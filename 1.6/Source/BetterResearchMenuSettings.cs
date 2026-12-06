using RimWorld;
using Verse;

namespace BetterResearchMenu
{
    public enum AdvancementType { Foundations, EraCompletion }

    public class BetterResearchMenuSettings : ModSettings
    {
        public bool restrictResearchToTechLevel = true;
        public bool restrictViewingFutureTechLevels = true;
        public bool restrictViewingFutureProjects = true;
        public bool foundationsAlwaysVisible = false;
        public bool enableTechAdvancement = true;
        public bool disableVFETribalsAdvancement = true;
        public bool startCollapsed = false;
        public bool neverCollapseFoundations = true;
        public bool dynamicScalingMode = true;
        public bool physicsEnabled = true;
        public bool showHistoricalPrerequisites = true;
        public bool zoomToCursor = false;
        public bool pinRightPanel = false;
        public bool requireDevModeForSourceFilter = true;
        public bool enableAnimations = true;
        public bool enableGroupClouds = false;
        public float groupCloudCohesion = 1f;

        public bool collapseOnCompletion = false;
        public int maxExpandedNodes = -1;
        public bool autoOpenMenuOnFinish = true;
        public bool forbidVanillaMenu = false;
        public bool hideDiscoveryLockedNodes = false;
        public bool obscureDiscoveryLockedNodeDetails = false;
        public bool hideUnlockedWithSection = true;
        public bool listHiddenUnlocks = false;
        public bool makeRecollapsedNodesRed = true;
        public bool exemptRecollapsedNodesFromAutoOpen = true;
        public AdvancementType advancementTiedTo = AdvancementType.Foundations;
        public float eraCompletionPercentage = 1f;
        public float autoOpenRate = 0.3f;
        public bool autoOpenEnabled = false;

        public bool revealAllInGodMode = true;
        public bool revealMysteryNodeOnHover = false;
        public bool enableEmergence = true;
        public bool hideFinishedEmergenceNodes = true;
        public float emergenceCostNeolithic = 500f;
        public float emergenceCostMedieval = 5000f;
        public float emergenceCostIndustrial = 10000f;
        public float emergenceCostSpacer = 20000f;
        public float emergenceCostUltra = 40000f;
        public float emergenceCostArchotech = 100000f;

        public float spacingForceMultiplier = 1.634f;
        public float contractingForceMultiplier = 1.09f;
        public float centerForceMultiplier = 1f;
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref restrictResearchToTechLevel, "restrictResearchToTechLevel", true);
            Scribe_Values.Look(ref restrictViewingFutureTechLevels, "restrictViewingFutureTechLevels", true);
            Scribe_Values.Look(ref restrictViewingFutureProjects, "restrictViewingFutureProjects", true);
            Scribe_Values.Look(ref foundationsAlwaysVisible, "foundationsAlwaysVisible", false);
            Scribe_Values.Look(ref enableTechAdvancement, "enableTechAdvancement", true);
            Scribe_Values.Look(ref disableVFETribalsAdvancement, "disableVFETribalsAdvancement", true);
            Scribe_Values.Look(ref startCollapsed, "startCollapsed", false);
            Scribe_Values.Look(ref neverCollapseFoundations, "neverCollapseFoundations", true);
            Scribe_Values.Look(ref dynamicScalingMode, "dynamicScalingMode", true);
            Scribe_Values.Look(ref physicsEnabled, "physicsEnabled", true);
            Scribe_Values.Look(ref showHistoricalPrerequisites, "showHistoricalPrerequisites", true);
            Scribe_Values.Look(ref zoomToCursor, "zoomToCursor", false);
            Scribe_Values.Look(ref pinRightPanel, "pinRightPanel", false);
            Scribe_Values.Look(ref requireDevModeForSourceFilter, "requireDevModeForSourceFilter", true);
            Scribe_Values.Look(ref enableAnimations, "enableAnimations", true);
            Scribe_Values.Look(ref enableGroupClouds, "enableGroupClouds", false);
            Scribe_Values.Look(ref groupCloudCohesion, "groupCloudCohesion", 1f);

            Scribe_Values.Look(ref collapseOnCompletion, "collapseOnCompletion", false);
            Scribe_Values.Look(ref maxExpandedNodes, "maxExpandedNodes", -1);
            Scribe_Values.Look(ref autoOpenMenuOnFinish, "autoOpenMenuOnFinish", true);
            Scribe_Values.Look(ref forbidVanillaMenu, "forbidVanillaMenu", false);
            Scribe_Values.Look(ref hideDiscoveryLockedNodes, "hideDiscoveryLockedNodes", false);
            Scribe_Values.Look(ref obscureDiscoveryLockedNodeDetails, "obscureDiscoveryLockedNodeDetails", false);
            Scribe_Values.Look(ref hideUnlockedWithSection, "hideUnlockedWithSection", true);
            Scribe_Values.Look(ref listHiddenUnlocks, "listHiddenUnlocks", false);
            Scribe_Values.Look(ref makeRecollapsedNodesRed, "makeRecollapsedNodesRed", true);
            Scribe_Values.Look(ref exemptRecollapsedNodesFromAutoOpen, "exemptRecollapsedNodesFromAutoOpen", true);
            Scribe_Values.Look(ref advancementTiedTo, "advancementTiedTo", AdvancementType.Foundations);
            Scribe_Values.Look(ref eraCompletionPercentage, "eraCompletionPercentage", 1f);
            Scribe_Values.Look(ref autoOpenRate, "autoOpenRate", 0.3f);
            Scribe_Values.Look(ref autoOpenEnabled, "autoOpenEnabled", false);

            Scribe_Values.Look(ref revealAllInGodMode, "revealAllInGodMode", true);
            Scribe_Values.Look(ref revealMysteryNodeOnHover, "revealMysteryNodeOnHover", false);
            Scribe_Values.Look(ref enableEmergence, "enableEmergence", true);
            Scribe_Values.Look(ref hideFinishedEmergenceNodes, "hideFinishedEmergenceNodes", true);
            Scribe_Values.Look(ref emergenceCostNeolithic, "emergenceCostNeolithic", 500f);
            Scribe_Values.Look(ref emergenceCostMedieval, "emergenceCostMedieval", 5000f);
            Scribe_Values.Look(ref emergenceCostIndustrial, "emergenceCostIndustrial", 10000f);
            Scribe_Values.Look(ref emergenceCostSpacer, "emergenceCostSpacer", 20000f);
            Scribe_Values.Look(ref emergenceCostUltra, "emergenceCostUltra", 40000f);
            Scribe_Values.Look(ref emergenceCostArchotech, "emergenceCostArchotech", 100000f);

            Scribe_Values.Look(ref spacingForceMultiplier, "spacingForceMultiplier", 1.634f);
            Scribe_Values.Look(ref contractingForceMultiplier, "contractingForceMultiplier", 1.09f);
            Scribe_Values.Look(ref centerForceMultiplier, "centerForceMultiplier", 1f);
        }

        public float GetEmergenceCost(TechLevel level)
        {
            switch (level)
            {
                case TechLevel.Neolithic: return emergenceCostNeolithic;
                case TechLevel.Medieval: return emergenceCostMedieval;
                case TechLevel.Industrial: return emergenceCostIndustrial;
                case TechLevel.Spacer: return emergenceCostSpacer;
                case TechLevel.Ultra: return emergenceCostUltra;
                case TechLevel.Archotech: return emergenceCostArchotech;
                default: return 1000f;
            }
        }
    }
}
