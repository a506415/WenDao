using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace WenDao
{
    public class TechniqueSpell
    {
        public AbilityDef ability;
        /// <summary>領悟所需層數（從 1 起算）。</summary>
        public int layer = 1;
    }

    /// <summary>功法。層數 = layerCosts.Count + 1；數值以滿層計，隨層數線性增長。</summary>
    public class TechniqueDef : Def
    {
        /// <summary>1 黃、2 玄、3 地、4 天。</summary>
        public int grade = 1;
        /// <summary>體修：靈根倍率取 1 與原值的平均。</summary>
        public bool body;
        public List<SpiritElementDef> elements = new List<SpiritElementDef>();
        public CultivationRealmDef minRealm;
        /// <summary>升到下一層所需的修煉所得。</summary>
        public List<float> layerCosts = new List<float>();
        public float studyDays = 1f;

        public float speed = 1f;
        public float speedPerLayer = 0.05f;
        public float zhenyuanFactor = 1f;
        public float spellCostFactor = 1f;
        public float hungerFactor = 1f;
        public List<StatModifier> statFactors = new List<StatModifier>();
        public List<TechniqueSpell> spells = new List<TechniqueSpell>();

        [Unsaved] private ThingDef slip;

        public int MaxLayer => layerCosts.Count + 1;

        /// <summary>記載此功法的玉簡。</summary>
        public ThingDef Slip => slip ?? (slip = DefDatabase<ThingDef>.AllDefs.First(d => d.GetCompProperties<CompProperties_TechniqueSlip>()?.technique == this));

        public string GradeLabel => ("WD_TechniqueGrade" + grade).Translate();

        public string ElementsLabel => elements.Count == 0 ? (string)"WD_TechniqueNoElement".Translate()
            : string.Join("WD_ElementSeparator".Translate().Resolve(), elements.Select(e => e.label));

        /// <summary>玉簡與選單共用的說明。</summary>
        public string Summary()
        {
            var lines = new List<string>
            {
                "WD_TechniqueKind".Translate(GradeLabel, (body ? "WD_TechniqueBody" : "WD_TechniqueSpell").Translate(), ElementsLabel, MaxLayer),
                "WD_TechniqueMinRealm".Translate(minRealm.label),
                "WD_TechniqueSpeed".Translate(speed.ToString("0.00"), (speed + speedPerLayer * (MaxLayer - 1)).ToString("0.00"))
            };
            if (zhenyuanFactor != 1f)
                lines.Add("WD_TechniqueFactor".Translate(WD_DefOf.WD_Zhenyuan.LabelCap, zhenyuanFactor.ToStringPercent()));
            if (spellCostFactor != 1f)
                lines.Add("WD_TechniqueFactor".Translate("WD_SpellCostLabel".Translate(), spellCostFactor.ToStringPercent()));
            if (hungerFactor != 1f)
                lines.Add("WD_TechniqueFactor".Translate("HungerRate".Translate(), hungerFactor.ToStringPercent()));
            foreach (StatModifier m in statFactors)
                lines.Add("WD_TechniqueFactor".Translate(m.stat.LabelCap, m.value.ToStringPercent()));
            foreach (TechniqueSpell s in spells)
                lines.Add("WD_TechniqueTeaches".Translate(s.layer, s.ability.label));
            return string.Join("\n", lines);
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
                yield return e;
            if (minRealm == null)
                yield return "no minRealm";
            if (MaxLayer < 3 || MaxLayer > 9)
                yield return "techniques must have 3 to 9 layers";
            if (spells.Any(s => s.layer < 1 || s.layer > MaxLayer))
                yield return "spell layer out of range";
            if (!DefDatabase<ThingDef>.AllDefs.Any(d => d.GetCompProperties<CompProperties_TechniqueSlip>()?.technique == this))
                yield return "no jade slip teaches this technique";
        }
    }

    /// <summary>悟道分支：主修功法修滿後二選一。</summary>
    public class TechniqueBranchDef : Def
    {
        /// <summary>體修或法修的分支。</summary>
        public bool body;
        public float spellPower = 1f;
        public float zhenyuanFactor = 1f;
        public List<StatModifier> statFactors = new List<StatModifier>();

        public string Summary()
        {
            var lines = new List<string> { description };
            if (spellPower != 1f)
                lines.Add("WD_BranchFactor".Translate("WD_SpellPowerLabel".Translate(), spellPower.ToStringPercent()));
            if (zhenyuanFactor != 1f)
                lines.Add("WD_BranchFactor".Translate(WD_DefOf.WD_Zhenyuan.LabelCap, zhenyuanFactor.ToStringPercent()));
            foreach (StatModifier m in statFactors)
                lines.Add("WD_BranchFactor".Translate(m.stat.LabelCap, m.value.ToStringPercent()));
            return string.Join("\n", lines);
        }
    }

    /// <summary>某人已掌握的一部功法。</summary>
    public class KnownTechnique : IExposable
    {
        public TechniqueDef def;
        public int layer = 1;
        public float progress;
        public TechniqueBranchDef branch;

        public bool Mastered => layer >= def.MaxLayer;

        /// <summary>火候：滿層為 1。</summary>
        public float Fraction => (float)layer / def.MaxLayer;

        public string Label => def.label + " " + "WD_TechniqueLayer".Translate(layer, def.MaxLayer) + (branch == null ? "" : " " + branch.label);

        public void ExposeData()
        {
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref layer, "layer", 1);
            Scribe_Values.Look(ref progress, "progress");
            Scribe_Defs.Look(ref branch, "branch");
        }
    }
}