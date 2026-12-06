using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Sound;

namespace BetterResearchMenu
{
    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    public static class ResearchManager_FinishProject_Patch
    {
        public static void Postfix(ResearchProjectDef proj, Pawn researcher)
        {
            if (BetterResearchMenuMod.settings.collapseOnCompletion)
            {
                State.nodeStates[proj.defName] = NodeState.Minimized;
                State.expandedNodeOrder.Remove(proj.defName);
            }

            bool snoozed = TriumphantResearchCompat.ResearchSnoozed;

            bool isEmergence = proj.HasModExtension<EmergenceExtension>();
            if (isEmergence)
            {
                var ext = proj.GetModExtension<EmergenceExtension>();
                Faction.OfPlayer.def.techLevel = ext.targetLevel;
                if (!snoozed) Find.WindowStack.Add(new Window_TechAdvance(ext.targetLevel));
                DefsOf.BRM_Advancement.PlayOneShotOnCamera();
                VFETribalsCompat.GrantCornerstonePoint();
                if (Find.WindowStack.WindowOfType<MainTabWindow_BetterResearch>() is MainTabWindow_BetterResearch win)
                    win.ForceEra(TechLevel.Undefined, fastForward: true);
                else
                    MainTabWindow_BetterResearch.RequestFastForward();
            }

            if (!isEmergence && Current.ProgramState == ProgramState.Playing)
            {
                ResearchQueue.Remove(proj);
                var manager = Find.ResearchManager;
                if (Prefs.DevMode)
                    Log.Message($"[BRM] FinishProject({proj.defName}): current={manager.currentProj?.defName ?? "null"} queue=[{string.Join(", ", ResearchQueue.DefNames)}] snoozed={snoozed}");
                if (manager.currentProj == null || manager.currentProj == proj)
                {
                    QueueTicker.RequestStartNext();
                }
                else if (Prefs.DevMode)
                    Log.Message("[BRM] FinishProject: StartNext skipped, currentProj is neither null nor the finished project");
            }

            if (!isEmergence && !snoozed && Find.TickManager.TicksGame > 0 && BetterResearchMenuMod.settings.autoOpenMenuOnFinish && Current.ProgramState == ProgramState.Playing)
            {
                LongEventHandler.ExecuteWhenFinished(() =>
                    Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Research));
            }

            if (snoozed && Current.ProgramState == ProgramState.Playing && Find.GameInitData == null && Find.TickManager.TicksGame > 0)
            {
                string text = "BRM_ResearchFinishedMessage".Translate(proj.LabelCap);
                if (researcher != null)
                    Messages.Message(text, researcher, MessageTypeDefOf.PositiveEvent);
                else
                    Messages.Message(text, MessageTypeDefOf.PositiveEvent);
            }
        }
    }
}
