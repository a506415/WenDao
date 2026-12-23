using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;
using static WenDao.Tests.TestKit;

namespace WenDao.Tests
{
    /// <summary>Phase 3：元嬰以上、心魔、走火入魔、罡氣、悟道、法寶、奪舍。</summary>
    public static partial class Tests
    {
        private static Pawn Attacker(IntVec3 cell, string realm = null)
        {
            Pawn p = realm == null ? Mortal(cell) : Cultivator(cell, realm);
            p.SetFaction(Sect("WD_Faction_BloodFiend"));
            return p;
        }

        /// <summary>對軀幹造成一次傷害，回傳實際增加的傷勢。</summary>
        private static float Hurt(Pawn victim, float amount, Pawn by = null, DamageDef def = null, float ap = 0f)
        {
            float before = victim.health.hediffSet.hediffs.OfType<Hediff_Injury>().Sum(h => h.Severity);
            BodyPartRecord torso = victim.RaceProps.body.corePart;
            victim.TakeDamage(new DamageInfo(def ?? DamageDefOf.Bullet, amount, ap, -1f, by, torso));
            return victim.health.hediffSet.hediffs.OfType<Hediff_Injury>().Sum(h => h.Severity) - before;
        }

        private static void Strip(Pawn p)
        {
            p.apparel.DestroyAll();
            p.equipment.DestroyAllEquipment();
        }

        [DebugAction(Cat, "High: golden core backlash", allowedGameStates = OnMap)]
        private static void CoreBacklash()
        {
            ClearSite();
            int dropped = 0;
            for (int i = 0; i < 30; i++)
            {
                Pawn p = ReadyToBreakThrough(Site, "WD_GoldenCore");
                Check(p.GetCultivation().realm.Next.defName == "WD_NascentSoul", "golden core should lead to nascent soul");
                BreakthroughUtility.Fail(p, "test");
                Hediff_Cultivation c = p.GetCultivation();
                Check(!p.Dead && p.MentalStateDef == WD_DefOf.WD_QiDeviation, "failure should cause qi deviation");
                Check(InnerDemonUtility.Of(p) > 0.2f && c.lifespanLost >= 20f && c.lifespanLost <= 50f, "wrong backlash");
                if (c.realm.defName == "WD_FoundationEstablishment")
                {
                    dropped++;
                    Check(c.AtBottleneck && c.insight == 0f, "a fallen cultivator should be at the old bottleneck");
                }
                else
                    Check(c.realm.defName == "WD_GoldenCore" && c.stage == 0 && c.progress == 0f, "stage should reset");
                Dismiss(p);
            }
            Check(dropped > 1 && dropped < 22, "realm drop rate looks wrong: " + dropped + "/30");
        }

        [DebugAction(Cat, "High: remnant soul and possession", allowedGameStates = OnMap)]
        private static void Possession()
        {
            ClearSite();
            RemnantSoul soul = null;
            string name = null;
            for (int i = 0; i < 60 && soul == null; i++)
            {
                Pawn dying = Cultivator(Site, "WD_SpiritTransformation", 3, 14);
                Know(dying, "WD_Technique_GrandVoid", 6);
                name = dying.Name.ToStringShort;
                BreakthroughUtility.Fail(dying, "test");
                soul = TestMap.listerThings.ThingsOfDef(WD_DefOf.WD_RemnantSoul).FirstOrDefault() as RemnantSoul;
                Check(soul == null || dying.Dead, "a living cultivator left a soul");
                if (dying.Dead)
                    dying.Corpse?.Destroy();
                else
                    Dismiss(dying);
            }
            Check(soul != null, "no remnant soul in 60 failures");

            Pawn caster = Cultivator(Site + IntVec3.East * 3);
            Pawn host = Mortal(Site + IntVec3.West * 3, 2);
            host.SetFaction(Sect("WD_Faction_BloodFiend"));
            host.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
            host.guest.Recruitable = false;
            Check(RemnantSoul.CanHost(host).Accepted, "a rooted prisoner should be a valid host");
            Check(soul.GetFloatMenuOptions(caster).Any(o => !o.Disabled && o.Label.Contains(host.LabelShort)), "no possession option");
            var job = JobMaker.MakeJob(WD_DefOf.WD_PossessHost, soul, host);
            job.count = 1;
            Check(caster.jobs.TryTakeOrderedJob(job, Verse.AI.JobTag.Misc), "job refused");
            TickUntil(() => host.IsColonist, 4000, "possession");
            Hediff_Cultivation c = host.GetCultivation();
            Check(soul.Destroyed && host.Name.ToStringShort == name, "the soul should have taken over");
            Check(c.realm.defName == "WD_NascentSoul" && c.Main?.def.defName == "WD_Technique_GrandVoid" && c.Main.layer == 6, "realm or technique not carried over");
            Check(host.skills.GetSkill(SkillDefOf.Crafting).Level == 14, "skills not carried over");
            Check(BreakthroughUtility.AidBonus(c) > 0.1f && c.insight > 0f, "no past-life insight");
            Check(host.abilities.GetAbility(Def<AbilityDef>("WD_ThunderStrike")) != null, "spells not restored");
            Dismiss(host);
            Dismiss(caster);
        }

        [DebugAction(Cat, "High: inner demon", allowedGameStates = OnMap)]
        private static void InnerDemon()
        {
            ClearSite();
            Pawn p = ReadyToBreakThrough(Site, "WD_FoundationEstablishment");
            Hediff_Cultivation c = p.GetCultivation();
            float clean = BreakthroughUtility.SuccessChance(c, 0f);
            InnerDemonUtility.Add(p, 0.5f);
            Near(clean - BreakthroughUtility.SuccessChance(c, 0f), 0.125f, 0.02f, "inner demon penalty");
            Check(BreakthroughUtility.SuccessChance(c, 1f) - BreakthroughUtility.SuccessChance(c, 0f) > WenDaoTuningDef.Get.guardBonus + 0.03f, "guards should suppress the inner demon");
            Thing pill = ThingMaker.MakeThing(Def<ThingDef>("WD_ClearHeartPill"));
            pill.TryGetComp<CompQuality>().SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
            pill.Ingested(p, 0f);
            Near(InnerDemonUtility.Of(p), 0.25f, 0.03f, "after a clear heart pill");
            Dismiss(p);

            // 心魔熾盛會走火入魔
            Pawn mad = Cultivator(Site, "WD_FoundationEstablishment");
            HealthUtility.AdjustSeverity(mad, WD_DefOf.WD_InnerDemon, 1f);
            for (int i = 0; i < 4000 && !mad.InMentalState; i++)
            {
                mad.needs.mood.CurLevel = 0f;
                HealthUtility.AdjustSeverity(mad, WD_DefOf.WD_InnerDemon, 1f);
                mad.health.hediffSet.GetFirstHediffOfDef(WD_DefOf.WD_InnerDemon).TickInterval(2500);
            }
            Check(mad.MentalStateDef == WD_DefOf.WD_QiDeviation, "a raging inner demon should cause qi deviation");
            Check(Hediff(mad, "WD_QiBacklash") != null, "qi deviation should hurt");
            Dismiss(mad);
        }

        [DebugAction(Cat, "High: protective qi and suppression", allowedGameStates = OnMap)]
        private static void ProtectiveQi()
        {
            ClearSite();
            Pawn core = Cultivator(Site, "WD_GoldenCore");
            Strip(core);
            float full = Zhenyuan(core).CurLevel;
            float taken = Hurt(core, 10f);
            Near(taken, 5f, 1.1f, "damage through protective qi");
            Near(full - Zhenyuan(core).CurLevel, 5f, 0.6f, "essence spent");
            Check(Hurt(core, 10f, null, DamageDefOf.Bomb) > 6f, "explosions should pierce protective qi");
            Check(Hurt(core, 10f, null, null, 0.9f) > 6f, "armor-piercing hits should pierce protective qi");
            Zhenyuan(core).CurLevel = 0f;
            Near(Hurt(core, 10f), 10f, 1.1f, "damage with no essence");
            Dismiss(core);

            Pawn weak = Cultivator(Site), strong = Attacker(Site + IntVec3.East, "WD_GoldenCore"), mortal = Attacker(Site + IntVec3.West);
            Strip(weak);
            Near(Hurt(weak, 6f, strong), 6f * 1.3f, 1.1f, "a higher realm should hit harder");
            Near(Hurt(weak, 6f, mortal), 6f, 1.1f, "mortals are not suppressed");
            Dismiss(weak);
            Dismiss(strong);
            Dismiss(mortal);
        }

        [DebugAction(Cat, "High: technique branches", allowedGameStates = OnMap)]
        private static void Branches()
        {
            ClearSite();
            Pawn p = Cultivator(Site);
            KnownTechnique k = Know(p, "WD_Technique_BlazingFire", 4);
            Hediff_Cultivation c = p.GetCultivation();
            Check(k.Mastered && TechniqueUtility.MenuOptions(c).Count(o => o.Label.Contains(Def<TechniqueBranchDef>("WD_Branch_Assault").label) || o.Label.Contains(Def<TechniqueBranchDef>("WD_Branch_Guardian").label)) == 2,
                "a mastered spell technique should offer two branches");
            float essence = c.ZhenyuanMax, armor = p.GetStatValue(StatDefOf.IncomingDamageFactor);
            TechniqueUtility.ChooseBranch(c, k, Def<TechniqueBranchDef>("WD_Branch_Guardian"));
            Near(c.ZhenyuanMax / essence, 1.2f, 0.01f, "essence with the guardian branch");
            Near(p.GetStatValue(StatDefOf.IncomingDamageFactor, true, 0) / armor, 0.8f, 0.01f, "damage taken with the guardian branch");
            TechniqueUtility.ChooseBranch(c, k, Def<TechniqueBranchDef>("WD_Branch_Assault"));
            Check(k.branch.defName == "WD_Branch_Guardian", "the choice should be permanent");
            Dismiss(p);
        }

        [DebugAction(Cat, "High: forging and artifacts", allowedGameStates = OnMap)]
        private static void Forging()
        {
            ClearSite();
            Thing bench = Place("WD_ForgingTable", Site + new IntVec3(0, 0, 4));
            bench.TryGetComp<CompRefuelable>().Refuel(30f);
            Place("Steel", Site + new IntVec3(3, 0, 2), count: 60);
            Place("WD_SpiritStone", Site + new IntVec3(4, 0, 2), count: 25);
            Pawn mortal = Mortal(Site + IntVec3.West * 3);
            Check(mortal.WorkTypeIsDisabled(WD_DefOf.WD_Forging), "mortals should not forge artifacts");
            Pawn smith = Cultivator(Site, "WD_GoldenCore", 0, 20);
            Check(!smith.WorkTypeIsDisabled(WD_DefOf.WD_Forging), "cultivators should be able to forge");
            var bill = (Bill_Production)Def<RecipeDef>("Make_WD_Artifact_FlyingSword").MakeNewBill();
            ((IBillGiver)bench).BillStack.AddBill(bill);
            var giver = (WorkGiver_DoBill)Def<WorkGiverDef>("WD_DoBillsForging").Worker;
            Verse.AI.Job job = giver.JobOnThing(smith, bench);
            Check(job != null, "no forging job: " + Verse.AI.JobFailReason.Reason);
            smith.jobs.StartJob(job, Verse.AI.JobCondition.InterruptForced);
            ThingDef swordDef = Def<ThingDef>("WD_Artifact_FlyingSword");
            UnfinishedThing work = null;
            TickUntil(() => (work = TestMap.listerThings.AllThings.OfType<UnfinishedThing>().FirstOrDefault()) != null && work.workLeft < 13900f, 3000, "work on the flying sword");
            ((Verse.AI.JobDriver_DoBill)smith.jobs.curDriver).workLeft = 10f;
            TickUntil(() => TestMap.listerThings.ThingsOfDef(swordDef).Count > 0, 1000, "forging a flying sword");
            var sword = (ThingWithComps)TestMap.listerThings.ThingsOfDef(swordDef)[0];
            Check(sword.TryGetQuality(out QualityCategory q) && q >= QualityCategory.Normal, "a grandmaster forged " + q);
            Dismiss(smith);
            Dismiss(mortal);

            Pawn user = Cultivator(Site, "WD_FoundationEstablishment", 0, 15);
            if (sword.Spawned)
                sword.DeSpawn();
            sword.holdingOwner?.Remove(sword);
            user.equipment.DestroyAllEquipment();
            user.equipment.AddEquipment(sword);
            CompArtifact artifact = sword.GetComp<CompArtifact>();
            float cost = artifact.Cost(user), power = artifact.Power(user);
            Pawn target = Attacker(Site + IntVec3.East * 8);
            Strip(target);
            user.drafter.Drafted = true;
            Zhenyuan(user).CurLevel = 6f;
            Verse.AI.Job attack = JobMaker.MakeJob(JobDefOf.AttackStatic, target);
            user.jobs.TryTakeOrderedJob(attack, Verse.AI.JobTag.DraftedOrder);
            TickUntil(() => Injuries(target) > 0 || target.Dead, 3000, "the flying sword to hit");
            Check(Zhenyuan(user).CurLevel < 6f, "shooting should cost essence");
            Zhenyuan(user).CurLevel = 0f;
            Check(!user.equipment.PrimaryEq.PrimaryVerb.Available(), "no essence, no shot");
            if (!target.Dead)
                Dismiss(target);

            float years = user.GetCultivation().LifespanRemainingYears;
            artifact.Bind(user);
            Near(years - user.GetCultivation().LifespanRemainingYears, 5f, 0.1f, "lifespan paid");
            Near(artifact.Cost(user) / cost, 0.5f, 0.01f, "bound cost");
            Near(artifact.Power(user) / power, 1.3f, 0.01f, "bound power");
            sword.Destroy(DestroyMode.KillFinalize);
            Check(user.GetCultivation().lifeArtifact == null && Hediff(user, "WD_QiBacklash") != null && InnerDemonUtility.Of(user) > 0.2f, "losing a life artifact should hurt");
            Dismiss(user);
        }

        [DebugAction(Cat, "High: thunder and sword storm", allowedGameStates = OnMap)]
        private static void HighSpells()
        {
            ClearSite();
            Pawn p = Cultivator(Site, "WD_GoldenCore");
            Know(p, "WD_Technique_ThunderSword", 7);
            Pawn a = Attacker(Site + IntVec3.East * 10), b = Attacker(Site + IntVec3.East * 12), c = Attacker(Site + new IntVec3(11, 0, 2));
            foreach (Pawn x in new[] { a, b, c })
            {
                Strip(x);
                x.stances.stunner.StunFor(5000, null, false);
            }
            p.drafter.Drafted = true;
            Ability storm = p.abilities.GetAbility(Def<AbilityDef>("WD_SwordStorm"));
            Check(storm != null && storm.CanCast, "should know ten thousand swords");
            storm.QueueCastingJob(a, LocalTargetInfo.Invalid);
            TickUntil(() => new[] { a, b, c }.All(x => x.Dead || Injuries(x) > 0), 600, "every enemy to be hit");
            foreach (Pawn x in new[] { a, b, c }.Where(x => !x.Dead))
                Dismiss(x);

            Pawn d = Attacker(Site + IntVec3.East * 10);
            Strip(d);
            d.stances.stunner.StunFor(5000, null, false);
            FillNeeds(p);
            Ability thunder = p.abilities.GetAbility(Def<AbilityDef>("WD_ThunderStrike"));
            Check(thunder.EffectComps.All(e => e.Valid((LocalTargetInfo)d)), "should be castable in the open");
            TestMap.roofGrid.SetRoof(d.Position, RoofDefOf.RoofConstructed);
            Check(!thunder.EffectComps.All(e => e.Valid((LocalTargetInfo)d)), "should not work under a roof");
            TestMap.roofGrid.SetRoof(d.Position, null);
            thunder.QueueCastingJob(d, LocalTargetInfo.Invalid);
            TickUntil(() => d.Dead || Injuries(d) > 0, 600, "thunder to strike");
            if (!d.Dead)
                Dismiss(d);
            Dismiss(p);
        }
    }
}
