using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI;
using static WenDao.Tests.TestKit;

namespace WenDao.Tests
{
    /// <summary>
    /// 每個方法是一項獨立測試：丟出例外即失敗。依名稱排序執行；
    /// "Save 2" 開頭的在存檔並讀檔之後才跑。
    /// </summary>
    public static partial class Tests
    {
        private const string Cat = "WenDao Tests";
        private const AllowedGameStates OnMap = AllowedGameStates.PlayingOnMap;

        // ===== 靈根 =====

        [DebugAction(Cat, "Root: distribution and generation", allowedGameStates = OnMap)]
        private static void RootDistribution()
        {
            const int n = 20000;
            var grades = DefDatabase<SpiritRootGradeDef>.AllDefsListForReading;
            float total = grades.Sum(g => g.commonality);
            var rolls = Enumerable.Range(0, n).Select(_ => SpiritRootUtility.RollGrade()).GroupBy(g => g).ToDictionary(g => g.Key, g => g.Count());
            foreach (SpiritRootGradeDef g in grades)
                Near(rolls.TryGetValue(g, 0) / (float)n, g.commonality / total, 0.015f, g.defName + " share");
            Pawn p = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
            Check(p.GetSpiritRoot() != null, "generated pawn has no spirit root");
        }

        [DebugAction(Cat, "Root: breakthrough factor per grade", allowedGameStates = OnMap)]
        private static void RootBreakthroughFactor()
        {
            ClearSite();
            Pawn p = ReadyToBreakThrough(Site, "WD_QiRefining");
            foreach ((string grade, float chance) in new[]
                     { ("WD_FiveRoot", 0.075f), ("WD_FourRoot", 0.15f), ("WD_ThreeRoot", 0.75f), ("WD_HeavenlyRoot", 0.75f) })
            {
                SetRoot(p, grade);
                Near(BreakthroughUtility.SuccessChance(p.GetCultivation(), 0f), chance, 0.001f, grade + " chance");
                Near(BreakthroughUtility.GuardBonus(p.GetCultivation(), 1f), 0.15f, 0.001f, grade + " guard bonus");
            }
        }

        [DebugAction(Cat, "Root: testing plate reveals", allowedGameStates = OnMap)]
        private static void TestingPlate()
        {
            ClearSite();
            Pawn p = Mortal(Site);
            Check(!p.GetSpiritRoot().Visible, "root visible before testing");
            Thing plate = Place("WD_SpiritTestingPlate", Site + new IntVec3(4, 0, 0), Stuff("WD_SpiritTestingPlate"));
            plate.TryGetComp<CompSpiritTester>().CompFloatMenuOptions(p).Single().action();
            TickUntil(() => p.GetSpiritRoot().revealed, 2500, "root revealed");
            Check(plate.TryGetComp<CompSpiritTester>().CompFloatMenuOptions(p).Single().Disabled, "tested pawn can be tested again");
        }

        // ===== 修煉 =====

        [DebugAction(Cat, "Cultivate: progress, qi drain, stages, insight", allowedGameStates = OnMap)]
        private static void Cultivate()
        {
            ClearSite(1f);
            Pawn p = Mortal(Site);
            Thing cushion = Place("WD_MeditationCushion", Site + new IntVec3(3, 0, 0), Stuff("WD_MeditationCushion"));
            Order(p, WD_DefOf.WD_Cultivate, cushion);
            TickUntil(() => p.GetCultivation() != null, 2000, "cultivation started");
            Check(Zhenyuan(p) != null, "cultivator has no true essence need");
            float perHour = CultivationUtility.GainPerHour(p, cushion.Position, 1f);
            Hediff_Cultivation c = p.GetCultivation();
            Tick(4000);
            Near(c.progress, perHour * 1.6f, perHour * 0.25f, "progress after 1.6 h");
            Near(Grid.BaseQiAt(cushion.Position) - Grid.QiAt(cushion.Position), 0.015f, 0.004f, "qi drained in 1.6 h");
            Check(Zhenyuan(p).CurLevel > 0f, "true essence did not recover");

            c.AddCultivation(20f);
            Check(c.stage == 1, "did not reach layer 2");
            c.stage = c.realm.StageCount - 1;
            c.progress = c.StageCost - 1f;
            c.AddCultivation(5f);
            Check(c.AtBottleneck && c.insight == 0f, "bottleneck should cap progress");
            c.AddCultivation(5f);
            Near(c.insight, 5f, 0.01f, "insight at bottleneck");
        }

        // ===== 突破 =====

        [DebugAction(Cat, "Breakthrough: guarded seclusion", allowedGameStates = OnMap)]
        private static void GuardedSeclusion()
        {
            ClearSite();
            Pawn p = ReadyToBreakThrough(Site, "WD_QiRefining");
            Pawn guard = Mortal(Site + new IntVec3(0, 0, 4));
            Thing cushion = Place("WD_MeditationCushion", Site + new IntVec3(2, 0, 0), Stuff("WD_MeditationCushion"));
            CompCultivationSpot spot = cushion.TryGetComp<CompCultivationSpot>();
            spot.CompFloatMenuOptions(p).Single().action();
            TickUntil(() => BreakthroughUtility.IsInSeclusion(p), 1500, "seclusion started");
            spot.CompFloatMenuOptions(guard).Single().action();
            var driver = (JobDriver_Seclusion)p.jobs.curDriver;

            float last = 0f;
            bool left = false, returned = false;
            for (int i = 0; i < 260 && BreakthroughUtility.IsInSeclusion(p); i++)
            {
                if (i == 40)
                    guard.needs.food.CurLevelPercentage = 0.1f;
                bool guarding = guard.CurJobDef == WD_DefOf.WD_GuardSeclusion;
                if (i > 40 && !guarding && !left)
                {
                    left = true;
                    FillNeeds(guard);
                }
                returned |= left && guarding;
                if (i != 40 && (i < 40 || returned) && i % 8 == 0)
                    FillNeeds(guard);
                Check(driver.GuardedFraction >= last, "guard fraction dropped from " + last + " to " + driver.GuardedFraction);
                last = driver.GuardedFraction;
                Tick(250);
            }
            Check(!BreakthroughUtility.IsInSeclusion(p), "seclusion never ended");
            Check(left, "hungry guard never left");
            Check(returned, "guard did not come back");
            Check(last > 0.85f, "guard fraction only reached " + last);
            Check(p.needs.food.CurLevelPercentage > 0.6f, "needs fell during seclusion: food " + p.needs.food.CurLevelPercentage);
            Hediff_Cultivation c = p.GetCultivation();
            Check(c.realm.defName == "WD_FoundationEstablishment" || (c.insight == 0f && Hediff(p, "WD_QiBacklash") != null),
                "seclusion ended with neither success nor backlash");
        }

        [DebugAction(Cat, "Breakthrough: interruption, forced cost, foundation pill", allowedGameStates = OnMap)]
        private static void BreakthroughOutcomes()
        {
            ClearSite();
            Pawn p = ReadyToBreakThrough(Site, "WD_QiRefining");
            Thing cushion = Place("WD_MeditationCushion", Site + new IntVec3(2, 0, 0), Stuff("WD_MeditationCushion"));
            Order(p, WD_DefOf.WD_Seclusion, cushion);
            TickUntil(() => BreakthroughUtility.IsInSeclusion(p), 1500, "seclusion started");
            p.TakeDamage(new DamageInfo(DamageDefOf.Blunt, 3f));
            Tick(5);
            Hediff_Cultivation c = p.GetCultivation();
            Check(!BreakthroughUtility.IsInSeclusion(p) && c.insight == 0f, "damage did not interrupt seclusion");
            Check(Hediff(p, "WD_QiBacklash") != null, "no backlash after interruption");
            Check(c.lifespanLost >= 1f && c.lifespanLost <= 3f, "lifespan lost out of range: " + c.lifespanLost);

            Pawn forced = ReadyToBreakThrough(Site, "WD_QiRefining");
            c = forced.GetCultivation();
            c.insight = 0f;
            Near(BreakthroughUtility.SuccessChance(c, 0f), 0.225f, 0.001f, "forced chance");
            Eat(forced, "WD_FoundationPill", QualityCategory.Normal);
            Near(BreakthroughUtility.SuccessChance(c, 0f), 0.425f, 0.001f, "chance with foundation pill");
            BreakthroughUtility.Succeed(forced, true);
            Check(c.realm.defName == "WD_FoundationEstablishment" && c.stage == 0, "did not advance");
            Near(c.lifespanLost, 20f, 0.01f, "forced breakthrough cost");

            c.stage = c.realm.StageCount - 1;
            c.progress = c.StageCost;
            BreakthroughUtility.Fail(forced, "test");
            Check(Hediff(forced, "WD_DamagedFoundation") != null, "no permanent damage after failing foundation breakthrough");
        }

        [DebugAction(Cat, "Breakthrough: tribulation", allowedGameStates = OnMap)]
        private static void Tribulation()
        {
            ClearSite();
            Pawn p = ReadyToBreakThrough(Site, "WD_FoundationEstablishment");
            GameCondition_HeavenlyTribulation.Start(p, p.GetCultivation().realm.Next, false);
            Tick(2400);
            Check(p.CurJobDef == WD_DefOf.WD_EndureTribulation, "target is not enduring: " + p.CurJobDef);
            Check(!p.health.hediffSet.hediffs.OfType<Hediff_Injury>().Any(), "injured before the first bolt");
            Tick(400);
            Check(p.health.hediffSet.hediffs.OfType<Hediff_Injury>().Any(), "first bolt caused no injury");
            TickUntil(() => BreakthroughUtility.ActiveTribulationFor(p) == null, 9000, "tribulation over");
            Check(!p.Dead, "healthy pawn died in the tribulation");
            Check(p.GetCultivation().realm.defName == "WD_GoldenCore", "survived but did not advance");
            Check(!TestMap.listerThings.ThingsOfDef(ThingDefOf.Fire).Any(f => f.Position.InHorDistOf(Site, 15f)), "tribulation started a fire");
        }

        [DebugAction(Cat, "Lifespan: warning then death", allowedGameStates = OnMap)]
        private static void Lifespan()
        {
            ClearSite();
            Pawn p = Cultivator(Site);
            Hediff_Cultivation c = p.GetCultivation();
            Near(c.LifespanRemainingYears, 95f, 0.1f, "remaining lifespan");
            int letters = Find.LetterStack.LettersListForReading.Count;
            c.LoseLifespan(c.LifespanRemainingYears - 14f);
            Check(!p.Dead && Find.LetterStack.LettersListForReading.Count == letters + 1, "no warning letter below 15 years");
            c.LoseLifespan(14.5f);
            Check(p.Dead, "pawn outlived its lifespan");
        }

        // ===== 法術 =====

        [DebugAction(Cat, "Spells: unlock, cost and effects", allowedGameStates = OnMap)]
        private static void Spells()
        {
            ClearSite();
            Check(SpellUtility.AllSpells.Count == 6, "expected 6 spells, got " + SpellUtility.AllSpells.Count);
            Pawn p = Cultivator(Site, "WD_FoundationEstablishment", 3);
            Check(p.abilities.abilities.All(a => a.def.SpellProps() == null), "realm alone still teaches spells");
            Know(p, "WD_Technique_Evergreen", 1);
            Check(p.abilities.GetAbility(Def<AbilityDef>("WD_SwiftWind")) != null, "layer 1 should teach swift wind");
            Check(p.abilities.GetAbility(Def<AbilityDef>("WD_Heal")) == null, "healing art needs layer 2");
            p.GetCultivation().AddTechniqueProgress(60f);
            Check(p.abilities.GetAbility(Def<AbilityDef>("WD_Heal")) != null, "layer 2 should teach healing art");
            Know(p, "WD_Technique_BlazingFire");
            Know(p, "WD_Technique_MetalSword");
            Pawn burner = Cultivator(Site + new IntVec3(-8, 0, -8), "WD_FoundationEstablishment");
            Know(burner, "WD_Technique_BloodBurning", 2);
            Pawn dummy = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist);
            GenSpawn.Spawn(dummy, Site + new IntVec3(8, 0, 0), TestMap);
            foreach (Apparel a in dummy.apparel.WornApparel.ToList())
                dummy.apparel.Remove(a);

            float speed = p.GetStatValue(StatDefOf.MoveSpeed);
            Cast(p, "WD_SwiftWind", p, 9f);
            Check(p.GetStatValue(StatDefOf.MoveSpeed) > speed + 0.5f, "swift wind did not speed up");

            foreach ((string spell, float cost) in new[] { ("WD_FlyingSword", 9f), ("WD_Fireball", 12f) })
            {
                int before = Injuries(dummy);
                dummy.stances.stunner.StunFor(300, null);
                Cast(p, spell, dummy, cost);
                TickUntil(() => dummy.Dead || Injuries(dummy) > before, 300, spell + " hits");
            }

            p.TakeDamage(new DamageInfo(DamageDefOf.Cut, 8f, 999f));
            Check(Wounds(p) > 4f, "cut did not wound the caster");
            Cast(p, "WD_Heal", p, 18f);
            Near(Wounds(p), 0f, 0.001f, "wounds left after heal");

            // √(60 ÷ 20) × 屬性相合（天靈根同為火則 ×1.5）
            SetElement(p, "WD_Fire");
            Near(SpellUtility.Power(p, Def<AbilityDef>("WD_Fireball")), 1.732f * 1.5f, 0.01f, "fireball power at 60 true essence");

            Hediff_Cultivation c = burner.GetCultivation();
            Zhenyuan(burner).CurLevel = 1f;
            float power = SpellUtility.Power(burner, Def<AbilityDef>("WD_BloodBurning_Spell"));
            burner.abilities.GetAbility(Def<AbilityDef>("WD_BloodBurning_Spell")).Activate(burner, LocalTargetInfo.Invalid);
            Near(c.lifespanLost, 5f, 0.01f, "blood burning lifespan");
            Near(Zhenyuan(burner).CurLevel, c.ZhenyuanMax, 0.01f, "blood burning refill");
            Near(SpellUtility.Power(burner, Def<AbilityDef>("WD_BloodBurning_Spell")) / power, 1.5f, 0.01f, "blood burning power");

            Pawn defender = Cultivator(Site + new IntVec3(-6, 0, 6));
            Know(defender, "WD_Technique_ThickEarth", 2);
            float before2 = defender.GetStatValue(StatDefOf.IncomingDamageFactor);
            defender.TakeDamage(new DamageInfo(DamageDefOf.Cut, 2f, 999f));
            Tick(60);
            Check(Hediff(defender, "WD_GoldenShieldBuff") != null, "golden shield did not auto-cast");
            Near(defender.GetStatValue(StatDefOf.IncomingDamageFactor) / before2, 0.4f, 0.01f, "shield damage factor");
        }

        // ===== 功法 =====

        [DebugAction(Cat, "Technique: rules", allowedGameStates = OnMap)]
        private static void TechniqueRules()
        {
            ClearSite();
            Pawn p = Cultivator(Site);
            SetElement(p, "WD_Wood");
            Hediff_Cultivation c = p.GetCultivation();
            Check(p.needs.TryGetNeed(WD_DefOf.WD_Zhenyuan) != null, "no true essence need");
            Near(TechniqueUtility.SpeedFactor(p), 0.6f, 0.001f, "speed without technique");
            Near(BreakthroughUtility.SuccessChance(ReadyToBreakThrough(Site + new IntVec3(4, 0, 0), "WD_QiRefining").GetCultivation(), 0f), 0.75f, 0.001f, "chance without technique");

            Check(!TechniqueUtility.CanLearn(p, Def<TechniqueDef>("WD_Technique_Evergreen")).Accepted, "untested root may learn");
            p.GetSpiritRoot().revealed = true;
            Check(TechniqueUtility.CanLearn(p, Def<TechniqueDef>("WD_Technique_Evergreen")).Accepted, "cannot learn a basic technique");
            Check(!TechniqueUtility.CanLearn(p, Def<TechniqueDef>("WD_Technique_MetalSword")).Accepted, "minimum realm ignored");

            // 主修同屬性：1.0 × 1.3；滿層突破 +15%
            KnownTechnique wood = Know(p, "WD_Technique_Evergreen");
            Check(c.Main == wood, "first technique should be the main one");
            Near(TechniqueUtility.SpeedFactor(p), 1.3f, 0.001f, "matching element at layer 1");
            wood.layer = 4;
            Near(TechniqueUtility.SpeedFactor(p), 1.15f * 1.3f, 0.001f, "matching element at the last layer");
            Near(TechniqueUtility.BreakthroughBonus(c), 0.15f, 0.001f, "mastered main technique bonus");
            // 金剋木：相剋主修降低倍率與突破率
            SetElement(p, "WD_Metal");
            Near(TechniqueUtility.SpeedFactor(p), 1.15f * 0.8f, 0.001f, "conflicting element");
            Near(TechniqueUtility.BreakthroughBonus(c), -0.15f, 0.001f, "conflicting main technique penalty");
            SetElement(p, "WD_Fire");
            Near(TechniqueUtility.SpeedFactor(p), 1.15f, 0.001f, "unrelated element");

            // 輔修體質只有四分之一；轉為主修後全額、真元上限下降、損失一半本階修為
            float damage = p.GetStatValue(StatDefOf.IncomingDamageFactor);
            Know(p, "WD_Technique_ThickEarth", 4);
            Near(p.GetStatValue(StatDefOf.IncomingDamageFactor) / damage, 0.95f, 0.001f, "secondary body effect");
            Near(TechniqueUtility.BreakthroughBonus(c), 0.175f, 0.001f, "main plus one mastered secondary");
            c.progress = 10f;
            c.SetMain(Def<TechniqueDef>("WD_Technique_ThickEarth"));
            Near(c.progress, 5f, 0.001f, "progress after switching");
            Near(p.GetStatValue(StatDefOf.IncomingDamageFactor) / damage, 0.8f, 0.001f, "main body effect");
            Near(Zhenyuan(p).MaxLevel, 16f, 0.001f, "body refining essence cap");
            Check(Zhenyuan(p).CurLevel <= 16f, "essence above the new cap");
            float raw = p.GetSpiritRoot().cultivationSpeed;
            p.GetSpiritRoot().cultivationSpeed = 0.4f;
            float weak = p.GetStatValue(WD_DefOf.WD_CultivationSpeed);
            p.GetSpiritRoot().cultivationSpeed = 1f;
            Near(weak / p.GetStatValue(WD_DefOf.WD_CultivationSpeed), 0.7f, 0.01f, "body refining halves root dependence");
            p.GetSpiritRoot().cultivationSpeed = raw;

            Know(p, "WD_Technique_BlazingFire");
            Check(!TechniqueUtility.CanLearn(p, Def<TechniqueDef>("WD_Technique_Breathing")).Accepted, "fourth technique allowed");
            Check(p.abilities.GetAbility(Def<AbilityDef>("WD_Heal")) != null, "healing art missing");
            c.Forget(Def<TechniqueDef>("WD_Technique_Evergreen"));
            Check(p.abilities.GetAbility(Def<AbilityDef>("WD_Heal")) == null && c.techniques.Count == 2, "abandoned technique left traces");
            Check(p.GetGizmos().OfType<Command_Action>().Any(g => g.defaultLabel == "WD_Techniques".Translate()), "technique gizmo missing");
            Check(TechniqueUtility.MenuOptions(c).Count() == 5, "unexpected technique menu");
        }

        [DebugAction(Cat, "Technique: grows by meditation", allowedGameStates = OnMap)]
        private static void TechniqueGrowth()
        {
            ClearSite(1f);
            Pawn p = Cultivator(Site);
            KnownTechnique main = Know(p, "WD_Technique_Breathing"), other = Know(p, "WD_Technique_Evergreen");
            main.progress = 49.9f;
            Thing cushion = Place("WD_MeditationCushion", Site + new IntVec3(2, 0, 0), Stuff("WD_MeditationCushion"));
            Order(p, WD_DefOf.WD_Cultivate, cushion);
            TickUntil(() => main.layer == 2, 2500, "main technique layer 2");
            Check(other.layer == 1 && other.progress == 0f, "secondary technique grew");
            Hediff_Cultivation c = p.GetCultivation();
            c.stage = c.realm.StageCount - 1;
            c.progress = c.StageCost;
            c.insight = c.realm.insightRequired;
            Check(CultivationUtility.CanCultivateNow(p), "cannot refine the technique at a full bottleneck");
            c.AddTechniqueProgress(1000f);
            Check(main.Mastered && !CultivationUtility.CanCultivateNow(p), "keeps meditating with nothing to gain");
        }

        [DebugAction(Cat, "Technique: study a jade slip", allowedGameStates = OnMap)]
        private static void StudySlip()
        {
            ClearSite();
            Pawn p = Mortal(Site);
            p.GetSpiritRoot().revealed = true;
            p.workSettings.EnableAndInitialize();
            foreach (WorkTypeDef w in DefDatabase<WorkTypeDef>.AllDefs)
                p.workSettings.SetPriority(w, 0);
            p.workSettings.SetPriority(Def<WorkTypeDef>("WD_Cultivate"), 1);
            Thing slip = Place("WD_Slip_Evergreen", Site + new IntVec3(3, 0, 0));
            CompTechniqueSlip comp = slip.TryGetComp<CompTechniqueSlip>();
            comp.CompFloatMenuOptions(p).Single().action();
            TickUntil(() => comp.progress > 0.1f, 9000, "study under way");
            p.needs.food.CurLevelPercentage = 0.1f;
            TickUntil(() => p.CurJobDef != WD_DefOf.WD_StudySlip, 1000, "hungry reader stops");
            float kept = comp.progress;
            FillNeeds(p);
            p.jobs.EndCurrentJob(JobCondition.InterruptForced);
            TickUntil(() => p.CurJobDef == WD_DefOf.WD_StudySlip, 2500, "reader resumes alone");
            Check(comp.progress >= kept, "progress lost");
            for (int i = 0; i < 30 && !slip.Destroyed; i++)
            {
                FillNeeds(p);
                Tick(2500);
            }
            Check(slip.Destroyed, "slip never finished");
            Check(p.MainTechnique()?.def.defName == "WD_Technique_Evergreen", "technique not learned");
            Check(p.abilities.GetAbility(Def<AbilityDef>("WD_SwiftWind")) != null, "spell not learned");
        }

        [DebugAction(Cat, "Technique: oral teaching", allowedGameStates = OnMap)]
        private static void OralTeaching()
        {
            ClearSite();
            Pawn teacher = Cultivator(Site), student = Mortal(Site + new IntVec3(6, 0, 0));
            student.GetSpiritRoot().revealed = true;
            KnownTechnique k = Know(teacher, "WD_Technique_BlazingFire");
            Check(TechniqueUtility.MenuOptions(teacher.GetCultivation()).First().Disabled, "layer 1 can already teach");
            k.layer = 2;
            TechniqueUtility.TryStartTeaching(teacher, student, k.def);
            TickUntil(() => student.CurJobDef == WD_DefOf.WD_ListenTechnique, 1500, "student listens");
            TickUntil(() => student.MainTechnique() != null, 12000, "student learns");
            Tick(60);
            Check(student.MainTechnique().layer == 1 && student.CurJobDef != WD_DefOf.WD_ListenTechnique, "lesson did not end cleanly");
        }

        [DebugAction(Cat, "Technique: traders sell slips", allowedGameStates = OnMap)]
        private static void TradersSellSlips()
        {
            foreach (string trader in new[] { "Orbital_Exotic", "Caravan_Outlander_Exotic" })
            {
                var stock = ThingSetMakerDefOf.TraderStock.root.Generate(new ThingSetMakerParams { traderDef = Def<TraderKindDef>(trader), tile = TestMap.Tile });
                Check(stock.Any(t => t.TryGetComp<CompTechniqueSlip>() != null), trader + " has no jade slips");
            }
        }

        // ===== 丹藥 =====

        [DebugAction(Cat, "Elixirs: effects and quality", allowedGameStates = OnMap)]
        private static void Elixirs()
        {
            ClearSite();
            Pawn p = Cultivator(Site);
            float speed = p.GetStatValue(WD_DefOf.WD_CultivationSpeed);
            foreach ((QualityCategory q, float factor) in new[]
                     { (QualityCategory.Awful, 1.15f), (QualityCategory.Normal, 1.3f), (QualityCategory.Legendary, 1.6f) })
            {
                Eat(p, "WD_QiGatheringPill", q);
                ClearToxicity(p);
                Near(p.GetStatValue(WD_DefOf.WD_CultivationSpeed) / speed, factor, 0.01f, "qi-gathering pill " + q);
            }
            Tick(500);
            int left = Hediff(p, "WD_QiGathering").TryGetComp<HediffComp_Disappears>().ticksToDisappear;
            Eat(p, "WD_QiGatheringPill", QualityCategory.Normal);
            Near(Hediff(p, "WD_QiGathering").Severity, 2f, 0.01f, "weaker pill must not replace stronger");
            Check(Hediff(p, "WD_QiGathering").TryGetComp<HediffComp_Disappears>().ticksToDisappear <= left, "weaker pill extended the effect");
            Near(Hediff(p, "WD_PillToxicity").Severity, 0.12f, 0.005f, "toxicity");
            ClearToxicity(p);

            Zhenyuan(p).CurLevel = 0f;
            Eat(p, "WD_EssencePill", QualityCategory.Normal);
            Near(Zhenyuan(p).CurLevel, 8f, 0.01f, "essence pill");

            Hediff_Cultivation c = p.GetCultivation();
            Eat(p, "WD_LongevityPill", QualityCategory.Normal);
            Eat(p, "WD_LongevityPill", QualityCategory.Normal);
            Near(-c.lifespanLost, 22.5f, 0.01f, "two longevity pills");

            Pawn mortal = Mortal(Site + new IntVec3(3, 0, 0));
            mortal.TakeDamage(new DamageInfo(DamageDefOf.Cut, 8f, 999f));
            Eat(mortal, "WD_HealingPill", QualityCategory.Normal);
            Near(Wounds(mortal), 0f, 0.001f, "wounds left after healing pill");
        }

        [DebugAction(Cat, "Alchemy: furnace work and restriction", allowedGameStates = OnMap)]
        private static void Alchemy()
        {
            ClearSite();
            Pawn mortal = Mortal(Site + new IntVec3(-5, 0, 0));
            Pawn p = Cultivator(Site, skill: 12);
            Check(mortal.WorkTypeIsDisabled(WD_DefOf.WD_Alchemy), "mortal can be assigned to alchemy");
            Check(!p.WorkTypeIsDisabled(WD_DefOf.WD_Alchemy), "cultivator cannot be assigned to alchemy");

            var furnace = (Building_WorkTable)Place("WD_AlchemyFurnace", Site + new IntVec3(4, 0, 0), "Steel");
            furnace.GetComp<CompRefuelable>().Refuel(50f);
            Place("WD_SpiritHerb", Site + new IntVec3(2, 0, 2), count: 6);
            var bill = (Bill_Production)Def<RecipeDef>("WD_Make_QiGatheringPill").MakeNewBill();
            furnace.BillStack.AddBill(bill);

            var giver = (WorkGiver_Alchemy)Def<WorkGiverDef>("WD_DoBillsAlchemy").Worker;
            Check(giver.JobOnThing(mortal, furnace, true) == null, "mortal got an alchemy job");
            Job job = giver.JobOnThing(p, furnace, true);
            Check(job != null, "cultivator got no alchemy job");
            p.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            ThingDef pill = Def<ThingDef>("WD_QiGatheringPill");
            TickUntil(() => TestMap.listerThings.ThingsOfDef(pill).Any() || p.carryTracker.CarriedThing?.def == pill, 10000, "pills refined");

            var ext = Def<ThingDef>("WD_FoundationPill").GetModExtension<ElixirExtension>();
            Near(AlchemyUtility.ExplodeChance(ext, 0), 0.25f, 0.001f, "explosion chance at level 0");
            Near(AlchemyUtility.ExplodeChance(ext, 20), 0.05f, 0.001f, "explosion chance at level 20");
        }

        // ===== 靈植與聚靈陣 =====

        [DebugAction(Cat, "Array: laying, power and drift", allowedGameStates = OnMap)]
        private static void ArrayLifecycle()
        {
            ClearSite();
            Pawn mortal = Mortal(Site + new IntVec3(0, 0, -3));
            Pawn p = Cultivator(Site + new IntVec3(3, 0, 0));
            Thing array = Place("WD_QiGatheringArray", Site, "BlocksGranite");
            CompQiArray comp = array.TryGetComp<CompQiArray>();
            CompRefuelable fuel = array.TryGetComp<CompRefuelable>();
            Check(array.GetInspectString().Contains("WD_ArrayNotSetUp".Translate()), "new array does not say it is not laid");
            FloatMenuOption denied = comp.CompFloatMenuOptions(mortal).Single();
            Check(denied.Disabled && denied.Label.Contains("WD_OnlyCultivatorsArray".Translate()), "mortal may lay the formation");

            comp.CompFloatMenuOptions(p).Single().action();
            TickUntil(() => p.CurJobDef != WD_DefOf.WD_SetupArray, 4000, "formation laid");
            Check(!comp.Active, "array active without fuel");
            fuel.Refuel(30f);
            Near(comp.ActiveStrength, 0.45f, 0.001f, "strength at skill 10");

            IntVec3 inside = Site + new IntVec3(5, 0, 0), outside = Site + new IntVec3(8, 0, 0);
            Tick(250);
            Near(Grid.BaseQiAt(inside), 1.25f, 0.001f, "target qi inside");
            Near(Grid.BaseQiAt(outside), 0.8f, 0.001f, "target qi outside");
            Check(Grid.QiAt(inside) < 0.85f, "qi jumped at once");
            float fuelBefore = fuel.Fuel;
            Tick(17500);
            Near(Grid.QiAt(inside), 0.8f + 0.45f * 0.5f, 0.03f, "qi after 7 h");
            Near(fuelBefore - fuel.Fuel, 2f * 17500 / 60000, 0.05f, "fuel used in 7 h");

            // 重疊取最強，不疊加
            Thing second = Place("WD_QiGatheringArray", Site + new IntVec3(3, 0, 3), "BlocksGranite");
            second.TryGetComp<CompRefuelable>().Refuel(30f);
            second.TryGetComp<CompQiArray>().Setup(Cultivator(Site + new IntVec3(-4, 0, 0), skill: 20));
            Tick(250);
            Near(Grid.BaseQiAt(inside), 1.6f, 0.001f, "overlap uses the stronger array");
            second.Destroy();
            Near(Grid.BaseQiAt(inside), 1.25f, 0.001f, "target after the stronger array is gone");

            AccessTools.Field(typeof(CompFlickable), "switchOnInt").SetValue(array.TryGetComp<CompFlickable>(), false);
            Tick(250);
            Near(Grid.BaseQiAt(inside), 0.8f, 0.001f, "target after switching off");
            float peak = Grid.QiAt(inside);
            Tick(5000);
            Check(Grid.QiAt(inside) < peak - 0.02f, "qi did not fall after switching off");

            AccessTools.Field(typeof(CompFlickable), "switchOnInt").SetValue(array.TryGetComp<CompFlickable>(), true);
            fuel.ConsumeFuel(100f);
            Check(!comp.Active, "array active after running dry");
            fuel.Refuel(30f);
            Check(comp.Active, "array did not resume after refuelling");
            array.DeSpawn();
            GenSpawn.Spawn(array, Site + new IntVec3(1, 0, 0), TestMap);
            Check(!comp.Active, "moved array still active");
        }

        [DebugAction(Cat, "Array: lingzhi needs dense qi", allowedGameStates = OnMap)]
        private static void SpiritPlants()
        {
            ClearSite(0.9f);
            var plant = (Plant_Spirit)Place("WD_Plant_Lingzhi", Site);
            var factor = AccessTools.PropertyGetter(typeof(Plant_Spirit), "QiFactor");
            Near((float)factor.Invoke(plant, null), 0f, 0.001f, "lingzhi grows below 1.0 qi");
            Check(plant.GetInspectString().Contains("0.90"), "inspect string does not show qi");
            SetQi(1.2f);
            Near((float)factor.Invoke(plant, null), 1.2f, 0.001f, "lingzhi growth factor");
            var herb = (Plant_Spirit)Place("WD_Plant_SpiritHerb", Site + new IntVec3(1, 0, 0));
            SetQi(0.5f);
            Near((float)factor.Invoke(herb, null), 0.5f, 0.001f, "spirit herb growth factor");
        }

        [DebugAction(Cat, "Array: lightning ward", allowedGameStates = OnMap)]
        private static void LightningWard()
        {
            ClearSite();
            Pawn p = ReadyToBreakThrough(Site, "WD_FoundationEstablishment");
            Thing ward = Place("WD_LightningWardArray", Site + new IntVec3(3, 0, 0), "BlocksGranite");
            CompRefuelable fuel = ward.TryGetComp<CompRefuelable>();
            fuel.Refuel(20f);
            Near(CompLightningWard.Absorb(TestMap, Site), 0f, 0f, "ward works before it is laid");
            ward.TryGetComp<CompLightningWard>().CompFloatMenuOptions(p).Single().action();
            TickUntil(() => ward.TryGetComp<CompLightningWard>().Active, 4000, "ward laid");
            Tick(2500);
            Near(fuel.Fuel, 20f, 0.001f, "idle ward burned fuel");
            // 造詣 10 + 築基 3 = 13 → 0.3 + 0.2 × 0.3
            Near(CompLightningWard.Absorb(TestMap, Site), 0.36f, 0.001f, "damage reduction");
            Near(CompLightningWard.Absorb(TestMap, Site + new IntVec3(-5, 0, 0)), 0f, 0f, "reduction out of range");
            Near(fuel.Fuel, 19f, 0.001f, "fuel per bolt");
            p.Position = Site; // 等待期間會閒晃出陣外
            p.Notify_Teleported();
            GameCondition_HeavenlyTribulation.Start(p, p.GetCultivation().realm.Next, false);
            Tick(100);
            TickUntil(() => BreakthroughUtility.ActiveTribulationFor(p) == null, 9500, "tribulation over");
            Near(fuel.Fuel, 10f, 0.001f, "fuel after nine bolts");
            Check(p.GetCultivation().realm.defName == "WD_GoldenCore", "did not advance under the ward");
        }

        [DebugAction(Cat, "Array: spirit stone veins can generate", allowedGameStates = OnMap)]
        private static void SpiritStoneVeins()
        {
            var step = new GenStep_ScatterLumpsMineable();
            var choose = AccessTools.Method(typeof(GenStep_ScatterLumpsMineable), "ChooseThingDef");
            Check(Enumerable.Range(0, 3000).Any(_ => ((ThingDef)choose.Invoke(step, null))?.defName == "WD_MineableSpiritStone"), "map generation never picks spirit stone");
        }

        [DebugAction(Cat, "Lifespan: ageing diseases delayed", allowedGameStates = OnMap)]
        private static void AgeingDiseases()
        {
            ClearSite();
            Pawn p = Cultivator(Site, "WD_FoundationEstablishment");
            Hediff_Cultivation c = p.GetCultivation();
            int Rolls() => Enumerable.Range(0, 300).Sum(_ => AgeInjuryUtility.RandomHediffsToGainOnBirthday(p, 90f).Count());
            Check(Rolls() == 0, "foundation cultivator got an ageing disease with a century left");
            c.LoseLifespan(c.LifespanRemainingYears - 14f);
            Check(Rolls() > 0, "no ageing diseases near the end of life");
            Pawn novice = Cultivator(Site + new IntVec3(3, 0, 0));
            Check(Enumerable.Range(0, 300).Sum(_ => AgeInjuryUtility.RandomHediffsToGainOnBirthday(novice, 90f).Count()) > 0, "qi refining should age normally");
        }

        [DebugAction(Cat, "Cultivate: schedule slot", allowedGameStates = OnMap)]
        private static void Schedule()
        {
            ClearSite();
            Pawn p = Cultivator(Site), mortal = Mortal(Site + new IntVec3(-3, 0, 0));
            SetRoot(mortal, "WD_NoRoot");
            Thing cushion = Place("WD_MeditationCushion", Site + new IntVec3(4, 0, 0), Stuff("WD_MeditationCushion"));
            foreach (Pawn x in new[] { p, mortal })
            {
                x.workSettings.EnableAndInitialize();
                x.workSettings.SetPriority(Def<WorkTypeDef>("WD_Cultivate"), 0);
                for (int h = 0; h < 24; h++)
                    x.timetable.SetAssignment(h, WD_DefOf.WD_CultivationTime);
                x.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
            Check(p.timetable.CurrentAssignment == TimeAssignmentDefOf.Anything, "vanilla code sees the custom slot");
            TickUntil(() => p.CurJobDef == WD_DefOf.WD_Cultivate, 2500, "scheduled pawn cultivates");
            Check(p.CurJob.targetA.Thing == cushion, "did not use the cushion");
            Tick(2500);
            Check(mortal.CurJobDef != WD_DefOf.WD_Cultivate, "pawn without a root cultivates");

            p.needs.rest.CurLevel = 0.1f;
            p.jobs.EndCurrentJob(JobCondition.InterruptForced);
            TickUntil(() => p.CurJobDef == JobDefOf.LayDown, 1500, "tired pawn sleeps first");
            FillNeeds(p);
            for (int h = 0; h < 24; h++)
                p.timetable.SetAssignment(h, TimeAssignmentDefOf.Anything);
            p.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Tick(1000);
            Check(p.CurJobDef != WD_DefOf.WD_Cultivate, "cultivates outside the slot with the work type off");
        }

        // ===== 派系與靈石 =====

        private static readonly string[] Traders = { "WD_Faction_Evergreen", "WD_Faction_HeavenlySword", "WD_Faction_Rogue" };

        private static Faction Sect(string def)
        {
            Faction f = Find.FactionManager.FirstFactionOfDef(Def<FactionDef>(def));
            Check(f != null, def + " missing from the world");
            return f;
        }

        private static void CheckCultivator(Pawn p, Faction f)
        {
            var ext = p.kindDef.GetModExtension<CultivatorKindExtension>();
            Hediff_Cultivation c = p.GetCultivation();
            Check(c != null && c.realm.order >= (ext.scalesWithColony ? 2 : ext.realm.order), p.kindDef + " has the wrong realm");
            Check(c.Main != null && f.def.GetModExtension<SectExtension>().techniques.Contains(c.Main.def), p.kindDef + " practises no technique of " + f.def);
            Check(TechniqueUtility.Affinity(p, c.Main.def) >= 0f, p.kindDef + " conflicts with the sect technique");
            Check(!p.Dead, p.kindDef + " generated dead");
            Check(Zhenyuan(p)?.CurLevel > 0f, p.kindDef + " has no essence: " + (Zhenyuan(p)?.CurLevel.ToString() ?? "no need") + ", main " + c.Main.Label + ", max " + c.ZhenyuanMax);
            Check(c.LifespanRemainingYears > 0f, p.kindDef + " has no lifespan, age " + p.ageTracker.AgeBiologicalYears);
        }

        private static void CheckLeaders(string when)
        {
            foreach (Faction f in Find.FactionManager.AllFactionsVisible.Where(f => !f.IsPlayer))
                Check(f.leader != null && !f.leader.Dead && !f.leader.Destroyed && !f.leader.Discarded && (f.leader.Spawned || Find.WorldPawns.Contains(f.leader)),
                    f.Name + " leader is broken " + when + ": " + (f.leader == null ? "null" : f.leader.LabelShort + " dead " + f.leader.Dead + " destroyed " + f.leader.Destroyed
                    + " discarded " + f.leader.Discarded + " spawned " + f.leader.Spawned + " world " + Find.WorldPawns.Contains(f.leader)));
        }

        [DebugAction(Cat, "Faction: sects in the world", allowedGameStates = OnMap)]
        private static void SectsInWorld()
        {
            foreach (string def in Traders)
            {
                Faction f = Sect(def);
                Check(f.PlayerRelationKind == FactionRelationKind.Neutral, def + " does not start neutral");
                Check(f.leader?.GetCultivation()?.realm.defName == "WD_FoundationEstablishment", def + " leader is not a foundation cultivator");
                Check(Find.WorldObjects.Settlements.Any(s => s.Faction == f), def + " has no settlement");
            }
            Faction fiend = Sect("WD_Faction_BloodFiend");
            Check(fiend.HostileTo(Faction.OfPlayer) && fiend.def.permanentEnemy, "blood fiends are not hostile");
            Check(fiend.Name == "血煞教", "faction name not translated: " + fiend.Name);
            CheckLeaders("at start");
            foreach (string def in Traders.Append("WD_Faction_BloodFiend"))
            {
                foreach (PawnKindDef kind in DefDatabase<PawnKindDef>.AllDefs.Where(k => k.HasModExtension<CultivatorKindExtension>()))
                {
                    for (int i = 0; i < 25; i++)
                    {
                        Pawn p = PawnGenerator.GeneratePawn(kind, Sect(def));
                        CheckCultivator(p, Sect(def));
                        Dismiss(p);
                    }
                }
                CheckLeaders("after generating pawns of " + def);
            }
        }

        [DebugAction(Cat, "Faction: sect caravans trade", allowedGameStates = OnMap)]
        private static void SectCaravans()
        {
            ClearSite();
            Mortal(Site); // 沒有殖民者在場時原版會略過事件
            var sellable = Def<ThingDef>("WD_Lingzhi");
            foreach (string def in Traders.Concat(Traders).Concat(Traders))
            {
                Faction f = Sect(def);
                TraderKindDef kind = f.def.caravanTraderKinds.Single();
                Check(IncidentDefOf.TraderCaravanArrival.Worker.TryExecute(new IncidentParms { target = TestMap, faction = f, traderKind = kind, points = 500f }), def + " caravan did not arrive");
                Pawn trader = TestMap.mapPawns.SpawnedPawnsInFaction(f).FirstOrDefault(p => p.TraderKind != null);
                Check(trader != null, def + " caravan has no trader: " + string.Join(", ", TestMap.mapPawns.AllPawnsSpawned.Where(p => p.Faction == f).Select(p => p.kindDef.defName + (p.Dead ? " dead" : "") + (p.trader == null ? "" : " tracker"))));
                CheckCultivator(trader, f);
                var goods = trader.trader.Goods.ToList();
                Check(goods.Any(t => t.def.defName == "WD_SpiritStone"), def + " sells no spirit stones");
                Check(goods.Any(t => t.TryGetComp<CompTechniqueSlip>() != null), def + " sells no slips");
                Check(kind.WillTrade(sellable), def + " does not buy lingzhi");
                foreach (Pawn p in TestMap.mapPawns.SpawnedPawnsInFaction(f).ToList())
                    Dismiss(p);
            }
            foreach (TraderKindDef kind in DefDatabase<TraderKindDef>.AllDefs.Where(k => !k.defName.StartsWith("WD_")))
                Check(!kind.stockGenerators.OfType<StockGenerator_Category>().Any(g => g.HandlesThingDef(Def<ThingDef>("WD_LongevityPill"))), kind + " may stock elixirs");
        }

        [DebugAction(Cat, "Faction: blood fiend raid", allowedGameStates = OnMap)]
        private static void BloodFiendRaid()
        {
            ClearSite();
            Mortal(Site);
            Faction f = Sect("WD_Faction_BloodFiend");
            Check(IncidentDefOf.RaidEnemy.Worker.TryExecute(new IncidentParms { target = TestMap, faction = f, points = 600f, forced = true }), "raid did not start");
            var raiders = TestMap.mapPawns.SpawnedPawnsInFaction(f).ToList();
            Check(raiders.Count >= 3, "only " + raiders.Count + " raiders");
            foreach (Pawn p in raiders)
                CheckCultivator(p, f);
            Tick(600);
            Check(f.def.raidLootMaker.root.Generate(new ThingSetMakerParams { totalMarketValueRange = new FloatRange(800f, 900f) }).Count > 0, "raid loot is empty");
        }

        [DebugAction(Cat, "Cultivate: spirit stones in the cushion", allowedGameStates = OnMap)]
        private static void CushionStones()
        {
            ClearSite(1f);
            Pawn p = Cultivator(Site);
            Thing cushion = Place("WD_MeditationCushion", Site, Stuff("WD_MeditationCushion"));
            CompRefuelable fuel = cushion.TryGetComp<CompRefuelable>();
            Check(!fuel.allowAutoRefuel, "cushion takes stones without being asked");
            float plain = CultivationUtility.GainPerHour(p, Site, CultivationUtility.SpotEfficiency(cushion));
            fuel.Refuel(2f);
            Near(CultivationUtility.GainPerHour(p, Site, CultivationUtility.SpotEfficiency(cushion)) / plain, 1.5f, 0.001f, "stone speed");
            Order(p, WD_DefOf.WD_Cultivate, cushion);
            Tick(4900);
            Near(fuel.Fuel, 1f, 0.11f, "stones left after two hours");
            fuel.ConsumeFuel(10f);
            Near(CultivationUtility.SpotEfficiency(cushion), 1f, 0.001f, "efficiency without stones");
        }

        // ===== 存讀檔 =====

        [DebugAction(Cat, "Save 1: prepare", allowedGameStates = OnMap)]
        private static void SavePrepare()
        {
            ClearSite();
            Thing array = Place("WD_QiGatheringArray", Site, "BlocksGranite");
            array.TryGetComp<CompRefuelable>().Refuel(30f);
            Pawn p = ReadyToBreakThrough(Site + new IntVec3(6, 0, 6), "WD_FoundationEstablishment");
            p.Name = new NameTriple("Save", "SaveProbe", "Probe");
            p.GetCultivation().lifespanLost = 7f;
            p.timetable.SetAssignment(3, WD_DefOf.WD_CultivationTime);
            Know(p, "WD_Technique_ProfoundWater", 3).progress = 12f;
            Know(p, "WD_Technique_ThickEarth", 2);
            CompTechniqueSlip slip = Place("WD_Slip_BlazingFire", Site + new IntVec3(9, 0, 9)).TryGetComp<CompTechniqueSlip>();
            slip.Study(p, 6000);
            // 功法加入前的存檔：修士沒有 techniques 節點
            Pawn legacy = Cultivator(Site + new IntVec3(-9, 0, -9));
            legacy.Name = new NameTriple("Old", "LegacyProbe", "Save");
            legacy.abilities.GainAbility(Def<AbilityDef>("WD_Fireball"));
            array.TryGetComp<CompQiArray>().Setup(p);
            // 赴大比未歸的修士，以及尚未答覆的宗門來信
            Pawn away = Cultivator(Site + new IntVec3(9, 0, -9));
            away.Name = new NameTriple("Away", "AwayProbe", "Save");
            Know(away, "WD_Technique_BlazingFire", 2);
            SectContest.Send(away, Sect("WD_Faction_Evergreen"));
            FireIncident("WD_FleeingDisciple");
            Tick(5000);
            legacy.GetCultivation().techniques = null;
            CheckLeaders("before saving");
        }

        [DebugAction(Cat, "Save 2: verify after reload", allowedGameStates = OnMap)]
        private static void SaveVerify()
        {
            SectContest contest = GameComponent_WenDao.Instance.contests.Single();
            Check(contest.pawn?.Name.ToStringShort == "AwayProbe" && contest.sect != null && contest.map == TestMap, "contestant lost on load");
            contest.returnTick = 0;
            TickUntil(() => contest.pawn.Spawned, 300, "contestant returns after load");
            Check(contest.pawn.IsColonistPlayerControlled && contest.pawn.GetCultivation().Main.layer == 2, "contestant broken after load");
            var letter = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter_FleeingDisciple>().Last();
            Check(letter.pawn != null && letter.sect != null && letter.hunters != null, "sect letter lost its references");
            Choose(letter, 1);
            Pawn legacy = TestMap.mapPawns.FreeColonists.First(x => x.Name.ToStringShort == "LegacyProbe");
            Check(legacy.GetCultivation().techniques.Count == 0 && Zhenyuan(legacy) != null, "legacy cultivator broken after load");
            Check(legacy.abilities.GetAbility(Def<AbilityDef>("WD_Fireball")) != null, "legacy spell lost");
            Pawn p = TestMap.mapPawns.FreeColonists.FirstOrDefault(x => x.Name.ToStringShort == "SaveProbe");
            Check(p != null, "probe pawn missing after load");
            Hediff_Cultivation c = p.GetCultivation();
            Check(c.realm.defName == "WD_FoundationEstablishment" && c.InsightFull, "cultivation lost on load");
            Near(c.lifespanLost, 7f, 0.01f, "lifespan lost");
            Check(p.timetable.GetAssignment(3) == WD_DefOf.WD_CultivationTime, "schedule slot lost on load");
            Check(c.Main?.def.defName == "WD_Technique_ProfoundWater" && c.Main.layer == 3 && c.techniques.Count == 2, "techniques lost on load");
            Near(c.Main.progress, 12f, 0.01f, "technique progress");
            Near(Zhenyuan(p).MaxLevel, 69f, 0.01f, "essence cap after load");
            CompTechniqueSlip slip = TestMap.listerThings.ThingsOfDef(Def<ThingDef>("WD_Slip_BlazingFire")).Single().TryGetComp<CompTechniqueSlip>();
            Check(slip.reader == p && slip.progress > 0.05f, "study progress lost on load");
            Check(p.GetSpiritRoot().grade.defName == "WD_HeavenlyRoot", "spirit root lost on load");
            CompQiArray comp = TestMap.listerThings.ThingsOfDef(Def<ThingDef>("WD_QiGatheringArray")).Single().TryGetComp<CompQiArray>();
            // 造詣 10 + 築基 3 = 13 → 0.45 + 0.35 × 0.3
            Near(comp.ActiveStrength, 0.555f, 0.001f, "array strength after load");
            Near(Grid.BaseQiAt(Site), 1.355f, 0.002f, "target qi after load");
            Check(Grid.QiAt(Site) > 0.85f && Grid.QiAt(Site) < 1.1f, "current qi after load: " + Grid.QiAt(Site));
        }

        // ===== 畫面：test.ps1 會在每個 View 之後截圖，供人工檢視 =====

        [DebugAction(Cat, "View 1: qi overlay", allowedGameStates = OnMap)]
        private static void ViewOverlay()
        {
            ClearSite();
            Thing array = Place("WD_QiGatheringArray", Site, "BlocksGranite");
            array.TryGetComp<CompRefuelable>().Refuel(30f);
            array.TryGetComp<CompQiArray>().Setup(Cultivator(Site + new IntVec3(2, 0, 0), skill: 20));
            Tick(10000);
            MapComponent_SpiritQi.showOverlay = true;
            Place("WD_LightningWardArray", Site + new IntVec3(-4, 0, 0), "BlocksGranite");
            Find.Selector.ClearSelection();
            Find.Selector.Select(array, false);
            Find.CameraDriver.SetRootPosAndSize(Site.ToVector3Shifted(), 18f);
        }

        [DebugAction(Cat, "View 2: schedule tab", allowedGameStates = OnMap)]
        private static void ViewSchedule()
        {
            MapComponent_SpiritQi.showOverlay = false;
            Find.MainTabsRoot.SetCurrentTab(Def<MainButtonDef>("Schedule"));
        }

        [DebugAction(Cat, "View 3: technique menu", allowedGameStates = OnMap)]
        private static void ViewTechniques()
        {
            Find.MainTabsRoot.EscapeCurrentTab(false);
            ClearSite();
            Pawn p = Cultivator(Site);
            p.GetSpiritRoot().revealed = true;
            Know(p, "WD_Technique_Evergreen", 2);
            Know(p, "WD_Technique_ThickEarth");
            Find.CameraDriver.SetRootPosAndSize(Site.ToVector3Shifted(), 14f);
            Find.Selector.ClearSelection();
            Find.Selector.Select(p, false);
            Find.WindowStack.Add(new FloatMenu(TechniqueUtility.MenuOptions(p.GetCultivation()).ToList()));
        }

        [DebugAction(Cat, "View 4: trade with a sect", allowedGameStates = OnMap)]
        private static void ViewTrade()
        {
            Find.WindowStack.TryRemove(typeof(FloatMenu), false);
            ClearSite();
            Pawn p = Cultivator(Site);
            Place("WD_SpiritStone", Site + new IntVec3(1, 0, 0), count: 50);
            Place("Silver", Site + new IntVec3(2, 0, 0), count: 300);
            Faction f = Sect("WD_Faction_Evergreen");
            IncidentDefOf.TraderCaravanArrival.Worker.TryExecute(new IncidentParms { target = TestMap, faction = f, traderKind = f.def.caravanTraderKinds.Single(), points = 500f });
            Pawn trader = TestMap.mapPawns.SpawnedPawnsInFaction(f).First(x => x.TraderKind != null);
            Find.WindowStack.Add(new Dialog_Trade(p, trader));
        }

        // ===== 小工具 =====

        private static void SetElement(Pawn p, string element)
        {
            Hediff_SpiritRoot root = p.GetSpiritRoot();
            root.elements.Clear();
            root.elements.Add(Def<SpiritElementDef>(element));
        }

        private static string Stuff(string def)
        {
            ThingDef d = Def<ThingDef>(def);
            return d.MadeFromStuff ? GenStuff.DefaultStuffFor(d).defName : null;
        }

        private static int Injuries(Pawn p) => p.health.hediffSet.hediffs.Count(h => h is Hediff_Injury || h is Hediff_MissingPart);

        private static float Wounds(Pawn p) => p.health.hediffSet.hediffs.OfType<Hediff_Injury>().Sum(i => i.Severity);

        private static void ClearToxicity(Pawn p)
        {
            Hediff h = Hediff(p, "WD_PillToxicity");
            if (h != null)
                p.health.RemoveHediff(h);
        }

        private static void Eat(Pawn p, string def, QualityCategory quality)
        {
            Thing t = ThingMaker.MakeThing(Def<ThingDef>(def));
            t.TryGetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Outsider);
            GenSpawn.Spawn(t, p.Position, TestMap);
            t.Ingested(p, 0f);
        }

        private static void Cast(Pawn p, string def, LocalTargetInfo target, float cost)
        {
            Ability a = p.abilities.GetAbility(Def<AbilityDef>(def));
            Check(a != null, p + " does not know " + def);
            Need n = Zhenyuan(p);
            n.CurLevel = n.MaxLevel;
            Check(a.CanCast, def + " cannot be cast");
            a.Activate(target, LocalTargetInfo.Invalid);
            Near(n.CurLevel, n.MaxLevel - cost, 0.01f, def + " cost");
        }
    }
}
