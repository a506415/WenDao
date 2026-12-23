using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace WenDao
{
    /// <summary>
    /// 把殖民地修士的境界計入襲擊點數，免得「財富低、戰力高」讓遊戲變簡單。
    /// 原版每名殖民者的點數只看財富、沒有可掛的欄位，因此只能 postfix；套用與原版相同的難度與適應係數。
    /// </summary>
    [HarmonyPatch(typeof(StorytellerUtility), nameof(StorytellerUtility.DefaultThreatPointsNow))]
    public static class Patch_RaidPoints
    {
        private const float VanillaMaxPoints = 10000f;

        public static void Postfix(IIncidentTarget target, ref float __result)
        {
            if (target is Map { IsPocketMap: true } map)
                target = map.PocketMapParent.sourceMap;
            float points = target.PlayerPawnsForStoryteller.Where(p => p.IsFreeColonist && !p.IsQuestLodger()).Sum(PointsFor);
            if (points <= 0f)
                return;
            Storyteller teller = Find.Storyteller;
            points *= Mathf.Lerp(1f, Find.StoryWatcher.watcherAdaptation.TotalThreatPointsFactor, teller.difficulty.adaptationEffectFactor)
                      * teller.difficulty.threatScale * teller.def.pointsFactorFromDaysPassed.Evaluate(GenDate.DaysPassedSinceSettle);
            __result = Mathf.Max(__result, Mathf.Min(__result + points, VanillaMaxPoints));
        }

        /// <summary>戰力來自功法，沒有功法的修士與凡人無異。</summary>
        public static float PointsFor(Pawn pawn)
        {
            Hediff_Cultivation c = pawn.GetCultivation();
            if (c == null || c.techniques.Count == 0)
                return 0f;
            float stage = c.realm.StageCount > 1 ? c.stage / (c.realm.StageCount - 1f) : 1f;
            return c.realm.raidPoints.LerpThroughRange(stage) * pawn.health.summaryHealth.SummaryHealthPercent;
        }
    }
}
