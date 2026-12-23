using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace WenDao
{
    /// <summary>時間表「修煉」時段：優先於工作，但餓了、累了、太久沒娛樂仍會先處理。</summary>
    public class JobGiver_ScheduledCultivation : ThinkNode_JobGiver
    {
        // 原版「任意」時段：工作 5.5、缺娛樂 6、睏倦 8。
        private const float Priority = 5.8f;

        public static bool Scheduled(Pawn pawn) =>
            pawn.IsColonist && !pawn.IsPrisonerOfColony
            && pawn.timetable?.GetAssignment(GenLocalDate.HourOfDay(pawn)) == WD_DefOf.WD_CultivationTime;

        public override float GetPriority(Pawn pawn) => Scheduled(pawn) ? Priority : 0f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!CultivationUtility.CanCultivateNow(pawn))
                return null;
            var study = (WorkGiver_ResumeStudy)WD_DefOf.WD_ResumeStudy.Worker;
            Thing slip = study.PotentialWorkThingsGlobal(pawn).FirstOrDefault(t => study.HasJobOnThing(pawn, t) && pawn.CanReach(t, study.PathEndMode, Danger.Some));
            if (slip != null)
                return study.JobOnThing(pawn, slip);
            var onCushion = (WorkGiver_CultivateOnCushion)WD_DefOf.WD_CultivateOnCushion.Worker;
            Thing cushion = GenClosest.ClosestThing_Global_Reachable(pawn.Position, pawn.Map,
                pawn.Map.listerThings.ThingsMatching(onCushion.PotentialWorkThingRequest), onCushion.PathEndMode, TraverseParms.For(pawn),
                9999f, t => onCushion.HasJobOnThing(pawn, t), t => onCushion.GetPriority(pawn, t));
            return cushion != null ? onCushion.JobOnThing(pawn, cushion) : WD_DefOf.WD_CultivateOnGround.Worker.NonScanJob(pawn);
        }
    }

    /// <summary>
    /// 原版多個 JobGiver 遇到不認識的時段會丟 NotImplementedException，沒有可擴充的接口；
    /// 對外一律回報「任意」，實際時段由 JobGiver_ScheduledCultivation 讀取。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_TimetableTracker), nameof(Pawn_TimetableTracker.CurrentAssignment), MethodType.Getter)]
    public static class Patch_Timetable_CurrentAssignment
    {
        public static void Postfix(ref TimeAssignmentDef __result)
        {
            if (__result == WD_DefOf.WD_CultivationTime)
                __result = TimeAssignmentDefOf.Anything;
        }
    }

    /// <summary>時段選擇器的按鈕在原版寫死，只能補畫一格。</summary>
    [HarmonyPatch(typeof(TimeAssignmentSelector), nameof(TimeAssignmentSelector.DrawTimeAssignmentSelectorGrid))]
    public static class Patch_TimeAssignmentSelector
    {
        private static readonly System.Action<Rect, TimeAssignmentDef> DrawCell =
            AccessTools.MethodDelegate<System.Action<Rect, TimeAssignmentDef>>(
                AccessTools.Method(typeof(TimeAssignmentSelector), "DrawTimeAssignmentSelectorFor"));

        public static void Postfix(Rect rect)
        {
            // 接在原版那一排之後；Royalty 會多佔一格。
            var cell = new Rect(rect.x, rect.y, rect.width / 2f, (rect.height - 2f) / 2f);
            cell.x += cell.width * (ModsConfig.RoyaltyActive ? 5 : 4);
            DrawCell(cell, WD_DefOf.WD_CultivationTime);
        }
    }
}