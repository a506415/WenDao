using System.Collections.Generic;
using System.Linq;
using Verse;

namespace WenDao
{
    /// <summary>全 mod 數值總表，唯一實例 WD_Tuning。</summary>
    public class WenDaoTuningDef : Def
    {
        public float baseGainPerHour = 1f;
        public float groundEfficiency = 0.6f;
        public int sessionTicks = 5000;
        public float cushionStoneFactor = 1.5f;
        public float cushionStonesPerHour = 0.5f;

        public FloatRange mapBaseQi = new FloatRange(0.7f, 1.3f);
        public float qiNoiseAmplitude = 0.35f;
        public float qiNoiseFrequency = 0.04f;
        public float minQi = 0.05f;
        public float qiDrainPerHour = 0.01f;
        public float qiDrainRadius = 2.9f;
        public float qiRegenFractionPerHour = 0.1f;

        public float zhenyuanRegenPerDay = 1f;
        public float zhenyuanCultivatingFactor = 3f;

        public float forcedChanceMin = 0.3f;
        public float forcedLifespanCapFraction = 0.1f;
        public float guardBonus = 0.15f;
        public float guardRadius = 3.9f;
        public FloatRange breakthroughChanceRange = new FloatRange(0.02f, 0.95f);

        public int tribulationWarningTicks = 2500;
        public int tribulationIntervalTicks = 600;
        public float tribulationSplashRadius = 2.9f;

        public float lifespanWarningYears = 15f;

        // ---- 功法 ----
        public float noTechniqueSpeed = 0.6f;
        public int maxSecondaryTechniques = 2;
        public float secondaryBodyFactor = 0.25f;
        public float affinityMatch = 0.3f;
        public float affinityConflict = 0.2f;
        public float mainBreakthroughBonus = 0.15f;
        public float secondaryBreakthroughBonus = 0.05f;
        public float switchProgressLoss = 0.5f;
        public int teachMinLayer = 2;
        public int teachTicksPerGrade = 10000;
        public SimpleCurve studySpeedBySkill;

        public float spellBaseZhenyuan = 20f;
        public float spellPowerPerLayer = 0.08f;
        public float spellElementBonus = 0.5f;
        public float bloodBurningSpellPower = 1.5f;
        public int autoDefendWindowTicks = 120;
        public int aiEngageWindowTicks = 600;
        public FloatRange aiApproachRange = new FloatRange(8f, 40f);
        public float aiHealBelow = 0.7f;
        public float aiDesperateBelow = 0.5f;
        /// <summary>高階修士的境界最多比殖民地最高境界多幾階。</summary>
        public int realmsAboveColony = 1;

        // ---- 罡氣、境界壓制 ----
        public float realmSuppression = 0.15f;
        public float guardEssencePerDamage = 1f;
        public float guardPiercingAP = 0.4f;
        public float guardPiercedFactor = 0.5f;

        // ---- 心魔、走火入魔 ----
        public float innerDemonChancePenalty = 0.25f;
        public SimpleCurve innerDemonPerDayByMood;
        public float innerDemonOutbreak = 0.6f;
        public float innerDemonMtbDays = 8f;
        public float innerDemonOutbreakRelief = 0.2f;
        public float forcedInnerDemon = 0.1f;
        public float deviationBacklash = 0.3f;
        /// <summary>主修與靈根相剋時，打坐走火入魔的平均間隔（天）。</summary>
        public float conflictDeviationMtbDays = 20f;

        // ---- 奪舍 ----
        public int possessionHostTraitMaxGap = 2;
        public float possessionInsight = 0.3f;
        public float possessionBreakthroughBonus = 0.15f;

        // ---- 師徒與道侶 ----
        public float lectureRadius = 9f;
        public float lectureBase = 0.2f;
        public float lecturePerRealm = 0.1f;
        public float lecturePerSocial = 0.01f;
        public float dualBonus = 0.25f;
        public float dualHarmonyBonus = 0.15f;
        public float daoHeartPenalty = 0.15f;

        // ---- 宗門求援 ----
        public int aidStones = 60;
        public int aidGoodwill = 12;
        public float aidInjuryPerLoss = 14f;

        // ---- 飛升 ----
        public float ascensionGraceDays = 30f;
        public float ascensionOverdueStrength = 1.3f;
        public int ascensionWaveTicks = 20000;
        public int ascensionStrikeInterval = 300;
        /// <summary>九重天劫每一重的落雷數；清單長度即重數。</summary>
        public List<int> ascensionStrikes = new List<int>();
        public FloatRange ascensionDamage = new FloatRange(6f, 8f);
        public float ascensionDamagePerWave = 1f;
        /// <summary>第幾重（1 起算）有天魔來襲，與其襲擊點數倍率。</summary>
        public List<CurvePoint> ascensionDemons = new List<CurvePoint>();
        /// <summary>第幾重（1 起算）有心魔幻境。</summary>
        public List<int> ascensionIllusions = new List<int>();
        public float ascensionIllusionDemon = 0.12f;
        public float abodeQiBonus = 0.25f;
        public float blessingProgress = 0.3f;

        // ---- 秘境 ----
        public float secretRealmDaysOpen = 15f;
        public float secretRealmExploreDays = 1.5f;
        public FloatRange secretRealmPoints = new FloatRange(250f, 2500f);
        public float secretRealmQi = 1.2f;

        // ---- 妖獸 ----
        public float beastGrowthPerDay = 0.01f;
        public float beastMinQi = 1f;
        public float beastPowerFactor = 1.8f;

        // ---- 法寶 ----
        public float artifactPowerExponent = 0.3f;
        public float lifeboundPower = 1.3f;
        public float lifeboundCostFactor = 0.5f;
        public float lifeboundLifespanCost = 5f;
        public float lifeboundLossBacklash = 0.4f;
        public float lifeboundLossDemon = 0.3f;
        public float forgingSkillPerRealm = 2f;

        // ---- 宗門事件 ----
        public int discipleMinGrade = 3;
        public int discipleStonesPerGrade = 15;
        public int discipleGoodwill = 25;
        public int refuseGoodwillLoss = 5;
        public int shelterGoodwill = 15;
        public float hunterPointsFactor = 0.9f;
        public IntRange hunterDelayTicks = new IntRange(5000, 12500);
        public float contestDays = 3f;
        public List<FloatRange> contestRivals = new List<FloatRange>();
        /// <summary>依勝場數（0 起）給的靈石。</summary>
        public List<int> contestStones = new List<int>();
        public int contestGoodwillPerWin = 5;

        public float alchemySkillPerRealm = 3f;
        public float arraySkillPerRealm = 3f;
        public SimpleCurve arrayStrengthBySkill;
        public SimpleCurve wardReductionBySkill;
        public float wardFuelPerStrike = 1f;
        public float furnaceExplosionRadius = 1.9f;
        public int furnaceExplosionDamage = 8;
        public float longevityRepeatFactor = 0.5f;
        public SimpleCurve elixirEffectByQuality;
        public SimpleCurve elixirToxicityByQuality;

        public static WenDaoTuningDef Get => WD_DefOf.WD_Tuning;
    }

    public class HediffSeverity
    {
        public HediffDef hediff;
        public float severity = 1f;
    }

    /// <summary>大境界。小階之間自動推進；大境界之間需要突破。</summary>
    public class CultivationRealmDef : Def
    {
        public int order;
        public float zhenyuanMax = 10f;
        // 整份清單翻譯（<li> 形式）需要 TranslationCanChangeCount 才會被套用。
        [MustTranslate, TranslationCanChangeCount]
        public List<string> stageLabels = new List<string>();
        public List<float> stageCosts = new List<float>();

        /// <summary>此境界的壽元上限（年）。</summary>
        public float lifespanYears = 100f;

        /// <summary>殖民者在此境界初階與圓滿時，額外計入襲擊點數；沒有功法者不計。</summary>
        public FloatRange raidPoints = FloatRange.Zero;

        /// <summary>壽元將盡前不得原版老化疾病。</summary>
        public bool delaysAgeing;

        // ---- 突破出此境界 ----
        public float insightRequired = 50f;
        public float seclusionDays = 1f;
        public float breakthroughChance = 0.5f;
        public FloatRange failureLifespanLoss = FloatRange.Zero;
        public List<HediffSeverity> failureHediffs = new List<HediffSeverity>();

        /// <summary>失敗時直接死亡的機率。</summary>
        public float failureDeathChance;
        /// <summary>失敗時走火入魔。</summary>
        public bool failureDeviation;
        /// <summary>失敗時跌落一個大境界的機率；未跌落則退到本境界初階。</summary>
        public float failureRealmDropChance;
        public bool failureResetsStage;
        public float failureInnerDemon;
        /// <summary>突破身死時元嬰出竅、留下殘魂的機率。</summary>
        public float remnantSoulChance;

        /// <summary>護體罡氣抵去的傷害比例；0 表示尚無罡氣。</summary>
        public float guardAbsorb;

        /// <summary>渡劫期：不再突破，而是引九重天劫飛升。</summary>
        public bool ascends;

        // ---- 突破進此境界 ----
        public int tribulationStrikes;
        public FloatRange tribulationDamage = FloatRange.Zero;

        public bool HasTribulation => tribulationStrikes > 0;

        public int SeclusionTicks => UnityEngine.Mathf.RoundToInt(seclusionDays * RimWorld.GenDate.TicksPerDay);

        public int StageCount => stageCosts.Count;

        public string StageLabel(int stage)
        {
            return stage >= 0 && stage < stageLabels.Count ? stageLabels[stage] : (stage + 1).ToString();
        }

        public static IEnumerable<CultivationRealmDef> AllInOrder =>
            DefDatabase<CultivationRealmDef>.AllDefs.OrderBy(r => r.order);

        public static CultivationRealmDef First => AllInOrder.First();

        public CultivationRealmDef Next => AllInOrder.FirstOrDefault(r => r.order > order);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors())
                yield return e;
            if (stageCosts.NullOrEmpty())
                yield return "no stageCosts";
            if (stageLabels.Count != stageCosts.Count)
                yield return "stageLabels count must match stageCosts count";
            if (stageCosts.Any(c => c <= 0f))
                yield return "stageCosts must be positive";
        }
    }
}
