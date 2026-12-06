using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace BetterResearchMenu
{
    public partial class MainTabWindow_BetterResearch
    {
        private const float BrowsePanelWidth = 264f;
        private const float BrowseButtonWidth = 76f;
        private const float BrowseButtonHeight = 22f;
        private const float BrowseRowGap = 4f;
        private const float BrowseChipHeight = 22f;
        private const float BrowseCheckHeight = 24f;

        private static Color ColorBrowseChipOff = new ColorInt(42, 44, 48).ToColor;
        private static Color ColorBrowseSeparator = new ColorInt(70, 72, 78).ToColor;

        private bool browseOpen;
        private bool browseReady = true;
        private bool browseSnoozed = true;
        private bool browseLocked = true;
        private bool browseOrphansOnly;
        private bool browseFoundationsOnly;
        private bool browseRandomOrder;
        private int browseShuffleSeed;
        private TechLevel browseEra = TechLevel.Undefined;
        private string browseSource;
        private string browseSourceLabel;
        private bool browseSourceVisibleCache;
        private bool browseDirty = true;
        private int browseReadyCount;
        private int browseSnoozedCount;
        private int browseLockedCount;
        private int browseIndex;
        private float browseListHeight;
        private float prevBrowseWidth;
        private float lastBrowseRefreshTime = -999f;
        private Vector2 browseScroll;
        private Rect browseButtonRect;
        private Rect browsePanelRect;
        private Rect browseExclRect;
        private readonly List<ResearchNode> browseResults = new List<ResearchNode>();

        private int advProgressFrame = -1;
        private float advProgressCache;

        private float AdvancementProgressThisFrame()
        {
            if (advProgressFrame != Time.frameCount)
            {
                advProgressFrame = Time.frameCount;
                advProgressCache = GetAdvancementProgress(out _, out _);
            }
            return advProgressCache;
        }

        private bool AdvanceButtonShowing =>
            LeftBarVisible && !BetterResearchMenuMod.settings.enableEmergence && AdvancementProgressThisFrame() >= 1f;

        private static bool SourceFilterVisible =>
            !BetterResearchMenuMod.settings.requireDevModeForSourceFilter || Prefs.DevMode;

        private static string SourceIdOf(ResearchProjectDef def) => def?.modContentPack?.PackageId ?? "";

        private static bool BrowseEligible(ResearchNode n) =>
            n != null && n.def != null && !n.isPhantom && !n.isGroupNode
            && n.state != NodeState.Hidden && !n.isFinishedCache;

        private static bool IsLockedNode(ResearchNode n) =>
            n.isLockedCache || IsResearchLockedByDiscovery(n.def);

        private static bool IsCollapsedNode(ResearchNode n) =>
            n.state == NodeState.Minimized || n.state == NodeState.Dot;

        private static bool IsOrphanNode(ResearchNode node)
        {
            if (node?.def == null) return false;
            for (int i = 0; i < node.nodeEdges.Count; i++)
            {
                var edge = node.nodeEdges[i];
                if (!edge.isGroupEdge && edge.to == node && edge.from.state != NodeState.Hidden) return false;
            }
            return true;
        }

        private void ToggleBrowsePanel()
        {
            browseOpen = !browseOpen;
            SoundDefOf.Click.PlayOneShotOnCamera();
            if (!browseOpen) return;
            selectedNode = null;
            selectedProject = null;
            selectionLocked = false;
            browseScroll = Vector2.zero;
            browseDirty = true;
        }

        private void OpenBrowseSourceMenu()
        {
            var counts = new Dictionary<string, int>();
            var names = new Dictionary<string, string>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (!BrowseEligible(n)) continue;
                string id = SourceIdOf(n.def);
                counts.TryGetValue(id, out int c);
                counts[id] = c + 1;
                if (!names.ContainsKey(id))
                    names[id] = n.def.modContentPack?.Name ?? "BRM_BrowseSourceUnknown".Translate().ToString();
            }

            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption("BRM_BrowseSourceAny".Translate(), delegate
                {
                    browseSource = null;
                    browseSourceLabel = null;
                    browseDirty = true;
                })
            };

            foreach (var kv in names.OrderBy(k => k.Value, StringComparer.OrdinalIgnoreCase))
            {
                string id = kv.Key;
                string name = kv.Value;
                options.Add(new FloatMenuOption(name + " (" + counts[id] + ")", delegate
                {
                    browseSource = id;
                    browseSourceLabel = name;
                    browseDirty = true;
                }));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private float LayoutBrowse(Rect inRect)
        {
            float x = (LeftBarVisible ? 35f : 0f) + 5f;
            float y = TopBarHeight + (!LeftBarVisible ? 4f : AdvanceButtonShowing ? 60f : 26f);
            browseButtonRect = new Rect(x, y, BrowseButtonWidth, BrowseButtonHeight);

            if (!browseOpen)
            {
                browsePanelRect = default;
                browseExclRect = browseButtonRect;
                return 0f;
            }

            float panelW = Mathf.Min(BrowsePanelWidth, inRect.width - x - 6f - RightPanelWidth - 220f);
            if (panelW < 150f)
            {
                browsePanelRect = default;
                browseExclRect = browseButtonRect;
                return 0f;
            }

            float top = browseButtonRect.yMax + 4f;
            float height = Mathf.Max(230f, inRect.height - BottomBarHeight - top - 6f);
            browsePanelRect = new Rect(x, top, panelW, height);
            browseExclRect = Rect.MinMaxRect(
                Mathf.Min(browseButtonRect.x, browsePanelRect.x),
                browseButtonRect.y,
                Mathf.Max(browseButtonRect.xMax, browsePanelRect.xMax),
                browsePanelRect.yMax);
            return browsePanelRect.xMax + 6f;
        }

        private void RefreshBrowseResults()
        {
            browseDirty = false;
            lastBrowseRefreshTime = Time.realtimeSinceStartup;
            var keep = browseIndex >= 0 && browseIndex < browseResults.Count ? browseResults[browseIndex].def : null;
            browseResults.Clear();
            browseReadyCount = 0;
            browseSnoozedCount = 0;
            browseLockedCount = 0;
            bool sourceFilter = SourceFilterVisible && browseSource != null;

            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (!BrowseEligible(n)) continue;

                bool locked = IsLockedNode(n);
                bool snoozed = !locked && IsCollapsedNode(n) && WasEverOpened(n);
                bool ready = !locked && !snoozed;

                if (locked) browseLockedCount++;
                else if (snoozed) browseSnoozedCount++;
                else if (ready) browseReadyCount++;

                if (!((locked && browseLocked) || (snoozed && browseSnoozed) || (ready && browseReady))) continue;
                if (browseEra != TechLevel.Undefined && n.def.techLevel != browseEra) continue;
                if (sourceFilter && SourceIdOf(n.def) != browseSource) continue;
                if (browseOrphansOnly && !IsOrphanNode(n)) continue;
                if (browseFoundationsOnly && !n.isFoundation) continue;
                browseResults.Add(n);
            }

            if (browseRandomOrder) browseResults.Sort(CompareBrowseShuffled);
            else browseResults.Sort(CompareBrowseRows);

            browseIndex = 0;
            if (keep == null) return;
            for (int i = 0; i < browseResults.Count; i++)
            {
                if (browseResults[i].def != keep) continue;
                browseIndex = i;
                return;
            }
        }

        private int ShuffleKey(ResearchProjectDef def)
        {
            unchecked
            {
                int h = def.defName.GetHashCode() ^ browseShuffleSeed;
                h *= -1640531527;
                return h ^ (h >> 15);
            }
        }

        private int CompareBrowseShuffled(ResearchNode a, ResearchNode b)
        {
            int ka = ShuffleKey(a.def);
            int kb = ShuffleKey(b.def);
            return ka != kb ? ka.CompareTo(kb) : string.CompareOrdinal(a.def.defName, b.def.defName);
        }

        private static int CompareBrowseRows(ResearchNode a, ResearchNode b)
        {
            int byEra = ((int)a.def.techLevel).CompareTo((int)b.def.techLevel);
            if (byEra != 0) return byEra;
            int byCost = a.def.Cost.CompareTo(b.def.Cost);
            if (byCost != 0) return byCost;
            return string.Compare(a.def.label, b.def.label, StringComparison.OrdinalIgnoreCase);
        }

        private void ScrollBrowseResultIntoView()
        {
            if (browseListHeight <= 0f) return;
            int visible = Mathf.Max(1, Mathf.FloorToInt(browseListHeight / SearchResultRowHeight));
            float maxScroll = Mathf.Max(0f, browseResults.Count * SearchResultRowHeight - visible * SearchResultRowHeight);
            float target = browseIndex * SearchResultRowHeight - (visible - 1) * SearchResultRowHeight * 0.5f;
            browseScroll.y = Mathf.Clamp(target, 0f, maxScroll);
        }

        private void CenterOnBrowseResult(bool scrollIntoView = true)
        {
            if (browseResults.Count == 0) return;
            browseIndex = Mathf.Clamp(browseIndex, 0, browseResults.Count - 1);
            if (scrollIntoView) ScrollBrowseResultIntoView();

            var node = browseResults[browseIndex];
            selectedNode = node;
            selectedProject = node.def;
            selectionLocked = true;
            EaseCameraTo(-node.pos);
            cachedCameraOffsets[$"{CurTab.defName}_{currentEra}_{GodModeReveal}"] = cameraTarget;
        }

        private void StepBrowseResult(int delta)
        {
            if (browseResults.Count == 0) return;
            browseIndex = (browseIndex + delta + browseResults.Count) % browseResults.Count;
            CenterOnBrowseResult();
        }

        private void DrawBrowse(Rect inRect)
        {
            if (Widgets.ButtonText(browseButtonRect, "BRM_Browse".Translate())) ToggleBrowsePanel();
            if (!browseOpen || browsePanelRect.width <= 0f)
            {
                TooltipHandler.TipRegion(browseButtonRect, "BRM_BrowseDesc".Translate());
                return;
            }

            bool showSource = SourceFilterVisible;
            if (browseSourceVisibleCache != showSource)
            {
                browseSourceVisibleCache = showSource;
                if (browseSource != null) browseDirty = true;
            }

            if (browseDirty || Time.realtimeSinceStartup - lastBrowseRefreshTime > NodeStateCountInterval)
                RefreshBrowseResults();

            Widgets.DrawBoxSolid(browsePanelRect, ColorSearchResultsBg);
            Widgets.DrawBox(browsePanelRect, 1);

            float x = browsePanelRect.x + 6f;
            float w = browsePanelRect.width - 12f;
            float y = browsePanelRect.y + 6f;

            float chipW = (w - BrowseRowGap * 2f) / 3f;
            if (BrowseChip(new Rect(x, y, chipW, BrowseChipHeight), "BRM_BrowseReady".Translate(), browseReadyCount, browseReady))
                { browseReady = !browseReady; browseDirty = true; }
            if (BrowseChip(new Rect(x + chipW + BrowseRowGap, y, chipW, BrowseChipHeight), "BRM_BrowseSnoozed".Translate(), browseSnoozedCount, browseSnoozed))
                { browseSnoozed = !browseSnoozed; browseDirty = true; }
            if (BrowseChip(new Rect(x + (chipW + BrowseRowGap) * 2f, y, chipW, BrowseChipHeight), "BRM_BrowseLocked".Translate(), browseLockedCount, browseLocked))
                { browseLocked = !browseLocked; browseDirty = true; }
            y += BrowseChipHeight + BrowseRowGap;

            float eraW = showSource ? (w - BrowseRowGap) / 2f : w;
            var eraRect = new Rect(x, y, eraW, BrowseChipHeight);
            string eraLabel = browseEra == TechLevel.Undefined
                ? "BRM_BrowseEraAny".Translate().ToString()
                : browseEra.ToStringHuman().CapitalizeFirst();
            using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleCenter))
            {
                string eraText = ("BRM_BrowseEra".Translate() + ": " + eraLabel).Truncate(eraW - 8f);
                if (Widgets.ButtonText(eraRect, eraText)) OpenBrowseEraMenu();
            }

            if (showSource)
            {
                var sourceRect = new Rect(x + eraW + BrowseRowGap, y, w - eraW - BrowseRowGap, BrowseChipHeight);
                string sourceLabel = browseSource == null
                    ? "BRM_BrowseSourceAny".Translate().ToString()
                    : browseSourceLabel ?? browseSource;
                using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleCenter))
                {
                    string sourceText = ("BRM_BrowseSource".Translate() + ": " + sourceLabel).Truncate(sourceRect.width - 8f);
                    if (Widgets.ButtonText(sourceRect, sourceText)) OpenBrowseSourceMenu();
                }
                TooltipHandler.TipRegion(sourceRect, "BRM_BrowseSourceDesc".Translate());
            }
            y += BrowseChipHeight + BrowseRowGap;

            var randomRect = new Rect(x, y, w, BrowseCheckHeight);
            bool randomWas = browseRandomOrder;
            using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft))
            {
                Widgets.CheckboxLabeled(randomRect, "BRM_BrowseRandomize".Translate(), ref browseRandomOrder);
            }
            TooltipHandler.TipRegion(randomRect, "BRM_BrowseRandomizeDesc".Translate());
            if (randomWas != browseRandomOrder)
            {
                if (browseRandomOrder) browseShuffleSeed = Environment.TickCount;
                browseDirty = true;
            }
            y += BrowseCheckHeight + BrowseRowGap;

            var orphanRect = new Rect(x, y, w, BrowseCheckHeight);
            bool orphansWas = browseOrphansOnly;
            using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft))
            {
                Widgets.CheckboxLabeled(orphanRect, "BRM_BrowseOrphans".Translate(), ref browseOrphansOnly);
            }
            TooltipHandler.TipRegion(orphanRect, "BRM_BrowseOrphansDesc".Translate());
            if (orphansWas != browseOrphansOnly) browseDirty = true;
            y += BrowseCheckHeight + BrowseRowGap;

            var foundationRect = new Rect(x, y, w, BrowseCheckHeight);
            bool foundationsWas = browseFoundationsOnly;
            using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft))
            {
                Widgets.CheckboxLabeled(foundationRect, "BRM_BrowseFoundations".Translate(), ref browseFoundationsOnly);
            }
            TooltipHandler.TipRegion(foundationRect, "BRM_BrowseFoundationsDesc".Translate());
            if (foundationsWas != browseFoundationsOnly) browseDirty = true;
            y += BrowseCheckHeight + BrowseRowGap;

            Widgets.DrawLineHorizontal(x, y, w, ColorBrowseSeparator);
            y += 6f;

            var countRect = new Rect(x, y, w - 40f, 18f);
            using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleLeft))
            {
                GUI.color = ColorNodeStateSummary;
                Widgets.Label(countRect, "BRM_BrowseResults".Translate(browseResults.Count));
                GUI.color = Color.white;
            }

            if (browseResults.Count > 0)
            {
                var nextRect = new Rect(x + w - 18f, y, 18f, 18f);
                var prevRect = new Rect(nextRect.x - 20f, y, 18f, 18f);
                if (Widgets.ButtonImage(prevRect, TexPreviousResult)) StepBrowseResult(-1);
                if (Widgets.ButtonImage(nextRect, TexNextResult)) StepBrowseResult(1);
            }
            y += 22f;

            var listRect = new Rect(browsePanelRect.x + 2f, y, browsePanelRect.width - 4f,
                Mathf.Max(0f, browsePanelRect.yMax - y - 4f));
            browseListHeight = listRect.height;
            DrawBrowseResults(listRect);
        }

        private bool BrowseChip(Rect rect, string label, int count, bool active)
        {
            var back = active ? ColorSearchResultSelected : Mouse.IsOver(rect) ? ColorSearchResultHover : ColorBrowseChipOff;
            Widgets.DrawBoxSolid(rect, back);
            using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleCenter))
            {
                GUI.color = active ? Color.white : ColorNodeStateSummary;
                Widgets.Label(rect, label + " " + count);
                GUI.color = Color.white;
            }
            return Widgets.ButtonInvisible(rect);
        }

        private void DrawBrowseResults(Rect rect)
        {
            if (rect.height < SearchResultRowHeight) return;
            if (browseResults.Count == 0)
            {
                using (new TextBlock(GameFont.Tiny, TextAnchor.UpperCenter))
                {
                    GUI.color = ColorNodeStateSummary;
                    Widgets.Label(rect.ContractedBy(8f), "BRM_BrowseNoResults".Translate());
                    GUI.color = Color.white;
                }
                return;
            }

            float contentHeight = browseResults.Count * SearchResultRowHeight;
            bool needsScroll = contentHeight > rect.height;
            var viewRect = new Rect(0f, 0f, rect.width - (needsScroll ? 16f : 0f), contentHeight);
            var activeProjects = GetActiveProjectsCached(CurTab);

            Widgets.BeginScrollView(rect, ref browseScroll, viewRect);
            for (int i = 0; i < browseResults.Count; i++)
            {
                var node = browseResults[i];
                var rowRect = new Rect(0f, i * SearchResultRowHeight, viewRect.width, SearchResultRowHeight);
                DrawResultRow(rowRect, node, i == browseIndex, activeProjects);
                if (!Widgets.ButtonInvisible(rowRect)) continue;
                if (ResultRowModifierAction(node)) continue;
                browseIndex = i;
                CenterOnBrowseResult(false);
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            Widgets.EndScrollView();
        }

        private void OpenBrowseEraMenu()
        {
            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption("BRM_BrowseEraAny".Translate(), delegate
                {
                    browseEra = TechLevel.Undefined;
                    browseDirty = true;
                })
            };

            var present = new HashSet<TechLevel>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (BrowseEligible(nodes[i])) present.Add(nodes[i].def.techLevel);
            }

            foreach (var level in AllTechLevels)
            {
                if (!present.Contains(level)) continue;
                var captured = level;
                options.Add(new FloatMenuOption(captured.ToStringHuman().CapitalizeFirst(), delegate
                {
                    browseEra = captured;
                    browseDirty = true;
                }));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }
    }
}
