using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace WenDao
{
    public static class TechniqueUtility
    {
        public static KnownTechnique MainTechnique(this Pawn pawn) => pawn.GetCultivation()?.Main;

        /// <summary>契合度：同屬性為正（靈根越雜越小），只有相剋為負，其餘為 0。</summary>
        public static float Affinity(Pawn pawn, TechniqueDef t)
        {
            Hediff_SpiritRoot root = pawn.GetSpiritRoot();
            if (root == null || root.elements.Count == 0 || t.elements.Count == 0)
                return 0f;
            WenDaoTuningDef tuning = WenDaoTuningDef.Get;
            if (root.elements.Any(e => t.elements.Contains(e)))
                return tuning.affinityMatch / root.elements.Count;
            return root.elements.Any(r => t.elements.Any(e => r.overcomes == e || e.overcomes == r)) ? -tuning.affinityConflict : 0f;
        }

        /// <summary>T：功法修煉倍率（含契合度），只看主修。</summary>
        public static float SpeedFactor(Pawn pawn)
        {
            KnownTechnique main = pawn.MainTechnique();
            if (main == null)
                return WenDaoTuningDef.Get.noTechniqueSpeed;
            return (main.def.speed + main.def.speedPerLayer * (main.layer - 1)) * (1f + Affinity(pawn, main.def));
        }

        /// <summary>突破成功率加成：主修隨火候增長，與靈根相剋則反成阻礙；輔修只有少許。</summary>
        public static float BreakthroughBonus(Hediff_Cultivation c)
        {
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            float sum = 0f;
            foreach (KnownTechnique k in c.techniques)
            {
                if (k != c.Main)
                    sum += t.secondaryBreakthroughBonus / t.maxSecondaryTechniques * k.Fraction;
                else
                    sum += Affinity(c.pawn, k.def) < 0f ? -t.mainBreakthroughBonus : t.mainBreakthroughBonus * k.Fraction;
            }
            return sum;
        }

        public static AcceptanceReport CanLearn(Pawn pawn, TechniqueDef t)
        {
            Hediff_SpiritRoot root = pawn.GetSpiritRoot();
            if (root == null || !root.revealed)
                return "WD_RootNotTested".Translate();
            if (!root.CanCultivate)
                return "WD_CannotCultivate".Translate();
            Hediff_Cultivation c = pawn.GetCultivation();
            if ((c?.realm ?? CultivationRealmDef.First).order < t.minRealm.order)
                return "WD_TechniqueMinRealm".Translate(t.minRealm.label);
            if (c == null)
                return true;
            if (c.Knows(t) != null)
                return "WD_TechniqueKnown".Translate();
            if (c.techniques.Count > WenDaoTuningDef.Get.maxSecondaryTechniques)
                return "WD_TechniqueFull".Translate();
            return true;
        }

        public static void Learn(Pawn pawn, TechniqueDef t)
        {
            Hediff_Cultivation c = CultivationUtility.GetOrStartCultivation(pawn);
            if (c == null || c.Knows(t) != null)
                return;
            c.techniques.Add(new KnownTechnique { def = t });
            if (c.Main == null)
                c.mainTechnique = t;
            c.Notify_TechniquesChanged();
            if (PawnUtility.ShouldSendNotificationAbout(pawn))
                Messages.Message("WD_TechniqueLearned".Translate(pawn.LabelShort, t.label), pawn, MessageTypeDefOf.PositiveEvent);
            SpellUtility.SyncSpells(pawn, true);
        }

        // ===== 口傳 =====

        public static int TeachTicks(Pawn teacher, TechniqueDef t)
        {
            float social = teacher.skills?.GetSkill(SkillDefOf.Social).Level ?? 0;
            return Mathf.RoundToInt(WenDaoTuningDef.Get.teachTicksPerGrade * t.grade / Mathf.Lerp(0.8f, 1.4f, social / 20f));
        }

        public static void TryStartTeaching(Pawn teacher, Pawn student, TechniqueDef t)
        {
            AcceptanceReport report = CanLearn(student, t);
            if (student == teacher)
                return;
            if (report.Accepted && (student.Downed || student.InMentalState || !teacher.CanReserveAndReach(student, PathEndMode.Touch, Danger.Deadly)))
                report = "NoPath".Translate();
            if (!report.Accepted)
            {
                Messages.Message("WD_CannotTeach".Translate(student.LabelShort, t.label, report.Reason), student, MessageTypeDefOf.RejectInput, false);
                return;
            }
            Job job = JobMaker.MakeJob(WD_DefOf.WD_TeachTechnique, student);
            job.thingDefToCarry = t.Slip; // Job 沒有可存任意 Def 的欄位，以對應的玉簡代表功法
            teacher.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        // ===== 選單 =====

        public static IEnumerable<Gizmo> Gizmos(Hediff_Cultivation c)
        {
            if (!c.pawn.IsColonistPlayerControlled)
                yield break;
            yield return new Command_Action
            {
                defaultLabel = "WD_Techniques".Translate(),
                defaultDesc = c.TechniquesDesc(),
                icon = WD_DefOf.WD_Slip_Breathing.uiIcon,
                defaultIconColor = WD_DefOf.WD_Slip_Breathing.uiIconColor,
                action = () => Find.WindowStack.Add(new FloatMenu(MenuOptions(c).ToList()))
            };
            foreach (Gizmo g in CompArtifact.Gizmos(c).Concat(AscensionUtility.Gizmos(c)))
                yield return g;
        }

        public static IEnumerable<FloatMenuOption> MenuOptions(Hediff_Cultivation c)
        {
            if (c.techniques.Count == 0)
                yield return new FloatMenuOption("WD_TechniqueNone".Translate(), null);
            foreach (KnownTechnique k in c.techniques)
            {
                TechniqueDef t = k.def;
                if (k == c.Main && k.Mastered && k.branch == null)
                {
                    foreach (TechniqueBranchDef b in DefDatabase<TechniqueBranchDef>.AllDefs.Where(b => b.body == t.body))
                        yield return new FloatMenuOption("WD_BranchChoose".Translate(b.label), () => Confirm(
                            "WD_BranchConfirm".Translate(c.pawn.LabelShort, t.label, b.label, b.Summary()), () => ChooseBranch(c, k, b)));
                }
                if (k != c.Main)
                    yield return new FloatMenuOption("WD_TechniqueSetMain".Translate(k.Label), () => Confirm(
                        "WD_TechniqueSetMainConfirm".Translate(c.pawn.LabelShort, t.label, WenDaoTuningDef.Get.switchProgressLoss.ToStringPercent()), () => c.SetMain(t)));
                if (k.layer < WenDaoTuningDef.Get.teachMinLayer)
                    yield return new FloatMenuOption("WD_TechniqueTeach".Translate(t.label) + " (" + "WD_TechniqueTeachLayer".Translate(WenDaoTuningDef.Get.teachMinLayer) + ")", null);
                else
                    yield return new FloatMenuOption("WD_TechniqueTeach".Translate(t.label), () => Find.Targeter.BeginTargeting(
                        new TargetingParameters { canTargetPawns = true, canTargetBuildings = false, validator = x => x.Thing is Pawn p && p != c.pawn && p.IsColonistPlayerControlled },
                        target => TryStartTeaching(c.pawn, target.Pawn, t)));
                yield return new FloatMenuOption("WD_TechniqueForget".Translate(t.label), () => Confirm(
                    "WD_TechniqueForgetConfirm".Translate(c.pawn.LabelShort, t.label), () => c.Forget(t)));
            }
        }

        public static void ChooseBranch(Hediff_Cultivation c, KnownTechnique k, TechniqueBranchDef branch)
        {
            if (!k.Mastered || k.branch != null)
                return;
            k.branch = branch;
            c.Notify_TechniquesChanged();
            Messages.Message("WD_BranchChosen".Translate(c.pawn.LabelShort, k.def.label, branch.label), c.pawn, MessageTypeDefOf.PositiveEvent);
        }

        private static void Confirm(string text, System.Action action) =>
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(text, action, true));
    }

    /// <summary>T：功法倍率。</summary>
    public class StatPart_Technique : StatPart
    {
        public override void TransformValue(StatRequest req, ref float val)
        {
            if (req.Thing is Pawn pawn)
                val *= TechniqueUtility.SpeedFactor(pawn);
        }

        public override string ExplanationPart(StatRequest req)
        {
            if (!(req.Thing is Pawn pawn))
                return null;
            return "WD_StatPartTechnique".Translate(pawn.MainTechnique()?.Label ?? (string)"WD_TechniqueNone".Translate(),
                TechniqueUtility.SpeedFactor(pawn).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Factor));
        }
    }
}