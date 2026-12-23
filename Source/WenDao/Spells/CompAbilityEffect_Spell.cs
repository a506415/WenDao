using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace WenDao
{
    /// <summary>非玩家修士在戰鬥中何時施放。</summary>
    public enum SpellAIUse
    {
        Never,
        /// <summary>對敵人施放。</summary>
        Attack,
        /// <summary>剛受到攻擊時。</summary>
        WhenHurt,
        /// <summary>敵人尚有一段距離，用來接近。</summary>
        Approach,
        /// <summary>自己受傷時。</summary>
        Heal,
        /// <summary>傷重時的最後手段。</summary>
        Desperate
    }

    /// <summary>每個法術必備：真元消耗、折壽、屬性。由哪部功法傳授見 TechniqueDef.spells。</summary>
    public class CompProperties_Spell : CompProperties_AbilityEffect
    {
        /// <summary>消耗占真元上限的比例。</summary>
        public float zhenyuanFraction;
        public float lifespanCost;
        /// <summary>每次施放滋長的心魔。</summary>
        public float innerDemon;
        public List<SpiritElementDef> elements = new List<SpiritElementDef>();
        public bool autoCastDefensive;
        public SpellAIUse aiUse;

        public CompProperties_Spell()
        {
            compClass = typeof(CompAbilityEffect_Spell);
        }

        public override IEnumerable<string> ConfigErrors(AbilityDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef))
                yield return e;
            if (!DefDatabase<TechniqueDef>.AllDefs.Any(t => t.spells.Any(s => s.ability == parentDef)))
                yield return "no technique teaches this spell";
        }
    }

    public class CompAbilityEffect_Spell : CompAbilityEffect
    {
        public new CompProperties_Spell Props => (CompProperties_Spell)props;

        private Need Zhenyuan => parent.pawn.needs?.TryGetNeed(WD_DefOf.WD_Zhenyuan);

        private float Cost => SpellUtility.Cost(parent.pawn, Props);

        private bool EnoughZhenyuan => Cost <= 0f || (Zhenyuan?.CurLevel ?? 0f) >= Cost;

        private float LifespanLeft => parent.pawn.GetCultivation()?.LifespanRemainingYears ?? 0f;

        private bool EnoughLifespan => Props.lifespanCost <= 0f || LifespanLeft > Props.lifespanCost;

        public override bool CanCast => EnoughZhenyuan && EnoughLifespan;

        public override bool GizmoDisabled(out string reason)
        {
            if (!EnoughZhenyuan)
            {
                reason = "WD_NotEnoughZhenyuan".Translate(Cost.ToString("0.#"));
                return true;
            }
            if (!EnoughLifespan)
            {
                reason = "WD_NotEnoughLifespan".Translate(Props.lifespanCost.ToString("0.#"));
                return true;
            }
            return base.GizmoDisabled(out reason);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Need n = Zhenyuan;
            if (n != null)
                n.CurLevel -= Cost;
            InnerDemonUtility.Add(parent.pawn, Props.innerDemon);
            if (Props.lifespanCost > 0f)
                parent.pawn.GetCultivation()?.LoseLifespan(Props.lifespanCost);
        }

        public override Window ConfirmationDialog(LocalTargetInfo target, Action confirmAction)
        {
            if (Props.lifespanCost <= 0f)
                return null;
            return Dialog_MessageBox.CreateConfirmation("WD_ConfirmLifespanSpell".Translate(parent.pawn.LabelShort, parent.def.label,
                Props.lifespanCost.ToString("0.#"), LifespanLeft.ToString("0.#")), confirmAction, destructive: true);
        }

        public override string ExtraTooltipPart()
        {
            var lines = new List<string>();
            if (Cost > 0f)
                lines.Add("WD_SpellCost".Translate(Cost.ToString("0.#")));
            if (Props.lifespanCost > 0f)
                lines.Add("WD_SpellLifespanCost".Translate(Props.lifespanCost.ToString("0.#")));
            if (Props.elements.Count > 0)
                lines.Add("WD_SpellElements".Translate(string.Join("WD_ElementSeparator".Translate().Resolve(),
                    Props.elements.Select(e => e.label))));
            lines.Add("WD_SpellPower".Translate(SpellUtility.Power(parent.pawn, parent.def).ToStringPercent()));
            if (Props.autoCastDefensive)
                lines.Add("WD_SpellAutoCast".Translate());
            return string.Join("\n", lines);
        }
    }

    /// <summary>法術效果共用：取得威力。</summary>
    public abstract class CompAbilityEffect_SpellEffect : CompAbilityEffect
    {
        protected float Power => SpellUtility.Power(parent.pawn, parent.def);
    }

    // ---- 投射物 ----

    public class CompProperties_SpellProjectile : CompProperties_AbilityEffect
    {
        public ThingDef projectileDef;
        /// <summary>同時射出的數量；多出的分散射向目標附近的敵人。</summary>
        public int count = 1;
        public float spreadRadius = 4.9f;

        public CompProperties_SpellProjectile()
        {
            compClass = typeof(CompAbilityEffect_SpellProjectile);
        }
    }

    public class CompAbilityEffect_SpellProjectile : CompAbilityEffect_SpellEffect
    {
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn pawn = parent.pawn;
            var p = (CompProperties_SpellProjectile)props;
            var targets = new List<LocalTargetInfo> { target };
            if (p.count > 1)
                targets.AddRange(GenRadial.RadialDistinctThingsAround(target.Cell, pawn.Map, p.spreadRadius, true)
                    .Where(x => x != target.Thing && x is Pawn e && !e.Downed && e.HostileTo(pawn)).Select(x => (LocalTargetInfo)x));
            for (int i = 0; i < p.count; i++)
            {
                LocalTargetInfo at = targets[i % targets.Count];
                var projectile = (Projectile)GenSpawn.Spawn(p.projectileDef, pawn.Position, pawn.Map);
                if (projectile is ISpellProjectile spell)
                    spell.Power = Power;
                projectile.Launch(pawn, pawn.DrawPos, at, at, ProjectileHitFlags.IntendedTarget);
            }
        }
    }

    // ---- 落雷 ----

    public class CompProperties_SpellStrike : CompProperties_AbilityEffect
    {
        public DamageDef damageDef;
        public int damage = 20;
        public float radius = 1.9f;
        public float armorPenetration = 0.5f;

        public CompProperties_SpellStrike()
        {
            compClass = typeof(CompAbilityEffect_SpellStrike);
        }
    }

    /// <summary>引天雷劈向目標；有屋頂遮蔽處無法施放。</summary>
    public class CompAbilityEffect_SpellStrike : CompAbilityEffect_SpellEffect
    {
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (target.IsValid && parent.pawn.Map != null && target.Cell.InBounds(parent.pawn.Map) && target.Cell.Roofed(parent.pawn.Map))
            {
                if (throwMessages)
                    Messages.Message("WD_StrikeRoofed".Translate(), parent.pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            var p = (CompProperties_SpellStrike)props;
            Map map = parent.pawn.Map;
            map.weatherManager.eventHandler.AddEvent(new WeatherEvent_TribulationBolt(map, target.Cell));
            GenExplosion.DoExplosion(target.Cell, map, p.radius, p.damageDef, parent.pawn, damAmount: UnityEngine.Mathf.RoundToInt(p.damage * Power),
                armorPenetration: p.armorPenetration, doSoundEffects: false);
        }
    }

    // ---- 給自己上 hediff ----

    public class CompProperties_SpellSelfHediff : CompProperties_AbilityEffect
    {
        public HediffDef hediff;
        public int durationTicks = 1200;
        /// <summary>持續時間是否隨威力延長。</summary>
        public bool durationScales = true;

        public CompProperties_SpellSelfHediff()
        {
            compClass = typeof(CompAbilityEffect_SpellSelfHediff);
        }
    }

    public class CompAbilityEffect_SpellSelfHediff : CompAbilityEffect_SpellEffect
    {
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            var p = (CompProperties_SpellSelfHediff)props;
            Pawn pawn = parent.pawn;
            float power = p.durationScales ? Power : 1f;
            Hediff old = pawn.health.hediffSet.GetFirstHediffOfDef(p.hediff);
            if (old != null)
                pawn.health.RemoveHediff(old);
            Hediff h = HediffMaker.MakeHediff(p.hediff, pawn);
            HediffComp_Disappears d = h.TryGetComp<HediffComp_Disappears>();
            if (d != null)
                d.ticksToDisappear = UnityEngine.Mathf.RoundToInt(p.durationTicks * power);
            pawn.health.AddHediff(h);
            if (pawn.Spawned)
                FleckMaker.ThrowLightningGlow(pawn.DrawPos, pawn.Map, 1.5f);
        }
    }

    // ---- 治癒 ----

    public class CompProperties_SpellHeal : CompProperties_AbilityEffect
    {
        public float healAmount = 12f;

        public CompProperties_SpellHeal()
        {
            compClass = typeof(CompAbilityEffect_SpellHeal);
        }
    }

    public class CompAbilityEffect_SpellHeal : CompAbilityEffect_SpellEffect
    {
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn p = target.Pawn;
            if (p == null || !p.RaceProps.IsFlesh || !SpellUtility.Healable(p).Any())
            {
                if (throwMessages && p != null)
                    Messages.Message("WD_NothingToHeal".Translate(p.LabelShort), p, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            return base.Valid(target, throwMessages);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn p = target.Pawn;
            if (p == null)
                return;
            SpellUtility.HealInjuries(p, ((CompProperties_SpellHeal)props).healAmount * Power);
        }
    }

    // ---- 回滿真元 ----

    public class CompProperties_SpellRefillZhenyuan : CompProperties_AbilityEffect
    {
        public CompProperties_SpellRefillZhenyuan()
        {
            compClass = typeof(CompAbilityEffect_SpellRefillZhenyuan);
        }
    }

    public class CompAbilityEffect_SpellRefillZhenyuan : CompAbilityEffect_SpellEffect
    {
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Need n = parent.pawn.needs?.TryGetNeed(WD_DefOf.WD_Zhenyuan);
            if (n != null)
                n.CurLevel = n.MaxLevel;
        }
    }
}
