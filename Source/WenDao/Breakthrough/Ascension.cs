using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace WenDao
{
    /// <summary>飛升者名錄的一筆，仙緣依此決定內容。</summary>
    public class AscensionRecord : IExposable
    {
        public string name;
        public int tick;
        public TechniqueDef technique;
        public List<SpiritElementDef> elements = new List<SpiritElementDef>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref name, "name");
            Scribe_Values.Look(ref tick, "tick");
            Scribe_Defs.Look(ref technique, "technique");
            Scribe_Collections.Look(ref elements, "elements", LookMode.Def);
        }
    }

    public static class AscensionUtility
    {
        public static GameCondition_NinefoldTribulation ActiveFor(Pawn pawn) => pawn.MapHeld?.gameConditionManager.ActiveConditions
            .OfType<GameCondition_NinefoldTribulation>().FirstOrDefault(c => c.target == pawn);

        public static bool CanStart(Pawn pawn) => pawn.Spawned && pawn.Map.IsPlayerHome && pawn.IsColonist && pawn.GetCultivation()?.realm.ascends == true
                                                  && !pawn.Map.gameConditionManager.ConditionIsActive(WD_DefOf.WD_NinefoldTribulation);

        public static void Start(Pawn pawn, bool overdue)
        {
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            var cond = (GameCondition_NinefoldTribulation)GameConditionMaker.MakeConditionPermanent(WD_DefOf.WD_NinefoldTribulation);
            cond.target = pawn;
            cond.targetRealm = pawn.GetCultivation().realm;
            cond.strength = overdue ? t.ascensionOverdueStrength : 1f;
            pawn.Map.gameConditionManager.RegisterCondition(cond);
            Find.LetterStack.ReceiveLetter("WD_LetterNinefoldLabel".Translate(pawn.LabelShort),
                (overdue ? "WD_LetterNinefoldOverdue" : "WD_LetterNinefold").Translate(pawn.LabelShort, t.ascensionStrikes.Count,
                    (t.ascensionWaveTicks / (float)GenDate.TicksPerHour).ToString("0.#")), LetterDefOf.ThreatBig, pawn);
        }

        public static IEnumerable<Gizmo> Gizmos(Hediff_Cultivation c)
        {
            if (!c.realm.ascends || ActiveFor(c.pawn) != null)
                yield break;
            var command = new Command_Action
            {
                defaultLabel = "WD_InvokeTribulation".Translate(),
                defaultDesc = "WD_InvokeTribulationDesc".Translate(),
                icon = DefDatabase<AbilityDef>.GetNamed("WD_ThunderStrike").uiIcon,
                action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "WD_InvokeTribulationConfirm".Translate(c.pawn.LabelShort, WenDaoTuningDef.Get.ascensionStrikes.Count), () => Start(c.pawn, false), true))
            };
            if (!CanStart(c.pawn))
                command.Disable("WD_InvokeOnlyAtHome".Translate());
            yield return command;
        }

        public static void Ascend(Pawn pawn)
        {
            Map map = pawn.Map;
            IntVec3 cell = pawn.Position;
            Hediff_Cultivation c = pawn.GetCultivation();
            var record = new AscensionRecord
            {
                name = pawn.Name.ToStringShort,
                tick = Find.TickManager.TicksGame,
                technique = c.mainTechnique,
                elements = pawn.GetSpiritRoot()?.elements.ToList() ?? new List<SpiritElementDef>()
            };
            GameComponent_WenDao.Instance.ascended.Add(record);

            pawn.equipment?.DropAllEquipment(cell, false);
            pawn.inventory?.DropAllNearPawn(cell);
            List<Pawn> witnesses = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists.Where(p => p != pawn).ToList();
            foreach (Pawn p in witnesses.Where(p => BondUtility.MasterOf(p) == pawn))
                p.needs?.mood?.thoughts?.memories?.TryGainMemory(WD_DefOf.WD_MasterAscended);
            pawn.DeSpawn();
            pawn.SetFaction(null);
            if (!Find.WorldPawns.Contains(pawn))
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
            foreach (Pawn p in witnesses)
                p.needs?.mood?.thoughts?.memories?.TryGainMemory(WD_DefOf.WD_WitnessedAscension);

            map.weatherManager.eventHandler.AddEvent(new WeatherEvent_TribulationBolt(map, cell));
            Thing abode = ThingMaker.MakeThing(WD_DefOf.WD_ImmortalAbode);
            abode.SetFactionDirect(Faction.OfPlayer);
            GenPlace.TryPlaceThing(abode, cell, map, ThingPlaceMode.Near);
            MapComponent_SpiritQi.For(map).ShiftAll(WenDaoTuningDef.Get.abodeQiBonus);
            if (record.technique != null)
            {
                Thing slip = ThingMaker.MakeThing(record.technique.Slip);
                slip.TryGetComp<CompTechniqueSlip>().everlasting = true;
                GenPlace.TryPlaceThing(slip, cell, map, ThingPlaceMode.Near);
            }
            Find.LetterStack.ReceiveLetter("WD_LetterAscendedLabel".Translate(record.name),
                "WD_LetterAscended".Translate(record.name, record.technique?.label ?? (string)"WD_TechniqueNone".Translate()), LetterDefOf.PositiveEvent, new TargetInfo(cell, map));
        }

        /// <summary>身死道消：不留屍身，只餘隨身之物與些許靈石。</summary>
        public static void Perish(Pawn pawn, Map map)
        {
            Map at = pawn.MapHeld;
            IntVec3 cell = pawn.PositionHeld;
            if (at != null)
            {
                pawn.equipment?.DropAllEquipment(cell, false);
                pawn.inventory?.DropAllNearPawn(cell);
                SectEventUtility.Place(SectEventUtility.Gifts(null, 40, false), cell, at);
            }
            if (!pawn.Dead)
                pawn.Kill(null, pawn.GetCultivation());
            pawn.Corpse?.Destroy();
            Find.LetterStack.ReceiveLetter("WD_LetterPerishedLabel".Translate(pawn.LabelShort), "WD_LetterPerished".Translate(pawn.LabelShort),
                LetterDefOf.Death, new TargetInfo(cell.IsValid && at != null ? cell : map.Center, map));
        }
    }

    /// <summary>
    /// 九重天劫：每重先落一陣雷，之後留一段喘息；其中數重伴隨域外天魔來襲或心魔幻境。
    /// 落雷期間修士原地硬撐，喘息時可自由行動、療傷。全部撐過即飛升，死亡或離開此地則身死道消。
    /// </summary>
    public class GameCondition_NinefoldTribulation : GameCondition_HeavenlyTribulation
    {
        public float strength = 1f;
        /// <summary>目前第幾重（0 起算）。</summary>
        public int wave;
        private bool waveStarted;

        private static WenDaoTuningDef T => WenDaoTuningDef.Get;

        public override bool Enduring => waveStarted && strikesDone < T.ascensionStrikes[wave];

        public override void Init()
        {
            base.Init();
            nextStrikeTick = Find.TickManager.TicksGame + T.tribulationWarningTicks;
        }

        public override void GameConditionTick()
        {
            if (finished)
                return;
            if (target == null || target.Dead || target.MapHeld != SingleMap)
            {
                if (target != null)
                    AscensionUtility.Perish(target, SingleMap);
                Finish();
                return;
            }
            if (Enduring && target.Spawned && target.IsHashIntervalTick(30))
                KeepEnduring();
            if (Find.TickManager.TicksGame < nextStrikeTick || !target.Spawned)
                return;
            if (!waveStarted)
                BeginWave();

            float extra = T.ascensionDamagePerWave * wave;
            Strike(new FloatRange(T.ascensionDamage.min + extra, T.ascensionDamage.max + extra) * strength);
            strikesDone++;
            nextStrikeTick += T.ascensionStrikeInterval;
            if (target.Dead || strikesDone < T.ascensionStrikes[wave])
                return;
            if (wave >= T.ascensionStrikes.Count - 1)
            {
                Pawn pawn = target;
                Finish();
                AscensionUtility.Ascend(pawn);
                return;
            }
            nextStrikeTick += T.ascensionWaveTicks - T.ascensionStrikes[wave] * T.ascensionStrikeInterval;
            wave++;
            strikesDone = 0;
            waveStarted = false;
        }

        private void BeginWave()
        {
            waveStarted = true;
            var text = new StringBuilder("WD_NinefoldWave".Translate(wave + 1, T.ascensionStrikes.Count));
            foreach (CurvePoint p in T.ascensionDemons.Where(p => Mathf.RoundToInt(p.x) == wave + 1))
            {
                float points = StorytellerUtility.DefaultThreatPointsNow(SingleMap) * p.y * strength;
                if (OuterDemonUtility.TryAssault(SingleMap, points))
                    text.Append(" ").Append("WD_NinefoldDemons".Translate());
            }
            if (T.ascensionIllusions.Contains(wave + 1))
            {
                text.Append(" ").Append("WD_NinefoldIllusion".Translate());
                foreach (Pawn p in SingleMap.mapPawns.FreeColonistsSpawned.ToList())
                {
                    if (p.GetCultivation() != null)
                        InnerDemonUtility.Add(p, T.ascensionIllusionDemon * (p == target ? 1.5f : 1f));
                    else
                        p.needs?.mood?.thoughts?.memories?.TryGainMemory(WD_DefOf.WD_Illusion);
                }
            }
            Messages.Message(text.ToString(), target, MessageTypeDefOf.ThreatBig);
        }

        public override string Description
        {
            get
            {
                string s = def.description + "\n\n" + "WD_NinefoldProgress".Translate(wave + 1, T.ascensionStrikes.Count, strikesDone, T.ascensionStrikes[wave]);
                if (!Enduring)
                    s += "\n" + "WD_NinefoldNext".Translate(Mathf.Max(0, nextStrikeTick - Find.TickManager.TicksGame).ToStringTicksToPeriod());
                return s;
            }
        }

        public override float SkyTargetLerpFactor(Map map) => GameConditionUtility.LerpInOutValue(this, TransitionTicks, 0.6f);

        public override SkyTarget? SkyTarget(Map map) =>
            new SkyTarget(0.5f, new SkyColorSet(new Color(0.55f, 0.45f, 0.75f), Color.white, new Color(0.7f, 0.6f, 0.85f), 1f), 1f, 0f);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref strength, "strength", 1f);
            Scribe_Values.Look(ref wave, "wave");
            Scribe_Values.Look(ref waveStarted, "waveStarted");
        }
    }

    /// <summary>域外天魔：隱藏派系，從地圖邊緣殺向殖民地。</summary>
    public static class OuterDemonUtility
    {
        public static Faction Demons
        {
            get
            {
                Faction f = Find.FactionManager.FirstFactionOfDef(WD_DefOf.WD_Faction_Demons);
                if (f == null)
                {
                    // 舊存檔沒有這個派系
                    FactionGenerator.CreateFactionAndAddToManager(WD_DefOf.WD_Faction_Demons);
                    f = Find.FactionManager.FirstFactionOfDef(WD_DefOf.WD_Faction_Demons);
                }
                return f;
            }
        }

        public static bool TryAssault(Map map, float points)
        {
            if (!SectEventUtility.TryFindEntryCell(map, out IntVec3 entry))
                return false;
            int count = Mathf.Clamp(Mathf.RoundToInt(points / WD_DefOf.WD_OuterDemon.combatPower), 3, 60);
            var pawns = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(WD_DefOf.WD_OuterDemon, Demons);
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 8), map);
                pawns.Add(p);
            }
            LordMaker.MakeNewLord(Demons, new LordJob_AssaultColony(Demons, false, false, false, false, false), map, pawns);
            return true;
        }
    }

    /// <summary>仙府遺澤：極佳的打坐處，並刻有飛升者名錄。</summary>
    public class Building_ImmortalAbode : Building
    {
        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            foreach (AscensionRecord r in GameComponent_WenDao.Instance.ascended)
                sb.AppendInNewLine("WD_AscendedEntry".Translate(r.name, GenDate.DateFullStringAt(GenDate.TickGameToAbs(r.tick), Find.WorldGrid.LongLatOf(Map.Tile))));
            return sb.ToString();
        }
    }

    public class ElementTreasure
    {
        public SpiritElementDef element;
        public ThingDef thing;
        public int count = 1;
    }

    /// <summary>天降之物：清單由 ThingSetMakerDef 決定；仙緣另依飛升者的靈根屬性加贈，並指點一名後輩。</summary>
    public class TreasureExtension : DefModExtension
    {
        public ThingSetMakerDef treasure;
        public bool fromAscended;
        public List<ElementTreasure> byElement = new List<ElementTreasure>();
    }

    public class IncidentWorker_Treasure : IncidentWorker
    {
        private TreasureExtension Ext => def.GetModExtension<TreasureExtension>();

        protected override bool CanFireNowSub(IncidentParms parms) =>
            base.CanFireNowSub(parms) && (!Ext.fromAscended || GameComponent_WenDao.Instance.ascended.Count > 0);

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var map = (Map)parms.target;
            IntVec3 cell = DropCellFinder.TradeDropSpot(map);
            List<Thing> things = Ext.treasure.root.Generate();
            string who = "", guided = "";
            if (Ext.fromAscended)
            {
                AscensionRecord record = GameComponent_WenDao.Instance.ascended.RandomElement();
                who = record.name;
                if (Ext.byElement.Where(e => record.elements.Contains(e.element)).TryRandomElement(out ElementTreasure extra))
                {
                    Thing t = ThingMaker.MakeThing(extra.thing);
                    t.stackCount = Mathf.Min(extra.count, extra.thing.stackLimit);
                    t.TryGetComp<CompQuality>()?.SetQuality(QualityUtility.GenerateQualityReward(), ArtGenerationContext.Outsider);
                    things.Add(t);
                }
                if (map.mapPawns.FreeColonistsSpawned.Where(p => p.GetCultivation() != null).TryRandomElement(out Pawn junior))
                {
                    Hediff_Cultivation c = junior.GetCultivation();
                    c.AddCultivation((c.AtBottleneck ? c.realm.insightRequired : c.StageCost) * WenDaoTuningDef.Get.blessingProgress);
                    guided = "\n\n" + "WD_LetterBlessingGuided".Translate(junior.LabelShort);
                }
            }
            string list = things.Select(t => t.LabelCap.ToString()).ToLineList("- ");
            map.weatherManager.eventHandler.AddEvent(new WeatherEvent_TribulationBolt(map, cell));
            SectEventUtility.Place(things, cell, map);
            Find.LetterStack.ReceiveLetter(def.letterLabel, def.letterText.Formatted(list, who) + guided, def.letterDef, new TargetInfo(cell, map));
            return true;
        }
    }
}
