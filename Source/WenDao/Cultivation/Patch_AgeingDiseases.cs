using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace WenDao
{
    /// <summary>
    /// 築基以上的修士在壽元將盡前不得老化疾病。機率寫死在原版以種族壽命計算的方法裡，
    /// 沒有逐人調整的欄位，故過濾其結果。
    /// </summary>
    [HarmonyPatch(typeof(AgeInjuryUtility), nameof(AgeInjuryUtility.RandomHediffsToGainOnBirthday), typeof(Pawn), typeof(float))]
    public static class Patch_AgeingDiseases
    {
        public static void Postfix(Pawn pawn, ref IEnumerable<HediffGiver_Birthday> __result)
        {
            Hediff_Cultivation c = pawn.GetCultivation();
            if (c?.realm?.delaysAgeing == true && c.LifespanRemainingYears >= WenDaoTuningDef.Get.lifespanWarningYears)
                __result = Enumerable.Empty<HediffGiver_Birthday>();
        }
    }
}