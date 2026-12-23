using RimWorld;
using UnityEngine;
using Verse;

namespace WenDao
{
    /// <summary>掛在 GameConditionDef：靈氣潮汐期間，全圖靈氣目標值的倍率。</summary>
    public class QiTideExtension : DefModExtension
    {
        public float factor = 1f;
    }

    /// <summary>掛在 IncidentDef：靈脈變動的範圍與幅度。</summary>
    public class QiVeinExtension : DefModExtension
    {
        public float radius = 14f;
        public FloatRange change = FloatRange.Zero;
    }

    /// <summary>靈脈復甦或枯竭：永久改變一片地方的靈氣基準。</summary>
    public class IncidentWorker_QiVein : IncidentWorker
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var map = (Map)parms.target;
            QiVeinExtension ext = def.GetModExtension<QiVeinExtension>();
            IntVec3 cell = CellFinderLoose.RandomCellWith(c => c.Standable(map) && !c.Fogged(map) && c.DistanceToEdge(map) > ext.radius * 0.5f, map);
            MapComponent_SpiritQi.For(map).ShiftBase(cell, ext.radius, ext.change.RandomInRange);
            SendStandardLetter(def.letterLabel, def.letterText, def.letterDef, parms, new TargetInfo(cell, map));
            return true;
        }
    }
}
