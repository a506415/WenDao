using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace WenDao
{
    /// <summary>師徒與道侶。</summary>
    public static class BondUtility
    {
        private const float PartnerRange = 3.5f;

        private static WenDaoTuningDef T => WenDaoTuningDef.Get;

        private static bool Meditating(Pawn p) => p.CurJobDef == WD_DefOf.WD_Cultivate && !p.pather.Moving;

        /// <summary>聽講與雙修對打坐收穫的倍率。</summary>
        public static float CultivationFactor(Pawn pawn)
        {
            float factor = 1f;
            Pawn lecturer = LecturerFor(pawn);
            if (lecturer != null)
                factor += T.lectureBase + T.lecturePerRealm * (Order(lecturer) - Order(pawn)) + T.lecturePerSocial * lecturer.skills.GetSkill(SkillDefOf.Social).Level;
            Pawn partner = DualPartner(pawn);
            if (partner != null)
                factor += T.dualBonus + (Harmonious(pawn, partner) ? T.dualHarmonyBonus : 0f);
            return factor;
        }

        private static int Order(Pawn p) => p.GetCultivation()?.realm.order ?? -1;

        public static Pawn LecturerFor(Pawn pawn) => pawn.Map.mapPawns.FreeColonistsSpawned
            .Where(p => p != pawn && p.jobs.curDriver is JobDriver_Lecture lecture && lecture.Speaking && CanAttend(pawn, p, lecture.Stand)).OrderByDescending(Order).FirstOrDefault();

        public static bool CanAttend(Pawn student, Pawn teacher, Thing stand) => student != teacher && Meditating(student) && Order(student) < Order(teacher)
            && student.Position.InHorDistOf(stand.Position, T.lectureRadius) && student.GetRoom() == stand.InteractionCell.GetRoom(stand.Map);

        public static IEnumerable<Pawn> Students(Pawn teacher, Thing stand) => stand.Map.mapPawns.FreeColonistsSpawned.Where(p => CanAttend(p, teacher, stand));

        public static Pawn MasterOf(Pawn pawn) => pawn.relations?.GetFirstDirectRelationPawn(WD_DefOf.WD_Master);

        /// <summary>首次授課即結師徒；師尊在世時不另拜師。</summary>
        public static bool TryBond(Pawn master, Pawn disciple)
        {
            Pawn current = MasterOf(disciple);
            if (current != null && (current == master || (!current.Dead && current.IsColonist)) || MasterOf(master) == disciple)
                return false;
            if (current != null)
                disciple.relations.RemoveDirectRelation(WD_DefOf.WD_Master, current);
            disciple.relations.AddDirectRelation(WD_DefOf.WD_Master, master);
            return true;
        }

        public static Pawn PartnerOf(Pawn pawn)
        {
            Pawn partner = pawn.relations == null ? null : LovePartnerRelationUtility.ExistingLovePartner(pawn);
            return partner?.GetCultivation() != null && pawn.GetCultivation() != null ? partner : null;
        }

        /// <summary>在同一間靜室並肩打坐的道侶。</summary>
        public static Pawn DualPartner(Pawn pawn)
        {
            Pawn partner = PartnerOf(pawn);
            return partner != null && partner.Spawned && partner.Map == pawn.Map && Meditating(partner) && Beside(pawn.Position, partner) ? partner : null;
        }

        public static bool Beside(IntVec3 cell, Pawn partner)
        {
            Room room = cell.GetRoom(partner.Map);
            return room != null && !room.PsychologicallyOutdoors && room == partner.GetRoom() && cell.InHorDistOf(partner.Position, PartnerRange);
        }

        /// <summary>靈根中有相生的屬性：甲所剋者之所剋，即生甲者。</summary>
        public static bool Harmonious(Pawn a, Pawn b)
        {
            bool Generates(SpiritElementDef x, SpiritElementDef y) => y.overcomes?.overcomes == x;
            List<SpiritElementDef> ea = a.GetSpiritRoot().elements, eb = b.GetSpiritRoot().elements;
            return ea.Any(x => eb.Any(y => Generates(x, y) || Generates(y, x)));
        }

        /// <summary>修士離世：道侶道心受損，主修功法留給弟子。</summary>
        public static void Notify_Died(Pawn pawn)
        {
            Pawn partner = PartnerOf(pawn);
            if (partner != null && !partner.Dead)
                partner.health.AddHediff(WD_DefOf.WD_DaoHeartShaken);

            Map map = pawn.MapHeld;
            TechniqueDef main = pawn.GetCultivation().mainTechnique;
            if (map == null || main == null || !pawn.IsColonist)
                return;
            Pawn heir = map.mapPawns.FreeColonists.FirstOrDefault(p => p != pawn && MasterOf(p) == pawn && p.GetCultivation()?.Knows(main) == null);
            if (heir == null)
                return;
            GenPlace.TryPlaceThing(ThingMaker.MakeThing(main.Slip), pawn.PositionHeld, map, ThingPlaceMode.Near);
            Messages.Message("WD_MasterLegacy".Translate(pawn.LabelShort, main.label, heir.LabelShort), new TargetInfo(pawn.PositionHeld, map), MessageTypeDefOf.NeutralEvent);
        }
    }

    public class PawnRelationWorker_Disciple : PawnRelationWorker
    {
        public override bool InRelation(Pawn me, Pawn other) => me != other && other.relations?.DirectRelationExists(WD_DefOf.WD_Master, me) == true;
    }

    /// <summary>台下有境界較低者打坐時，上講道台授課。</summary>
    public class WorkGiver_Lecture : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(WD_DefOf.WD_LectureStand);

        public override PathEndMode PathEndMode => PathEndMode.InteractionCell;

        public override bool ShouldSkip(Pawn pawn, bool forced = false) => pawn.GetCultivation() == null || BreakthroughUtility.IsBusyBreakingThrough(pawn);

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) =>
            !t.IsForbidden(pawn) && !t.IsBurning() && pawn.CanReserve(t, 1, -1, null, forced) && BondUtility.Students(pawn, t).Any();

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => JobMaker.MakeJob(WD_DefOf.WD_Lecture, t);
    }

    public class JobDriver_Lecture : JobDriver
    {
        private const int Interval = 250;

        public Thing Stand => TargetThingA;

        public bool Speaking { get; private set; }

        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

            Toil speak = ToilMaker.MakeToil("WD_Lecture");
            speak.tickAction = () =>
            {
                Speaking = true;
                pawn.rotationTracker.FaceCell(Stand.Position);
                pawn.skills?.Learn(SkillDefOf.Social, 0.05f);
                if (!pawn.IsHashIntervalTick(Interval))
                    return;
                List<Pawn> students = BondUtility.Students(pawn, Stand).ToList();
                if (students.Count == 0)
                {
                    EndJobWith(JobCondition.Succeeded);
                    return;
                }
                foreach (Pawn s in students.Where(s => BondUtility.TryBond(pawn, s)))
                    Messages.Message("WD_BecameDisciple".Translate(s.LabelShort, pawn.LabelShort), new LookTargets(s, pawn), MessageTypeDefOf.PositiveEvent);
            };
            speak.defaultCompleteMode = ToilCompleteMode.Delay;
            speak.defaultDuration = WenDaoTuningDef.Get.sessionTicks;
            speak.handlingFacing = true;
            speak.socialMode = RandomSocialMode.Off;
            speak.activeSkill = () => SkillDefOf.Social;
            yield return speak;
        }
    }

    /// <summary>開局劇本「落魄宗門」：最年長者為築基師尊，其餘為其練氣弟子。</summary>
    public class ScenPart_FallenSect : ScenPart
    {
        public CultivationRealmDef masterRealm, discipleRealm;
        public int discipleStage = 2;
        public SpiritRootGradeDef masterMinRoot, discipleMinRoot;
        public TechniqueDef technique;
        public int masterLayer = 4;

        public override string Summary(Scenario scen) => "WD_FallenSectSummary".Translate();

        public override void PostGameStart() => SetUp(PawnsFinder.AllMaps_FreeColonists.ToList());

        public void SetUp(List<Pawn> pawns)
        {
            Pawn master = pawns.MaxBy(p => p.ageTracker.AgeBiologicalTicks);
            Make(master, masterRealm, 0, masterMinRoot, masterLayer);
            foreach (Pawn p in pawns.Where(p => p != master))
            {
                Make(p, discipleRealm, discipleStage, discipleMinRoot, 1);
                BondUtility.TryBond(master, p);
            }
        }

        private void Make(Pawn p, CultivationRealmDef realm, int stage, SpiritRootGradeDef minRoot, int layer)
        {
            Hediff_SpiritRoot root = SpiritRootUtility.EnsureSpiritRoot(p);
            if (root.grade.order < minRoot.order)
            {
                p.health.RemoveHediff(root);
                root = SpiritRootUtility.GiveSpiritRoot(p, minRoot);
            }
            root.revealed = true;
            Hediff_Cultivation c = CultivationUtility.GetOrStartCultivation(p);
            c.realm = realm;
            c.stage = stage;
            if (c.Knows(technique) == null)
                TechniqueUtility.Learn(p, technique);
            c.Knows(technique).layer = layer;
            c.Notify_TechniquesChanged();
            SpellUtility.SyncSpells(p, false);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref masterRealm, "masterRealm");
            Scribe_Defs.Look(ref discipleRealm, "discipleRealm");
            Scribe_Values.Look(ref discipleStage, "discipleStage", 2);
            Scribe_Defs.Look(ref masterMinRoot, "masterMinRoot");
            Scribe_Defs.Look(ref discipleMinRoot, "discipleMinRoot");
            Scribe_Defs.Look(ref technique, "technique");
            Scribe_Values.Look(ref masterLayer, "masterLayer", 4);
        }
    }
}
