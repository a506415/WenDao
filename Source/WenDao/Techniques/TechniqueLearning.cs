using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace WenDao
{
    public class CompProperties_TechniqueSlip : CompProperties
    {
        public TechniqueDef technique;

        public CompProperties_TechniqueSlip()
        {
            compClass = typeof(CompTechniqueSlip);
        }
    }

    /// <summary>玉簡：研讀進度記在玉簡上，中斷後同一人可續讀，換人則重來；讀畢碎裂。</summary>
    public class CompTechniqueSlip : ThingComp
    {
        public Pawn reader;
        public float progress;
        /// <summary>飛升者所留，讀畢不碎。</summary>
        public bool everlasting;

        public override string TransformLabel(string label) => everlasting ? (string)"WD_EverlastingSlip".Translate(label) : label;

        public TechniqueDef Technique => ((CompProperties_TechniqueSlip)props).technique;

        public void Study(Pawn pawn, int ticks)
        {
            if (reader != pawn)
            {
                reader = pawn;
                progress = 0f;
            }
            float skill = pawn.skills?.GetSkill(SkillDefOf.Intellectual).Level ?? 0;
            progress += ticks / (Technique.studyDays * GenDate.TicksPerDay) * WenDaoTuningDef.Get.studySpeedBySkill.Evaluate(skill);
        }

        /// <summary>讀畢：一般玉簡碎裂，傳功玉簡等待下一位。</summary>
        public void Finish()
        {
            reader = null;
            progress = 0f;
            if (!everlasting)
                parent.Destroy();
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            string label = "WD_StudySlip".Translate(Technique.label);
            AcceptanceReport report = TechniqueUtility.CanLearn(selPawn, Technique);
            if (report.Accepted && !selPawn.CanReach(parent, PathEndMode.Touch, Danger.Deadly))
                report = "NoPath".Translate();
            if (report.Accepted && !selPawn.CanReserve(parent))
                report = "Reserved".Translate();
            if (!report.Accepted)
                yield return new FloatMenuOption(label + " (" + report.Reason + ")", null);
            else
                yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
                    selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(WD_DefOf.WD_StudySlip, parent), JobTag.Misc)), selPawn, parent);
        }

        public override string CompInspectStringExtra()
        {
            return reader == null ? null : (string)"WD_SlipProgress".Translate(reader.LabelShort, progress.ToStringPercent());
        }

        public override string GetDescriptionPart() => Technique.description + "\n\n" + Technique.Summary();

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref reader, "reader");
            Scribe_Values.Look(ref progress, "progress");
            Scribe_Values.Look(ref everlasting, "everlasting");
        }
    }

    /// <summary>研讀玉簡；餓了累了先離開，之後由 WorkGiver_ResumeStudy 接續。</summary>
    public class JobDriver_StudySlip : JobDriver
    {
        private const int Interval = 250;

        private CompTechniqueSlip Slip => job.GetTarget(TargetIndex.A).Thing.TryGetComp<CompTechniqueSlip>();

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.GetTarget(TargetIndex.A), job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => !TechniqueUtility.CanLearn(pawn, Slip.Technique).Accepted);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil study = ToilMaker.MakeToil("WD_StudySlip");
            study.initAction = () => pawn.pather.StopDead();
            study.tickAction = () =>
            {
                pawn.rotationTracker.FaceTarget(TargetA);
                if (!pawn.IsHashIntervalTick(Interval))
                    return;
                Slip.Study(pawn, Interval);
                pawn.skills?.Learn(SkillDefOf.Intellectual, 0.05f * Interval);
                if (Slip.progress >= 1f)
                {
                    TechniqueDef t = Slip.Technique;
                    Slip.Finish();
                    TechniqueUtility.Learn(pawn, t);
                    EndJobWith(JobCondition.Succeeded);
                }
                else if (GuardNeeds.MustLeave(pawn))
                    EndJobWith(JobCondition.Succeeded);
            };
            study.WithProgressBar(TargetIndex.A, () => Slip?.progress ?? 0f);
            study.defaultCompleteMode = ToilCompleteMode.Never;
            study.handlingFacing = true;
            yield return study;
        }
    }

    /// <summary>接續自己讀到一半的玉簡（屬「修煉」工作）。</summary>
    public class WorkGiver_ResumeStudy : WorkGiver_Scanner
    {
        private static List<ThingDef> slipDefs;

        private static List<ThingDef> SlipDefs =>
            slipDefs ?? (slipDefs = DefDatabase<TechniqueDef>.AllDefs.Select(t => t.Slip).ToList());

        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) =>
            SlipDefs.SelectMany(d => pawn.Map.listerThings.ThingsOfDef(d));

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            CompTechniqueSlip slip = t.TryGetComp<CompTechniqueSlip>();
            return slip != null && slip.reader == pawn && !t.IsForbidden(pawn) && !GuardNeeds.MustLeave(pawn)
                   && TechniqueUtility.CanLearn(pawn, slip.Technique).Accepted && pawn.CanReserve(t, 1, -1, null, forced);
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => JobMaker.MakeJob(WD_DefOf.WD_StudySlip, t);
    }

    /// <summary>口傳：師者與受教者相對而坐，一次講完；中斷則須重來。</summary>
    public class JobDriver_TeachTechnique : JobDriver
    {
        private Pawn Student => job.GetTarget(TargetIndex.A).Pawn;

        private TechniqueDef Technique => job.thingDefToCarry.GetCompProperties<CompProperties_TechniqueSlip>().technique;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.GetTarget(TargetIndex.A), job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnDowned(TargetIndex.A);
            this.FailOn(() => !TechniqueUtility.CanLearn(Student, Technique).Accepted || pawn.GetCultivation()?.Knows(Technique) == null);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Do(() =>
                Student.jobs.StartJob(JobMaker.MakeJob(WD_DefOf.WD_ListenTechnique, pawn), JobCondition.InterruptForced));

            Toil teach = Toils_General.Wait(TechniqueUtility.TeachTicks(pawn, Technique), TargetIndex.A);
            teach.WithProgressBarToilDelay(TargetIndex.A);
            teach.FailOn(() => Student.CurJobDef != WD_DefOf.WD_ListenTechnique);
            teach.socialMode = RandomSocialMode.Off;
            yield return teach;
            yield return Toils_General.Do(() =>
            {
                TechniqueUtility.Learn(Student, Technique);
                pawn.skills?.Learn(SkillDefOf.Social, 500f);
            });
        }
    }

    public class JobDriver_ListenTechnique : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            Toil listen = ToilMaker.MakeToil("WD_ListenTechnique");
            listen.initAction = () => pawn.pather.StopDead();
            listen.tickAction = () =>
            {
                Pawn teacher = TargetA.Pawn;
                pawn.rotationTracker.FaceTarget(teacher);
                if (teacher.CurJobDef != WD_DefOf.WD_TeachTechnique || teacher.CurJob.targetA.Thing != pawn)
                    EndJobWith(JobCondition.Succeeded);
            };
            listen.defaultCompleteMode = ToilCompleteMode.Never;
            listen.handlingFacing = true;
            listen.socialMode = RandomSocialMode.Off;
            yield return listen;
        }
    }
}