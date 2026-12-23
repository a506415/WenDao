using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace WenDao
{
    public static class SpellUtility
    {
        private static List<AbilityDef> allSpells;

        public static List<AbilityDef> AllSpells =>
            allSpells ?? (allSpells = DefDatabase<AbilityDef>.AllDefs.Where(d => d.SpellProps() != null).ToList());

        public static CompProperties_Spell SpellProps(this AbilityDef def)
        {
            return def.comps.OfType<CompProperties_Spell>().FirstOrDefault();
        }

        /// <summary>傳授此法術的已知功法中，層數最高的一部；未達領悟層數者不算。</summary>
        public static KnownTechnique TechniqueFor(Hediff_Cultivation c, AbilityDef spell)
        {
            return c.techniques.Where(k => k.def.spells.Any(s => s.ability == spell && k.layer >= s.layer))
                .OrderByDescending(k => k.layer).FirstOrDefault();
        }

        /// <summary>真元消耗 = 上限 × 固定比例 × 主修功法的消耗係數。</summary>
        public static float Cost(Pawn pawn, CompProperties_Spell props)
        {
            Hediff_Cultivation c = pawn.GetCultivation();
            return c == null ? 0f : c.ZhenyuanMax * props.zhenyuanFraction * (c.Main?.def.spellCostFactor ?? 1f);
        }

        /// <summary>依功法層數補上該會的法術；只增不減，舊存檔已學會的保留。</summary>
        public static void SyncSpells(Pawn pawn, bool sendMessage)
        {
            Hediff_Cultivation c = pawn.GetCultivation();
            if (c == null || pawn.abilities == null)
                return;
            foreach (AbilityDef def in AllSpells)
            {
                if (pawn.abilities.GetAbility(def) != null || TechniqueFor(c, def) == null)
                    continue;
                pawn.abilities.GainAbility(def);
                if (sendMessage && PawnUtility.ShouldSendNotificationAbout(pawn))
                    Messages.Message("WD_SpellLearned".Translate(pawn.LabelShort, def.label), pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>法術威力 = √(真元上限 ÷ 基準) × 功法層數 × 屬性相合 × 燃血。屬性越雜，相合加成越小。</summary>
        public static float Power(Pawn pawn, AbilityDef spell)
        {
            CompProperties_Spell props = spell.SpellProps();
            Hediff_Cultivation c = pawn.GetCultivation();
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            float power = c == null ? 1f : UnityEngine.Mathf.Sqrt(c.ZhenyuanMax / t.spellBaseZhenyuan);
            KnownTechnique k = c == null ? null : TechniqueFor(c, spell);
            if (k != null)
                power *= 1f + t.spellPowerPerLayer * (k.layer - 1);
            power *= c?.Main?.branch?.spellPower ?? 1f;
            Hediff_SpiritRoot root = pawn.GetSpiritRoot();
            if (root != null && root.elements.Any(e => props.elements.Contains(e)))
                power *= 1f + t.spellElementBonus / root.elements.Count;
            if (pawn.health.hediffSet.HasHediff(WD_DefOf.WD_BloodBurning))
                power *= t.bloodBurningSpellPower;
            return power;
        }

        public static IEnumerable<Hediff_Injury> Healable(Pawn p)
        {
            return p.health.hediffSet.hediffs.OfType<Hediff_Injury>().Where(i => !i.IsPermanent() && i.Severity > 0f);
        }

        /// <summary>癒合新傷，先治流血最兇的傷口。</summary>
        public static void HealInjuries(Pawn p, float total)
        {
            foreach (Hediff_Injury injury in Healable(p).OrderByDescending(i => i.BleedRate).ThenByDescending(i => i.Severity).ToList())
            {
                float amount = UnityEngine.Mathf.Min(total, injury.Severity);
                injury.Heal(amount);
                total -= amount;
                if (total <= 0f)
                    break;
            }
            if (p.Spawned)
                FleckMaker.ThrowMetaIcon(p.Position, p.Map, FleckDefOf.HealingCross);
        }

        /// <summary>非玩家修士在戰鬥中施法。每次最多一個，保命優先於進攻。</summary>
        public static void TryAIFight(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Faction == Faction.OfPlayer || pawn.IsPrisoner || pawn.Downed || !pawn.Awake() || pawn.abilities == null
                || pawn.stances.FullBodyBusy || pawn.CurJobDef == WD_DefOf.WD_CastSpell || pawn.carryTracker.CarriedThing != null)
                return;
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            Thing enemy = pawn.mindState.enemyTarget;
            if (enemy == null || !enemy.Spawned || enemy.Map != pawn.Map || !pawn.HostileTo(enemy) || (enemy as IAttackTarget)?.ThreatDisabled(pawn) == true
                || Find.TickManager.TicksGame - pawn.mindState.lastEngageTargetTick > t.aiEngageWindowTicks)
                return;
            float health = pawn.health.summaryHealth.SummaryHealthPercent;
            float distance = pawn.Position.DistanceTo(enemy.Position);
            Ability best = null;
            foreach (Ability a in pawn.abilities.abilities)
            {
                SpellAIUse use = a.def.SpellProps()?.aiUse ?? SpellAIUse.Never;
                bool wanted = use switch
                {
                    SpellAIUse.Attack => a.verb.CanHitTarget(enemy) && a.CanApplyOn((LocalTargetInfo)enemy) && a.EffectComps.All(e => e.Valid((LocalTargetInfo)enemy)) && !AlliesInBlast(pawn, a.def, enemy.Position),
                    SpellAIUse.WhenHurt => Find.TickManager.TicksGame - pawn.mindState.lastHarmTick <= t.autoDefendWindowTicks,
                    SpellAIUse.Approach => distance > t.aiApproachRange.min && distance < t.aiApproachRange.max,
                    SpellAIUse.Heal => health < t.aiHealBelow && Healable(pawn).Any(),
                    SpellAIUse.Desperate => health < t.aiDesperateBelow,
                    _ => false
                };
                if (wanted && a.CanCast && (best == null || use > best.def.SpellProps().aiUse))
                    best = a;
            }
            if (best == null)
                return;
            if (best.verb.verbProps.warmupTime <= 0f)
            {
                best.Activate(pawn, LocalTargetInfo.Invalid);
                return;
            }
            LocalTargetInfo target = best.def.SpellProps().aiUse == SpellAIUse.Attack ? enemy : pawn;
            pawn.jobs.StartJob(best.GetJob(target, target), JobCondition.InterruptForced);
        }

        /// <summary>爆炸範圍內有自己或同伴就不放。</summary>
        private static bool AlliesInBlast(Pawn pawn, AbilityDef def, IntVec3 center)
        {
            float radius = def.comps.OfType<CompProperties_SpellProjectile>().FirstOrDefault()?.projectileDef.projectile.explosionRadius
                           ?? def.comps.OfType<CompProperties_SpellStrike>().FirstOrDefault()?.radius ?? 0f;
            return radius > 0f && GenRadial.RadialDistinctThingsAround(center, pawn.Map, radius + 0.5f, true)
                .Any(x => x is Pawn p && (p == pawn || (p.Faction == pawn.Faction && !p.Downed)));
        }

        /// <summary>非徵召時只自動施放防禦法術：剛受到攻擊、真元足夠才用。</summary>
        public static void TryAutoDefend(Pawn pawn)
        {
            if (!pawn.Spawned || !pawn.IsColonistPlayerControlled || pawn.Drafted || pawn.Downed || !pawn.Awake()
                || pawn.abilities == null
                || Find.TickManager.TicksGame - pawn.mindState.lastHarmTick > WenDaoTuningDef.Get.autoDefendWindowTicks
                || BreakthroughUtility.IsBusyBreakingThrough(pawn))
                return;
            foreach (AbilityDef def in AllSpells)
            {
                CompProperties_Spell props = def.SpellProps();
                if (!props.autoCastDefensive)
                    continue;
                Ability ability = pawn.abilities.GetAbility(def);
                if (ability == null || !ability.CanCast || ability.GizmoDisabled(out _))
                    continue;
                ability.Activate(pawn, LocalTargetInfo.Invalid);
            }
        }
    }
}
