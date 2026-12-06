using System.Reflection;
using HarmonyLib;
using Verse;

namespace BetterResearchMenu
{
    [HarmonyPatch]
    public static class SemiRandomResearch_AnnounceCompletion_Patch
    {
        private const string ContinuedPackageId = "cruesoe.semirandompfork.continued";
        private const string ForkPackageId = "arodoid.semirandomprogression";

        private static MethodBase announceCompletion;

        public static bool Prepare()
        {
            if (announceCompletion != null) return true;
            if (!ModCompat.IsActive(ContinuedPackageId) && !ModCompat.IsActive(ForkPackageId)) return false;

            var type = AccessTools.TypeByName("CM_Semi_Random_Research.Patch_ResearchManager_FinishProject");
            announceCompletion = type == null ? null : AccessTools.Method(type, "AnnounceCompletion");
            if (announceCompletion == null)
                Log.Warning("[BetterResearchMenu] Semi Random Research is active but Patch_ResearchManager_FinishProject.AnnounceCompletion was not found, so a snooze will not stop it opening the research tab.");

            return announceCompletion != null;
        }

        public static MethodBase TargetMethod() => announceCompletion;

        public static bool Prefix() => !TriumphantResearchCompat.ResearchSnoozed;
    }
}
