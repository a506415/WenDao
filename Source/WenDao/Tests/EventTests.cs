using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;
using static WenDao.Tests.TestKit;

namespace WenDao.Tests
{
    public static partial class Tests
    {
        private static T Fire<T>(string incident) where T : ChoiceLetter
        {
            FireIncident(incident);
            return Find.LetterStack.LettersListForReading.OfType<T>().Last();
        }

        private static void FireIncident(string incident)
        {
            IncidentDef def = Def<IncidentDef>(incident);
            Check(def.Worker.TryExecute(new IncidentParms { target = TestMap, forced = true }), incident + " did not fire");
        }

        private static void Choose(ChoiceLetter letter, int index)
        {
            DiaOption option = letter.Choices.ElementAt(index);
            Check(!option.disabled, "option disabled: " + option.disabledReason);
            option.action();
            Check(!Find.LetterStack.LettersListForReading.Contains(letter), "letter stayed after choosing");
        }

        [DebugAction(Cat, "Event: sect asks for a disciple", allowedGameStates = OnMap)]
        private static void DiscipleRequest()
        {
            ClearSite();
            foreach (Pawn other in TestMap.mapPawns.FreeColonists.Where(x => x.GetSpiritRoot() != null))
                other.GetSpiritRoot().revealed = false;
            Mortal(Site + new IntVec3(5, 0, 0));
            Pawn p = Mortal(Site);
            p.GetSpiritRoot().revealed = true;
            var letter = Fire<ChoiceLetter_DiscipleRequest>("WD_DiscipleRequest");
            Check(letter.pawn == p, "wrong candidate");
            int goodwill = letter.sect.PlayerGoodwill;
            Choose(letter, 1);
            Check(p.IsColonist && letter.sect.PlayerGoodwill == goodwill - 5, "refusal went wrong: " + goodwill + " -> " + letter.sect.PlayerGoodwill);

            letter = Fire<ChoiceLetter_DiscipleRequest>("WD_DiscipleRequest");
            goodwill = letter.sect.PlayerGoodwill;
            Choose(letter, 0);
            Check(p.Faction == letter.sect && letter.sect.PlayerGoodwill > goodwill, "candidate did not join the sect");
            Check(TestMap.listerThings.ThingsOfDef(WD_DefOf.WD_SpiritStone).Sum(t => t.stackCount) >= 75, "no stones left behind");
            TickUntil(() => !p.Spawned, 12000, "new disciple leaves the map");
        }

        [DebugAction(Cat, "Event: fleeing disciple", allowedGameStates = OnMap)]
        private static void FleeingDisciple()
        {
            ClearSite();
            Mortal(Site);
            var letter = Fire<ChoiceLetter_FleeingDisciple>("WD_FleeingDisciple");
            Pawn refused = letter.pawn;
            Choose(letter, 1);
            Check(refused.Discarded || !Find.WorldPawns.Contains(refused), "refused disciple lingers in the world");

            letter = Fire<ChoiceLetter_FleeingDisciple>("WD_FleeingDisciple");
            Pawn p = letter.pawn;
            Choose(letter, 0);
            Check(p.Spawned && p.IsColonist && p.GetCultivation()?.Main != null, "disciple did not join");
            Check(Find.Storyteller.incidentQueue.Count > 0, "no hunters queued");
            for (int i = 0; i < 13000; i++) // 測試中說書人停用，佇列須自行推進
            {
                Tick(1);
                Find.Storyteller.incidentQueue.IncidentQueueTick();
            }
            Check(TestMap.mapPawns.SpawnedPawnsInFaction(letter.hunters).Count > 0 || TestMap.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).Any(t => ((Corpse)t).InnerPawn.Faction == letter.hunters), "hunters never came");
            Find.Storyteller.incidentQueue.Clear();
            foreach (Pawn h in TestMap.mapPawns.SpawnedPawnsInFaction(letter.hunters).ToList())
                Dismiss(h);
        }

        [DebugAction(Cat, "Event: sect contest", allowedGameStates = OnMap)]
        private static void Contest()
        {
            ClearSite();
            Mortal(Site + new IntVec3(5, 0, 0));
            Pawn p = Cultivator(Site, "WD_GoldenCore", 3);
            Know(p, "WD_Technique_MetalSword", 6);
            var letter = Fire<ChoiceLetter_SectContest>("WD_SectContest");
            Choose(letter, 0);
            Check(!p.Spawned && GameComponent_WenDao.Instance.contests.Single().pawn == p, "contestant did not leave");
            Tick(1000);
            GameComponent_WenDao.Instance.contests.Single().returnTick = Find.TickManager.TicksGame;
            TickUntil(() => p.Spawned, 300, "contestant returns");
            Check(p.IsColonistPlayerControlled && !p.Dead && p.GetCultivation().Main != null, "contestant came back broken: faction " + p.Faction + " dead " + p.Dead + " mental " + p.InMentalState + " host " + p.HostFaction + " drafter " + (p.drafter != null) + " main " + p.GetCultivation()?.Main?.Label);
            Check(GameComponent_WenDao.Instance.contests.Count == 0, "contest not cleared");
            Tick(100);
            float weak = Enumerable.Range(0, 2000).Average(_ => (float)SectContest.Fight(10f)), strong = Enumerable.Range(0, 2000).Average(_ => (float)SectContest.Fight(280f));
            Check(weak < 0.6f && strong > 1.8f, "contest odds: " + weak + " / " + strong);
        }

        [DebugAction(Cat, "Event: qi tides and veins", allowedGameStates = OnMap)]
        private static void QiEvents()
        {
            ClearSite(1f);
            FireIncident("WD_QiFlood");
            Tick(2500 * 20);
            Check(Grid.QiAt(Site) > 1.35f && Grid.QiAt(Site) <= 1.5f, "qi in a flood: " + Grid.QiAt(Site));
            Check(!Def<IncidentDef>("WD_QiEbb").Worker.CanFireNow(new IncidentParms { target = TestMap, bypassStorytellerSettings = true }), "flood and ebb at once");
            TestMap.gameConditionManager.GetActiveCondition(Def<GameConditionDef>("WD_QiFlood")).End();
            Tick(2500 * 20);
            Check(Grid.QiAt(Site) < 1.1f, "qi did not settle after the flood: " + Grid.QiAt(Site));
            SetQi(1f);
            FireIncident("WD_QiVeinAwakens");
            Check(TestMap.AllCells.Max(c => Grid.BaseQiAt(c)) > 1.35f, "vein did not raise the base qi");
            SetQi(1f);
            FireIncident("WD_QiVeinWithers");
            Check(TestMap.AllCells.Min(c => Grid.BaseQiAt(c)) < 0.8f, "vein did not lower the base qi");
            SetQi(1f);
        }
    }
}
