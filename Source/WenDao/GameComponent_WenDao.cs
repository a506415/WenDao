using RimWorld;
using Verse;

namespace WenDao
{
    /// <summary>
    /// 舊存檔中途加入本 mod 時，替已存在、尚無靈根的人形小人補擲靈根。
    /// </summary>
    public class GameComponent_WenDao : GameComponent
    {
        /// <summary>已檢查過宗門是否存在；新遊戲由玩家在開局設定決定，不強加。</summary>
        private bool sectsChecked;

        public GameComponent_WenDao(Game game)
        {
        }

        public override void StartedNewGame() => sectsChecked = true;

        public override void LoadedGame()
        {
            if (sectsChecked)
                return;
            sectsChecked = true;
            SectUtility.AddMissingFactions();
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref sectsChecked, "sectsChecked");
        }

        public override void FinalizeInit()
        {
            int given = 0;
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
            {
                if (SpiritRootUtility.CanHaveSpiritRoot(pawn) && pawn.GetSpiritRoot() == null)
                {
                    SpiritRootUtility.TryGiveOnGeneration(pawn);
                    given++;
                }
                // 舊存檔的修士補上已達境界的法術。
                if (!pawn.Dead)
                {
                    SpellUtility.SyncSpells(pawn, false);
                    // 清除舊存檔中凡人已指派的煉丹。
                    if (pawn.Faction?.IsPlayer == true && pawn.workSettings?.EverWork == true)
                        pawn.Notify_DisabledWorkTypesChanged();
                }
            }
            if (given > 0)
                Log.Message("[WenDao] Gave spirit roots to " + given + " existing pawns.");
        }
    }
}
