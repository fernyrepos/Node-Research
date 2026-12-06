using System.Collections.Generic;
using RimWorld;
using Verse;

namespace BetterResearchMenu
{
    public static class ResearchQueueGroups
    {
        private static Dictionary<ResearchProjectDef, List<ResearchProjectDef>> childMap;
        private static readonly Dictionary<ResearchProjectDef, List<ResearchProjectDef>> subtreeCache = new Dictionary<ResearchProjectDef, List<ResearchProjectDef>>();

        public static List<string> Roots => State.queueGroupRoots ??= new List<string>();
        public static Dictionary<string, string> GroupOf => State.queueGroupOf ??= new Dictionary<string, string>();
        public static HashSet<string> Collapsed => State.queueGroupsCollapsed ??= new HashSet<string>();

        private static Dictionary<ResearchProjectDef, List<ResearchProjectDef>> ChildMap
        {
            get
            {
                if (childMap != null) return childMap;
                childMap = new Dictionary<ResearchProjectDef, List<ResearchProjectDef>>();
                foreach (var def in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                {
                    if (def.prerequisites == null) continue;
                    foreach (var prereq in def.prerequisites)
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

        public static bool HasChildren(ResearchProjectDef def) =>
            def != null && ChildMap.TryGetValue(def, out var list) && list.Count > 0;

        public static List<ResearchProjectDef> Subtree(ResearchProjectDef root)
        {
            if (root == null) return new List<ResearchProjectDef>();
            if (subtreeCache.TryGetValue(root, out var cached)) return cached;

            var ordered = new List<ResearchProjectDef>();
            var seen = new HashSet<ResearchProjectDef> { root };
            var frontier = new List<ResearchProjectDef> { root };
            while (frontier.Count > 0)
            {
                var next = new List<ResearchProjectDef>();
                foreach (var node in frontier)
                {
                    if (!ChildMap.TryGetValue(node, out var children)) continue;
                    foreach (var child in children)
                    {
                        if (!seen.Add(child)) continue;
                        ordered.Add(child);
                        next.Add(child);
                    }
                }
                frontier = next;
            }
            subtreeCache[root] = ordered;
            return ordered;
        }

        public static bool IsFollowed(ResearchProjectDef def) => def != null && Roots.Contains(def.defName);

        public static string GroupRootOf(ResearchProjectDef def) =>
            def != null && GroupOf.TryGetValue(def.defName, out var root) ? root : null;

        public static bool IsCollapsed(string root) => Collapsed.Contains(root);

        public static void ToggleCollapsed(string root)
        {
            if (!Collapsed.Remove(root)) Collapsed.Add(root);
        }

        public static void AddGroup(ResearchProjectDef root)
        {
            if (root == null || Roots.Contains(root.defName)) return;
            Roots.Add(root.defName);
            Sync(true);
        }

        public static void RemoveGroup(string root)
        {
            if (root == null) return;
            Roots.Remove(root);
            Collapsed.Remove(root);
            var members = new List<string>();
            foreach (var pair in GroupOf)
                if (pair.Value == root) members.Add(pair.Key);
            foreach (var member in members)
            {
                GroupOf.Remove(member);
                ResearchQueue.DefNames.Remove(member);
            }
        }

        private static bool IsDiscovered(string defName) =>
            State.openedNodes != null && State.openedNodes.Contains(defName);

        private static bool IsSnoozed(string defName) =>
            State.snoozedNodes != null && State.snoozedNodes.Contains(defName);

        private static float lastSyncTime = -99f;
        private const float SyncInterval = 0.4f;

        public static void Sync(bool force = false)
        {
            if (!force && UnityEngine.Time.realtimeSinceStartup - lastSyncTime < SyncInterval) return;
            lastSyncTime = UnityEngine.Time.realtimeSinceStartup;
            if (Current.ProgramState != ProgramState.Playing) return;
            if (Current.Game?.researchManager == null) return;

            var queue = ResearchQueue.DefNames;

            string activeName = Find.ResearchManager.currentProj?.defName;
            if (State.queueActive != null && State.queueActive != activeName) State.queueActive = null;
            var stale = new List<string>();
            foreach (var pair in GroupOf)
            {
                if (pair.Key == activeName && Roots.Contains(pair.Value)) continue;
                if (!Roots.Contains(pair.Value) || !queue.Contains(pair.Key)) stale.Add(pair.Key);
            }
            foreach (var member in stale) GroupOf.Remove(member);

            for (int i = Roots.Count - 1; i >= 0; i--)
            {
                var rootDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(Roots[i]);
                if (rootDef == null)
                {
                    Roots.RemoveAt(i);
                    continue;
                }

                var candidates = Subtree(rootDef);
                for (int c = -1; c < candidates.Count; c++)
                {
                    var candidate = c < 0 ? rootDef : candidates[c];
                    string name = candidate.defName;
                    bool mine = GroupOf.TryGetValue(name, out var owner) && owner == Roots[i];

                    if (IsSnoozed(name))
                    {
                        if (mine)
                        {
                            GroupOf.Remove(name);
                            queue.Remove(name);
                        }
                        continue;
                    }

                    if (!IsDiscovered(name)) continue;
                    if (c >= 0 && !candidate.CanStartNow) continue;
                    if (queue.Contains(name)) continue;
                    if (!ResearchQueue.CanQueue(candidate, out _)) continue;

                    queue.Add(name);
                    GroupOf[name] = Roots[i];
                }
            }

            Regroup();
        }

        private static void Regroup()
        {
            var queue = ResearchQueue.DefNames;
            var ordered = new List<string>(queue.Count);
            var emitted = new HashSet<string>();

            for (int i = 0; i < queue.Count; i++)
            {
                string name = queue[i];
                if (!emitted.Add(name)) continue;

                if (!GroupOf.TryGetValue(name, out var root))
                {
                    ordered.Add(name);
                    continue;
                }

                for (int j = i; j < queue.Count; j++)
                {
                    string other = queue[j];
                    if (!GroupOf.TryGetValue(other, out var otherRoot) || otherRoot != root) continue;
                    if (other != name && !emitted.Add(other)) continue;
                    ordered.Add(other);
                }
            }

            queue.Clear();
            queue.AddRange(ordered);
        }
    }
}
