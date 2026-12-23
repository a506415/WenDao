using RimWorld;
using UnityEngine;
using Verse;

namespace WenDao
{
    /// <summary>心魔：心情好時消退、差時滋長；太重時可能走火入魔。</summary>
    public class Hediff_InnerDemon : HediffWithComps
    {
        private const int Interval = 2500;

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (!pawn.IsHashIntervalTick(Interval, delta))
                return;
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            float mood = pawn.needs?.mood?.CurLevel ?? 0.5f;
            Severity += t.innerDemonPerDayByMood.Evaluate(mood) * Interval / GenDate.TicksPerDay;
            if (Severity >= t.innerDemonOutbreak && pawn.Spawned && !BreakthroughUtility.IsBusyBreakingThrough(pawn)
                && Rand.MTBEventOccurs(t.innerDemonMtbDays, GenDate.TicksPerDay, Interval) && InnerDemonUtility.StartQiDeviation(pawn, "WD_DeviationInnerDemon".Translate()))
                Severity -= t.innerDemonOutbreakRelief;
        }

        public override bool ShouldRemove => Severity <= 0f;
    }

    public static class InnerDemonUtility
    {
        public static float Of(Pawn pawn) => pawn?.health.hediffSet.GetFirstHediffOfDef(WD_DefOf.WD_InnerDemon)?.Severity ?? 0f;

        public static void Add(Pawn pawn, float amount)
        {
            if (pawn != null && !pawn.Dead && amount > 0f && pawn.GetCultivation() != null)
                HealthUtility.AdjustSeverity(pawn, WD_DefOf.WD_InnerDemon, amount);
        }

        /// <summary>對突破率的扣減；護法在旁可壓制一半。</summary>
        public static float BreakthroughPenalty(Pawn pawn, float guardedFraction) =>
            Of(pawn) * WenDaoTuningDef.Get.innerDemonChancePenalty * (1f - 0.5f * Mathf.Clamp01(guardedFraction));

        /// <summary>走火入魔：發狂並受反噬內傷。</summary>
        public static bool StartQiDeviation(Pawn pawn, string reason)
        {
            if (pawn.Dead || pawn.Downed || !pawn.mindState.mentalStateHandler.TryStartMentalState(WD_DefOf.WD_QiDeviation, reason, forced: true, forceWake: true))
                return false;
            HealthUtility.AdjustSeverity(pawn, WD_DefOf.WD_QiBacklash, WenDaoTuningDef.Get.deviationBacklash);
            return true;
        }
    }
}
