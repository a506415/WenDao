using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace WenDao
{
    /// <summary>掛在 FactionDef：門中傳承的功法。</summary>
    public class SectExtension : DefModExtension
    {
        public List<TechniqueDef> techniques = new List<TechniqueDef>();
    }

    /// <summary>掛在 PawnKindDef：生成時即為修士。</summary>
    public class CultivatorKindExtension : DefModExtension
    {
        public CultivationRealmDef realm;
        /// <summary>小階（從 1 起算）。</summary>
        public IntRange stage = IntRange.One;
        public IntRange techniqueLayer = IntRange.One;
        /// <summary>隨身帶著所修功法玉簡的機率。</summary>
        public float slipChance;
        /// <summary>境界受殖民地最高境界限制（見 realmsAboveColony），以免開局就遇上金丹。</summary>
        public bool scalesWithColony;
    }

    public static class SectUtility
    {
        /// <summary>依小人類型與所屬宗門，給予靈根、境界與主修功法。</summary>
        public static void TryMakeCultivator(Pawn pawn, Faction faction)
        {
            CultivatorKindExtension ext = pawn?.kindDef?.GetModExtension<CultivatorKindExtension>();
            if (ext == null || !SpiritRootUtility.CanHaveSpiritRoot(pawn))
                return;
            // 生成器可能重用既有的世界小人，並可能換了職位：境界不低於新職位者保留原修為，否則重新安排。
            Hediff_Cultivation old = pawn.GetCultivation();
            CultivationRealmDef realm = RealmFor(ext);
            if (old == null || old.Main == null || old.realm.order < realm.order)
            {
                if (old != null)
                    pawn.health.RemoveHediff(old);
                InitCultivation(pawn, faction, ext, realm);
            }
            // 重用時原版會把需求重設為初始值，故一律補滿。
            Need zhenyuan = pawn.needs?.TryGetNeed(WD_DefOf.WD_Zhenyuan);
            if (zhenyuan != null)
                zhenyuan.CurLevel = zhenyuan.MaxLevel;
        }

        private static CultivationRealmDef RealmFor(CultivatorKindExtension ext)
        {
            if (!ext.scalesWithColony)
                return ext.realm;
            int colony = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.Select(p => p.GetCultivation()?.realm.order ?? 0).DefaultIfEmpty(0).Max();
            int cap = UnityEngine.Mathf.Max(2, colony + WenDaoTuningDef.Get.realmsAboveColony);
            return CultivationRealmDef.AllInOrder.Last(r => r.order <= UnityEngine.Mathf.Min(cap, ext.realm.order));
        }

        private static void InitCultivation(Pawn pawn, Faction faction, CultivatorKindExtension ext, CultivationRealmDef realm)
        {
            Hediff_SpiritRoot root = pawn.GetSpiritRoot();
            if (root == null || !root.CanCultivate || (realm.order > 1 && root.grade.breakthroughFactor < 1f))
            {
                if (root != null)
                    pawn.health.RemoveHediff(root);
                root = SpiritRootUtility.GiveSpiritRoot(pawn, DefDatabase<SpiritRootGradeDef>.AllDefs
                    .Where(g => g.canCultivate && (realm.order == 1 || g.breakthroughFactor >= 1f)).RandomElementByWeight(g => g.commonality));
            }
            root.revealed = true;

            Hediff_Cultivation c = CultivationUtility.GetOrStartCultivation(pawn);
            c.realm = realm;
            c.stage = UnityEngine.Mathf.Clamp(ext.stage.RandomInRange, 1, realm.StageCount) - 1;
            c.progress = Rand.Range(0f, c.StageCost * 0.9f);

            List<TechniqueDef> pool = faction?.def.GetModExtension<SectExtension>()?.techniques
                                      ?? DefDatabase<TechniqueDef>.AllDefs.Where(t => t.grade == 1).ToList();
            if (pool.Where(t => t.minRealm.order <= realm.order).TryRandomElementByWeight(t => t.grade, out TechniqueDef technique))
            {
                // 宗門按功法收徒：靈根必與所修功法同屬性。
                if (technique.elements.Count > 0 && !root.elements.Any(x => technique.elements.Contains(x)))
                    root.elements[0] = technique.elements[0];
                TechniqueUtility.Learn(pawn, technique);
                c.Main.layer = UnityEngine.Mathf.Clamp(ext.techniqueLayer.RandomInRange, 1, technique.MaxLayer);
                SpellUtility.SyncSpells(pawn, false);
                if (Rand.Chance(ext.slipChance))
                    pawn.inventory?.innerContainer.TryAdd(ThingMaker.MakeThing(technique.Slip));
            }
            c.Notify_TechniquesChanged();
        }

        /// <summary>替加入這些派系之前的存檔補上宗門。</summary>
        public static void AddMissingFactions()
        {
            var added = new List<string>();
            foreach (FactionDef def in DefDatabase<FactionDef>.AllDefs.Where(d => d.HasModExtension<SectExtension>()))
            {
                if (Find.FactionManager.FirstFactionOfDef(def) != null)
                    continue;
                FactionGenerator.CreateFactionAndAddToManager(def);
                added.Add(Find.FactionManager.FirstFactionOfDef(def).Name);
            }
            if (added.Count > 0)
                Find.LetterStack.ReceiveLetter("WD_LetterSectsLabel".Translate(), "WD_LetterSects".Translate(added.ToLineList("- ")), LetterDefOf.NeutralEvent);
        }
    }

    /// <summary>
    /// 宗門貨單：指定數種物品，丹藥帶品質。countRange 為 0 時只收購、不販售。
    /// </summary>
    public class StockGenerator_Sect : StockGenerator
    {
        public List<ThingDef> thingDefs = new List<ThingDef>();
        /// <summary>從清單中隨機選幾種。</summary>
        public IntRange kinds = new IntRange(99, 99);

        public override IEnumerable<Thing> GenerateThings(PlanetTile forTile, Faction faction = null)
        {
            foreach (ThingDef def in thingDefs.InRandomOrder().Take(kinds.RandomInRange))
            {
                int left = RandomCountOf(def);
                while (left > 0)
                {
                    Thing t = ThingMaker.MakeThing(def);
                    t.stackCount = UnityEngine.Mathf.Min(left, def.stackLimit);
                    left -= t.stackCount;
                    t.TryGetComp<CompQuality>()?.SetQuality(QualityUtility.GenerateQualityTraderItem(), ArtGenerationContext.Outsider);
                    yield return t;
                }
            }
        }

        public override bool HandlesThingDef(ThingDef thingDef) => thingDefs.Contains(thingDef);
    }
}