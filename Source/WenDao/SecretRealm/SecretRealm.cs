using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace WenDao
{
    /// <summary>秘境現世：在附近地格開一處限時地點。</summary>
    public class IncidentWorker_SecretRealm : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms) => base.CanFireNowSub(parms) && TryFindTile((Map)parms.target, out _);

        private static bool TryFindTile(Map map, out PlanetTile tile) => TileFinder.TryFindNewSiteTile(out tile, map.Tile, 3, 14);

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var map = (Map)parms.target;
            if (!TryFindTile(map, out PlanetTile tile))
                return false;
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            float points = t.secretRealmPoints.ClampToRange(StorytellerUtility.DefaultThreatPointsNow(map));
            Site site = SiteMaker.MakeSite(WD_DefOf.WD_SecretRealm, tile, null, threatPoints: points);
            site.GetComponent<TimeoutComp>().StartTimeout((int)(t.secretRealmDaysOpen * GenDate.TicksPerDay));
            Find.WorldObjects.Add(site);
            Find.LetterStack.ReceiveLetter(def.letterLabel, def.letterText.Formatted(t.secretRealmDaysOpen.ToString("0"), (t.secretRealmExploreDays * 24f).ToString("0")), def.letterDef, site);
            return true;
        }
    }

    public class SitePartWorker_SecretRealm : SitePartWorker
    {
        public override void PostMapGenerate(Map map)
        {
            base.PostMapGenerate(map);
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            MapComponent_SpiritQi.For(map).ShiftAll(t.secretRealmQi, true);
            map.gameConditionManager.RegisterCondition(GameConditionMaker.MakeCondition(WD_DefOf.WD_RealmClosing, (int)(t.secretRealmExploreDays * GenDate.TicksPerDay)));
        }
    }

    /// <summary>秘境即將閉合：時限一到，把所有自己人連同所攜之物送出。</summary>
    public class GameCondition_RealmClosing : GameCondition
    {
        private const int WarnTicks = 7500;
        private bool warned;

        public override void GameConditionTick()
        {
            base.GameConditionTick();
            if (warned || TicksLeft > WarnTicks)
                return;
            warned = true;
            Find.LetterStack.ReceiveLetter("WD_LetterRealmClosingLabel".Translate(), "WD_LetterRealmClosing".Translate(TicksLeft.ToStringTicksToPeriod()),
                LetterDefOf.NegativeEvent, new TargetInfo(SingleMap.Center, SingleMap));
        }

        public override void End()
        {
            Map map = SingleMap;
            base.End();
            Expel(map);
        }

        public static void Expel(Map map)
        {
            List<Pawn> ours = map.mapPawns.AllPawns.Where(p => !p.Dead && (p.Faction == Faction.OfPlayer || p.HostFaction == Faction.OfPlayer)).ToList();
            foreach (Pawn p in ours.Where(p => p.ParentHolder is Pawn_CarryTracker))
                ((Pawn_CarryTracker)p.ParentHolder).TryDropCarriedThing(((Pawn_CarryTracker)p.ParentHolder).pawn.Position, ThingPlaceMode.Near, out _);
            ours.RemoveAll(p => !p.Spawned);
            if (!ours.Any(p => p.IsColonist))
                return;
            Caravan caravan = CaravanExitMapUtility.ExitMapAndCreateCaravan(ours, Faction.OfPlayer, map.Tile, CaravanExitMapUtility.RandomBestExitTileFrom(map), PlanetTile.Invalid, false);
            Find.LetterStack.ReceiveLetter("WD_LetterRealmClosedLabel".Translate(), "WD_LetterRealmClosed".Translate(), LetterDefOf.NeutralEvent, caravan);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref warned, "warned");
        }
    }

    /// <summary>秘境的核心：殘破石殿、前人遺骸與遺物、靈藥，以及守關妖獸。</summary>
    public class GenStep_SecretRealm : GenStep
    {
        public ThingSetMakerDef treasure;
        public PawnKindDef remainsKind;
        public ThingDef rarePlant, commonPlant;
        public IntRange rarePlants = new IntRange(6, 10);
        public IntRange commonPlants = new IntRange(15, 25);
        public IntVec2 size = new IntVec2(15, 13);

        public override int SeedPart => 771934226;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (!RCellFinder.TryFindRandomCellNearTheCenterOfTheMapWith(c => c.Standable(map) && map.reachability.CanReachMapEdge(c, TraverseParms.For(TraverseMode.PassDoors)), map, out IntVec3 center))
                center = map.Center;
            CellRect hall = CellRect.CenteredOn(center, size.x, size.z).ClipInsideMap(map);
            ThingDef stone = GenStuff.RandomStuffInexpensiveFor(ThingDefOf.Wall, TechLevel.Neolithic, d => d.stuffProps.categories.Contains(StuffCategoryDefOf.Stony)) ?? ThingDefOf.BlocksGranite;
            foreach (IntVec3 c in hall)
            {
                foreach (Thing t in c.GetThingList(map).Where(t => t.def.destroyable && !(t is Pawn)).ToList())
                    t.Destroy();
                map.roofGrid.SetRoof(c, null);
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
                bool gate = c.x == hall.CenterCell.x && (c.z == hall.minZ || c.z == hall.maxZ);
                if (hall.IsOnEdge(c) && !gate && Rand.Chance(0.75f))
                {
                    Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, stone), c, map);
                    wall.HitPoints = Mathf.Max(1, Mathf.RoundToInt(wall.MaxHitPoints * Rand.Range(0.3f, 0.9f)));
                }
            }
            MapGenerator.GetOrGenerateVar<List<CellRect>>("UsedRects").Add(hall);

            foreach (Thing t in treasure.root.Generate())
                GenPlace.TryPlaceThing(t, hall.ContractedBy(2).RandomCell, map, ThingPlaceMode.Near, (thing, _) => thing.SetForbidden(true, false));
            LeaveRemains(hall.ContractedBy(2).RandomCell, map);
            Grow(rarePlant, rarePlants.RandomInRange, center, 14, hall, map);
            Grow(commonPlant, commonPlants.RandomInRange, center, 22, hall, map);
            SpawnGuardians(parms.sitePart?.parms.threatPoints ?? 400f, hall.CenterCell, map);
        }

        private void LeaveRemains(IntVec3 cell, Map map)
        {
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(remainsKind, null, forceGenerateNewPawn: true, forceDead: false));
            p.equipment?.DestroyAllEquipment();
            p.Kill(null);
            Corpse corpse = p.Corpse ?? p.MakeCorpse(null, null);
            corpse.TryGetComp<CompRottable>().RotProgress = 60f * GenDate.TicksPerYear;
            corpse.Age = 60 * GenDate.TicksPerYear;
            GenPlace.TryPlaceThing(corpse, cell, map, ThingPlaceMode.Near);
            corpse.SetForbidden(true, false);
        }

        private static void Grow(ThingDef def, int count, IntVec3 center, int radius, CellRect hall, Map map)
        {
            for (int i = 0; i < count; i++)
            {
                if (!CellFinder.TryFindRandomCellNear(center, map, radius, c => c.Standable(map) && c.GetPlant(map) == null && c.GetEdifice(map) == null && !hall.Contains(c) && !c.Roofed(map), out IntVec3 cell))
                    continue;
                if (map.fertilityGrid.FertilityAt(cell) < def.plant.fertilityMin)
                    map.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil); // 沙漠、冰原上的秘境也要有靈藥
                var plant = (Plant)GenSpawn.Spawn(def, cell, map);
                plant.Growth = Rand.Range(0.75f, 1f);
            }
        }

        private static void SpawnGuardians(float points, IntVec3 center, Map map)
        {
            List<Pawn> beasts = DemonBeastUtility.Generate(points, map.Tile, OuterDemonUtility.Demons);
            foreach (Pawn b in beasts)
                GenSpawn.Spawn(b, CellFinder.RandomClosewalkCellNear(center, map, 7), map);
            if (beasts.Count > 0)
                LordMaker.MakeNewLord(OuterDemonUtility.Demons, new LordJob_DefendPoint(center, 10f, 28f), map, beasts);
        }
    }
}
