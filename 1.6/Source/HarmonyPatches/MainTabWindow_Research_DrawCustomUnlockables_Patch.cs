using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace BetterResearchMenu
{
    [HarmonyPatch(typeof(MainTabWindow_Research), "DrawCustomUnlockables")]
    public static class MainTabWindow_Research_DrawCustomUnlockables_Patch
    {
        public static void Postfix(ref float __result, Rect rect, ResearchProjectDef project)
        {
            var below = new Rect(rect.x, rect.yMin + __result, rect.width, Mathf.Max(0f, rect.height - __result));
            __result += HiddenUnlocks.Draw(below, project);
        }
    }

    public static class HiddenUnlocks
    {
        private static Dictionary<ResearchProjectDef, List<ResearchProjectDef>> childMap;
        private static readonly List<ResearchProjectDef> buffer = new List<ResearchProjectDef>();

        private static Dictionary<ResearchProjectDef, List<ResearchProjectDef>> ChildMap
        {
            get
            {
                if (childMap != null) return childMap;
                childMap = new Dictionary<ResearchProjectDef, List<ResearchProjectDef>>();
                foreach (var def in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                {
                    var prereqs = MainTabWindow_BetterResearch.EffectivePrereqs(def);
                    if (prereqs == null) continue;
                    foreach (var prereq in prereqs)
                    {
                        if (prereq == null) continue;
                        if (!childMap.TryGetValue(prereq, out var list))
                        {
                            list = new List<ResearchProjectDef>();
                            childMap[prereq] = list;
                        }
                        if (!list.Contains(def)) list.Add(def);
                    }
                }
                return childMap;
            }
        }

        public static bool IsHiddenReveal(ResearchProjectDef def)
        {
            if (def == null || def.IsFinished || def.IsHidden) return false;
            if (def.HasModExtension<EmergenceExtension>()) return false;
            if (MainTabWindow_BetterResearch.IsResearchLockedByDiscovery(def)) return false;

            var settings = BetterResearchMenuMod.settings;
            if (settings.foundationsAlwaysVisible && def.IsFoundation()) return false;
            if (settings.restrictViewingFutureTechLevels && def.techLevel > Faction.OfPlayer.def.techLevel) return true;
            if (settings.restrictViewingFutureProjects && !def.PrerequisitesCompleted) return true;
            return false;
        }

        private static int Compare(ResearchProjectDef a, ResearchProjectDef b)
        {
            int byEra = ((int)a.techLevel).CompareTo((int)b.techLevel);
            if (byEra != 0) return byEra;
            return string.Compare(a.label, b.label, StringComparison.OrdinalIgnoreCase);
        }

        public static float Draw(Rect rect, ResearchProjectDef project)
        {
            if (project == null || !BetterResearchMenuMod.settings.listHiddenUnlocks) return 0f;
            if (MainTabWindow_BetterResearch.GodModeReveal) return 0f;
            if (!ChildMap.TryGetValue(project, out var children)) return 0f;

            buffer.Clear();
            for (int i = 0; i < children.Count; i++)
            {
                if (IsHiddenReveal(children[i])) buffer.Add(children[i]);
            }
            if (buffer.Count == 0) return 0f;
            buffer.Sort(Compare);

            float yMin = rect.yMin;
            Widgets.LabelCacheHeight(ref rect, "BRM_RevealsResearch".Translate() + ":");
            rect.x += 6f;
            rect.yMin += rect.height;
            for (int i = 0; i < buffer.Count; i++)
            {
                var def = buffer[i];
                Widgets.LabelCacheHeight(ref rect, def.LabelCap.ToString().Colorize(ColoredText.SubtleGrayColor));
                rect.yMin += rect.height;
            }
            buffer.Clear();
            return rect.yMin - yMin;
        }
    }
}
