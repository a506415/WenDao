using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Verse;

namespace WenDao
{
    /// <summary>
    /// 非修士在工作分頁不能指派煉丹與煉器。原版只支援以 WorkTags 停用工作，
    /// 無法針對單一自訂 WorkType，故 postfix GetDisabledWorkTypes 與其原因。
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetDisabledWorkTypes))]
    public static class Patch_Pawn_GetDisabledWorkTypes
    {
        public static readonly WorkTypeDef[] CultivatorWork = { WD_DefOf.WD_Alchemy, WD_DefOf.WD_Forging };

        public static bool Forbidden(Pawn pawn) => pawn.RaceProps.Humanlike && pawn.GetCultivation() == null;

        // __result 是原版的快取清單；修為增減時由 Hediff_Cultivation 通知清快取。
        public static void Postfix(Pawn __instance, bool permanentOnly, List<WorkTypeDef> __result)
        {
            if (permanentOnly || Scribe.mode != LoadSaveMode.Inactive || !Forbidden(__instance))
                return;
            foreach (WorkTypeDef work in CultivatorWork)
            {
                if (!__result.Contains(work))
                    __result.Add(work);
            }
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetReasonsForDisabledWorkType))]
    public static class Patch_Pawn_GetReasonsForDisabledWorkType
    {
        public static void Postfix(Pawn __instance, WorkTypeDef workType, List<string> __result)
        {
            if (!Patch_Pawn_GetDisabledWorkTypes.CultivatorWork.Contains(workType) || !Patch_Pawn_GetDisabledWorkTypes.Forbidden(__instance))
                return;
            string reason = "WD_OnlyCultivators".Translate();
            if (!__result.Contains(reason))
                __result.Add(reason);
        }
    }
}
