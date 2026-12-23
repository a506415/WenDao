using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace WenDao
{
    public class CompProperties_ProtectiveQi : CompProperties
    {
        public CompProperties_ProtectiveQi()
        {
            compClass = typeof(CompProtectiveQi);
        }
    }

    /// <summary>
    /// 護體罡氣：金丹以上以真元抵去部分傷害，對爆炸與穿甲攻擊較差，真元耗盡即失效。
    /// 境界壓制：修士之間依境界差增減傷害；凡人的槍砲不受影響。
    /// </summary>
    public class CompProtectiveQi : ThingComp
    {
        private bool enabled = true;

        private Pawn Pawn => (Pawn)parent;

        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PostPreApplyDamage(ref dinfo, out absorbed);
            if (absorbed || dinfo.Amount <= 0f || dinfo.Def == null || !dinfo.Def.ExternalViolenceFor(parent) || !dinfo.Def.harmsHealth)
                return;
            Hediff_Cultivation c = Pawn.GetCultivation();
            if (c?.realm == null)
                return;
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            float amount = dinfo.Amount;
            if (dinfo.Instigator is Pawn attacker && attacker != Pawn && attacker.GetCultivation() is Hediff_Cultivation a && a.realm != null)
                amount *= Mathf.Clamp(1f + t.realmSuppression * (a.realm.order - c.realm.order), 0.4f, 1.6f);
            amount -= Absorb(c, dinfo, amount, t);
            dinfo.SetAmount(amount);
            absorbed = amount <= 0.01f;
        }

        private float Absorb(Hediff_Cultivation c, DamageInfo dinfo, float amount, WenDaoTuningDef t)
        {
            Need essence = Pawn.needs?.TryGetNeed(WD_DefOf.WD_Zhenyuan);
            if (!enabled || c.realm.guardAbsorb <= 0f || essence == null || essence.CurLevel <= 0f)
                return 0f;
            float share = c.realm.guardAbsorb;
            if (dinfo.Def.isExplosive || dinfo.ArmorPenetrationInt >= t.guardPiercingAP)
                share *= t.guardPiercedFactor;
            float taken = Mathf.Min(amount * share, essence.CurLevel / t.guardEssencePerDamage);
            essence.CurLevel -= taken * t.guardEssencePerDamage;
            if (taken > 0.5f && Pawn.Spawned)
                FleckMaker.ThrowLightningGlow(Pawn.DrawPos, Pawn.Map, 0.8f);
            return taken;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (!Pawn.IsColonistPlayerControlled || !(Pawn.GetCultivation()?.realm?.guardAbsorb > 0f))
                yield break;
            float absorb = Pawn.GetCultivation().realm.guardAbsorb;
            yield return new Command_Toggle
            {
                defaultLabel = "WD_ProtectiveQi".Translate(),
                defaultDesc = "WD_ProtectiveQiDesc".Translate(absorb.ToStringPercent(), WenDaoTuningDef.Get.guardEssencePerDamage.ToString("0.##")),
                icon = DefDatabase<AbilityDef>.GetNamed("WD_GoldenShield").uiIcon,
                isActive = () => enabled,
                toggleAction = () => enabled = !enabled
            };
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref enabled, "wdProtectiveQi", true);
        }
    }
}
