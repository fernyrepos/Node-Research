using Verse;

namespace BetterResearchMenu
{
    public class QueueTicker : GameComponent
    {
        private static bool startNextPending;

        public QueueTicker(Game game) { }

        public static void RequestStartNext() => startNextPending = true;

        private int syncCounter;

        public override void GameComponentTick()
        {
            if (++syncCounter >= 60)
            {
                syncCounter = 0;
                ResearchQueueGroups.Sync();
            }

            if (!startNextPending) return;
            startNextPending = false;
            if (Current.ProgramState != ProgramState.Playing) return;
            if (Find.ResearchManager == null) return;
            if (ResearchQueue.Count == 0) return;

            if (Prefs.DevMode)
                Log.Message($"[BRM] deferred StartNext running, currentProj={Find.ResearchManager.currentProj?.defName ?? "null"}");
            ResearchQueue.StartNext();
        }
    }
}
