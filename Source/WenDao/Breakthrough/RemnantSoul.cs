using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace WenDao
{
    /// <summary>殘魂所存的生前：姓名、背景、特性、技能、境界與功法。</summary>
    public class SoulRecord : IExposable
    {
        public Name name;
        public BackstoryDef childhood, adulthood;
        public List<TraitRecord> traits = new List<TraitRecord>();
        public List<SkillEntry> skills = new List<SkillEntry>();
        public CultivationRealmDef realm;
        public List<KnownTechnique> techniques = new List<KnownTechnique>();
        public TechniqueDef mainTechnique;

        public class TraitRecord : IExposable
        {
            public TraitDef def;
            public int degree;

            public void ExposeData()
            {
                Scribe_Defs.Look(ref def, "def");
                Scribe_Values.Look(ref degree, "degree");
            }
        }

        public class SkillEntry : IExposable
        {
            public SkillDef def;
            public int level;
            public Passion passion;

            public void ExposeData()
            {
                Scribe_Defs.Look(ref def, "def");
                Scribe_Values.Look(ref level, "level");
                Scribe_Values.Look(ref passion, "passion");
            }
        }

        public static SoulRecord Of(Pawn pawn)
        {
            Hediff_Cultivation c = pawn.GetCultivation();
            return new SoulRecord
            {
                name = pawn.Name,
                childhood = pawn.story.Childhood,
                adulthood = pawn.story.Adulthood,
                traits = pawn.story.traits.allTraits.Select(t => new TraitRecord { def = t.def, degree = t.Degree }).ToList(),
                skills = pawn.skills.skills.Select(s => new SkillEntry { def = s.def, level = s.levelInt, passion = s.passion }).ToList(),
                realm = c.realm,
                techniques = c.techniques.Select(k => new KnownTechnique { def = k.def, layer = k.layer, progress = k.progress, branch = k.branch }).ToList(),
                mainTechnique = c.mainTechnique
            };
        }

        public void ExposeData()
        {
            Scribe_Deep.Look(ref name, "name");
            Scribe_Defs.Look(ref childhood, "childhood");
            Scribe_Defs.Look(ref adulthood, "adulthood");
            Scribe_Collections.Look(ref traits, "traits", LookMode.Deep);
            Scribe_Collections.Look(ref skills, "skills", LookMode.Deep);
            Scribe_Defs.Look(ref realm, "realm");
            Scribe_Collections.Look(ref techniques, "techniques", LookMode.Deep);
            Scribe_Defs.Look(ref mainTechnique, "mainTechnique");
        }
    }

    /// <summary>殘魂：化神修士突破失敗身死時留下，隨時間消散；可由修士引入俘虜體內奪舍。</summary>
    public class RemnantSoul : ThingWithComps
    {
        public SoulRecord soul;

        public override string LabelNoCount => soul?.name == null ? base.LabelNoCount : (string)"WD_SoulLabel".Translate(soul.name.ToStringShort);

        public static RemnantSoul Leave(Pawn pawn)
        {
            if (!pawn.SpawnedOrAnyParentSpawned)
                return null;
            var thing = (RemnantSoul)ThingMaker.MakeThing(WD_DefOf.WD_RemnantSoul);
            thing.soul = SoulRecord.Of(pawn);
            GenPlace.TryPlaceThing(thing, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
            return thing;
        }

        public static AcceptanceReport CanHost(Pawn host)
        {
            if (host.GetSpiritRoot()?.grade?.canCultivate != true)
                return "WD_HostNoRoot".Translate();
            return !host.Dead && host.IsPrisonerOfColony;
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption o in base.GetFloatMenuOptions(selPawn))
                yield return o;
            if (soul == null)
                yield break;
            if (selPawn.GetCultivation() == null)
            {
                yield return new FloatMenuOption("WD_Possess".Translate(soul.name.ToStringShort) + " (" + "WD_OnlyCultivatorsPossess".Translate() + ")", null);
                yield break;
            }
            List<Pawn> hosts = Map.mapPawns.PrisonersOfColonySpawned.ToList();
            if (hosts.Count == 0)
                yield return new FloatMenuOption("WD_Possess".Translate(soul.name.ToStringShort) + " (" + "WD_NoHost".Translate() + ")", null);
            foreach (Pawn host in hosts)
            {
                string label = "WD_PossessHost".Translate(soul.name.ToStringShort, host.LabelShort);
                AcceptanceReport report = CanHost(host);
                if (report.Accepted && !(selPawn.CanReserveAndReach(this, PathEndMode.Touch, Danger.Deadly) && selPawn.CanReserveAndReach(host, PathEndMode.Touch, Danger.Deadly)))
                    report = "NoPath".Translate();
                if (!report.Accepted)
                    yield return new FloatMenuOption(label + " (" + report.Reason + ")", null);
                else
                    yield return new FloatMenuOption(label, () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                        "WD_PossessConfirm".Translate(soul.name.ToStringShort, host.LabelShort), () =>
                        {
                            Job job = JobMaker.MakeJob(WD_DefOf.WD_PossessHost, this, host);
                            job.count = 1;
                            selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                        }, true)));
            }
        }

        /// <summary>奪舍：軀體與靈根屬宿主，其餘皆屬殘魂；境界跌落一階。</summary>
        public void Possess(Pawn host)
        {
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            string hostName = host.LabelShort;
            int gap = soul.realm.order - (host.GetCultivation()?.realm.order ?? 0);

            RecruitUtility.Recruit(host, Faction.OfPlayer);
            host.Name = soul.name;
            host.story.Childhood = soul.childhood;
            host.story.Adulthood = soul.adulthood;

            // 境界相近時，宿主的一個特性殘留下來。
            Trait kept = gap <= t.possessionHostTraitMaxGap ? host.story.traits.allTraits.RandomElementWithFallback() : null;
            foreach (Trait trait in host.story.traits.allTraits.Where(x => x != kept).ToList())
                host.story.traits.RemoveTrait(trait);
            foreach (SoulRecord.TraitRecord r in soul.traits.Where(r => r.def != null && (kept == null || (r.def != kept.def && !r.def.ConflictsWith(kept)))))
                host.story.traits.GainTrait(new Trait(r.def, r.degree, true));

            foreach (SoulRecord.SkillEntry s in soul.skills.Where(s => s.def != null))
            {
                SkillRecord own = host.skills.GetSkill(s.def);
                own.Level = s.level;
                own.passion = s.passion;
                own.xpSinceLastLevel = 0f;
            }
            host.needs?.mood?.thoughts?.memories?.Memories.Clear();

            Hediff_Cultivation c = CultivationUtility.GetOrStartCultivation(host);
            foreach (TechniqueDef old in c.techniques.Select(k => k.def).ToList())
                c.Forget(old);
            c.realm = CultivationRealmDef.AllInOrder.LastOrDefault(r => r.order < soul.realm.order) ?? soul.realm;
            c.stage = 0;
            c.progress = 0f;
            c.techniques = soul.techniques;
            c.mainTechnique = soul.mainTechnique;
            // 已有過該境界的體悟：重返時感悟已得一部分，成功率亦略高。
            c.insight = c.realm.insightRequired * t.possessionInsight;
            Hediff aid = HediffMaker.MakeHediff(WD_DefOf.WD_PastLife, host);
            aid.Severity = t.possessionBreakthroughBonus;
            host.health.AddHediff(aid);
            c.Notify_TechniquesChanged();
            SpellUtility.SyncSpells(host, false);
            host.Notify_DisabledWorkTypesChanged();
            host.skills.Notify_SkillDisablesChanged();
            Find.LetterStack.ReceiveLetter("WD_LetterPossessedLabel".Translate(soul.name.ToStringShort),
                "WD_LetterPossessed".Translate(soul.name.ToStringShort, hostName, c.realm.label), LetterDefOf.PositiveEvent, host);
            Destroy();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref soul, "soul");
        }
    }

    /// <summary>攜殘魂至俘虜身旁，施法奪舍。</summary>
    public class JobDriver_PossessHost : JobDriver
    {
        private const int Duration = 1500;

        private Pawn Host => (Pawn)job.GetTarget(TargetIndex.B).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(TargetA, job, 1, 1, null, errorOnFailed) && pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnDespawnedOrNull(TargetIndex.B);
            this.FailOn(() => !RemnantSoul.CanHost(Host).Accepted);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            Toil rite = Toils_General.WaitWith(TargetIndex.B, Duration, true, true);
            yield return rite;
            yield return Toils_General.Do(() => ((RemnantSoul)job.GetTarget(TargetIndex.A).Thing).Possess(Host));
        }
    }
}
