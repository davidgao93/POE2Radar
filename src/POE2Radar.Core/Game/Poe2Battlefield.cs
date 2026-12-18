using System.Globalization;
using NumVec2 = System.Numerics.Vector2;

namespace POE2Radar.Core.Game;

/// <summary>
/// Live read layer for the Conquerors of Wraeclast (1.0) Battlefield planning screen.
/// Reads the player's 8 army slots (with screen rects for badge overlays) and the 8 enemy
/// battlefield squads (mapped to exact lane 0..3 top-left → bottom-right, front/back row),
/// plus each troop's structured traits, tags, and resistances from <c>ConquerorsTroopTypes.dat</c>.
/// Validated live on Steam build 27464856.
/// </summary>
public sealed class Poe2Battlefield
{
    private readonly MemoryReader _reader;
    private readonly Dictionary<nint, TroopInfo> _troopCache = new();
    private nint _bfPanel;
    private nint _enemyContainer;
    private nint _enemyPowerText;
    private DateTime _nextResolveUtc = DateTime.MinValue;
    private const int ResolveThrottleMs = 250;

    public Poe2Battlefield(MemoryReader reader) => _reader = reader;

    public sealed record TroopInfo(
        string Id,
        string Name,
        string Description,
        IReadOnlyList<string> Properties,
        IReadOnlyList<string> Tags,
        IReadOnlyList<string> Resistances);

    public sealed record PlayerSlot(
        int SlotIndex, // 1..8 (visual top-left to bottom-right in the 2x4 bar)
        int Count,
        TroopInfo Troop,
        float X, float Y, float W, float H);

    /// <summary>One enemy squad on the 4-lane x 2-row battlefield.
    /// <see cref="Lane"/>: 0 = top-left (col 3), 1 = upper-mid (col 2), 2 = lower-mid (col 1), 3 = bottom-right (col 0).
    /// <see cref="IsFront"/>: true = enemy frontline (row 1), false = enemy backline (row 0).</summary>
    public sealed record EnemySquad(
        int Lane,
        bool IsFront,
        int Count,
        TroopInfo Troop);

    public sealed record SlotWorldPos(int Lane, bool IsFront, Vector3 World);

    public sealed record Snapshot(
        bool Open,
        bool SiegeAvailable,
        int PlayerPower,
        int EnemyPower,
        IReadOnlyList<PlayerSlot> PlayerSlots,
        IReadOnlyList<EnemySquad> EnemySquads,
        IReadOnlyList<SlotWorldPos>? PlayerSlotPositions = null);

    public static readonly Snapshot Closed = new(false, false, 0, 0, Array.Empty<PlayerSlot>(), Array.Empty<EnemySquad>(), Array.Empty<SlotWorldPos>());

    public Snapshot Read(nint inGameState, float winW, float winH)
    {
        var uiRoot = Ptr(inGameState + Poe2.InGameState.UiRoot);
        if (uiRoot == 0) { Invalidate(); return Closed; }

        var now = DateTime.UtcNow;
        if (_bfPanel == 0 || !IsBattlefieldPanel(_bfPanel))
        {
            if (now < _nextResolveUtc) return Closed;
            _nextResolveUtc = now.AddMilliseconds(ResolveThrottleMs);
            _bfPanel = FindBattlefieldPanel(uiRoot);
            if (_bfPanel == 0) return Closed;
        }

        if (!HierarchicallyVisible(_bfPanel)) return Closed;

        // Player 8-slot bar: bf.5.0.1
        var p5 = Child(_bfPanel, 5);
        var p50 = Child(p5, 0);
        var playerContainer = Child(p50, 1);
        if (playerContainer == 0 || !Children(playerContainer, out var pFirst, out var pCount) || pCount <= 0)
            return Closed;

        var playerSlots = new List<PlayerSlot>((int)Math.Min(pCount, 8));
        for (int i = 0; i < pCount && i < 8; i++)
        {
            var slotEl = Ptr(pFirst + i * 8);
            var portrait = Child(slotEl, 0);
            if (portrait == 0) continue;
            var row = Ptr(portrait + Poe2.Battlefield.TroopRow);
            if (row == 0 || !IsTroopHolder(Ptr(portrait + Poe2.Battlefield.TroopHolder))) continue;
            var troop = ReadTroop(row);
            if (troop is null) continue;
            var countEl = Child(portrait, 0);
            var count = ParseInt(countEl != 0 ? ReadStdWString(countEl + Poe2.UiElement.Text) : "");
            TryScreenRect(slotEl, winW, winH, out var pos, out var sz);
            playerSlots.Add(new PlayerSlot(i + 1, count, troop, pos.X, pos.Y, sz.X, sz.Y));
        }

        var playerPowerEl = Child(Child(p50, 2), 1);
        var playerPower = ParseInt(playerPowerEl != 0 ? ReadStdWString(playerPowerEl + Poe2.UiElement.Text) : "");
        var siegeSlot = Child(p5, 1);
        var siegeAvailable = siegeSlot != 0 && Visible(siegeSlot);

        // Enemy 8-squad roster from the World/Conquerors preview panel (populated whenever a battle is entered).
        if (_enemyContainer == 0 || !IsEnemyContainer(_enemyContainer))
            (_enemyContainer, _enemyPowerText) = FindEnemyContainer(uiRoot);

        var enemySquads = new List<EnemySquad>(8);
        var enemyPower = _enemyPowerText != 0 ? ParseInt(ReadStdWString(_enemyPowerText + Poe2.UiElement.Text)) : 0;
        if (_enemyContainer != 0 && Children(_enemyContainer, out var eFirst, out var eCount))
        {
            for (int i = 0; i < eCount && i < 8; i++)
            {
                var slotEl = Ptr(eFirst + i * 8);
                var portrait = Child(slotEl, 0);
                if (portrait == 0) continue;
                var row = Ptr(portrait + Poe2.Battlefield.TroopRow);
                if (row == 0 || !IsTroopHolder(Ptr(portrait + Poe2.Battlefield.TroopHolder))) continue;
                var troop = ReadTroop(row);
                if (troop is null) continue;
                var countEl = Child(portrait, 0);
                var count = ParseInt(countEl != 0 ? ReadStdWString(countEl + Poe2.UiElement.Text) : "");
                if (count <= 0) continue;
                // Verified live against Noble Necropolis screenshot & 3D entity positions:
                // i = 0..3 -> enemy backline, lanes 0..3 (top-left -> bottom-right)
                // i = 4..7 -> enemy frontline, lanes 0..3 (top-left -> bottom-right)
                bool isFront = i >= 4;
                int lane = i % 4;
                enemySquads.Add(new EnemySquad(lane, isFront, count, troop));
            }
        }

        var slotPositions = ReadSlotWorldPositions(_bfPanel + Poe2.Battlefield.PlayerSlotsVec);
        return new Snapshot(true, siegeAvailable, playerPower, enemyPower, playerSlots, enemySquads, slotPositions);
    }

    private List<SlotWorldPos> ReadSlotWorldPositions(nint vecAddr)
    {
        var result = new List<SlotWorldPos>(8);
        var first = Ptr(vecAddr);
        if (first == 0 || !_reader.TryReadStruct<nint>(vecAddr + 8, out var last)) return result;
        var count = ((long)last - first) / Poe2.Battlefield.SlotEntryStride;
        if (count is <= 0 or > 16) return result;
        for (int i = 0; i < count; i++)
        {
            var entry = first + i * Poe2.Battlefield.SlotEntryStride;
            var ent = Ptr(entry);
            if (ent == 0) continue;
            if (!_reader.TryReadStruct<byte>(entry + Poe2.Battlefield.SlotRowOff, out var row)) continue;
            if (!_reader.TryReadStruct<byte>(entry + Poe2.Battlefield.SlotColOff, out var col)) continue;
            if (row > 1 || col > 3) continue;
            if (TryReadMarkerWorld(ent, out var world))
                result.Add(new SlotWorldPos(3 - col, row == 1, world));
        }
        return result;
    }

    private bool TryReadMarkerWorld(nint ent, out Vector3 world)
    {
        world = default;
        var cl0 = Ptr(ent + Poe2.Entity.ComponentList);
        if (cl0 == 0 || !_reader.TryReadStruct<nint>(ent + Poe2.Entity.ComponentList + 8, out var cl1)) return false;
        var n = ((long)cl1 - cl0) / 8;
        if (n is <= 0 or > 24) return false;
        for (int i = 0; i < n; i++)
        {
            var comp = Ptr(cl0 + i * 8);
            if (comp == 0) continue;
            if (_reader.TryReadStruct<Vector3>(comp + Poe2.Render.CurrentWorldPosition, out var v) &&
                float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) &&
                v.X is > 100f and < 100000f && v.Y is > 100f and < 100000f && MathF.Abs(v.Z) < 10000f)
            {
                world = v;
                return true;
            }
        }
        return false;
    }

    private void Invalidate()
    {
        _bfPanel = 0;
        _enemyContainer = 0;
        _enemyPowerText = 0;
        _troopCache.Clear();
    }

    // ── panel locators ────────────────────────────────────────────────────────────────────────────

    private bool IsBattlefieldPanel(nint el)
    {
        if (el == 0 || Ptr(el + Poe2.UiElement.Self) != el) return false;
        var title = Child(Child(el, 1), 0);
        if (title != 0 && string.Equals(ReadStdWString(title + Poe2.UiElement.Text), "Battlefield", StringComparison.OrdinalIgnoreCase))
            return true;
        var btn = Child(Child(Child(el, 2), 0), 0);
        return btn != 0 && string.Equals(ReadStdWString(btn + Poe2.UiElement.Text), "start battle", StringComparison.OrdinalIgnoreCase);
    }

    private nint FindBattlefieldPanel(nint uiRoot)
    {
        if (!Children(uiRoot, out var first, out var n)) return 0;
        for (long i = 0; i < n; i++)
        {
            var ch = Ptr(first + (nint)(i * 8));
            if (ch == 0 || !Visible(ch)) continue;
            if (IsBattlefieldPanel(ch)) return ch;
        }
        return 0;
    }

    private bool IsEnemyContainer(nint el)
    {
        if (el == 0 || Ptr(el + Poe2.UiElement.Self) != el) return false;
        if (!Children(el, out var first, out var n) || n != 8) return false;
        for (int i = 0; i < 8; i++)
        {
            var portrait = Child(Ptr(first + i * 8), 0);
            if (portrait != 0 && IsTroopHolder(Ptr(portrait + Poe2.Battlefield.TroopHolder))) return true;
        }
        return false;
    }

    private (nint container, nint powerText) FindEnemyContainer(nint uiRoot)
    {
        // Fast path: World panel (UiRoot child 23) -> subtree containing "Enemy Power:"
        var world = Child(uiRoot, Poe2.AtlasPanel.UiRootChildIndex);
        if (world == 0) return (0, 0);

        // Known path in Steam 1.0: world.20.1.25 -> .1.0.0.2 ("Enemy Power:" value) and .2.0 (8 enemy slots)
        var knownPanel = Child(Child(Child(world, 20), 1), 25);
        var knownCont = Child(Child(knownPanel, 2), 0);
        if (IsEnemyContainer(knownCont))
        {
            var pow = Child(Child(Child(Child(knownPanel, 1), 0), 0), 2);
            return (knownCont, pow);
        }

        // Structural fallback: bounded BFS inside the World panel for "Enemy Power:" ancestor holding an 8-slot troop container.
        var q = new Queue<(nint el, int depth)>();
        q.Enqueue((world, 0));
        var seen = new HashSet<nint>();
        while (q.Count > 0 && seen.Count < 8000)
        {
            var (el, d) = q.Dequeue();
            if (el == 0 || d > 8 || !seen.Add(el) || Ptr(el + Poe2.UiElement.Self) != el) continue;
            var txt = ReadStdWString(el + Poe2.UiElement.Text);
            if (txt.StartsWith("Enemy Power", StringComparison.OrdinalIgnoreCase))
            {
                // Walk up to find the card ancestor holding both the power label and the 8-slot container.
                var par = Ptr(el + Poe2.UiElement.Parent);
                var powVal = par != 0 ? Child(par, 2) : 0;
                var anc = par;
                for (int up = 0; up < 5 && anc != 0; up++)
                {
                    if (Children(anc, out var af, out var an))
                    {
                        for (long k = 0; k < an && k < 16; k++)
                        {
                            var cand = Child(Ptr(af + (nint)(k * 8)), 0);
                            if (IsEnemyContainer(cand)) return (cand, powVal);
                        }
                    }
                    anc = Ptr(anc + Poe2.UiElement.Parent);
                }
            }
            if (Children(el, out var cf, out var cn) && cn <= 64)
                for (long i = 0; i < cn; i++) q.Enqueue((Ptr(cf + (nint)(i * 8)), d + 1));
        }
        return (0, 0);
    }

    // ── ConquerorsTroopTypes.dat reader ───────────────────────────────────────────────────────────

    private bool IsTroopHolder(nint holder)
    {
        if (holder == 0) return false;
        var fn = Ptr(holder + 0x08);
        return fn != 0 && string.Equals(_reader.ReadStringUtf16(fn, 64), "Data/Balance/ConquerorsTroopTypes.dat", StringComparison.OrdinalIgnoreCase);
    }

    private TroopInfo? ReadTroop(nint row)
    {
        if (_troopCache.TryGetValue(row, out var cached)) return cached;
        var buf = new byte[Poe2.Battlefield.TroopStride];
        if (_reader.TryReadBytes(row, buf) < buf.Length) return null;

        var idPtr = (nint)BitConverter.ToInt64(buf, Poe2.Battlefield.TroopId);
        var nmPtr = (nint)BitConverter.ToInt64(buf, Poe2.Battlefield.TroopName);
        var dsPtr = (nint)BitConverter.ToInt64(buf, Poe2.Battlefield.TroopDesc);
        var id = IsCanon(idPtr) ? _reader.ReadStringUtf16(idPtr, 64) : "";
        var name = IsCanon(nmPtr) ? _reader.ReadStringUtf16(nmPtr, 64) : "";
        var desc = IsCanon(dsPtr) ? _reader.ReadStringUtf16(dsPtr, 192) : "";
        if (name.Length == 0) name = id;
        if (name.Length == 0) return null;

        var props = ReadDatRefIds(buf, Poe2.Battlefield.TroopProperties);
        var tags = ReadDatRefIds(buf, Poe2.Battlefield.TroopTags);
        var res = ReadDatRefIds(buf, Poe2.Battlefield.TroopResistances);

        var info = new TroopInfo(id, name, desc, props, tags, res);
        _troopCache[row] = info;
        return info;
    }

    private string[] ReadDatRefIds(byte[] rowBuf, int off)
    {
        if (off + 16 > rowBuf.Length) return Array.Empty<string>();
        long cnt = BitConverter.ToInt64(rowBuf, off);
        var ptr = (nint)BitConverter.ToInt64(rowBuf, off + 8);
        if (cnt is <= 0 or > 24 || !IsCanon(ptr)) return Array.Empty<string>();
        var list = new List<string>((int)cnt);
        for (int k = 0; k < cnt; k++)
        {
            var rp = Ptr(ptr + k * 16);
            if (rp == 0) continue;
            var s0 = Ptr(rp);
            if (s0 == 0) continue;
            var s = _reader.ReadStringUtf16(s0, 64);
            if (s.Length > 0) list.Add(s);
        }
        return list.Count == 0 ? Array.Empty<string>() : list.ToArray();
    }

    // ── UI geometry & primitives (mirrors Poe2Runeforge) ──────────────────────────────────────────

    private bool TryScreenRect(nint el, float winW, float winH, out NumVec2 pos, out NumVec2 size)
    {
        pos = default; size = default;
        if (winW <= 0 || winH <= 0) return false;
        if (!_reader.TryReadStruct<byte>(el + Poe2.UiElement.ScaleIndex, out var idx)) return false;
        _reader.TryReadStruct<float>(el + Poe2.UiElement.LocalScaleMul, out var mul);
        _reader.TryReadStruct<float>(el + Poe2.UiElement.SizeW, out var uw);
        _reader.TryReadStruct<float>(el + Poe2.UiElement.SizeH, out var uh);
        var (sw, sh) = ScaleValue(idx, mul, winW, winH);
        if (sw <= 0f || sh <= 0f) return false;
        var p = UnscaledPos(el, 0, winW, winH);
        if (!float.IsFinite(p.X) || !float.IsFinite(p.Y)) return false;
        pos = new NumVec2(p.X * sw, p.Y * sh);
        size = new NumVec2(uw * sw, uh * sh);
        return size.X > 1f && size.Y > 1f;
    }

    private static (float w, float h) ScaleValue(byte idx, float mul, float winW, float winH)
    {
        if (mul == 0f) mul = 1f;
        var v1 = winW / (float)Poe2.UiElement.BaseResW;
        var v2 = winH / (float)Poe2.UiElement.BaseResH;
        float w = mul, h = mul;
        switch (idx)
        {
            case 1: w *= v1; h *= v1; break;
            case 2: w *= v2; h *= v2; break;
            case 3: w *= v1; h *= v2; break;
        }
        return (w, h);
    }

    private NumVec2 UnscaledPos(nint el, int depth, float winW, float winH)
    {
        _reader.TryReadStruct<float>(el + Poe2.UiElement.RelativePos, out var lx);
        _reader.TryReadStruct<float>(el + Poe2.UiElement.RelativePos + 4, out var ly);
        var local = new NumVec2(lx, ly);
        var parent = Ptr(el + Poe2.UiElement.Parent);
        if (parent == 0 || parent == el || depth >= 48) return local;

        var parentPos = UnscaledPos(parent, depth + 1, winW, winH);
        if (_reader.TryReadStruct<uint>(el + Poe2.UiElement.Flags, out var flags)
            && (flags & (1u << Poe2.UiElement.FlagModifyPosBit)) != 0)
        {
            _reader.TryReadStruct<float>(el + Poe2.UiElement.PositionModifier, out var mx);
            _reader.TryReadStruct<float>(el + Poe2.UiElement.PositionModifier + 4, out var my);
            parentPos += new NumVec2(mx, my);
        }

        _reader.TryReadStruct<byte>(el + Poe2.UiElement.ScaleIndex, out var elIdx);
        _reader.TryReadStruct<float>(el + Poe2.UiElement.LocalScaleMul, out var elMul);
        _reader.TryReadStruct<byte>(parent + Poe2.UiElement.ScaleIndex, out var pIdx);
        _reader.TryReadStruct<float>(parent + Poe2.UiElement.LocalScaleMul, out var pMul);
        if (pIdx == elIdx && pMul == elMul) return parentPos + local;

        var (psw, psh) = ScaleValue(pIdx, pMul, winW, winH);
        var (msw, msh) = ScaleValue(elIdx, elMul, winW, winH);
        if (msw == 0f || msh == 0f) return parentPos + local;
        return new NumVec2(parentPos.X * psw / msw + local.X, parentPos.Y * psh / msh + local.Y);
    }

    private bool HierarchicallyVisible(nint el)
    {
        var cur = el; var guard = 0;
        while (cur != 0 && guard++ < 16)
        {
            if (!Visible(cur)) return false;
            var par = Ptr(cur + Poe2.UiElement.Parent);
            if (par == cur) break;
            cur = par;
        }
        return true;
    }

    private bool Visible(nint el)
        => _reader.TryReadStruct<uint>(el + Poe2.UiElement.Flags, out var f)
           && (f & (1u << Poe2.UiElement.FlagVisibleBit)) != 0;

    private bool Children(nint el, out nint first, out long n)
    {
        first = Ptr(el + Poe2.UiElement.Children); n = 0;
        if (first == 0) return false;
        if (!_reader.TryReadStruct<nint>(el + Poe2.UiElement.ChildrenEnd, out var last)) return false;
        n = ((long)last - (long)first) / 8;
        return n is > 0 and <= 4096;
    }

    private nint Child(nint el, int index)
        => el != 0 && Children(el, out var first, out var n) && index >= 0 && index < n
            ? Ptr(first + (nint)(index * 8)) : 0;

    private string ReadStdWString(nint addr)
    {
        if (!_reader.TryReadStruct<int>(addr + 0x10, out var len) || len <= 0 || len > 512) return "";
        if (len < 8) return _reader.ReadStringUtf16(addr, len);
        var ptr = Ptr(addr);
        return ptr == 0 ? "" : _reader.ReadStringUtf16(ptr, len);
    }

    private static int ParseInt(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        var clean = s.Replace(",", "").Replace(" ", "").Trim();
        return int.TryParse(clean, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    private static bool IsCanon(nint p) => (ulong)p >= 0x10000 && (ulong)p <= 0x7FFFFFFFFFFF;

    private nint Ptr(nint addr)
    {
        if (!_reader.TryReadStruct<nint>(addr, out var p)) return 0;
        return IsCanon(p) ? p : 0;
    }
}
