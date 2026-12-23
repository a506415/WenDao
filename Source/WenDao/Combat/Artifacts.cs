using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace WenDao
{
    public class CompProperties_Artifact : CompProperties
    {
        /// <summary>每次出手消耗的真元。</summary>
        public float essencePerShot = 2f;

        public CompProperties_Artifact()
        {
            compClass = typeof(CompArtifact);
        }
    }

    /// <summary>法寶：以真元催動的武器。可由修士煉為本命法寶，威力更強、消耗減半，但被毀會反噬其主。</summary>
    public class CompArtifact : ThingComp
    {
        public Pawn owner;

        public CompProperties_Artifact Props => (CompProperties_Artifact)props;

        public float Cost(Pawn pawn) => Props.essencePerShot * (owner == pawn && pawn != null ? WenDaoTuningDef.Get.lifeboundCostFactor : 1f);

        public bool CanFire(Pawn pawn) => pawn != null && (owner == null || owner == pawn || owner.Dead)
                                          && (pawn.needs?.TryGetNeed(WD_DefOf.WD_Zhenyuan)?.CurLevel ?? 0f) >= Cost(pawn);

        public void Spend(Pawn pawn)
        {
            Need n = pawn?.needs?.TryGetNeed(WD_DefOf.WD_Zhenyuan);
            if (n != null)
                n.CurLevel -= Cost(pawn);
        }

        /// <summary>威力 =（真元上限 ÷ 基準）^ artifactPowerExponent × 本命加成；品質由原版武器數值另計。</summary>
        public float Power(Pawn pawn)
        {
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            Hediff_Cultivation c = pawn?.GetCultivation();
            float power = c == null ? 1f : Mathf.Pow(c.ZhenyuanMax / t.spellBaseZhenyuan, t.artifactPowerExponent);
            return owner != null && owner == pawn ? power * t.lifeboundPower : power;
        }

        public static CompArtifact LifeboundOf(Pawn pawn) => pawn?.equipment?.Primary?.TryGetComp<CompArtifact>() is CompArtifact c && c.owner == pawn ? c : null;

        public void Bind(Pawn pawn)
        {
            Hediff_Cultivation c = pawn.GetCultivation();
            if (c == null)
                return;
            c.lifeArtifact = parent;
            owner = pawn;
            Messages.Message("WD_ArtifactBound".Translate(pawn.LabelShort, parent.LabelNoCount), pawn, MessageTypeDefOf.PositiveEvent);
            c.LoseLifespan(WenDaoTuningDef.Get.lifeboundLifespanCost);
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            base.PostDestroy(mode, previousMap);
            if (owner == null || owner.Dead || owner.GetCultivation()?.lifeArtifact != parent)
                return;
            owner.GetCultivation().lifeArtifact = null;
            if (mode == DestroyMode.Vanish)
                return;
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            HealthUtility.AdjustSeverity(owner, WD_DefOf.WD_QiBacklash, t.lifeboundLossBacklash);
            InnerDemonUtility.Add(owner, t.lifeboundLossDemon);
            if (PawnUtility.ShouldSendNotificationAbout(owner))
                Find.LetterStack.ReceiveLetter("WD_LetterArtifactLostLabel".Translate(owner.LabelShort),
                    "WD_LetterArtifactLost".Translate(owner.LabelShort, parent.LabelNoCount), LetterDefOf.NegativeEvent, owner);
        }

        public override string CompInspectStringExtra() => owner == null ? null : (string)"WD_ArtifactOwner".Translate(owner.LabelShort);

        public override IEnumerable<StatDrawEntry> SpecialDisplayStats()
        {
            yield return new StatDrawEntry(StatCategoryDefOf.Weapon_Ranged, "WD_ArtifactCost".Translate(), Props.essencePerShot.ToString("0.#"), "WD_ArtifactCostDesc".Translate(), 5000);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref owner, "wdOwner", true);
        }

        /// <summary>手持法寶時，修士身上的「煉為本命」按鈕。</summary>
        public static IEnumerable<Gizmo> Gizmos(Hediff_Cultivation c)
        {
            CompArtifact held = c.pawn.equipment?.Primary?.TryGetComp<CompArtifact>();
            if (held == null || held.owner == c.pawn)
                yield break;
            float cost = WenDaoTuningDef.Get.lifeboundLifespanCost;
            var command = new Command_Action
            {
                defaultLabel = "WD_ArtifactBind".Translate(),
                defaultDesc = "WD_ArtifactBindDesc".Translate(cost.ToString("0.#"), WenDaoTuningDef.Get.lifeboundPower.ToStringPercent(), WenDaoTuningDef.Get.lifeboundCostFactor.ToStringPercent()),
                icon = held.parent.def.uiIcon,
                action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "WD_ArtifactBindConfirm".Translate(c.pawn.LabelShort, held.parent.LabelNoCount, cost.ToString("0.#"), c.LifespanRemainingYears.ToString("0.#")), () => held.Bind(c.pawn), true))
            };
            if (c.lifeArtifact != null && !c.lifeArtifact.Destroyed)
                command.Disable("WD_ArtifactAlreadyBound".Translate(c.lifeArtifact.LabelNoCount));
            else if (held.owner != null && !held.owner.Dead)
                command.Disable("WD_ArtifactOwner".Translate(held.owner.LabelShort));
            else if (c.LifespanRemainingYears <= cost)
                command.Disable("WD_NotEnoughLifespan".Translate(cost.ToString("0.#")));
            yield return command;
        }
    }

    /// <summary>法寶射擊：真元不足時無法使用，小人會自行改用其他攻擊方式。</summary>
    public class Verb_ShootArtifact : Verb_Shoot
    {
        private CompArtifact Artifact => EquipmentSource?.GetComp<CompArtifact>();

        public override bool Available() => base.Available() && Artifact?.CanFire(CasterPawn) == true;

        protected override bool TryCastShot()
        {
            CompArtifact artifact = Artifact;
            if (artifact == null || !artifact.CanFire(CasterPawn) || !base.TryCastShot())
                return false;
            artifact.Spend(CasterPawn);
            return true;
        }
    }

    /// <summary>
    /// 煉器：成品改以 手藝技能 + 境界加成 重擲品質（原版只看技能）。
    /// </summary>
    public class ArtifactWeapon : ThingWithComps
    {
        private Pawn maker;

        public override void Notify_RecipeProduced(Pawn pawn)
        {
            base.Notify_RecipeProduced(pawn);
            maker = pawn;
        }

        public override void PostQualitySet()
        {
            base.PostQualitySet();
            if (maker == null)
                return;
            Pawn pawn = maker;
            maker = null;
            int level = Mathf.Clamp(Mathf.RoundToInt((pawn.skills?.GetSkill(SkillDefOf.Crafting).Level ?? 0)
                + ((pawn.GetCultivation()?.realm?.order ?? 1) - 1) * WenDaoTuningDef.Get.forgingSkillPerRealm), 0, 20);
            GetComp<CompQuality>()?.SetQuality(QualityUtility.GenerateQualityCreatedByPawn(level, false), ArtGenerationContext.Colony);
        }
    }
}
