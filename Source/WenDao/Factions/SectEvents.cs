using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace WenDao
{
    public static class SectEventUtility
    {
        public static bool TryFindSect(out Faction sect) => Find.FactionManager.AllFactionsVisible
            .Where(f => f.def.HasModExtension<SectExtension>() && !f.def.permanentEnemy && !f.defeated && !f.HostileTo(Faction.OfPlayer)).TryRandomElement(out sect);

        /// <summary>行動自如、可以離開殖民地的自己人。</summary>
        public static IEnumerable<Pawn> Available(Map map) => map.mapPawns.FreeColonistsSpawned
            .Where(p => !p.IsQuestLodger() && !p.Downed && !p.InMentalState && !BreakthroughUtility.IsBusyBreakingThrough(p));

        public static bool TryFindEntryCell(Map map, out IntVec3 cell) =>
            CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && map.reachability.CanReachColony(c) && !c.Fogged(map), map, CellFinder.EdgeRoadChance_Neutral, out cell);

        /// <summary>宗門謝禮：靈石，以及可能的一部玉簡。</summary>
        public static List<Thing> Gifts(Faction sect, int stones, bool slip)
        {
            var gifts = new List<Thing>();
            for (int left = stones; left > 0;)
            {
                Thing t = ThingMaker.MakeThing(WD_DefOf.WD_SpiritStone);
                t.stackCount = Mathf.Min(left, t.def.stackLimit);
                left -= t.stackCount;
                gifts.Add(t);
            }
            if (slip)
                gifts.Add(ThingMaker.MakeThing(sect.def.GetModExtension<SectExtension>().techniques.Where(t => t.grade <= 2).RandomElement().Slip));
            return gifts;
        }

        public static void Place(IEnumerable<Thing> things, IntVec3 cell, Map map)
        {
            foreach (Thing t in things)
                GenPlace.TryPlaceThing(t, cell, map, ThingPlaceMode.Near);
        }
    }

    /// <summary>宗門來信的共用部分：未作決定就逾時視同拒絕。</summary>
    public abstract class ChoiceLetter_Sect : ChoiceLetter
    {
        public Map map;
        public Faction sect;
        private bool decided;

        public override bool CanDismissWithRightClick => false;

        protected DiaOption Decide(string label, System.Action action) => new DiaOption(label)
        {
            action = () =>
            {
                decided = true;
                action();
                Find.LetterStack.RemoveLetter(this);
            },
            resolveTree = true
        };

        protected abstract void Refuse();

        public override void Removed()
        {
            base.Removed();
            if (decided)
                return;
            decided = true;
            Refuse();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref map, "map");
            Scribe_References.Look(ref sect, "sect");
            Scribe_Values.Look(ref decided, "decided");
        }

        public static T Make<T>(LetterDef def, Map map, Faction sect, string label, string text, LookTargets look, int timeout) where T : ChoiceLetter_Sect
        {
            var letter = (T)LetterMaker.MakeLetter(label, text, def, look, sect);
            letter.title = label;
            letter.radioMode = true;
            letter.map = map;
            letter.sect = sect;
            letter.StartTimeout(timeout);
            return letter;
        }
    }

    // ===== 收徒 =====

    /// <summary>友好宗門看上殖民地中靈根最好的人。</summary>
    public class IncidentWorker_DiscipleRequest : IncidentWorker
    {
        private static bool TryFindCandidate(Map map, out Pawn pawn) => SectEventUtility.Available(map)
            .Where(p => p.GetSpiritRoot() is Hediff_SpiritRoot r && r.revealed && r.grade.order >= WenDaoTuningDef.Get.discipleMinGrade)
            .TryRandomElementByWeight(p => Mathf.Pow(p.GetSpiritRoot().grade.order, 3), out pawn);

        protected override bool CanFireNowSub(IncidentParms parms) =>
            base.CanFireNowSub(parms) && TryFindCandidate((Map)parms.target, out _) && SectEventUtility.TryFindSect(out _);

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var map = (Map)parms.target;
            if (!TryFindCandidate(map, out Pawn pawn) || !SectEventUtility.TryFindSect(out Faction sect))
                return false;
            int stones = WenDaoTuningDef.Get.discipleStonesPerGrade * pawn.GetSpiritRoot().grade.order;
            var letter = ChoiceLetter_Sect.Make<ChoiceLetter_DiscipleRequest>(def.letterDef, map, sect, "WD_LetterDiscipleLabel".Translate(pawn.LabelShort),
                "WD_LetterDisciple".Translate(sect.NameColored, pawn.LabelShort, pawn.GetSpiritRoot().grade.label, stones), pawn, GenDate.TicksPerDay);
            letter.pawn = pawn;
            letter.stones = stones;
            Find.LetterStack.ReceiveLetter(letter);
            return true;
        }
    }

    public class ChoiceLetter_DiscipleRequest : ChoiceLetter_Sect
    {
        public Pawn pawn;
        public int stones;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly)
                {
                    yield return Option_Close;
                    yield break;
                }
                DiaOption accept = Decide("WD_DiscipleAccept".Translate(pawn.LabelShort), Accept);
                if (pawn.Dead || !pawn.Spawned || pawn.Downed || pawn.Faction != Faction.OfPlayer || sect.HostileTo(Faction.OfPlayer))
                    accept.Disable("WD_NoLongerPossible".Translate());
                yield return accept;
                yield return Decide("RejectLetter".Translate(), Refuse);
                yield return Option_Postpone;
            }
        }

        private void Accept()
        {
            Map here = pawn.Map;
            SectEventUtility.Place(SectEventUtility.Gifts(sect, stones, true), pawn.Position, here);
            pawn.SetFaction(sect);
            LordMaker.MakeNewLord(sect, new LordJob_ExitMapBest(Verse.AI.LocomotionUrgency.Walk, canDig: true, canDefendSelf: true), here, new List<Pawn> { pawn });
            Faction.OfPlayer.TryAffectGoodwillWith(sect, WenDaoTuningDef.Get.discipleGoodwill);
        }

        protected override void Refuse()
        {
            if (sect != null && !sect.HostileTo(Faction.OfPlayer))
                Faction.OfPlayer.TryAffectGoodwillWith(sect, -WenDaoTuningDef.Get.refuseGoodwillLoss, canSendHostilityLetter: false);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref stones, "stones");
        }
    }

    // ===== 魔修追殺逃難弟子 =====

    public class IncidentWorker_FleeingDisciple : IncidentWorker
    {
        private static Faction Hunters => Find.FactionManager.AllFactionsVisible
            .FirstOrDefault(f => f.def.HasModExtension<SectExtension>() && f.def.permanentEnemy && !f.defeated && f.HostileTo(Faction.OfPlayer));

        protected override bool CanFireNowSub(IncidentParms parms) =>
            base.CanFireNowSub(parms) && Hunters != null && SectEventUtility.TryFindSect(out _) && SectEventUtility.TryFindEntryCell((Map)parms.target, out _);

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var map = (Map)parms.target;
            Faction hunters = Hunters;
            if (hunters == null || !SectEventUtility.TryFindSect(out Faction sect))
                return false;
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(def.pawnKind, sect, PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true));
            Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
            float points = Mathf.Max(StorytellerUtility.DefaultThreatPointsNow(map) * WenDaoTuningDef.Get.hunterPointsFactor, hunters.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat));
            Hediff_Cultivation c = pawn.GetCultivation();
            var letter = ChoiceLetter_Sect.Make<ChoiceLetter_FleeingDisciple>(def.letterDef, map, sect, "WD_LetterFleeingLabel".Translate(pawn.LabelShort),
                "WD_LetterFleeing".Translate(pawn.LabelShort, sect.NameColored, hunters.NameColored, c.realm.label + " " + c.StageLabel, c.Main?.Label ?? "", Mathf.RoundToInt(points)), LookTargets.Invalid, GenDate.TicksPerDay);
            letter.pawn = pawn;
            letter.hunters = hunters;
            letter.points = points;
            Find.LetterStack.ReceiveLetter(letter);
            return true;
        }
    }

    public class ChoiceLetter_FleeingDisciple : ChoiceLetter_Sect
    {
        public Pawn pawn;
        public Faction hunters;
        public float points;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly)
                {
                    yield return Option_Close;
                    yield break;
                }
                DiaOption accept = Decide("WD_FleeingAccept".Translate(pawn.LabelShort), Accept);
                if (map == null || !Find.Maps.Contains(map) || !SectEventUtility.TryFindEntryCell(map, out _))
                    accept.Disable("WD_NoLongerPossible".Translate());
                yield return accept;
                yield return Decide("RejectLetter".Translate(), Refuse);
                yield return Option_Postpone;
            }
        }

        private void Accept()
        {
            SectEventUtility.TryFindEntryCell(map, out IntVec3 cell);
            Find.WorldPawns.RemovePawn(pawn);
            GenSpawn.Spawn(pawn, cell, map);
            pawn.SetFaction(Faction.OfPlayer);
            pawn.GetSpiritRoot().revealed = true;
            CameraJumper.TryJump(pawn);
            if (hunters.HostileTo(Faction.OfPlayer))
            {
                var parms = new IncidentParms { target = map, faction = hunters, points = points, forced = true, raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn, raidStrategy = RaidStrategyDefOf.ImmediateAttack };
                Find.Storyteller.incidentQueue.Add(IncidentDefOf.RaidEnemy, Find.TickManager.TicksGame + WenDaoTuningDef.Get.hunterDelayTicks.RandomInRange, parms, 10000);
            }
            Faction.OfPlayer.TryAffectGoodwillWith(sect, WenDaoTuningDef.Get.shelterGoodwill);
        }

        protected override void Refuse()
        {
            if (pawn != null && Find.WorldPawns.Contains(pawn))
                Find.WorldPawns.RemoveAndDiscardPawnViaGC(pawn);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_References.Look(ref hunters, "hunters");
            Scribe_Values.Look(ref points, "points");
        }
    }

    // ===== 宗門大比 =====

    public class IncidentWorker_SectContest : IncidentWorker
    {
        protected virtual bool Aid => false;

        public static IEnumerable<Pawn> Contestants(Map map) => SectEventUtility.Available(map)
            .Where(p => Patch_RaidPoints.PointsFor(p) > 0f).OrderByDescending(Patch_RaidPoints.PointsFor);

        protected override bool CanFireNowSub(IncidentParms parms) =>
            base.CanFireNowSub(parms) && Contestants((Map)parms.target).Any() && SectEventUtility.TryFindSect(out _)
            && GameComponent_WenDao.Instance.contests.Count == 0;

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            var map = (Map)parms.target;
            if (!Contestants(map).Any() || !SectEventUtility.TryFindSect(out Faction sect))
                return false;
            string days = WenDaoTuningDef.Get.contestDays.ToString("0.#");
            var letter = ChoiceLetter_Sect.Make<ChoiceLetter_SectContest>(def.letterDef, map, sect, (Aid ? "WD_LetterAidLabel" : "WD_LetterContestLabel").Translate(sect.Name),
                (Aid ? "WD_LetterAid" : "WD_LetterContest").Translate(sect.NameColored, days), LookTargets.Invalid, GenDate.TicksPerDay);
            letter.aid = Aid;
            Find.LetterStack.ReceiveLetter(letter);
            return true;
        }
    }

    /// <summary>宗門求援：流程同大比，但真刀真槍，會受傷，好感與靈石也更多。</summary>
    public class IncidentWorker_SectAid : IncidentWorker_SectContest
    {
        protected override bool Aid => true;
    }

    public class ChoiceLetter_SectContest : ChoiceLetter_Sect
    {
        public bool aid;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref aid, "aid");
        }

        private const int MaxChoices = 5;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly)
                {
                    yield return Option_Close;
                    yield break;
                }
                if (map != null && Find.Maps.Contains(map) && !sect.HostileTo(Faction.OfPlayer))
                {
                    foreach (Pawn p in IncidentWorker_SectContest.Contestants(map).Take(MaxChoices).ToList())
                    {
                        Hediff_Cultivation c = p.GetCultivation();
                        DiaOption option = Decide("WD_ContestSend".Translate(p.LabelShort, c.realm.label, c.StageLabel), () => SectContest.Send(p, sect, aid));
                        if (map.mapPawns.FreeColonistsSpawnedCount < 2)
                            option.Disable("WD_ContestLastColonist".Translate());
                        yield return option;
                    }
                }
                yield return Decide("RejectLetter".Translate(), Refuse);
                yield return Option_Postpone;
            }
        }

        protected override void Refuse()
        {
        }
    }

    /// <summary>赴會中的修士：期間離開地圖，由本物件保管（送進世界小人名單會被原版改派系），時限一到帶著獎勵回來。</summary>
    public class SectContest : IExposable
    {
        public Pawn pawn;
        public Faction sect;
        public Map map;
        public int returnTick;
        public bool aid;

        public static void Send(Pawn pawn, Faction sect, bool aid = false)
        {
            var contest = new SectContest
            {
                pawn = pawn, sect = sect, map = pawn.Map, aid = aid,
                returnTick = Find.TickManager.TicksGame + Mathf.RoundToInt(WenDaoTuningDef.Get.contestDays * GenDate.TicksPerDay)
            };
            pawn.DeSpawn();
            GameComponent_WenDao.Instance.contests.Add(contest);
        }

        /// <summary>三輪比試，對手一輪強過一輪；勝率 = 自身戰力 ÷（自身 + 對手）。</summary>
        public static int Fight(float strength)
        {
            int wins = 0;
            foreach (FloatRange rival in WenDaoTuningDef.Get.contestRivals)
            {
                if (!Rand.Chance(strength / (strength + rival.RandomInRange)))
                    break;
                wins++;
            }
            return wins;
        }

        /// <summary>回到殖民地；原地圖已不在時改去其他殖民地，都沒有就等到有為止。</summary>
        public bool TryReturn()
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed)
                return true;
            Map home = map != null && Find.Maps.Contains(map) ? map : Find.AnyPlayerHomeMap;
            if (home == null || !SectEventUtility.TryFindEntryCell(home, out IntVec3 cell))
                return false;
            int wins = Fight(Patch_RaidPoints.PointsFor(pawn));
            GenSpawn.Spawn(pawn, cell, home);
            if (aid)
            {
                ReturnFromAid(wins, cell, home);
                return true;
            }
            List<int> stones = WenDaoTuningDef.Get.contestStones;
            List<Thing> gifts = SectEventUtility.Gifts(sect, stones[Mathf.Min(wins, stones.Count - 1)], wins >= WenDaoTuningDef.Get.contestRivals.Count);
            string list = gifts.Count == 0 ? (string)"WD_ContestNothing".Translate() : gifts.Select(g => g.LabelCap).ToLineList("- ");
            SectEventUtility.Place(gifts, cell, home);
            Faction.OfPlayer.TryAffectGoodwillWith(sect, WenDaoTuningDef.Get.contestGoodwillPerWin * wins + 1);
            Find.LetterStack.ReceiveLetter("WD_LetterContestResultLabel".Translate(pawn.LabelShort),
                "WD_LetterContestResult".Translate(pawn.LabelShort, sect.NameColored, wins, WenDaoTuningDef.Get.contestRivals.Count, list), LetterDefOf.PositiveEvent, pawn);
            return true;
        }

        public void ExposeData()
        {
            Scribe_Deep.Look(ref pawn, "pawn");
            Scribe_References.Look(ref sect, "sect");
            Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref returnTick, "returnTick");
            Scribe_Values.Look(ref aid, "aid");
        }

        private void ReturnFromAid(int wins, IntVec3 cell, Map home)
        {
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            int rounds = t.contestRivals.Count;
            for (int i = wins; i < rounds; i++)
            {
                HediffDef wound = HediffDefOf.Cut;
                BodyPartRecord part = pawn.health.hediffSet.GetNotMissingParts(depth: BodyPartDepth.Outside).Where(p => p.def.GetMaxHealth(pawn) > t.aidInjuryPerLoss * 2f).RandomElementWithFallback();
                if (part == null)
                    break;
                Hediff injury = HediffMaker.MakeHediff(wound, pawn, part);
                injury.Severity = t.aidInjuryPerLoss;
                pawn.health.AddHediff(injury, part);
            }
            SectEventUtility.Place(SectEventUtility.Gifts(sect, t.aidStones * wins, wins == rounds), cell, home);
            Faction.OfPlayer.TryAffectGoodwillWith(sect, t.aidGoodwill * (wins + 1));
            Find.LetterStack.ReceiveLetter("WD_LetterAidResultLabel".Translate(pawn.LabelShort), "WD_LetterAidResult".Translate(pawn.LabelShort, sect.NameColored, wins, rounds, t.aidStones * wins),
                wins > 0 ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, pawn);
        }
    }
}
