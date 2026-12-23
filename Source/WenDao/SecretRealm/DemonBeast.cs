using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace WenDao
{
    /// <summary>
    /// 妖化：吸納靈氣而生變的動物。嚴重度隨所在靈氣緩慢增長，死時凝出妖丹；馴服後即為靈獸。
    /// </summary>
    public class Hediff_DemonBeast : HediffWithComps
    {
        private const int Interval = 2500;

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (pawn.Spawned && pawn.IsHashIntervalTick(Interval, delta))
                Severity += MapComponent_SpiritQi.For(pawn.Map).QiAt(pawn.Position) * WenDaoTuningDef.Get.beastGrowthPerDay * Interval / GenDate.TicksPerDay;
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            Map map = pawn.MapHeld;
            if (map == null)
                return;
            Thing core = ThingMaker.MakeThing(WD_DefOf.WD_BeastCore);
            core.stackCount = Mathf.Clamp(Mathf.RoundToInt(pawn.BodySize * (1f + 2f * Severity)), 1, core.def.stackLimit);
            GenPlace.TryPlaceThing(core, pawn.PositionHeld, map, ThingPlaceMode.Near);
        }
    }

    public static class DemonBeastUtility
    {
        public static bool CanTurn(Pawn p) => p.RaceProps.Animal && !p.RaceProps.Insect && p.RaceProps.IsFlesh && !p.Dead
                                              && !p.health.hediffSet.HasHediff(WD_DefOf.WD_DemonBeast);

        public static void Turn(Pawn p, float severity)
        {
            Hediff h = HediffMaker.MakeHediff(WD_DefOf.WD_DemonBeast, p);
            h.Severity = severity;
            p.health.AddHediff(h);
        }

        /// <summary>依點數生成一群同種妖獸；妖化使戰力約加倍，故點數折半計。</summary>
        public static List<Pawn> Generate(float points, PlanetTile tile, Faction faction)
        {
            var beasts = new List<Pawn>();
            float budget = points / WenDaoTuningDef.Get.beastPowerFactor;
            if (!DefDatabase<PawnKindDef>.AllDefs.Where(k => k.RaceProps.Animal && k.RaceProps.predator && !k.RaceProps.Insect && k.race.modContentPack?.IsCoreMod == true
                    && k.combatPower >= 40f && budget >= k.combatPower * 0.8f).TryRandomElementByWeight(k => k.combatPower, out PawnKindDef kind))
                kind = PawnKindDef.Named("Wolf_Timber");
            for (int i = Mathf.Clamp(Mathf.RoundToInt(budget / kind.combatPower), 1, 20); i > 0; i--)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, tile: tile, fixedBiologicalAge: kind.RaceProps.lifeStageAges.Last().minAge + 1f));
                Turn(p, Rand.Range(0.2f, 0.7f));
                beasts.Add(p);
            }
            return beasts;
        }
    }

    /// <summary>靈氣濃郁處有野獸妖化。</summary>
    public class IncidentWorker_BeastTurns : IncidentWorker
    {
        private static IEnumerable<Pawn> Candidates(Map map) => map.mapPawns.AllPawnsSpawned.Where(p => p.Faction == null && DemonBeastUtility.CanTurn(p) && !p.Position.Fogged(map)
            && MapComponent_SpiritQi.For(map).QiAt(p.Position) >= WenDaoTuningDef.Get.beastMinQi);

        protected override bool CanFireNowSub(IncidentParms parms) => base.CanFireNowSub(parms) && Candidates((Map)parms.target).Any();

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var map = (Map)parms.target;
            if (!Candidates(map).TryRandomElementByWeight(p => MapComponent_SpiritQi.For(map).QiAt(p.Position) * p.BodySize, out Pawn beast))
                return false;
            DemonBeastUtility.Turn(beast, 0.3f);
            SendStandardLetter(def.letterLabel, def.letterText.Formatted(beast.KindLabel), def.letterDef, parms, beast);
            return true;
        }
    }

    /// <summary>獸潮：一群妖獸狂性大發，衝向殖民地。</summary>
    public class IncidentWorker_BeastTide : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms) => base.CanFireNowSub(parms) && SectEventUtility.TryFindEntryCell((Map)parms.target, out _);

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var map = (Map)parms.target;
            if (!SectEventUtility.TryFindEntryCell(map, out IntVec3 entry))
                return false;
            List<Pawn> beasts = DemonBeastUtility.Generate(parms.points, map.Tile, null);
            foreach (Pawn b in beasts)
            {
                GenSpawn.Spawn(b, CellFinder.RandomClosewalkCellNear(entry, map, 10), map);
                b.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.ManhunterPermanent);
            }
            SendStandardLetter(def.letterLabel, def.letterText.Formatted(beasts[0].KindLabel, beasts.Count), def.letterDef, parms, beasts);
            return true;
        }
    }
}
