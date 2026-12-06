using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace BetterResearchMenu
{
    [HotSwappable]
    public class BetterResearchMenuMod : Mod
    {
        public static BetterResearchMenuSettings settings;

        public static BetterResearchMenuMod instance;

        private enum SettingsTab
        {
            General,
            Graph,
            Emergence,
            Interface,
        }

        private SettingsTab activeTab = SettingsTab.General;
        private readonly List<TabRecord> tabRecords = new List<TabRecord>();
        private Vector2 scrollPos;
        private float scrollHeight = 9999999f;

        public BetterResearchMenuMod(ModContentPack pack) : base(pack)
        {
            settings = GetSettings<BetterResearchMenuSettings>();
            instance = this;
            new Harmony("BetterResearchMenuMod").PatchAll(System.Reflection.Assembly.GetExecutingAssembly());
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var footerRect = new Rect(inRect.x, inRect.yMax - 34f, inRect.width, 30f);
            var tabRect = inRect;
            tabRect.yMin += 32f;
            tabRect.yMax -= 40f;

            tabRecords.Clear();
            AddTab(SettingsTab.General, "BRM_TabGeneral");
            AddTab(SettingsTab.Graph, "BRM_TabGraph");
            AddTab(SettingsTab.Emergence, "BRM_TabEmergence");
            AddTab(SettingsTab.Interface, "BRM_TabInterface");

            Widgets.DrawMenuSection(tabRect);
            TabDrawer.DrawTabs(tabRect, tabRecords);

            var inner = tabRect.ContractedBy(12f);
            var viewRect = new Rect(0f, 0f, inner.width - 30f, scrollHeight);
            Widgets.BeginScrollView(inner, ref scrollPos, viewRect);
            var ls = new Listing_Standard();
            ls.maxOneColumn = true;
            ls.Begin(viewRect);
            var startY = ls.curY;

            switch (activeTab)
            {
                case SettingsTab.General: DoGeneralTab(ls); break;
                case SettingsTab.Graph: DoGraphTab(ls); break;
                case SettingsTab.Emergence: DoEmergenceTab(ls); break;
                default: DoInterfaceTab(ls); break;
            }

            scrollHeight = ls.curY - startY;
            ls.End();
            Widgets.EndScrollView();

            DoResetButton(footerRect);
        }

        private void AddTab(SettingsTab tab, string labelKey)
        {
            tabRecords.Add(new TabRecord(labelKey.Translate(), delegate
            {
                if (activeTab == tab) return;
                activeTab = tab;
                scrollPos = Vector2.zero;
                scrollHeight = 9999999f;
            }, activeTab == tab));
        }

        private void DoGeneralTab(Listing_Standard ls)
        {
            ls.CheckboxLabeled("BRM_RestrictResearchTechLevel".Translate(), ref settings.restrictResearchToTechLevel);
            ls.CheckboxLabeled("BRM_RestrictViewingFutureTechLevels".Translate(), ref settings.restrictViewingFutureTechLevels);
            ls.CheckboxLabeled("BRM_RestrictViewingFutureProjects".Translate(), ref settings.restrictViewingFutureProjects);
            ls.CheckboxLabeled("BRM_FoundationsAlwaysVisible".Translate(), ref settings.foundationsAlwaysVisible, "BRM_FoundationsAlwaysVisibleDesc".Translate());

            ls.Gap();
            ls.CheckboxLabeled("BRM_ExemptRecollapsedNodesFromAutoOpen".Translate(), ref settings.exemptRecollapsedNodesFromAutoOpen);
            ls.Label("BRM_AutoOpenRate".Translate(settings.autoOpenRate.ToString("F1")));
            settings.autoOpenRate = ls.Slider(settings.autoOpenRate, 0f, 1f);

            ls.Gap();
            ls.CheckboxLabeled("BRM_RevealAllInGodMode".Translate(), ref settings.revealAllInGodMode);
            ls.CheckboxLabeled("BRM_RevealMysteryNodeOnHover".Translate(), ref settings.revealMysteryNodeOnHover);

            ls.Gap();
            ls.CheckboxLabeled("BRM_HideDiscoveryLockedNodes".Translate(), ref settings.hideDiscoveryLockedNodes);
            ls.CheckboxLabeled("BRM_ObscureDiscoveryLockedNodeDetails".Translate(), ref settings.obscureDiscoveryLockedNodeDetails);
        }

        private void DoGraphTab(Listing_Standard ls)
        {
            ls.CheckboxLabeled("BRM_DynamicScalingMode".Translate(), ref settings.dynamicScalingMode, "BRM_DynamicScalingModeDesc".Translate());
            ls.CheckboxLabeled("BRM_ShowHistoricalPrerequisites".Translate(), ref settings.showHistoricalPrerequisites, "BRM_ShowHistoricalPrerequisitesDesc".Translate());
            ls.CheckboxLabeled("BRM_ZoomToCursor".Translate(), ref settings.zoomToCursor, "BRM_ZoomToCursorDesc".Translate());
            ls.CheckboxLabeled("BRM_PinRightPanel".Translate(), ref settings.pinRightPanel, "BRM_PinRightPanelDesc".Translate());
            ls.CheckboxLabeled("BRM_RequireDevModeForSourceFilter".Translate(), ref settings.requireDevModeForSourceFilter, "BRM_RequireDevModeForSourceFilterDesc".Translate());
            ls.CheckboxLabeled("BRM_EnableAnimations".Translate(), ref settings.enableAnimations, "BRM_EnableAnimationsDesc".Translate());
            ls.CheckboxLabeled("BRM_EnableGroupClouds".Translate(), ref settings.enableGroupClouds, "BRM_EnableGroupCloudsDesc".Translate());
            if (settings.enableGroupClouds)
            {
                ls.Label("BRM_GroupCloudCohesion".Translate() + ": " + settings.groupCloudCohesion.ToStringPercent("F0"),
                    -1f, "BRM_GroupCloudCohesionDesc".Translate());
                settings.groupCloudCohesion = Widgets.HorizontalSlider(ls.GetRect(22f), settings.groupCloudCohesion, 0f, 3f, false);
            }

            ls.Gap();
            ls.CheckboxLabeled("BRM_StartCollapsed".Translate(), ref settings.startCollapsed);
            ls.CheckboxLabeled("BRM_NeverCollapseFoundations".Translate(), ref settings.neverCollapseFoundations);
            ls.CheckboxLabeled("BRM_CollapseOnCompletion".Translate(), ref settings.collapseOnCompletion);
            ls.CheckboxLabeled("BRM_MakeRecollapsedNodesRed".Translate(), ref settings.makeRecollapsedNodesRed);

            var maxNodesStr = settings.maxExpandedNodes <= 0 ? "BRM_Infinite".Translate().ToString() : settings.maxExpandedNodes.ToString();
            ls.Label("BRM_MaxExpandedNodes".Translate(maxNodesStr));
            settings.maxExpandedNodes = (int)ls.Slider(settings.maxExpandedNodes, -1, 100);
        }

        private void DoEmergenceTab(Listing_Standard ls)
        {
            ls.CheckboxLabeled("BRM_EnableTechAdvancement".Translate(), ref settings.enableTechAdvancement);

            string currentAdvancementLabel = settings.advancementTiedTo switch
            {
                AdvancementType.Foundations => "BRM_Foundations".Translate().ToString(),
                AdvancementType.EraCompletion => "BRM_EraCompletion".Translate().ToString(),
                _ => settings.advancementTiedTo.ToString()
            };

            if (ls.ButtonText("BRM_AdvancementTiedTo".Translate(currentAdvancementLabel)))
            {
                Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
                {
                    new FloatMenuOption("BRM_Foundations".Translate(), () => settings.advancementTiedTo = AdvancementType.Foundations),
                    new FloatMenuOption("BRM_EraCompletion".Translate(), () => settings.advancementTiedTo = AdvancementType.EraCompletion)
                }));
            }

            if (settings.advancementTiedTo == AdvancementType.EraCompletion)
            {
                ls.Label("BRM_EraCompletionPercentage".Translate(settings.eraCompletionPercentage.ToStringPercent()));
                settings.eraCompletionPercentage = ls.Slider(settings.eraCompletionPercentage, 0.1f, 1f);
            }

            if (ModCompat.IsActive("OskarPotocki.VFE.Tribals"))
            {
                ls.Gap();
                ls.CheckboxLabeled("BRM_DisableVFETribalsAdvancement".Translate(), ref settings.disableVFETribalsAdvancement);
            }

            ls.Gap();
            ls.CheckboxLabeled("BRM_EnableEmergence".Translate(), ref settings.enableEmergence);
            if (!settings.enableEmergence) return;

            ls.CheckboxLabeled("BRM_HideFinishedEmergenceNodes".Translate(), ref settings.hideFinishedEmergenceNodes,
                "BRM_HideFinishedEmergenceNodesDesc".Translate());

            ls.Gap();
            EmergenceCostField(ls, "BRM_EmergenceCostNeolithic", ref settings.emergenceCostNeolithic);
            EmergenceCostField(ls, "BRM_EmergenceCostMedieval", ref settings.emergenceCostMedieval);
            EmergenceCostField(ls, "BRM_EmergenceCostIndustrial", ref settings.emergenceCostIndustrial);
            EmergenceCostField(ls, "BRM_EmergenceCostSpacer", ref settings.emergenceCostSpacer);
            EmergenceCostField(ls, "BRM_EmergenceCostUltra", ref settings.emergenceCostUltra);
            EmergenceCostField(ls, "BRM_EmergenceCostArchotech", ref settings.emergenceCostArchotech);
        }

        private static void EmergenceCostField(Listing_Standard ls, string labelKey, ref float value)
        {
            ls.Label(labelKey.Translate());
            string buffer = value.ToString();
            ls.TextFieldNumeric(ref value, ref buffer);
        }

        private void DoInterfaceTab(Listing_Standard ls)
        {
            ls.CheckboxLabeled("BRM_AutoOpenMenuOnFinish".Translate(), ref settings.autoOpenMenuOnFinish);
            ls.CheckboxLabeled("BRM_ForbidVanillaMenu".Translate(), ref settings.forbidVanillaMenu);
            ls.CheckboxLabeled("BRM_HideUnlockedWithSection".Translate(), ref settings.hideUnlockedWithSection);
            ls.CheckboxLabeled("BRM_ListHiddenUnlocks".Translate(), ref settings.listHiddenUnlocks, "BRM_ListHiddenUnlocksDesc".Translate());
        }

        private void DoResetButton(Rect rect)
        {
            var buttonRect = new Rect(rect.xMax - 220f, rect.y, 220f, rect.height);
            if (!Widgets.ButtonText(buttonRect, "BRM_ResetToDefault".Translate())) return;

            Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
            {
                new FloatMenuOption("BRM_ResetThisTab".Translate(TabLabel(activeTab)), delegate
                {
                    ResetTab(activeTab);
                    settings.Write();
                }),
                new FloatMenuOption("BRM_ResetAll".Translate(), ConfirmResetAll),
            }));
        }

        private static void ConfirmResetAll()
        {
            var dialog = Dialog_MessageBox.CreateConfirmation("BRM_ResetAllConfirm".Translate(), ResetAll, true);
            dialog.layer = WindowLayer.Super;
            Find.WindowStack.Add(dialog);
        }

        private static string TabLabel(SettingsTab tab)
        {
            switch (tab)
            {
                case SettingsTab.General: return "BRM_TabGeneral".Translate();
                case SettingsTab.Graph: return "BRM_TabGraph".Translate();
                case SettingsTab.Emergence: return "BRM_TabEmergence".Translate();
                default: return "BRM_TabInterface".Translate();
            }
        }

        private static void ResetAll()
        {
            foreach (SettingsTab tab in Enum.GetValues(typeof(SettingsTab)))
            {
                ResetTab(tab);
            }
            settings.Write();
        }

        private static void ResetTab(SettingsTab tab)
        {
            var d = new BetterResearchMenuSettings();
            switch (tab)
            {
                case SettingsTab.General:
                    settings.restrictResearchToTechLevel = d.restrictResearchToTechLevel;
                    settings.restrictViewingFutureTechLevels = d.restrictViewingFutureTechLevels;
                    settings.restrictViewingFutureProjects = d.restrictViewingFutureProjects;
                    settings.foundationsAlwaysVisible = d.foundationsAlwaysVisible;
                    settings.exemptRecollapsedNodesFromAutoOpen = d.exemptRecollapsedNodesFromAutoOpen;
                    settings.autoOpenRate = d.autoOpenRate;
                    settings.revealAllInGodMode = d.revealAllInGodMode;
                    settings.revealMysteryNodeOnHover = d.revealMysteryNodeOnHover;
                    settings.hideDiscoveryLockedNodes = d.hideDiscoveryLockedNodes;
                    settings.obscureDiscoveryLockedNodeDetails = d.obscureDiscoveryLockedNodeDetails;
                    break;

                case SettingsTab.Graph:
                    settings.dynamicScalingMode = d.dynamicScalingMode;
                    settings.showHistoricalPrerequisites = d.showHistoricalPrerequisites;
                    settings.zoomToCursor = d.zoomToCursor;
                    settings.pinRightPanel = d.pinRightPanel;
                    settings.requireDevModeForSourceFilter = d.requireDevModeForSourceFilter;
                    settings.enableAnimations = d.enableAnimations;
                    settings.enableGroupClouds = d.enableGroupClouds;
                    settings.groupCloudCohesion = d.groupCloudCohesion;
                    settings.startCollapsed = d.startCollapsed;
                    settings.neverCollapseFoundations = d.neverCollapseFoundations;
                    settings.collapseOnCompletion = d.collapseOnCompletion;
                    settings.makeRecollapsedNodesRed = d.makeRecollapsedNodesRed;
                    settings.maxExpandedNodes = d.maxExpandedNodes;
                    break;

                case SettingsTab.Emergence:
                    settings.enableTechAdvancement = d.enableTechAdvancement;
                    settings.advancementTiedTo = d.advancementTiedTo;
                    settings.eraCompletionPercentage = d.eraCompletionPercentage;
                    settings.disableVFETribalsAdvancement = d.disableVFETribalsAdvancement;
                    settings.enableEmergence = d.enableEmergence;
                    settings.hideFinishedEmergenceNodes = d.hideFinishedEmergenceNodes;
                    settings.emergenceCostNeolithic = d.emergenceCostNeolithic;
                    settings.emergenceCostMedieval = d.emergenceCostMedieval;
                    settings.emergenceCostIndustrial = d.emergenceCostIndustrial;
                    settings.emergenceCostSpacer = d.emergenceCostSpacer;
                    settings.emergenceCostUltra = d.emergenceCostUltra;
                    settings.emergenceCostArchotech = d.emergenceCostArchotech;
                    break;

                default:
                    settings.autoOpenMenuOnFinish = d.autoOpenMenuOnFinish;
                    settings.forbidVanillaMenu = d.forbidVanillaMenu;
                    settings.hideUnlockedWithSection = d.hideUnlockedWithSection;
                    settings.listHiddenUnlocks = d.listHiddenUnlocks;
                    break;
            }
        }

        public override void WriteSettings()
        {
            base.WriteSettings();
            Startup.UpdateEmergenceNodes();
        }

        public override string SettingsCategory() => Content.Name;
    }
}
