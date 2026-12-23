using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace WenDao.Tests
{
    /// <summary>遊戲內測試的共用工具。只在 Debug 組態編譯，由 tools/test.ps1 透過 RIMAPI 執行。</summary>
    public static class TestKit
    {
        public static Map TestMap => Find.CurrentMap;
        public static IntVec3 Site => TestMap.Center;
        public static MapComponent_SpiritQi Grid => MapComponent_SpiritQi.For(TestMap);

        public static void Check(bool ok, string what)
        {
            if (!ok)
                throw new Exception(what);
        }

        public static void Near(float actual, float expected, float tolerance, string what)
        {
            Check(Math.Abs(actual - expected) <= tolerance, what + ": expected " + expected + " ±" + tolerance + ", got " + actual);
        }

        /// <summary>把地圖中央清成平地，移走原有小人以外的一切，並重設該區靈氣。</summary>
        public static void ClearSite(float qi = 0.8f)
        {
            foreach (Thing t in TestMap.listerThings.ThingsOfDef(WD_DefOf.WD_ImmortalAbode).ToList())
                t.DeSpawn(); // 不可摧毀，會搶走其他測試的打坐者
            DebugSettings.enableStoryteller = false;
            foreach (Pawn p in TestMap.mapPawns.AllPawnsSpawned.ToList())
            {
                if (!p.IsColonist || p.Position.InHorDistOf(Site, 30f))
                    Dismiss(p);
            }
            foreach (GameCondition c in TestMap.gameConditionManager.ActiveConditions.ToList())
                c.End();
            foreach (IntVec3 cell in CellRect.CenteredOn(Site, 20))
            {
                foreach (Thing t in cell.GetThingList(TestMap).ToList())
                {
                    if (!t.Destroyed && t.def.destroyable)
                        t.Destroy();
                }
                TestMap.roofGrid.SetRoof(cell, null);
                TestMap.terrainGrid.SetTerrain(cell, TerrainDefOf.Soil);
                TestMap.fogGrid.Unfog(cell);
            }
            SetQi(qi);
        }

        /// <summary>移除小人；派系領袖可能親自帶隊，須送回世界，否則存檔後會遺失。</summary>
        public static void Dismiss(Pawn p)
        {
            bool leader = PawnUtility.IsFactionLeader(p);
            if (p.Spawned)
                p.DeSpawn();
            if (!Find.WorldPawns.Contains(p))
                Find.WorldPawns.PassToWorld(p, leader ? RimWorld.Planet.PawnDiscardDecideMode.KeepForever : RimWorld.Planet.PawnDiscardDecideMode.Discard);
        }

        public static void SetQi(float value)
        {
            var baseQi = (float[])AccessTools.Field(typeof(MapComponent_SpiritQi), "baseQi").GetValue(Grid);
            var qi = (float[])AccessTools.Field(typeof(MapComponent_SpiritQi), "qi").GetValue(Grid);
            for (int i = 0; i < qi.Length; i++)
                baseQi[i] = qi[i] = value;
        }

        public static T Def<T>(string name) where T : Def => DefDatabase<T>.GetNamed(name);

        public static Thing Place(string def, IntVec3 cell, string stuff = null, int count = 1)
        {
            Thing t = ThingMaker.MakeThing(Def<ThingDef>(def), stuff == null ? null : Def<ThingDef>(stuff));
            t.stackCount = count;
            if (t.def.CanHaveFaction)
                t.SetFactionDirect(Faction.OfPlayer);
            return GenSpawn.Spawn(t, cell, TestMap);
        }

        /// <summary>25 歲、無特性、無傷病、沒有禁用工作的殖民者。</summary>
        public static Pawn Mortal(IntVec3 cell, int skill = 10)
        {
            Pawn p;
            int tries = 0;
            do
            {
                p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true));
                Check(++tries < 300, "could not generate an unrestricted pawn");
            }
            while (p.CombinedDisabledWorkTags != WorkTags.None);
            foreach (Trait t in p.story.traits.allTraits.ToList())
                p.story.traits.RemoveTrait(t);
            foreach (Hediff h in p.health.hediffSet.hediffs.Where(h => !(h is Hediff_SpiritRoot)).ToList())
                p.health.RemoveHediff(h);
            p.ageTracker.AgeBiologicalTicks = 25L * GenDate.TicksPerYear;
            foreach (SkillRecord s in p.skills.skills)
                s.Level = skill;
            GenSpawn.Spawn(p, cell, TestMap);
            SetRoot(p, "WD_HeavenlyRoot");
            FillNeeds(p);
            return p;
        }

        public static void SetRoot(Pawn p, string grade)
        {
            Hediff old = p.GetSpiritRoot();
            if (old != null)
                p.health.RemoveHediff(old);
            SpiritRootUtility.GiveSpiritRoot(p, Def<SpiritRootGradeDef>(grade));
        }

        public static Pawn Cultivator(IntVec3 cell, string realm = "WD_QiRefining", int stage = 0, int skill = 10)
        {
            Pawn p = Mortal(cell, skill);
            Hediff_Cultivation c = CultivationUtility.GetOrStartCultivation(p);
            c.realm = Def<CultivationRealmDef>(realm);
            c.stage = stage;
            FillNeeds(p);
            return p;
        }

        /// <summary>直接習得功法並設定層數。</summary>
        public static KnownTechnique Know(Pawn p, string technique, int layer = 1)
        {
            Hediff_Cultivation c = p.GetCultivation();
            TechniqueUtility.Learn(p, Def<TechniqueDef>(technique));
            KnownTechnique k = c.Knows(Def<TechniqueDef>(technique));
            k.layer = layer;
            c.Notify_TechniquesChanged();
            SpellUtility.SyncSpells(p, false);
            FillNeeds(p);
            return k;
        }

        /// <summary>瓶頸且感悟圓滿。</summary>
        public static Pawn ReadyToBreakThrough(IntVec3 cell, string realm)
        {
            CultivationRealmDef r = Def<CultivationRealmDef>(realm);
            Pawn p = Cultivator(cell, realm, r.StageCount - 1);
            Hediff_Cultivation c = p.GetCultivation();
            c.progress = c.StageCost;
            c.insight = r.insightRequired;
            Check(c.CanAttemptBreakthrough && c.InsightFull, "pawn should be ready to break through");
            return p;
        }

        public static void FillNeeds(Pawn p)
        {
            foreach (Need n in p.needs.AllNeeds)
                n.CurLevel = n.MaxLevel;
        }

        public static Need Zhenyuan(Pawn p) => p.needs.TryGetNeed(WD_DefOf.WD_Zhenyuan);

        public static Hediff Hediff(Pawn p, string def) => p.health.hediffSet.GetFirstHediffOfDef(Def<HediffDef>(def));

        public static void Order(Pawn p, JobDef job, LocalTargetInfo target)
        {
            Check(p.jobs.TryTakeOrderedJob(JobMaker.MakeJob(job, target), JobTag.Misc), p + " refused job " + job);
        }

        public static void Tick(int ticks)
        {
            for (int i = 0; i < ticks; i++)
                Find.TickManager.DoSingleTick();
        }

        public static void TickUntil(Func<bool> done, int maxTicks, string what)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                if (done())
                    return;
                Find.TickManager.DoSingleTick();
            }
            Check(done(), "timed out after " + maxTicks + " ticks waiting for: " + what);
        }
    }

    /// <summary>RIMAPI 只回報例外訊息；空參考錯誤另記堆疊才查得到位置。</summary>
    [StaticConstructorOnStartup]
    public static class NullReferenceTracer
    {
        static NullReferenceTracer() => AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            if (e.Exception is NullReferenceException)
                Log.Message("[WenDao report] null reference at " + Environment.StackTrace);
        };
    }
}
