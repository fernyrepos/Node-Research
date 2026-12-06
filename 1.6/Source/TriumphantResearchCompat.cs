using System;
using HarmonyLib;
using Verse;

namespace BetterResearchMenu
{
    [StaticConstructorOnStartup]
    public static class TriumphantResearchCompat
    {
        public const string PackageId = "ferny.TriumphantResearch";

        private static Func<bool> isSnoozed;

        public static bool Active => isSnoozed != null;

        static TriumphantResearchCompat()
        {
            if (!ModCompat.IsActive(PackageId)) return;

            var tracker = AccessTools.TypeByName("TriumphantResearch.ResearchSnoozeTracker");
            if (tracker == null)
            {
                Log.Warning("[BetterResearchMenu] Triumphant Research is active but TriumphantResearch.ResearchSnoozeTracker was not found, so its snooze will not carry over.");
                return;
            }

            var getter = AccessTools.PropertyGetter(tracker, "IsSnoozed");
            if (getter == null || !getter.IsStatic || getter.ReturnType != typeof(bool))
            {
                Log.Warning("[BetterResearchMenu] Triumphant Research's ResearchSnoozeTracker.IsSnoozed was not found, so its snooze will not carry over.");
                return;
            }

            isSnoozed = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter, false);
            if (isSnoozed == null)
                Log.Warning("[BetterResearchMenu] Could not bind Triumphant Research's ResearchSnoozeTracker.IsSnoozed, so its snooze will not carry over.");
        }

        public static bool ResearchSnoozed
        {
            get
            {
                if (isSnoozed == null) return false;
                try
                {
                    return isSnoozed();
                }
                catch (Exception ex)
                {
                    isSnoozed = null;
                    Log.Error("[BetterResearchMenu] Triumphant Research's snooze check failed, so it will be ignored from now on: " + ex);
                    return false;
                }
            }
        }
    }
}
