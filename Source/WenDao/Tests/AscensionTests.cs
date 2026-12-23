using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using WorldSite = RimWorld.Planet.Site;
using Verse;
using static WenDao.Tests.TestKit;

namespace WenDao.Tests
{
    /// <summary>Phase 4、5：渡劫、飛升、傳承、秘境、妖獸。</summary>
    public static partial class Tests
    {
        private static Pawn Transcendent()
        {
            Pawn p = ReadyToBreakThrough(TestKit.Site, "WD_SpiritTransformation");
            Know(p, "WD_Technique_GrandVoid", 8);
            BreakthroughUtility.Succeed(p, false);
            Check(p.GetCultivation().realm.ascends && p.GetCultivation().ascensionTick > Find.TickManager.TicksGame, "should be waiting for the tribulation");
            FillNeeds(p);
            return p;
        }

        private static void HealAll(Pawn p)
        {
            foreach (Hediff h in p.health.hediffSet.hediffs.Where(h => h.def.isBad).ToList())
                p.health.RemoveHediff(h);
            FillNeeds(p);
        }

        [DebugAction(Cat, "Ascension: survive and leave a legacy", allowedGameStates = OnMap)]
        private static void Ascension()
        {
            ClearSite();
            Pawn p = Transcendent(), witness = Cultivator(TestKit.Site + new IntVec3(18, 0, 18));
            witness.drafter.Drafted = true; // 否則會閒晃進雷區
            SetRoot(p, "WD_HeavenlyRoot");
            p.GetSpiritRoot().elements = new List<SpiritElementDef> { Def<SpiritElementDef>("WD_Fire") };
            string name = p.Name.ToStringShort;
            Check(p.GetGizmos().OfType<Command_Action>().Any(g => g.defaultLabel == "WD_InvokeTribulation".Translate() && !g.Disabled), "no way to invoke the tribulation");
            Tick(1);
            float qi = Grid.QiAt(TestKit.Site + IntVec3.North * 15);
            AscensionUtility.Start(p, false);
            GameCondition_NinefoldTribulation storm = AscensionUtility.ActiveFor(p);
            int start = Find.TickManager.TicksGame, demons = 0;
            bool rested = false;
            // 測試中加速喘息時間；每重之間療傷並清除天魔
            System.Reflection.FieldInfo next = HarmonyLib.AccessTools.Field(typeof(GameCondition_HeavenlyTribulation), "nextStrikeTick");
            for (int i = 0; i < 60000 && !storm.Expired && GameComponent_WenDao.Instance.ascended.Count == 0; i++)
            {
                Tick(1);
                Check(!p.Dead, "died at wave " + storm.wave);
                if (i % 50 != 0 || !p.Spawned)
                    continue;
                HealAll(p);
                if (!storm.Enduring)
                {
                    rested |= storm.wave > 0 && p.CurJobDef != WD_DefOf.WD_EndureTribulation;
                    next.SetValue(storm, System.Math.Min((int)next.GetValue(storm), Find.TickManager.TicksGame + 60));
                }
                foreach (Pawn d in TestMap.mapPawns.AllPawnsSpawned.Where(x => x.kindDef == WD_DefOf.WD_OuterDemon).ToList())
                {
                    demons++;
                    Dismiss(d);
                }
            }
            Check(demons >= 9, "expected three demon assaults, saw " + demons + " demons");
            Check(rested, "the target should be free between waves");
            AscensionRecord record = GameComponent_WenDao.Instance.ascended.SingleOrDefault();
            Check(record?.name == name && record.technique.defName == "WD_Technique_GrandVoid", "no record of the ascension");
            Check(!p.Spawned && !p.Dead && !p.IsColonist && Find.WorldPawns.Contains(p), "the ascended should leave alive");
            Check(!TestMap.gameConditionManager.ConditionIsActive(WD_DefOf.WD_NinefoldTribulation), "the tribulation should end");
            Check(witness.needs.mood.thoughts.memories.GetFirstMemoryOfDef(WD_DefOf.WD_WitnessedAscension) != null, "no awe");
            Check(InnerDemonUtility.Of(witness) > 0.1f, "illusions should trouble other cultivators");

            Thing abode = TestMap.listerThings.ThingsOfDef(WD_DefOf.WD_ImmortalAbode).Single();
            Check(abode.GetInspectString().Contains(name), "the abode should list the ascended");
            Tick(1);
            var giver = (WorkGiver_CultivateOnCushion)WD_DefOf.WD_CultivateOnCushion.Worker;
            Check(giver.PotentialWorkThingsGlobal(witness).Contains(abode) && giver.HasJobOnThing(witness, abode), "should be able to meditate at the abode");
            TickUntil(() => Grid.QiAt(TestKit.Site + IntVec3.North * 15) > qi + 0.05f, 10000, "qi to rise");

            // 傳功玉簡讀畢不碎
            Thing slip = TestMap.listerThings.ThingsOfDef(Def<ThingDef>("WD_Slip_GrandVoid")).Single();
            slip.TryGetComp<CompTechniqueSlip>().Finish();
            Check(!slip.Destroyed && slip.Label.Contains("WD_EverlastingSlip".Translate("").Resolve().Trim()), "the everlasting slip should survive");

            // 仙緣依靈根屬性
            var incident = Def<IncidentDef>("WD_ImmortalBlessing");
            var parms = StorytellerUtility.DefaultParmsNow(incident.category, TestMap);
            Check(incident.Worker.TryExecute(parms), "no blessing");
            Check(TestMap.listerThings.ThingsOfDef(Def<ThingDef>("WD_Artifact_FireGourd")).Any(), "a fire root should send a fire gourd");
            GameComponent_WenDao.Instance.ascended.Clear();
            Check(!incident.Worker.CanFireNow(parms), "no blessing without an immortal");
            Dismiss(witness);
        }

        [DebugAction(Cat, "Ascension: overdue, death leaves nothing", allowedGameStates = OnMap)]
        private static void AscensionDeath()
        {
            ClearSite();
            Pawn p = Transcendent();
            p.GetCultivation().ascensionTick = Find.TickManager.TicksGame;
            TickUntil(() => AscensionUtility.ActiveFor(p) != null, 5000, "heaven to lose patience");
            GameCondition_NinefoldTribulation storm = AscensionUtility.ActiveFor(p);
            Near(storm.strength, 1.3f, 0.01f, "overdue strength");
            p.Kill(null);
            Tick(5);
            Check(p.Corpse == null || p.Corpse.Destroyed, "no body should remain");
            Check(!TestMap.gameConditionManager.ConditionIsActive(WD_DefOf.WD_NinefoldTribulation), "the tribulation should end");
            Check(GameComponent_WenDao.Instance.ascended.Count == 0, "the dead do not ascend");
            Check(TestMap.listerThings.ThingsOfDef(WD_DefOf.WD_SpiritStone).Sum(t => t.stackCount) >= 40, "a few relics should remain");
        }

        /// <summary>不靠作弊的渡劫：量測有無準備的存活率，供平衡參考。</summary>
        [DebugAction(Cat, "Sim 7: ascension odds, tended only", allowedGameStates = OnMap)]
        private static void AscensionAlone() => AscensionOdds(false);

        [DebugAction(Cat, "Sim 8: ascension odds, wards and pills", allowedGameStates = OnMap)]
        private static void AscensionPrepared() => AscensionOdds(true);

        private static void AscensionOdds(bool prepared)
        {
            string Try()
            {
                float lowest = 1f;
                int survived = 0;
                var waves = new List<int>();
                for (int n = 0; n < 6; n++)
                {
                    ClearSite(1f);
                    Pawn p = Transcendent();
                    Pawn doctor = Mortal(TestKit.Site + new IntVec3(19, 0, 0), 14);
                    if (prepared)
                    {
                        foreach (IntVec3 d in new[] { new IntVec3(3, 0, 3), new IntVec3(-3, 0, 3) })
                        {
                            Thing ward = Place("WD_LightningWardArray", TestKit.Site + d, Stuff("WD_LightningWardArray"));
                            ward.TryGetComp<CompRefuelable>().Refuel(50f);
                        }
                    }
                    AscensionUtility.Start(p, false);
                    GameCondition_NinefoldTribulation storm = AscensionUtility.ActiveFor(p);
                    int last = -1;
                    for (int i = 0; i < 200000 && !p.Dead && p.Spawned; i++)
                    {
                        Tick(1);
                        lowest = System.Math.Min(lowest, p.health.summaryHealth.SummaryHealthPercent);
                        if (i % 100 != 0)
                            continue;
                        foreach (Pawn d in TestMap.mapPawns.AllPawnsSpawned.Where(x => x.kindDef == WD_DefOf.WD_OuterDemon).ToList())
                            Dismiss(d);
                        foreach (Need need in p.needs.AllNeeds.Where(x => x.def != WD_DefOf.WD_Zhenyuan))
                            need.CurLevel = need.MaxLevel;
                        // 每重之後有人包紮；有準備者另服療傷丹
                        if (p.Dead || storm.Enduring || storm.wave == last)
                            continue;
                        last = storm.wave;
                        foreach (Hediff h in p.health.hediffSet.GetHediffsTendable().ToList())
                            h.Tended(0.7f, 1f);
                        if (prepared)
                            SpellUtility.HealInjuries(p, 20f);
                    }
                    waves.Add(storm.wave + 1);
                    if (!p.Dead)
                        survived++;
                    Dismiss(doctor);
                    foreach (Thing t in TestMap.listerThings.ThingsOfDef(WD_DefOf.WD_ImmortalAbode).ToList())
                        t.DeSpawn();
                }
                GameComponent_WenDao.Instance.ascended.Clear();
                return survived + "/6 (reached waves " + string.Join(",", waves) + "; lowest health " + lowest.ToString("0.00") + ")";
            }
            Log.Message("[WenDao report] ascension " + (prepared ? "with two wards and healing pills: " : "tended only: ") + Try());
        }

        [DebugAction(Cat, "Realm: explore a secret realm", allowedGameStates = OnMap)]
        private static void SecretRealm()
        {
            ClearSite();
            Map home = TestMap;
            var incident = Def<IncidentDef>("WD_SecretRealm");
            var parms = StorytellerUtility.DefaultParmsNow(incident.category, home);
            Check(incident.Worker.TryExecute(parms), "no secret realm appeared");
            WorldSite site = Find.WorldObjects.Sites.Single(s => s.MainSitePartDef == WD_DefOf.WD_SecretRealm);
            Check(site.GetComponent<TimeoutComp>().Active, "the realm should time out");
            // 最貧瘠的地形也要長得出靈藥
            Tile tile = Find.WorldGrid[site.Tile];
            tile.PrimaryBiome = Def<BiomeDef>("ExtremeDesert");
            Pawn a = Cultivator(TestKit.Site), b = Mortal(TestKit.Site + IntVec3.East);
            Caravan caravan = CaravanExitMapUtility.ExitMapAndCreateCaravan(new[] { a, b }, Faction.OfPlayer, home.Tile, site.Tile, PlanetTile.Invalid, false);
            Map realm = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, site.PreferredMapSize, null);
            CaravanEnterMapUtility.Enter(caravan, realm, CaravanEnterMode.Edge, CaravanDropInventoryMode.DoNotDrop);
            try
            {
                var beasts = realm.mapPawns.AllPawnsSpawned.Where(p => p.health.hediffSet.HasHediff(WD_DefOf.WD_DemonBeast)).ToList();
                Check(beasts.Count > 0 && beasts.All(p => p.HostileTo(Faction.OfPlayer)), "no guardians");
                Check(realm.listerThings.ThingsOfDef(Def<ThingDef>("WD_Plant_Lingzhi")).Count > 2, "no lingzhi");
                Check(realm.listerThings.ThingsOfDef(WD_DefOf.WD_SpiritStone).Count > 0, "no spirit stones");
                Check(realm.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).Any(c => c is Corpse k && k.InnerPawn.RaceProps.Humanlike), "no remains");
                Check(MapComponent_SpiritQi.For(realm).QiAt(realm.Center) > 1.4f, "the realm should be dense with qi: " + MapComponent_SpiritQi.For(realm).QiAt(realm.Center));
                foreach (Pawn beast in beasts)
                    beast.Kill(null);
                Check(realm.listerThings.ThingsOfDef(WD_DefOf.WD_BeastCore).Count > 0, "no beast cores");
                GameCondition closing = realm.gameConditionManager.GetActiveCondition(WD_DefOf.WD_RealmClosing);
                Check(closing != null, "the realm should be closing");
                Tick(10);
                closing.Duration = Find.TickManager.TicksGame - closing.startTick + 5;
                TickUntil(() => !a.Spawned && !b.Spawned, 200, "everyone to be pushed out");
                Check(a.GetCaravan() != null && a.GetCaravan() == b.GetCaravan(), "should form a caravan");
                TickUntil(() => !Find.WorldObjects.Contains(site), 500, "the realm to vanish");
            }
            finally
            {
                Current.Game.CurrentMap = home;
            }
            Caravan back = a.GetCaravan();
            foreach (Pawn p in new[] { a, b })
                Dismiss(p);
            if (!back.Destroyed)
                back.Destroy();
        }

        [DebugAction(Cat, "Beast: awakening, growth and tide", allowedGameStates = OnMap)]
        private static void Beasts()
        {
            ClearSite(1.5f);
            Pawn colonist = Mortal(TestKit.Site);
            Pawn wolf = PawnGenerator.GeneratePawn(PawnKindDef.Named("Wolf_Timber"), null);
            GenSpawn.Spawn(wolf, TestKit.Site + IntVec3.East * 12, TestMap);
            float before = wolf.GetStatValue(StatDefOf.MeleeDamageFactor, true, 0);
            var turns = Def<IncidentDef>("WD_BeastTurns");
            Check(turns.Worker.TryExecute(StorytellerUtility.DefaultParmsNow(turns.category, TestMap)), "no beast awoke");
            Pawn beast = TestMap.mapPawns.AllPawnsSpawned.Single(p => p.health.hediffSet.HasHediff(WD_DefOf.WD_DemonBeast));
            Hediff h = beast.health.hediffSet.GetFirstHediffOfDef(WD_DefOf.WD_DemonBeast);
            Check(beast.GetStatValue(StatDefOf.MeleeDamageFactor, true, 0) > before + 0.2f, "should hit harder");
            float severity = h.Severity;
            for (int i = 0; i < 24; i++)
                h.TickInterval(2500);
            Check(h.Severity > severity + 0.004f, "should grow in dense qi");
            beast.SetFaction(Faction.OfPlayer);
            Check(beast.health.hediffSet.HasHediff(WD_DefOf.WD_DemonBeast), "a tamed beast keeps its power");
            beast.Kill(null);
            Check(TestMap.listerThings.ThingsOfDef(WD_DefOf.WD_BeastCore).Count > 0, "no beast core");

            var tide = Def<IncidentDef>("WD_BeastTide");
            var parms = StorytellerUtility.DefaultParmsNow(tide.category, TestMap);
            parms.points = 700f;
            Check(tide.Worker.TryExecute(parms), "no beast tide");
            var pack = TestMap.mapPawns.AllPawnsSpawned.Where(p => p.health.hediffSet.HasHediff(WD_DefOf.WD_DemonBeast)).ToList();
            Check(pack.Count > 0 && pack.All(p => p.InAggroMentalState), "the pack should be mad");
            foreach (Pawn p in pack)
                Dismiss(p);
            Dismiss(colonist);
        }

        [DebugAction(Cat, "Elixirs: marrow cleansing", allowedGameStates = OnMap)]
        private static void Marrow()
        {
            ClearSite();
            Pawn p = Cultivator(TestKit.Site);
            SetRoot(p, "WD_FourRoot");
            var kept = p.GetSpiritRoot().elements.ToList();
            for (int i = 0; i < 40 && p.GetSpiritRoot().grade.defName == "WD_FourRoot"; i++)
            {
                Thing pill = ThingMaker.MakeThing(Def<ThingDef>("WD_MarrowPill"));
                pill.TryGetComp<CompQuality>().SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
                pill.Ingested(p, 0f);
                p.health.RemoveHediff(p.health.hediffSet.GetFirstHediffOfDef(WD_DefOf.WD_PillToxicity));
            }
            Hediff_SpiritRoot root = p.GetSpiritRoot();
            Check(root.grade.defName == "WD_ThreeRoot" && root.elements.Count == 3 && root.elements.All(kept.Contains), "should lose one element and rise one grade");
            Dismiss(p);
        }

        [DebugAction(Cat, "Bond: lecture, dual cultivation, loss", allowedGameStates = OnMap)]
        private static void Bonds()
        {
            ClearSite(1f);
            IntVec3 o = TestKit.Site;
            foreach (IntVec3 c in CellRect.CenteredOn(o, 5).EdgeCells)
                Place("Wall", c, "WoodLog");
            TestMap.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
            foreach (IntVec3 c in CellRect.CenteredOn(o, 4))
                TestMap.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            Thing stand = Place("WD_LectureStand", o + new IntVec3(0, 0, 3), "WoodLog");
            Thing left = Place("WD_MeditationCushion", o + IntVec3.West, "Cloth"), right = Place("WD_MeditationCushion", o + IntVec3.East, "Cloth");
            Pawn master = Cultivator(o + new IntVec3(0, 0, 1), "WD_FoundationEstablishment"), a = Cultivator(o + IntVec3.West), b = Cultivator(o + IntVec3.East);
            foreach (Pawn p in new[] { master, a, b })
                p.relations.ClearAllRelations(); // 生成時可能隨機帶有關係
            Know(master, "WD_Technique_Evergreen", 3);
            var giver = (WorkGiver_Lecture)Def<WorkGiverDef>("WD_Lecture").Worker;
            master.drafter.Drafted = true; // 否則會自己上台講課
            Check(!giver.HasJobOnThing(master, stand), "nobody to teach yet");
            Order(a, WD_DefOf.WD_Cultivate, left);
            Order(b, WD_DefOf.WD_Cultivate, right);
            Tick(60);
            Near(BondUtility.CultivationFactor(a), 1f, 0.001f, "alone");
            a.relations.AddDirectRelation(PawnRelationDefOf.Lover, b);
            a.GetSpiritRoot().elements = new List<SpiritElementDef> { Def<SpiritElementDef>("WD_Wood") };
            b.GetSpiritRoot().elements = new List<SpiritElementDef> { Def<SpiritElementDef>("WD_Fire") };
            Near(BondUtility.CultivationFactor(a), 1.4f, 0.001f, "harmonious partners");
            b.GetSpiritRoot().elements = new List<SpiritElementDef> { Def<SpiritElementDef>("WD_Metal") };
            Near(BondUtility.CultivationFactor(b), 1.25f, 0.001f, "partners");
            Check(giver.HasJobOnThing(master, stand) && !giver.HasJobOnThing(a, stand), "only the senior can teach");
            master.drafter.Drafted = false;
            Order(master, WD_DefOf.WD_Lecture, stand);
            TickUntil(() => BondUtility.MasterOf(a) == master && BondUtility.MasterOf(b) == master, 1500, "disciples");
            Check(BondUtility.CultivationFactor(a) > 1.6f, "lecture bonus: " + BondUtility.CultivationFactor(a));
            Check(master.GetRelations(a).Any(r => r.defName == "WD_Disciple"), "the master should see a disciple");
            Tick(250);
            Check(a.needs.mood.thoughts.memories.GetFirstMemoryOfDef(WD_DefOf.WD_DualCultivation) != null, "no shared thought");

            master.Kill(null);
            Check(a.needs.mood.thoughts.memories.Memories.Any(m => m.def.defName == "WD_MyMasterDied"), "no grief for the master");
            Check(TestMap.listerThings.ThingsOfDef(Def<ThingDef>("WD_Slip_Evergreen")).Any(), "the main technique should pass on");
            b.Kill(null);
            Check(a.health.hediffSet.HasHediff(WD_DefOf.WD_DaoHeartShaken), "losing a partner should shake the dao heart");
            Dismiss(a);
        }

        [DebugAction(Cat, "Scenario: fallen sect", allowedGameStates = OnMap)]
        private static void FallenSect()
        {
            ClearSite();
            Scenario scen = Def<ScenarioDef>("WD_FallenSect").scenario;
            Check(scen.AllParts.All(p => p.Valid() && !p.HasNullDefs()) && !scen.AllParts.SelectMany(p => p.ConfigErrors()).Any(), "invalid scenario");
            foreach (ScenPart p in scen.AllParts)
                foreach (Thing t in p.PlayerStartingThings())
                    Check(t != null, "missing starting thing");
            var pawns = new List<Pawn> { Mortal(TestKit.Site), Mortal(TestKit.Site + IntVec3.East * 2), Mortal(TestKit.Site + IntVec3.West * 2) };
            SetRoot(pawns[1], "WD_NoRoot");
            pawns[2].ageTracker.AgeBiologicalTicks = 60L * GenDate.TicksPerYear;
            scen.AllParts.OfType<ScenPart_FallenSect>().Single().SetUp(pawns);
            Check(pawns[2].GetCultivation().realm.defName == "WD_FoundationEstablishment" && pawns[2].GetCultivation().Main != null, "the eldest should be the master");
            Check(pawns.Take(2).All(p => p.GetCultivation()?.realm.defName == "WD_QiRefining" && BondUtility.MasterOf(p) == pawns[2]), "the rest should be disciples");
            foreach (Pawn p in pawns)
                Dismiss(p);
        }

        [DebugAction(Cat, "Event: sect asks for help", allowedGameStates = OnMap)]
        private static void SectAid()
        {
            ClearSite();
            Pawn guard = Mortal(TestKit.Site), hero = Cultivator(TestKit.Site + IntVec3.East * 2);
            Check(SectEventUtility.TryFindSect(out Faction sect), "no friendly sect");
            WenDaoTuningDef t = WenDaoTuningDef.Get;
            List<FloatRange> rivals = t.contestRivals;
            t.contestRivals = new List<FloatRange> { new FloatRange(1e6f, 1e6f), new FloatRange(1e6f, 1e6f), new FloatRange(1e6f, 1e6f) };
            try
            {
                int before = sect.PlayerGoodwill;
                SectContest.Send(hero, sect, true);
                SectContest trip = GameComponent_WenDao.Instance.contests.Single();
                Check(trip.TryReturn(), "should come back");
                GameComponent_WenDao.Instance.contests.Clear();
                Check(hero.Spawned && !hero.Dead && hero.health.hediffSet.hediffs.OfType<Hediff_Injury>().Count() == 3, "losing should wound");
                Check(sect.PlayerGoodwill > before || before >= 100, "help should be appreciated");
            }
            finally
            {
                t.contestRivals = rivals;
            }
            Dismiss(guard);
            Dismiss(hero);
        }
    }
}
