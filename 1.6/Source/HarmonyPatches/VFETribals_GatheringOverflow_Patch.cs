using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace BetterResearchMenu
{
    [HarmonyPatch]
    public static class VFETribals_GatheringOverflow_Patch
    {
        public static bool Prepare() => ModsConfig.IsActive("oskarpotocki.vfe.tribals");

        public static IEnumerable<MethodBase> TargetMethods()
        {
            var type = AccessTools.TypeByName("VFETribals.RitualOutcomeEffectWorker_TribalGathering");
            var method = type == null ? null : AccessTools.Method(type, "Apply");
            if (method == null)
            {
                Log.Warning("[BetterResearchMenu] VFE Tribals is active but RitualOutcomeEffectWorker_TribalGathering.Apply "
                    + "was not found; gathering research overflow will not carry to the queue.");
                yield break;
            }
            yield return method;
        }

        public static void Prefix() => GatheringOverflow.Begin();

        public static void Postfix() => GatheringOverflow.End();
    }

    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    public static class ResearchManager_FinishProject_GatheringOverflow_Patch
    {
        public static void Prefix(ResearchProjectDef proj) => GatheringOverflow.NoteFinish(proj);
    }

    public static class GatheringOverflow
    {
        private static bool active;
        private static float pending;

        public static void Begin()
        {
            active = true;
            pending = 0f;
        }

        public static void NoteFinish(ResearchProjectDef proj)
        {
            if (!active || proj == null || proj.baseCost <= 0f) return;
            float over = Find.ResearchManager.GetProgress(proj) - proj.Cost;
            if (over > 0f) pending += over;
        }

        public static void End()
        {
            if (!active) return;
            active = false;
            float carry = pending;
            pending = 0f;
            if (carry >= 1f) Distribute(carry);
        }

        private static bool CanReceive(ResearchProjectDef proj) =>
            proj != null && proj.baseCost > 0f && proj.CanStartNow
            && (proj.techLevel == TechLevel.Animal || proj.techLevel == TechLevel.Neolithic);

        private static void Distribute(float carry)
        {
            var manager = Find.ResearchManager;
            var queue = ResearchQueue.Projects();
            var spent = new List<string>();

            for (int i = 0; i < queue.Count && carry >= 1f; i++)
            {
                var proj = queue[i];
                if (!CanReceive(proj)) continue;

                float need = proj.Cost - manager.GetProgress(proj);
                if (need <= 0f) continue;

                float give = Mathf.Min(need, carry);
                manager.progress[proj] = manager.GetProgress(proj) + give;
                carry -= give;
                spent.Add(proj.LabelCap + " +" + Mathf.RoundToInt(give));

                if (proj.IsFinished) manager.FinishProject(proj, false, null, true);
            }

            if (spent.Count == 0) return;
            Messages.Message("BRM_GatheringOverflow".Translate(string.Join(", ", spent)),
                MessageTypeDefOf.PositiveEvent, false);
        }
    }
}
