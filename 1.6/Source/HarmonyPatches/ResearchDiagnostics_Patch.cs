using HarmonyLib;
using RimWorld;
using Verse;

namespace BetterResearchMenu
{
    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.SetCurrentProject))]
    public static class ResearchManager_SetCurrentProject_Diagnostic
    {
        public static void Postfix(ResearchManager __instance, ResearchProjectDef proj)
        {
            if (!Prefs.DevMode || Current.ProgramState != ProgramState.Playing) return;
            Log.Message($"[BRM] SetCurrentProject({proj?.defName ?? "null"}) baseCost={proj?.baseCost} -> currentProj={__instance.currentProj?.defName ?? "null"}");
        }
    }

    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.StopProject))]
    public static class ResearchManager_StopProject_Diagnostic
    {
        public static void Postfix(ResearchProjectDef proj)
        {
            if (!Prefs.DevMode || Current.ProgramState != ProgramState.Playing) return;
            Log.Message($"[BRM] StopProject({proj?.defName ?? "null"})");
        }
    }
}
