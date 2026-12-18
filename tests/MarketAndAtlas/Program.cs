using System.Globalization;
using POE2Radar.Core.Game;
using POE2Radar.Overlay;
using Entry = POE2Radar.Core.Game.Poe2CurrencyExchange.StockEntry;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
static void Check(bool pass, string message)
{
    if (!pass) throw new InvalidOperationException(message);
}

// Steam 27464856, I Want Exalted / I Have Chaos. Unpriced remainder excluded.
var offers = ExchangeGuide.Ladder([
    new Entry(164, 1, 164), new Entry(324, 1, 2592), new Entry(163, 1, 652),
    new Entry(160, 1, 37920), new Entry(157, 1, 15700), new Entry(0, 0, 419371)
], false, 8);
Check(offers.Count == 5 && offers[1].CumStock == 2756, "Cumulative want stock");
Check(ExchangeGuide.Summary(offers, []) == "Best 324:1", "One-sided market");
Check(ExchangeGuide.Fill(offers, 1) == "Spend 1 → get 324", "Chaos to Exalted");
Check(ExchangeGuide.Fill(offers, 9) == "Spend 9 → get 2,756", "Depth across two tiers");
Check(ExchangeGuide.Fill(offers, 0) == "", "Blank quantity");
var expensive = ExchangeGuide.Ladder([new Entry(1, 487, 3)], false, 8);
Check(ExchangeGuide.Rate(expensive[0]) == "1:487", "Small rates retain exact units");
Check(ExchangeGuide.Fill(expensive, 1000) == "Spend 974 → get 2  ·  26 left", "Whole lots");
Check(ExchangeGuide.Fill(expensive, 486).StartsWith("No whole lot"), "Insufficient payment");
Check(ExchangeGuide.Fill(expensive, 2000) == "Spend 1,461 → get 3  ·  539 left", "Stock cap");
foreach (var suffix in new[] { "Ezomyte", "Maraketh", "Karui", "EzomytePvP", "MarakethPvP",
                              "KaruiPvP", "Vampire", "Vampire_Arena", "Unclaimed" })
    Check(Poe2Atlas.Classify("Conquerors_Castle_" + suffix) == "Castle", suffix);
foreach (var code in new[] { "MapStronghold", "MapFortress", "Conquerors_EstateSiege", "ChayulaLeague_Tower",
                              "Conquerors_FaridunGates_Endgame", "Conquerors_Endgame_Recruit" })
    Check(Poe2Atlas.Classify(code) != "Castle", code);
Check(Poe2Atlas.Classify("MapUberBoss_JadeCitadel") == "Citadel", "Jade Isles");
Check(Poe2Atlas.IsUsableRecruitmentOutpost("Conquerors_Endgame_Recruit", true, false), "Accessible outpost is usable");
Check(!Poe2Atlas.IsUsableRecruitmentOutpost("Conquerors_Endgame_Recruit", false, false), "Locked outpost is not usable");
Check(!Poe2Atlas.IsUsableRecruitmentOutpost("Conquerors_Endgame_Recruit", false, true), "Consumed outpost is unmarked");
Check(!Poe2Atlas.IsUsableRecruitmentOutpost("Conquerors_Endgame_Recruit", true, true), "Completed outpost is unmarked");
Check(!Poe2Atlas.IsUsableRecruitmentOutpost("MapMire", true, false), "Normal accessible map is not an outpost");
Check(Poe2Atlas.Classify("PlayerAtlasHideout") == "Player Hideout", "Active PlayerAtlasHideout classified");
Check(Poe2Atlas.Classify("PlayerAtlasHideoutInert") == "Normal", "Inert PlayerAtlasHideout ignored");
var powerOffers = RuneMonolithCatalog.Instance.Offers(32, 4, 6, false, 80);
Check(powerOffers.Count == 2 && powerOffers.Any(o => o.Name == "Sovereign Alloy") &&
      powerOffers.Any(o => o.Name == "Void Flux"), "Monolith Power @ hole 5 offers");
Check(RuneMonolithCatalog.Instance.Offers(-1, 0, 6, false, 80).Count == 0,
      "Failed anchor decode must not fall back to unique offers");

// Conquerors Battlefield placement solver check (Noble Necropolis live army, with & without Siege B3)
var ghoul = new Poe2Battlefield.TroopInfo("Vampire/Ghoul", "Skulking Ghoul", "Weak Undead monster.", ["Vampiric"], ["Undead", "Melee"], []);
var necro = new Poe2Battlefield.TroopInfo("Factionless/SpinedNecromancer", "Spined Necromancer", "Unholy caster.", ["UnholyMagic"], ["Melee"], []);
var jav = new Poe2Battlefield.TroopInfo("Maraketh/MutewindWomanJavelin", "Faridun Javelineer", "Mid-ranged melee.", ["ThrownWeapon"], ["Human", "Melee"], ["FireVulnerable"]);
var brute = new Poe2Battlefield.TroopInfo("Factionless/BoneCultistShield", "Lost Men Brute", "Blocks ranged.", ["BlocksRanged"], ["Human", "Melee"], ["FireVulnerable"]);
var garg = new Poe2Battlefield.TroopInfo("Factionless/GargoyleGolem", "Gargoyle Demon", "Resilient melee.", ["Sturdy", "BlocksRanged"], ["Melee"], ["PhysicalResistant"]);
var cleaver = new Poe2Battlefield.TroopInfo("Ezomyte/LivingMercenary", "Ezomyte Cleaver", "Basic soldier.", [], ["Human", "Melee"], ["FireVulnerable"]);
var sniper = new Poe2Battlefield.TroopInfo("Factionless/GemlingSniper", "Gemling Sniper", "Targets back lines.", ["TargetsBackLine"], ["Human", "Ranged"], ["FireVulnerable"]);
var cultist = new Poe2Battlefield.TroopInfo("Ezomyte/PictFemaleBow", "Cultist Archer", "Effective against Beasts.", ["EffectiveBeasts"], ["Human", "Lightweight", "Ranged"], ["FireVulnerable"]);
var sprig = new Poe2Battlefield.TroopInfo("Ezomyte/TwigMonsterCaster", "Skeleton Spriggan", "Heals adjacent allies.", [], ["Ranged"], ["FireVulnerable"]);
var champ = new Poe2Battlefield.TroopInfo("Ezomyte/CourtGuards/CourtGuardUpgraded", "Ezomyte Champion", "Blocks ranged.", ["BlocksRanged"], ["Human", "Melee"], ["FireVulnerable"]);
var sharp = new Poe2Battlefield.TroopInfo("Ezomyte/CourtGuardArcher", "Ezomyte Sharpshooter", "Fire arrows.", ["DamageFire"], ["Human", "Ranged"], ["FireVulnerable"]);
var knight = new Poe2Battlefield.TroopInfo("Ezomyte/CourtGuardKnight", "Hedge Knight", "Effective against Undead.", ["EffectiveUndead"], ["Human", "Melee"], ["FireVulnerable"]);

var bfSnap = new Poe2Battlefield.Snapshot(true, false, 8034, 8216,
[
    new(1, 166, cleaver, 0, 0, 140, 120),
    new(2, 1, sniper, 0, 0, 140, 120),
    new(3, 241, cultist, 0, 0, 140, 120),
    new(4, 273, garg, 0, 0, 140, 120),
    new(5, 303, sprig, 0, 0, 140, 120),
    new(6, 87, champ, 0, 0, 140, 120),
    new(7, 73, sharp, 0, 0, 140, 120),
    new(8, 44, knight, 0, 0, 140, 120),
],
[
    new(0, false, 130, necro),
    new(1, false, 248, jav),
    new(2, false, 121, brute),
    new(3, false, 161, brute),
    new(0, true, 624, ghoul),
    new(1, true, 1414, ghoul),
    new(2, true, 1154, ghoul),
    new(3, true, 164, garg),
]);

var plan8 = BattlefieldAdvisor.Solve(bfSnap, reserveSiege: false);
Check(plan8.Cells.Count(c => c.Unit != null) == 8, "All 8 units assigned without siege");
var knightCell = plan8.Cells.First(c => c.Unit?.SlotIndex == 8);
Check(knightCell.IsFront && knightCell.Lane is 0 or 1 or 2, "Hedge Knight placed frontline against Undead");
var planSiege = BattlefieldAdvisor.Solve(bfSnap, reserveSiege: true);
Check(planSiege.Cells.Single(c => c.Code == "B3").IsSiege, "B3 reserved for Siege");
Check(planSiege.Badges.Count(b => b.TargetCode == "BENCH") == 1, "1 unit benched when Siege reserves B3");
Check(planSiege.Badges.Single(b => b.TargetCode == "BENCH").Slot.SlotIndex == 2, "1-unit Gemling Sniper benched first");

// Classic Expedition marker classification + order-sensitive planner & warning-remnant avoidance checks
Check(Poe2Expedition.ClassifyMarker("Metadata/Terrain/Doodads/Leagues/Expedition/elitemarker_02.ao") == Poe2Expedition.TargetKind.RunicMonster, "Runic marker");
Check(Poe2Expedition.ClassifyMarker("Metadata/Terrain/Doodads/Leagues/Expedition/ChestMarkers/ChestCurrency.ao") == Poe2Expedition.TargetKind.ChestCurrency, "Currency chest marker");
Check(Poe2Expedition.ClassifyMarker("Metadata/Terrain/Doodads/Leagues/Expedition/monstermarker.ao") == Poe2Expedition.TargetKind.NormalMonster, "Normal monster marker");

var expSnap = new Poe2Expedition.Snapshot(
    HasEncounter: true, Detonated: false, IsLogbook: true,
    DetonatorGrid: new(100, 100), DetonatorWorld: new() { X = 1087, Y = 1087, Z = 0 },
    TotalExplosives: 3, RemainingExplosives: 3, RadiusBonusPct: 0, RangeBonusPct: 0,
    AutoRadiusGrid: 30f, AutoRangeGrid: 87f,
    Remnants:
    [
        new(1, new(140, 100), new() { X = 1522, Y = 1087, Z = 0 }, ["ExpeditionRelicUpsidePackSize", "ExpeditionRelicUpsideItemRarityMonster"]),
        new(2, new(140, 160), new() { X = 1522, Y = 1739, Z = 0 }, ["ExpeditionRelicDownsideImmunePhysicalDamage", "ExpeditionRelicUpsideLogbookQuantity"]),
    ],
    Targets:
    [
        new(10, new(200, 100), new() { X = 2174, Y = 1087, Z = 0 }, Poe2Expedition.TargetKind.RunicMonster, "elitemarker.ao"),
        new(11, new(205, 105), new() { X = 2228, Y = 1141, Z = 0 }, Poe2Expedition.TargetKind.RunicMonster, "elitemarker.ao"),
        new(12, new(140, 162), new() { X = 1522, Y = 1761, Z = 0 }, Poe2Expedition.TargetKind.RunicMonster, "elitemarker.ao"),
    ],
    PlacedExplosives: []);

var expCfg = new ExpeditionPlanner.Config
{
    WarnKeys = new HashSet<string>(["ImmunePhysical"], StringComparer.OrdinalIgnoreCase),
    MaxSearchSeconds = 0.6f,
    SearchThreads = 2,
    PopulationSize = 40,
};
var orderRemnantFirst = ExpeditionPlanner.Evaluate(expSnap, null, expCfg, [new(140, 100), new(200, 100)]);
var orderLootFirst    = ExpeditionPlanner.Evaluate(expSnap, null, expCfg, [new(200, 100), new(140, 100)]);
Check(orderRemnantFirst.TotalScore > orderLootFirst.TotalScore, "Order-sensitive scoring: hitting upside remnant before runic loot scores higher");
var hitWarn = ExpeditionPlanner.Evaluate(expSnap, null, expCfg, [new(140, 160), new(200, 100)]);
Check(hitWarn.TotalWarningsHit == 1 && hitWarn.TotalScore == 0, "Warning remnant zeroes subsequent loot score");
var solved = ExpeditionPlanner.SolveAsync(expSnap, null, expCfg).GetAwaiter().GetResult();
Check(solved.Steps.Count == 3 && solved.TotalWarningsHit == 0 && solved.TotalScore >= orderRemnantFirst.TotalScore * 0.99,
    "Genetic solver avoids physical immune remnant and maximizes upside-boosted runic loot");

// High-value far Monolith (222 ex, ~3 hops away) must pull the explosive chain to capture it
var monoSnap = expSnap with
{
    TotalExplosives = 5,
    RemainingExplosives = 5,
    Targets = [
        ..expSnap.Targets,
        new(0x7F000001u, new(320, 100), new() { X = 3478, Y = 1087, Z = 0 }, Poe2Expedition.TargetKind.Monolith, "Expedition2Encounter", 222.0, "Perfect Jeweller's Orb"),
    ],
};
var solvedMono = ExpeditionPlanner.SolveAsync(monoSnap, null, expCfg).GetAwaiter().GetResult();
Check(solvedMono.TotalWarningsHit == 0 && solvedMono.TotalMonolithEx >= 220.0,
    "High-value far Monolith (222 ex) pulls multi-explosive chain to capture it");

Console.WriteLine("Exchange, Atlas, Monolith, Battlefield, and Expedition regression checks passed.");
