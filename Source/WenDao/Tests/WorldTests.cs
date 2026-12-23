using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using static WenDao.Tests.TestKit;

namespace WenDao.Tests
{
    public static partial class Tests
    {
        /// <summary>某宗門的敵方修士，只會指定的一部功法，正在進攻殖民地。</summary>
        private static Pawn Attacker(IntVec3 cell, string kind, string technique, int layer)
        {
            Faction f = Sect("WD_Faction_BloodFiend");
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>(kind), f, forceGenerateNewPawn: true));
            Hediff_Cultivation c = p.GetCultivation();
            foreach (KnownTechnique k in c.techniques.ToList())
                c.Forget(k.def);
            GenSpawn.Spawn(p, cell, TestMap);
            Know(p, technique, layer);
            LordMaker.MakeNewLord(f, new LordJob_AssaultColony(f, false, false), TestMap, new List<Pawn> { p });
            return p;
        }

        [DebugAction(Cat, "Enemy: cultivators cast spells", allowedGameStates = OnMap)]
        private static void EnemyCasts()
        {
            foreach ((string kind, string technique, int layer) in new[] { ("WD_InnerDisciple", "WD_Technique_BlazingFire", 2), ("WD_SectElder", "WD_Technique_MetalSword", 2) })
            {
                ClearSite();
                Pawn victim = Mortal(Site);
                Pawn enemy = Attacker(Site + new IntVec3(18, 0, 0), kind, technique, layer);
                victim.drafter.Drafted = true;
                TickUntil(() => victim.Dead || victim.Downed || Injuries(victim) > 0, 900, technique + " attack spell hits");
                Check(Zhenyuan(enemy).CurLevel < Zhenyuan(enemy).MaxLevel * 0.9f, technique + " cost no essence");
                Dismiss(enemy);
            }

            ClearSite();
            Pawn target = Mortal(Site);
            target.drafter.Drafted = true;
            Pawn runner = Attacker(Site + new IntVec3(18, 0, 0), "WD_InnerDisciple", "WD_Technique_Evergreen", 3);
            TickUntil(() => Hediff(runner, "WD_SwiftWindBuff") != null, 300, "swift wind while approaching");
            FillNeeds(runner);
            runner.TakeDamage(new DamageInfo(DamageDefOf.Cut, 12f, 999f, hitPart: runner.RaceProps.body.corePart));
            runner.TakeDamage(new DamageInfo(DamageDefOf.Cut, 12f, 999f, hitPart: runner.RaceProps.body.corePart));
            if (!runner.Downed)
            {
                float before = Wounds(runner);
                if (runner.health.summaryHealth.SummaryHealthPercent < 0.7f)
                    TickUntil(() => runner.Dead || Wounds(runner) < before - 5f || runner.Downed, 1500, "self healing");
            }
            Dismiss(runner);

            // 殖民地自己人不受影響，且非戰鬥中的敵對修士不亂放
            Pawn colonist = Cultivator(Site + new IntVec3(3, 0, 3));
            Know(colonist, "WD_Technique_BlazingFire");
            Pawn calm = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("WD_InnerDisciple"), Sect("WD_Faction_Evergreen"), forceGenerateNewPawn: true));
            GenSpawn.Spawn(calm, Site + new IntVec3(-5, 0, 0), TestMap);
            float full = Zhenyuan(calm).CurLevel;
            Tick(300);
            Check(Zhenyuan(calm).CurLevel >= full - 0.01f, "peaceful cultivator cast a spell");
            Check(Zhenyuan(colonist).CurLevel >= Zhenyuan(colonist).MaxLevel - 0.01f, "undrafted colonist attacked on their own");
            Dismiss(calm);
        }

        [DebugAction(Cat, "Enemy: slips drop from the fallen", allowedGameStates = OnMap)]
        private static void EnemySlips()
        {
            ClearSite();
            Mortal(Site + new IntVec3(10, 0, 10));
            const int n = 200;
            int carried = 0;
            Pawn carrier = null;
            for (int i = 0; i < n; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("WD_SectElder"), Sect("WD_Faction_BloodFiend"), forceGenerateNewPawn: true));
                Thing slip = p.inventory.innerContainer.FirstOrDefault(t => t.TryGetComp<CompTechniqueSlip>() != null);
                if (slip != null)
                {
                    carried++;
                    Check(p.GetCultivation().Knows(slip.TryGetComp<CompTechniqueSlip>().Technique) != null, "carries a slip of an unknown technique");
                }
                if (slip != null && carrier == null)
                    carrier = p;
                else
                    Dismiss(p);
            }
            Near(carried / (float)n, 0.3f, 0.12f, "share of elders with slips");
            GenSpawn.Spawn(carrier, Site, TestMap);
            carrier.Kill(null);
            bool Dropped() => Site.GetThingList(TestMap).Concat(GenAdj.CellsAdjacent8Way(new TargetInfo(Site, TestMap)).SelectMany(c => c.GetThingList(TestMap))).Any(t => t.TryGetComp<CompTechniqueSlip>() != null);
            if (!Dropped())
                carrier.Corpse.Strip();
            Check(Dropped(), "slip cannot be recovered from the corpse");
        }

        [DebugAction(Cat, "Enemy: raid points count cultivators", allowedGameStates = OnMap)]
        private static void RaidPoints()
        {
            ClearSite();
            Pawn p = Cultivator(Site, "WD_GoldenCore", 3);
            Check(Patch_RaidPoints.PointsFor(p) == 0f, "cultivator without techniques counted");
            float Average() => Enumerable.Range(0, 200).Average(_ => StorytellerUtility.DefaultThreatPointsNow(TestMap));
            float before = Average();
            Know(p, "WD_Technique_MetalSword", 3);
            Near(Patch_RaidPoints.PointsFor(p), 280f, 1f, "golden core points");
            Difficulty d = Find.Storyteller.difficulty;
            float expected = 280f * d.threatScale * Find.Storyteller.def.pointsFactorFromDaysPassed.Evaluate(GenDate.DaysPassedSinceSettle)
                             * UnityEngine.Mathf.Lerp(1f, Find.StoryWatcher.watcherAdaptation.TotalThreatPointsFactor, d.adaptationEffectFactor);
            Near(Average() - before, expected, expected * 0.25f + 5f, "raid points gained");
        }

        [DebugAction(Cat, "Enemy: grand elders follow the colony", allowedGameStates = OnMap)]
        private static void GrandElders()
        {
            ClearSite();
            int Realm()
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("WD_GrandElder"), Sect("WD_Faction_BloodFiend"), forceGenerateNewPawn: true));
                int order = p.GetCultivation().realm.order;
                Dismiss(p);
                return order;
            }
            foreach (Pawn p in TestMap.mapPawns.FreeColonists.ToList())
            {
                if (p.GetCultivation() is Hediff_Cultivation c && c.realm.order > 1)
                    Dismiss(p);
            }
            Check(Realm() == 2, "grand elder too strong for an early colony");
            Cultivator(Site, "WD_FoundationEstablishment");
            Check(Realm() == 3, "grand elder did not grow with the colony");
        }
    }
}
