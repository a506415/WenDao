using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace WenDao
{
    /// <summary>
    /// 修為：大境界、小階、本階修為、瓶頸時的感悟，以及壽元。
    /// 小階自動推進；最後一階修滿進入瓶頸，此後打坐改累積感悟，感悟圓滿即可閉關突破。
    /// 剩餘壽元 = 境界壽元上限 − 生理年齡 − 累計折壽；歸零即坐化。
    /// </summary>
    public class Hediff_Cultivation : Hediff
    {
        private const int LifespanCheckInterval = 2500;

        public CultivationRealmDef realm;
        public int stage;
        public float progress;
        public float insight;
        /// <summary>累計折壽（年）。</summary>
        public float lifespanLost;
        private bool lifespanWarned;
        /// <summary>已服延壽丹數，用於效果遞減。</summary>
        public int longevityTaken;

        // ===== 功法 =====

        public List<KnownTechnique> techniques = new List<KnownTechnique>();
        public TechniqueDef mainTechnique;
        private HediffStage techniqueStage;

        /// <summary>渡劫期修士引劫的期限；過期則天劫自行降臨。</summary>
        public int ascensionTick = -1;
        private bool ascensionWarned;

        /// <summary>本命法寶。</summary>
        public Thing lifeArtifact;

        public KnownTechnique Main => Knows(mainTechnique);

        public KnownTechnique Knows(TechniqueDef t) => t == null ? null : techniques.FirstOrDefault(k => k.def == t);

        public float ZhenyuanMax => realm.zhenyuanMax * (Main == null ? 1f : Mathf.Lerp(1f, Main.def.zhenyuanFactor, Main.Fraction)) * (Main?.branch?.zhenyuanFactor ?? 1f);

        /// <summary>以功法的體質加成組成的階段；輔修只取一部分。</summary>
        public override HediffStage CurStage => techniqueStage ?? (techniqueStage = BuildStage());

        private HediffStage BuildStage()
        {
            var factors = new Dictionary<StatDef, float>();
            float hunger = 1f;
            foreach (KnownTechnique k in techniques)
            {
                float weight = k.Fraction * (k == Main ? 1f : WenDaoTuningDef.Get.secondaryBodyFactor);
                hunger *= Mathf.Lerp(1f, k.def.hungerFactor, weight);
                foreach (StatModifier m in k.def.statFactors)
                    factors[m.stat] = factors.TryGetValue(m.stat, 1f) * Mathf.Lerp(1f, m.value, weight);
            }
            foreach (StatModifier m in Main?.branch?.statFactors ?? new List<StatModifier>())
                factors[m.stat] = factors.TryGetValue(m.stat, 1f) * m.value;
            return new HediffStage
            {
                enablesNeeds = def.stages[0].enablesNeeds,
                hungerRateFactor = hunger,
                statFactors = factors.Select(f => new StatModifier { stat = f.Key, value = f.Value }).ToList()
            };
        }

        public void Notify_TechniquesChanged()
        {
            techniqueStage = null;
            pawn.health.Notify_HediffChanged(this);
            Need zhenyuan = pawn.needs?.TryGetNeed(WD_DefOf.WD_Zhenyuan);
            if (zhenyuan != null)
                zhenyuan.CurLevel = Mathf.Min(zhenyuan.CurLevel, zhenyuan.MaxLevel);
        }

        /// <summary>主修功法隨打坐精進。</summary>
        public void AddTechniqueProgress(float amount)
        {
            KnownTechnique main = Main;
            if (main == null || main.Mastered || amount <= 0f)
                return;
            main.progress += amount;
            int old = main.layer;
            while (!main.Mastered && main.progress >= main.def.layerCosts[main.layer - 1])
            {
                main.progress -= main.def.layerCosts[main.layer - 1];
                main.layer++;
            }
            if (main.Mastered)
                main.progress = 0f;
            if (main.layer == old)
                return;
            Notify_TechniquesChanged();
            if (PawnUtility.ShouldSendNotificationAbout(pawn))
                Messages.Message("WD_TechniqueLayerUp".Translate(pawn.LabelShort, main.Label), pawn, MessageTypeDefOf.PositiveEvent);
            SpellUtility.SyncSpells(pawn, true);
        }

        /// <summary>轉修：損失本階部分修為。</summary>
        public void SetMain(TechniqueDef t)
        {
            if (t == mainTechnique || Knows(t) == null)
                return;
            if (Main != null)
                progress *= 1f - WenDaoTuningDef.Get.switchProgressLoss;
            mainTechnique = t;
            Notify_TechniquesChanged();
        }

        public void Forget(TechniqueDef t)
        {
            if (techniques.RemoveAll(k => k.def == t) == 0)
                return;
            if (mainTechnique == t)
                mainTechnique = techniques.FirstOrDefault()?.def;
            foreach (TechniqueSpell s in t.spells)
            {
                if (SpellUtility.TechniqueFor(this, s.ability) == null)
                    pawn.abilities?.RemoveAbility(s.ability);
            }
            Notify_TechniquesChanged();
        }

        public string TechniquesDesc()
        {
            if (techniques.Count == 0)
                return "WD_TechniqueNoneDesc".Translate(WenDaoTuningDef.Get.noTechniqueSpeed.ToString("0.0"));
            var sb = new StringBuilder();
            foreach (KnownTechnique k in techniques.OrderByDescending(k => k == Main))
            {
                sb.Append((k == Main ? "WD_TechniqueMain" : "WD_TechniqueSecondary").Translate(k.Label));
                if (k == Main && !k.Mastered)
                    sb.Append(" ").Append((k.progress / k.def.layerCosts[k.layer - 1]).ToStringPercent());
                float affinity = TechniqueUtility.Affinity(pawn, k.def);
                if (k == Main && affinity != 0f && pawn.GetSpiritRoot().revealed)
                    sb.Append("  ").Append("WD_TechniqueAffinity".Translate(affinity.ToStringPercentSigned()));
                sb.AppendLine();
            }
            sb.Append("WD_TechniqueBreakthrough".Translate(TechniqueUtility.BreakthroughBonus(this).ToStringPercentSigned()));
            return sb.ToString();
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            IEnumerable<Gizmo> basis = base.GetGizmos();
            return (basis ?? Enumerable.Empty<Gizmo>()).Concat(TechniqueUtility.Gizmos(this));
        }

        public float StageCost => realm.stageCosts[stage];

        public bool IsLastStage => stage >= realm.StageCount - 1;

        public bool AtBottleneck => IsLastStage && progress >= StageCost;

        /// <summary>瓶頸且有下一境界可突破。</summary>
        public bool CanAttemptBreakthrough => AtBottleneck && realm.Next != null;

        public bool InsightFull => insight >= realm.insightRequired;

        public float InsightPct => realm.insightRequired > 0f ? Mathf.Clamp01(insight / realm.insightRequired) : 1f;

        public float StageProgressPct => StageCost > 0f ? progress / StageCost : 0f;

        public string StageLabel => realm.StageLabel(stage);

        public float LifespanRemainingYears =>
            realm.lifespanYears - pawn.ageTracker.AgeBiologicalYearsFloat - lifespanLost;

        public override bool Visible => true;

        public override string LabelBase => realm != null ? realm.label : base.LabelBase;

        public override string LabelInBrackets
        {
            get
            {
                if (realm == null)
                    return null;
                if (!AtBottleneck)
                    return StageLabel + " " + StageProgressPct.ToStringPercent();
                if (CanAttemptBreakthrough)
                    return StageLabel + ", " + "WD_Bottleneck".Translate() + " " + "WD_Insight".Translate() + " " + InsightPct.ToStringPercent();
                return StageLabel + ", " + "WD_Bottleneck".Translate();
            }
        }

        public override string TipStringExtra
        {
            get
            {
                if (realm == null)
                    return base.TipStringExtra;
                var sb = new StringBuilder(base.TipStringExtra);
                sb.AppendLine("WD_CultivationProgress".Translate(progress.ToString("0.#"), StageCost.ToString("0.#")));
                if (CanAttemptBreakthrough)
                    sb.AppendLine("WD_InsightProgress".Translate(insight.ToString("0.#"), realm.insightRequired.ToString("0.#")));
                sb.AppendLine("WD_ZhenyuanCapacity".Translate(ZhenyuanMax.ToString("0")));
                sb.AppendLine(TechniquesDesc());
                sb.AppendLine("WD_LifespanRemaining".Translate(LifespanRemainingYears.ToString("0.#"), realm.lifespanYears.ToString("0"), lifespanLost.ToString("0.#")));
                if (realm.ascends && ascensionTick > 0)
                    sb.AppendLine("WD_AscensionDeadline".Translate(System.Math.Max(0, ascensionTick - Find.TickManager.TicksGame).ToStringTicksToPeriod()));
                else if (AtBottleneck)
                    sb.AppendLine((CanAttemptBreakthrough ? "WD_BottleneckDesc" : "WD_BottleneckNoNextRealm").Translate());
                return sb.ToString().TrimEndNewlines();
            }
        }

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            if (realm == null)
                realm = CultivationRealmDef.First;
            pawn.Notify_DisabledWorkTypesChanged(); // 成為修士後可煉丹
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            pawn.Notify_DisabledWorkTypesChanged();
        }

        private const int AutoDefendInterval = 30;
        private int ticksSinceLifespanCheck;

        // 1.6 的 hediff 以 TickInterval(delta) 批次推進。
        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (pawn.IsHashIntervalTick(AutoDefendInterval, delta))
            {
                SpellUtility.TryAutoDefend(pawn);
                SpellUtility.TryAIFight(pawn);
            }
            ticksSinceLifespanCheck += delta;
            if (ticksSinceLifespanCheck >= LifespanCheckInterval)
            {
                ticksSinceLifespanCheck = 0;
                CheckLifespan();
                CheckAscension();
            }
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            BondUtility.Notify_Died(pawn);
        }

        private void CheckAscension()
        {
            if (pawn.Dead || ascensionTick < 0 || !realm.ascends || !AscensionUtility.CanStart(pawn))
                return;
            int left = ascensionTick - Find.TickManager.TicksGame;
            if (left <= 0)
                AscensionUtility.Start(pawn, true);
            else if (!ascensionWarned && left < 5 * GenDate.TicksPerDay)
            {
                ascensionWarned = true;
                Find.LetterStack.ReceiveLetter("WD_LetterAscensionSoonLabel".Translate(pawn.LabelShort), "WD_LetterAscensionSoon".Translate(pawn.LabelShort, left.ToStringTicksToPeriod()), LetterDefOf.NegativeEvent, pawn);
            }
        }

        private void CheckLifespan()
        {
            if (realm == null || pawn.Dead)
                return;
            float remaining = LifespanRemainingYears;
            if (remaining <= 0f)
            {
                if (PawnUtility.ShouldSendNotificationAbout(pawn))
                {
                    Find.LetterStack.ReceiveLetter("WD_LetterLifespanEndedLabel".Translate(pawn.LabelShort),
                        "WD_LetterLifespanEnded".Translate(pawn.LabelShort, realm.label),
                        LetterDefOf.Death, pawn);
                }
                pawn.Kill(null, this);
                return;
            }
            if (!lifespanWarned && remaining < WenDaoTuningDef.Get.lifespanWarningYears)
            {
                lifespanWarned = true;
                if (PawnUtility.ShouldSendNotificationAbout(pawn))
                {
                    Find.LetterStack.ReceiveLetter("WD_LetterLifespanWarningLabel".Translate(pawn.LabelShort),
                        "WD_LetterLifespanWarning".Translate(pawn.LabelShort, remaining.ToString("0.#")),
                        LetterDefOf.NegativeEvent, pawn);
                }
            }
        }

        /// <summary>折壽（年）。可在突破失敗、強行突破、燃血秘術等處呼叫。</summary>
        public void LoseLifespan(float years)
        {
            if (years <= 0f)
                return;
            lifespanLost += years;
            CheckLifespan();
        }

        /// <summary>增壽（年）；累計折壽可為負。</summary>
        public void GainLifespan(float years)
        {
            lifespanLost -= years;
            if (LifespanRemainingYears >= WenDaoTuningDef.Get.lifespanWarningYears)
                lifespanWarned = false;
        }

        /// <summary>打坐所得：未到瓶頸加修為；瓶頸時加感悟。</summary>
        public void AddCultivation(float amount)
        {
            if (realm == null || amount <= 0f)
                return;
            if (AtBottleneck)
                AddInsight(amount);
            else
                AddProgress(amount);
        }

        /// <summary>加修為；跨過小階門檻就升階，最後一階封頂在瓶頸。</summary>
        public void AddProgress(float amount)
        {
            if (realm == null || amount <= 0f || AtBottleneck)
                return;
            progress += amount;
            while (progress >= StageCost && !IsLastStage)
            {
                progress -= StageCost;
                stage++;
                if (PawnUtility.ShouldSendNotificationAbout(pawn))
                {
                    Messages.Message("WD_StageAdvanced".Translate(pawn.LabelShort, realm.label, StageLabel),
                        pawn, MessageTypeDefOf.PositiveEvent);
                }
            }
            if (IsLastStage && progress >= StageCost)
            {
                progress = StageCost;
                if (PawnUtility.ShouldSendNotificationAbout(pawn))
                {
                    Messages.Message("WD_ReachedBottleneck".Translate(pawn.LabelShort, realm.label),
                        pawn, MessageTypeDefOf.NeutralEvent);
                }
            }
        }

        public void AddInsight(float amount)
        {
            if (!CanAttemptBreakthrough || InsightFull || amount <= 0f)
                return;
            insight = Mathf.Min(realm.insightRequired, insight + amount);
            if (InsightFull && PawnUtility.ShouldSendNotificationAbout(pawn))
            {
                Messages.Message("WD_InsightFull".Translate(pawn.LabelShort, realm.Next.label),
                    pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>進入下一個大境界的第一階（突破成功時呼叫）。</summary>
        public bool AdvanceRealm()
        {
            CultivationRealmDef next = realm?.Next;
            if (next == null)
                return false;
            realm = next;
            stage = 0;
            progress = 0f;
            insight = 0f;
            lifespanWarned = false;
            if (realm.ascends)
                ascensionTick = Find.TickManager.TicksGame + (int)(WenDaoTuningDef.Get.ascensionGraceDays * GenDate.TicksPerDay);
            Notify_TechniquesChanged();
            return true;
        }

        /// <summary>境界跌落：掉回上一大境界圓滿（須重新突破），或退到本境界初階。</summary>
        public void FallBack(bool wholeRealm)
        {
            CultivationRealmDef lower = CultivationRealmDef.AllInOrder.LastOrDefault(r => r.order < realm.order);
            if (wholeRealm && lower != null)
            {
                realm = lower;
                stage = realm.StageCount - 1;
                progress = StageCost;
            }
            else
            {
                stage = 0;
                progress = 0f;
            }
            insight = 0f;
            Notify_TechniquesChanged();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref realm, "realm");
            Scribe_Values.Look(ref stage, "stage");
            Scribe_Values.Look(ref progress, "progress");
            Scribe_Values.Look(ref insight, "insight");
            Scribe_Values.Look(ref lifespanLost, "lifespanLost");
            Scribe_Values.Look(ref lifespanWarned, "lifespanWarned");
            Scribe_Values.Look(ref longevityTaken, "longevityTaken");
            Scribe_Collections.Look(ref techniques, "techniques", LookMode.Deep);
            Scribe_Defs.Look(ref mainTechnique, "mainTechnique");
            Scribe_Values.Look(ref ascensionTick, "ascensionTick", -1);
            Scribe_Values.Look(ref ascensionWarned, "ascensionWarned");
            Scribe_References.Look(ref lifeArtifact, "lifeArtifact");
            // CurStage 在 PostLoadInit 之前就會被讀取；舊存檔沒有此節點，須立即補上。
            if (techniques == null)
                techniques = new List<KnownTechnique>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                techniques.RemoveAll(k => k?.def == null);
                techniqueStage = null;
                if (realm == null)
                    realm = CultivationRealmDef.First;
                stage = Mathf.Clamp(stage, 0, realm.StageCount - 1);
            }
        }
    }
}
