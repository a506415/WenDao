using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace WenDao
{
    public class CompProperties_Formation : CompProperties
    {
        public float radius = 5.9f;
        public int setupTicks = 2500;
    }

    /// <summary>陣法共用：由修士布陣後，以靈石供能運轉；斷能、關閉或搬移即失效。</summary>
    public abstract class CompFormation : ThingComp
    {
        /// <summary>布陣強度；0 為尚未布陣。</summary>
        private float strength;

        public CompProperties_Formation Props => (CompProperties_Formation)props;

        protected abstract SimpleCurve StrengthBySkill { get; }

        protected abstract string StrengthLabel(float value);

        public bool Active => parent.Spawned && strength > 0f
                              && parent.GetComp<CompRefuelable>()?.HasFuel != false
                              && parent.GetComp<CompFlickable>()?.SwitchIsOn != false;

        public float ActiveStrength => Active ? strength : 0f;

        /// <summary>布陣造詣 = (建造 + 智識) / 2 + 境界加成。</summary>
        public float StrengthFor(Pawn pawn)
        {
            float skill = pawn.skills == null ? 0f
                : (pawn.skills.GetSkill(SkillDefOf.Construction).Level + pawn.skills.GetSkill(SkillDefOf.Intellectual).Level) / 2f;
            skill += ((pawn.GetCultivation()?.realm?.order ?? 1) - 1) * WenDaoTuningDef.Get.arraySkillPerRealm;
            return StrengthBySkill.Evaluate(Mathf.Clamp(skill, 0f, 20f));
        }

        public void Setup(Pawn pawn)
        {
            strength = StrengthFor(pawn);
            Messages.Message("WD_ArraySetUp".Translate(pawn.LabelShort, StrengthLabel(strength)), parent, MessageTypeDefOf.PositiveEvent, false);
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            strength = 0f;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref strength, "strength");
        }

        public override string CompInspectStringExtra()
        {
            if (strength <= 0f)
                return "WD_ArrayNotSetUp".Translate();
            string s = StrengthLabel(strength);
            return Active ? s : s + " (" + "WD_ArrayInactive".Translate() + ")";
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            string label = strength > 0f ? "WD_ReSetupArray".Translate() : "WD_SetupArray".Translate();
            if (selPawn.GetCultivation() == null)
            {
                yield return new FloatMenuOption(label + " (" + "WD_OnlyCultivatorsArray".Translate() + ")", null);
                yield break;
            }
            label += " (" + StrengthLabel(StrengthFor(selPawn)) + ")";
            if (!selPawn.CanReach(parent, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + " (" + "NoPath".Translate() + ")", null);
                yield break;
            }
            if (!selPawn.CanReserve(parent))
            {
                yield return new FloatMenuOption(label + " (" + "Reserved".Translate() + ")", null);
                yield break;
            }
            yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(WD_DefOf.WD_SetupArray, parent), JobTag.Misc);
            }), selPawn, parent);
        }
    }

    /// <summary>聚靈陣：提高範圍內的靈氣基準。</summary>
    public class CompQiArray : CompFormation
    {
        protected override SimpleCurve StrengthBySkill => WenDaoTuningDef.Get.arrayStrengthBySkill;

        protected override string StrengthLabel(float value) => "WD_ArrayStrength".Translate(value.ToString("0.00"));

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            MapComponent_SpiritQi.For(parent.Map)?.RegisterArray(this);
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            MapComponent_SpiritQi.For(map)?.UnregisterArray(this);
            base.PostDeSpawn(map, mode);
        }
    }

    /// <summary>避雷陣：替範圍內的渡劫者卸去部分天雷，每擋一道耗靈石。</summary>
    public class CompLightningWard : CompFormation
    {
        protected override SimpleCurve StrengthBySkill => WenDaoTuningDef.Get.wardReductionBySkill;

        protected override string StrengthLabel(float value) => "WD_WardStrength".Translate(value.ToStringPercent());

        /// <summary>以涵蓋該格的最強避雷陣擋一道雷，回傳減傷比例。</summary>
        public static float Absorb(Map map, IntVec3 cell)
        {
            CompLightningWard best = null;
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
            {
                CompLightningWard ward = t.TryGetComp<CompLightningWard>();
                if (ward != null && ward.ActiveStrength > (best?.ActiveStrength ?? 0f) && cell.InHorDistOf(t.Position, ward.Props.radius))
                    best = ward;
            }
            if (best == null)
                return 0f;
            float reduction = best.ActiveStrength;
            best.parent.GetComp<CompRefuelable>()?.ConsumeFuel(WenDaoTuningDef.Get.wardFuelPerStrike);
            FleckMaker.ThrowLightningGlow(best.parent.DrawPos, map, 1.5f);
            return reduction;
        }
    }

    public class JobDriver_SetupArray : JobDriver
    {
        private CompFormation Formation => job.GetTarget(TargetIndex.A).Thing.TryGetComp<CompFormation>();

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(TargetIndex.A), job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil wait = Toils_General.Wait(Formation?.Props.setupTicks ?? 2500, TargetIndex.A);
            wait.WithProgressBarToilDelay(TargetIndex.A);
            wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            yield return wait;
            yield return Toils_General.Do(() => Formation?.Setup(pawn));
        }
    }
}