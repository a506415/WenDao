using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using LudeonTK;
using RimWorld;
using PlanetTile = RimWorld.Planet.PlanetTile;
using Tile = RimWorld.Planet.Tile;
using Hilliness = RimWorld.Planet.Hilliness;
using WorldObject = RimWorld.Planet.WorldObject;
using SettleUtility = RimWorld.Planet.SettleUtility;
using Verse;
using Verse.AI;
using static WenDao.Tests.TestKit;

namespace WenDao.Tests
{
    /// <summary>
    /// 各種環境的長時間模擬：在指定生態域開一座小殖民地，說書人照常運作，並密集觸發本 mod 的事件與襲擊。
    /// 不檢查勝負，只檢查沒有錯誤、狀態合理；結果以 [WenDao report] 記錄。test-worker 會在每項之後存檔再讀檔。
    /// </summary>
    public static partial class Tests
    {
        private const float SimDays = 1.5f;
        private const int EventEvery = 5000;

        [DebugAction(Cat, "Sim 1: temperate forest", allowedGameStates = OnMap)]
        private static void SimTemperate() => Simulate("TemperateForest", Hilliness.SmallHills);

        [DebugAction(Cat, "Sim 2: extreme desert", allowedGameStates = OnMap)]
        private static void SimDesert() => Simulate("ExtremeDesert", Hilliness.Flat);

        [DebugAction(Cat, "Sim 3: ice sheet", allowedGameStates = OnMap)]
        private static void SimIce() => Simulate("IceSheet", Hilliness.Flat);

        [DebugAction(Cat, "Sim 4: tropical swamp", allowedGameStates = OnMap)]
        private static void SimSwamp() => Simulate("TropicalSwamp", Hilliness.Flat);

        [DebugAction(Cat, "Sim 5: mountains", allowedGameStates = OnMap)]
        private static void SimMountain() => Simulate("BorealForest", Hilliness.Mountainous);

        [DebugAction(Cat, "Sim 6: sea ice", allowedGameStates = OnMap)]
        private static void SimSeaIce() => Simulate("SeaIce", Hilliness.Flat);

/// <summary>同點數的血煞教與海盜互打，看襲擊點數是否反映實際戰力。</summary>
        [DebugAction(Cat, "Sim 9: sect raiders against pirates", allowedGameStates = OnMap)]
        private static void SimBalance()
        {
            Faction sect = Sect("WD_Faction_BloodFiend"), pirates = Find.FactionManager.AllFactions.First(f => f.def.defName == "Pirate");
            sect.SetRelationDirect(pirates, FactionRelationKind.Hostile, false);
            var report = new List<string>();
            foreach (float points in new[] { 500f, 1500f, 4000f })
            {
                int wins = 0, losses = 0;
                string sizes = "";
                for (int n = 0; n < 4; n++)
                {
                    ClearSite();
                    var sides = new[] { sect, pirates }.Select((f, i) =>
                    {
                        var parms = new PawnGroupMakerParms { groupKind = PawnGroupKindDefOf.Combat, faction = f, points = points, tile = TestMap.Tile };
                        List<Pawn> group = PawnGroupMakerUtility.GeneratePawns(parms).ToList();
                        foreach (Pawn p in group)
                            GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(Site + new IntVec3(i == 0 ? -14 : 14, 0, 0), TestMap, 6), TestMap);
                        Verse.AI.Group.LordMaker.MakeNewLord(f, new Verse.AI.Group.LordJob_DefendPoint(Site, 6f, 40f), TestMap, group);
                        return group;
                    }).ToList();
                    if (n == 0)
                        sizes = sides[0].Count + " vs " + sides[1].Count;
                    bool Up(List<Pawn> side) => side.Any(p => p.Spawned && !p.Dead && !p.Downed);
                    for (int i = 0; i < 8000 && Up(sides[0]) && Up(sides[1]); i++)
                        Tick(1);
                    if (Up(sides[0]) && !Up(sides[1]))
                        wins++;
                    else if (Up(sides[1]) && !Up(sides[0]))
                        losses++;
                    foreach (Pawn p in sides.SelectMany(x => x).ToList())
                    {
                        if (p.Dead)
                            p.Corpse?.Destroy();
                        else
                            Dismiss(p);
                    }
                }
                report.Add(points + " points (" + sizes + "): " + wins + " won, " + losses + " lost");
            }
            Log.Message("[WenDao report] sect vs pirates: " + string.Join("; ", report));
        }

                private static void Simulate(string biome, Hilliness hills)
        {
            Map map = NewColonyMap(biome, hills);
            BuildSimBase(map);
            List<Pawn> colony = SimColonists();
            int start = Find.TickManager.TicksGame, end = start + (int)(SimDays * GenDate.TicksPerDay);
            var fired = new Dictionary<string, int>();
            var clock = Stopwatch.StartNew();
            DebugSettings.enableStoryteller = true;
            float progress = colony.Sum(p => p.GetCultivation()?.progress ?? 0f);
            try
            {
                while (Find.TickManager.TicksGame < end)
                {
                    int now = Find.TickManager.TicksGame - start;
                    if (now % EventEvery == 0)
                        SimEvent(map, now / EventEvery, fired);
                    if (now % 250 == 0)
                        SimUpkeep(map);
                    Tick(1);
                }
            }
            catch (System.Exception e)
            {
                throw new System.Exception("after " + (Find.TickManager.TicksGame - start) + " ticks: " + e);
            }
            finally
            {
                DebugSettings.enableStoryteller = false;
            }
            clock.Stop();

            Check(map.AllCells.All(c => Grid.QiAt(c) >= 0f && Grid.QiAt(c) < 10f), "qi grid has invalid values");
            foreach (Pawn p in PawnsFinder.AllMapsWorldAndTemporary_Alive.Where(x => x.GetCultivation() != null))
            {
                Hediff_Cultivation c = p.GetCultivation();
                Check(c.realm != null && c.stage < c.realm.StageCount && c.progress >= 0f && !float.IsNaN(c.progress), p + " has broken cultivation");
                Need z = Zhenyuan(p);
                Check(z == null || (z.CurLevel >= 0f && z.CurLevel <= z.MaxLevel + 0.01f), p + " has invalid essence " + z?.CurLevel + "/" + z?.MaxLevel);
            }
            CheckLeaders("after simulating " + biome);
            int alive = colony.Count(p => !p.Dead);
            Log.Message("[WenDao report] " + biome + " " + map.mapTemperature.OutdoorTemp.ToString("0") + "C: " + alive + "/" + colony.Count + " founders alive, "
                        + map.mapPawns.FreeColonistsCount + " colonists now, cultivation +" + (colony.Where(p => !p.Dead).Sum(p => p.GetCultivation()?.progress ?? 0f) - progress).ToString("0")
                        + ", " + ((end - start) / clock.Elapsed.TotalSeconds).ToString("0") + " ticks/s, events " + string.Join(" ", fired.Select(f => f.Key + "x" + f.Value)));
        }

        /// <summary>在世界上找（或改出）指定生態域的地格，開新殖民地地圖並移除舊地圖。</summary>
        private static Map NewColonyMap(string biome, Hilliness hills)
        {
            BiomeDef def = Def<BiomeDef>(biome);
            List<Map> old = Find.Maps.ToList();
            PlanetTile tile = PlanetTile.Invalid;
            var candidates = Enumerable.Range(0, Find.WorldGrid.TilesCount).Select(i => Find.WorldGrid[i]).Where(t => !Find.WorldObjects.AnyWorldObjectAt(t.tile)).ToList();
            if (candidates.Where(t => t.PrimaryBiome == def && t.hilliness == hills).TryRandomElement(out Tile found) || candidates.Where(t => t.PrimaryBiome == def).TryRandomElement(out found))
                tile = found.tile;
            else
            {
                // 小世界不一定有每種生態域：改造一格陸地
                found = candidates.Where(t => !t.WaterCovered).RandomElement();
                tile = found.tile;
                found.PrimaryBiome = def;
                found.temperature = 35f;
                found.rainfall = 50f;
            }
            found.hilliness = hills;
            SettleUtility.AddNewHome(tile, Faction.OfPlayer);
            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(tile, new IntVec3(200, 1, 200), null);
            Current.Game.CurrentMap = map;
            foreach (Map m in old)
            {
                WorldObject parent = m.Parent;
                Current.Game.DeinitAndRemoveMap(m, false);
                if (!parent.Destroyed)
                    parent.Destroy();
            }
            return map;
        }

        private static void BuildSimBase(Map map)
        {
            ClearSite(1f);
            CellRect room = CellRect.CenteredOn(Site, 7);
            foreach (IntVec3 c in room)
            {
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
                map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                if (room.IsOnEdge(c))
                    Place(c.x == Site.x && c.z == room.minZ ? "Door" : "Wall", c, "BlocksGranite");
            }
            foreach (int x in new[] { -5, -3, -1 })
                Place("WD_MeditationCushion", Site + new IntVec3(x, 0, 5), Stuff("WD_MeditationCushion")).TryGetComp<CompRefuelable>().Refuel(5f);
            Thing array = Place("WD_QiGatheringArray", Site + new IntVec3(-3, 0, 3), "BlocksGranite");
            array.TryGetComp<CompRefuelable>().Refuel(30f);
            for (int i = 0; i < 6; i++)
                GenSpawn.Spawn(MakeOwned("Bed", "WoodLog"), Site + new IntVec3(-5 + 2 * i, 0, -4), map, Rot4.North);
            Place("WD_AlchemyFurnace", Site + new IntVec3(4, 0, 4), Stuff("WD_AlchemyFurnace"));
            Place("MealSurvivalPack", Site + new IntVec3(0, 0, 0), count: 10);
            for (int i = 0; i < 6; i++)
                Place("MealSurvivalPack", Site + new IntVec3(1 + i, 0, 0), count: 10);
            Place("WD_SpiritStone", Site + new IntVec3(0, 0, 1), count: 50);
            Place("WD_Slip_ProfoundWater", Site + new IntVec3(1, 0, 1));
            Place("MedicineIndustrial", Site + new IntVec3(2, 0, 1), count: 25);
        }

        private static Thing MakeOwned(string def, string stuff)
        {
            Thing t = ThingMaker.MakeThing(Def<ThingDef>(def), Def<ThingDef>(stuff));
            t.SetFactionDirect(Faction.OfPlayer);
            return t;
        }

        private static List<Pawn> SimColonists()
        {
            var colony = new List<Pawn>();
            string[] techniques = { "WD_Technique_BlazingFire", "WD_Technique_MetalSword", "WD_Technique_ThickEarth", "WD_Technique_Evergreen" };
            for (int i = 0; i < 7; i++)
            {
                IntVec3 cell = Site + new IntVec3(i - 3, 0, -1);
                Pawn p = i < 4 ? Cultivator(cell, i == 1 ? "WD_FoundationEstablishment" : "WD_QiRefining", i) : Mortal(cell);
                p.GetSpiritRoot().revealed = true;
                if (i < 4)
                    Know(p, techniques[i], 2);
                else
                    p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("Gun_AssaultRifle")));
                p.workSettings.EnableAndInitialize();
                p.workSettings.SetPriority(Def<WorkTypeDef>("WD_Cultivate"), 2);
                for (int h = 8; h < 14; h++)
                    p.timetable.SetAssignment(h, WD_DefOf.WD_CultivationTime);
                colony.Add(p);
            }
            return colony;
        }

        /// <summary>室內保持舒適（只考驗戶外環境），敵人在場時全員徵召守在屋內，並隨機答覆宗門來信。</summary>
        private static void SimUpkeep(Map map)
        {
            Room room = Site.GetRoom(map);
            if (room != null && !room.UsesOutdoorTemperature)
                room.Temperature = 21f;
            bool danger = map.attackTargetsCache.TargetsHostileToColony.ToList().Any(t => t.Thing is Pawn p && !p.Downed && p.Position.InHorDistOf(Site, 45f) && !p.IsPsychologicallyInvisible());
            foreach (Pawn p in map.mapPawns.FreeColonistsSpawned.ToList())
            {
                if (p.drafter != null && p.drafter.Drafted != danger && !p.Downed && !p.InMentalState)
                    p.drafter.Drafted = danger;
            }
            foreach (ChoiceLetter letter in Find.LetterStack.LettersListForReading.OfType<ChoiceLetter_Sect>().ToList())
                letter.Choices.Where(o => !o.disabled).RandomElement().action?.Invoke(); // 稍後再說的選項沒有動作
            Find.WindowStack.TryRemove(typeof(Dialog_NodeTree), false);
        }

        private static void SimEvent(Map map, int step, Dictionary<string, int> fired)
        {
            var own = DefDatabase<IncidentDef>.AllDefs.Where(d => d.defName.StartsWith("WD_")).OrderBy(d => d.defName).ToList();
            IncidentDef def = step % 4 == 3 ? IncidentDefOf.RaidEnemy : own[(step - step / 4) % own.Count];
            var parms = StorytellerUtility.DefaultParmsNow(def.category, map);
            parms.forced = true;
            if (def == IncidentDefOf.RaidEnemy)
            {
                parms.faction = step % 8 == 3 ? Sect("WD_Faction_BloodFiend") : null;
                parms.points = 100f + 20f * step;
            }
            if (!def.Worker.CanFireNow(parms) || !def.Worker.TryExecute(parms))
                return;
            fired[def.defName] = fired.TryGetValue(def.defName, 0) + 1;
        }
    }
}
