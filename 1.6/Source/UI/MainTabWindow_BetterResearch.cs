using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace BetterResearchMenu
{
    [HotSwappable]
    public class ResearchNode
    {
        public ResearchProjectDef def;
        public Vector2 pos;
        public Vector2 dampVelocity;
        public Vector2 drawPos;
        public Vector2 velocity;
        public NodeState state;
        public bool isDragging;
        public int edgeCount;
        public bool isAnchor;
        public int nodeIndex;
        public string cachedKey;
        public float cachedMass;
        public float cachedWeight;
        public float collisionRadius;
        public float customScale = 1f;

        public Vector2 lastRepulsionForce;
        public Vector2 lastAttractionForce;
        public Vector2 lastCenterForce;

        public bool isPhantom;
        public bool isHistorical;
        public TechLevel phantomEra;
        public bool isGroupNode;
        public GroupNodeDef groupNodeDef;
        public bool isFoundation;
        public bool isEmergence;

        public bool isFinishedCache;
        public bool canStartNowCache;
        public bool isLockedCache;
        public bool matchesSearchCache;
        public int childCount;
        public int expandedChildCount;
        public float smoothedScale = -1f;
        public bool isRecollapsedCache;
        public HashSet<ResearchNode> connectedNodes = new HashSet<ResearchNode>();
        public List<ResearchEdge> nodeEdges = new List<ResearchEdge>();
        public string cachedSubLabel;
        public float cachedPhase;
        public float cachedTitleHeight_Tiny;
        public float cachedTitleHeight_Small;
        public float cachedTitleHeight_Medium;
        public float lastCachedZoom = -1f;
        public List<string> cachedSearchTerms;

        public const float DynamicScaleStep = 0.62f;
        public const float DynamicScaleMax = 5f;
        public const float RecollapsedScale = 0.5f;
        public const float LockedScale = 0.6f;

        public static bool DynamicScalingMode => BetterResearchMenuMod.settings?.dynamicScalingMode ?? false;

        public bool UsesLargeNodeStyle => this.isEmergence || (this.isFoundation && !DynamicScalingMode);
        public bool DrawAsSquare => this.isFoundation && !this.isPhantom && DynamicScalingMode;

        public float TargetDynamicScale => (DynamicScalingMode && !UsesLargeNodeStyle)
            ? Mathf.Min(1f + (Mathf.Sqrt(expandedChildCount + 1f) - 1f) * DynamicScaleStep, DynamicScaleMax)
            : 1f;

        public float DynamicScale => smoothedScale < 0f ? TargetDynamicScale : smoothedScale;

        public float CollapsedShrink => isRecollapsedCache ? RecollapsedScale : isLockedCache ? LockedScale : 1f;

        public void RefreshRecollapsed()
        {
            isRecollapsedCache = state == NodeState.Minimized && !isPhantom && !isGroupNode
                && (isFinishedCache || (State.openedNodes?.Contains(def.defName) ?? false));
        }

        public void UpdateSmoothedScale(float dt)
        {
            float target = TargetDynamicScale;
            if (smoothedScale < 0f || dt >= 1f) { smoothedScale = target; return; }
            smoothedScale = Mathf.Lerp(smoothedScale, target, 1f - Mathf.Exp(-9f * dt));
            if (Mathf.Abs(smoothedScale - target) < 0.002f) smoothedScale = target;
        }

        public float GetDynamicScale(NodeState currentState)
        {
            float s = DynamicScale;
            if (currentState != NodeState.Dot && currentState != NodeState.Minimized) return s;
            s = Mathf.Sqrt(s);
            return s * CollapsedShrink;
        }

        public float RadiusMultiplier => UsesLargeNodeStyle ? 1.95f : DynamicScale;
        public float SpacingMultiplier => (state == NodeState.Dot || state == NodeState.Minimized) ? 0.5f : 1.0f;

        public float GetCachedTitleHeight(GameFont font, float labelWidth, float zoom)
        {
            if (lastCachedZoom != zoom)
            {
                cachedTitleHeight_Tiny = 0f;
                cachedTitleHeight_Small = 0f;
                cachedTitleHeight_Medium = 0f;
                lastCachedZoom = zoom;
            }
            return font switch
            {
                GameFont.Tiny => cachedTitleHeight_Tiny > 0 ? cachedTitleHeight_Tiny : (cachedTitleHeight_Tiny = Text.CalcHeight(def.LabelCap, labelWidth)),
                GameFont.Medium => cachedTitleHeight_Medium > 0 ? cachedTitleHeight_Medium : (cachedTitleHeight_Medium = Text.CalcHeight(def.LabelCap, labelWidth)),
                _ => cachedTitleHeight_Small > 0 ? cachedTitleHeight_Small : (cachedTitleHeight_Small = Text.CalcHeight(def.LabelCap, labelWidth)),
            };
        }

        public float GetNodeSize(float baseSize, NodeState currentState)
        {
            if (!UsesLargeNodeStyle) return baseSize * GetDynamicScale(currentState);
            if (currentState != NodeState.Minimized) return baseSize * 2.275f;
            return baseSize * 2.4375f * CollapsedShrink;
        }
    }
    public class ResearchEdge
    {
        public ResearchNode from;
        public ResearchNode to;
        public bool isGroupEdge;
        public int childSlot;
        public int siblingCount = 1;
    }

    [HotSwappable]
    [StaticConstructorOnStartup]
    public partial class MainTabWindow_BetterResearch : MainTabWindow_Research
    {
        private static Texture2D TexBubble = ContentFinder<Texture2D>.Get("NodeResearch/Bubble");
        private static Texture2D TexGreenBubble = ContentFinder<Texture2D>.Get("NodeResearch/GreenBubble");
        private static Texture2D TexOrangeBubble = ContentFinder<Texture2D>.Get("NodeResearch/OrangeBubble");
        private static Texture2D TexSquare = ContentFinder<Texture2D>.Get("NodeResearch/Square");
        private static Texture2D TexGreenSquare = ContentFinder<Texture2D>.Get("NodeResearch/GreenSquare");
        private static Texture2D TexOrangeSquare = ContentFinder<Texture2D>.Get("NodeResearch/OrangeSquare");
        private static readonly Texture2D TexBarBg = SolidColorMaterials.NewSolidColorTexture(new Color(0.1f, 0.1f, 0.1f));
        private static readonly Texture2D TexBarFill = SolidColorMaterials.NewSolidColorTexture(new ColorInt(125, 183, 96).ToColor);
        private static Texture2D TexCenter = ContentFinder<Texture2D>.Get("NodeResearch/CenterSlider");
        private static Texture2D TexSpacing = ContentFinder<Texture2D>.Get("NodeResearch/SpacingSlider");
        private static Texture2D TexContracting = ContentFinder<Texture2D>.Get("NodeResearch/ContractingSlider");
        private static Texture2D TexPhysics = ContentFinder<Texture2D>.Get("NodeResearch/PhysicsToggle");
        private static Texture2D TexVanilla = ContentFinder<Texture2D>.Get("NodeResearch/TreeToggle");
        private static Texture2D TexLock = ContentFinder<Texture2D>.Get("NodeResearch/Lock");
        private static Texture2D TexSettings = ContentFinder<Texture2D>.Get("NodeResearch/Settings");
        private static Texture2D TexFullscreen = ContentFinder<Texture2D>.Get("NodeResearch/Fullscreen");
        private static Texture2D TexAutoOpen = ContentFinder<Texture2D>.Get("NodeResearch/Auto");
        private static Texture2D TexAnchor = ContentFinder<Texture2D>.Get("NodeResearch/anchor");
        private static Texture2D TexScale = ContentFinder<Texture2D>.Get("NodeResearch/Scale");
        private static Texture2D TexPreviousResult = ContentFinder<Texture2D>.Get("NodeResearch/PreviousResult");
        private static Texture2D TexNextResult = ContentFinder<Texture2D>.Get("NodeResearch/NextResult");
        private static Texture2D texGradient;
        public static Dictionary<TechLevel, Texture2D> TechLevelIcons = new Dictionary<TechLevel, Texture2D>
        {
            { TechLevel.Undefined, ContentFinder<Texture2D>.Get("NodeResearch/TechLevels/AllTab") },
            { TechLevel.Animal, ContentFinder<Texture2D>.Get("NodeResearch/TechLevels/Animal") },
            { TechLevel.Neolithic, ContentFinder<Texture2D>.Get("NodeResearch/TechLevels/Neolithic") },
            { TechLevel.Medieval, ContentFinder<Texture2D>.Get("NodeResearch/TechLevels/Medieval") },
            { TechLevel.Industrial, ContentFinder<Texture2D>.Get("NodeResearch/TechLevels/Industrial") },
            { TechLevel.Spacer, ContentFinder<Texture2D>.Get("NodeResearch/TechLevels/Spacer") },
            { TechLevel.Ultra, ContentFinder<Texture2D>.Get("NodeResearch/TechLevels/Ultra") },
            { TechLevel.Archotech, ContentFinder<Texture2D>.Get("NodeResearch/TechLevels/Archotech") }
        };

        static MainTabWindow_BetterResearch()
        {
            texGradient = new Texture2D(1, 2);
            texGradient.SetPixels(new[] { Color.black, Color.white });
            texGradient.Apply();

            if (ModsConfig.IsActive("vanillaexpanded.gravship"))
            {
                gravtechType = AccessTools.TypeByName("VanillaGravshipExpanded.World_ExposeData_Patch");
                if (gravtechType != null)
                {
                    currentGravtechProjectField = AccessTools.Field(gravtechType, "currentGravtechProject");
                }
                else
                {
                    Log.Error("Failed to find currentGravtechProject in VanillaGravshipExpanded.World_ExposeData_Patch");
                }
            }
        }

        private static Type gravtechType;
        private static FieldInfo currentGravtechProjectField;

        private const float ControlBtnSize = 24f;
        private const float ControlBtnGap = 8f;
        private const float ZoomThreshold = 0.1f;
        private const float ZoomFalloffStart = 1f;
        private const float HistoricalNodeScale = 0.75f;
        private static Color ColorHistoricalBubble = new Color(0.42f, 0.44f, 0.5f, 0.7f);
        private static Color ColorHistoricalIcon = new Color(0.5f, 0.52f, 0.58f, 0.85f);
        private static Color ColorHistoricalLabel = new Color(0.62f, 0.64f, 0.7f, 0.85f);
        private const float HubPairRepulsion = 25f;
        private const float HubCenterWeight = 1.1f;
        private const float BaseCollisionBuffer = 20f;

        public static List<TechLevel> AllTechLevels = Enum.GetValues(typeof(TechLevel)).Cast<TechLevel>().Where(tl => tl != TechLevel.Undefined).ToList();
        private float TopBarHeight => CurTab == DefsOf.Main ? 45f : 0f;
        private float RightPanelWidth = 300f;
        private float NodeSizeExpanded = 80f;
        private float BottomBarHeight => GetActiveProjectsCached(CurTab).Count > 0 ? 80f : 40f;
        public static bool SuppressUnlockedWithGroups;

        public static bool GodModeReveal => BetterResearchMenuMod.settings.revealAllInGodMode && DebugSettings.godMode;
        private float NodeSizeMinimized = 40f;
        private float NodeSizeDot = 20f;
        private static Color ColorBoxBackground = new ColorInt(38, 36, 36).ToColor;
        private static Color ColorGraphBackground = new ColorInt(15, 20, 26).ToColor;
        private static Color ColorAnomalyBackground = new ColorInt(45, 25, 25).ToColor;
        private static Color ColorVGEBackground = new ColorInt(25, 45, 45).ToColor;
        private static Color ColorEdgeFinished = new ColorInt(95, 99, 102).ToColor;
        private static Color ColorEdgeUnfinished = new ColorInt(95, 99, 102).ToColor;
        private static Color ColorNodeDot = new ColorInt(95, 99, 102).ToColor;
        private static Color ColorNodeMinimized = new ColorInt(95, 99, 102).ToColor;
        private static Color ColorNodeCollapsedOpened = new ColorInt(118, 82, 82).ToColor;
        private static Color ColorBubbleProgress = new ColorInt(125, 183, 96).ToColor;
        private static Color ColorTechLevelTab = new ColorInt(29, 34, 38).ToColor;
        private static Color ColorTechLevelTabSelected = new ColorInt(89, 94, 98).ToColor;
        private static Color ColorLeftBarBackground = new ColorInt(73, 78, 96).ToColor;
        private static Color ColorNodeStateSummary = new Color(1f, 1f, 1f, 0.42f);
        private const int NodeStateSummaryFontSize = 7;
        private static GUIStyle nodeStateSummaryStyle;
        private const float NodeStateCountInterval = 0.5f;
        private int nodesReadyToPop;
        private int nodesSnoozed;
        private int nodesLocked;
        private float lastNodeStateCountTime = -99f;
        private float ThicknessFinished = 3f;
        private float ThicknessUnfinished = 2f;
        private const float MinEdgeThickness = 0.34f;
        private float IconPadding = 12f;
        private const float QueueEntrySize = 36f;
        private const float QueuePad = 5f;
        private Rect queueStripRect;
        private Rect queueHoverRect;
        private bool queueExpanded;
        private Rect queueCompactRect;
        private Rect SearchResultsWindowRect => searchResultsRect.width <= 0f
            ? default
            : new Rect(searchResultsRect.x + graphRect.x, searchResultsRect.y + graphRect.y,
                searchResultsRect.width, searchResultsRect.height);
        private const float QueueExtensionWidth = 230f;
        private const float QueueScrollSmoothing = 16f;
        private const float QueueGroupIndent = 14f;
        private static Color ColorQueueGroupTie = new ColorInt(120, 140, 175).ToColor;
        private static Color ColorQueueGroupHeader = new ColorInt(150, 175, 215).ToColor;
        private static Color ColorQueueCurrentRow = new ColorInt(74, 60, 28).ToColor;
        private static Color ColorQueueCurrent = new ColorInt(255, 205, 92).ToColor;
        private ResearchProjectDef lastAutoPoppedProj;

        private const int GrabPulseMaxDepth = 5;
        private const float GrabPulseHopDelay = 0.055f;
        private const float GrabPulseEdgeTime = 0.30f;
        private float grabPulseStart = -99f;
        private readonly Dictionary<ResearchEdge, int> grabPulseDepth = new Dictionary<ResearchEdge, int>();
        private readonly HashSet<ResearchEdge> grabPulseUpstream = new HashSet<ResearchEdge>();

        private const float NodePopTime = 0.38f;
        private readonly Dictionary<string, float> nodePopStart = new Dictionary<string, float>();

        private const float PopPulseEdgeTime = 0.42f;
        private readonly Dictionary<string, float> popPulseStart = new Dictionary<string, float>();

        private const float CompletionRingTime = 0.95f;
        private struct CompletionRing { public Vector2 pos; public float start; public Color color; }
        private readonly List<CompletionRing> completionRings = new List<CompletionRing>();
        private HashSet<string> juiceFinishedSeen;
        private ResearchNode activeGlowNode;
        private ResearchNode hoveredNodeLast;
        private ResearchNode hoveredNodeFrame;
        private float hoverLift;
        private static Color ColorRingFinished = new Color(0.55f, 1f, 0.68f, 0.30f);
        private static Color ColorRingStarted = new Color(1f, 0.80f, 0.36f, 0.28f);

        private static bool Juice => BetterResearchMenuMod.settings.enableAnimations;

        private float NodeHaloRadius(ResearchNode node) =>
            node.state == NodeState.Expanded
                ? GetExpandedNodeSize(node) * 0.62f
                : NodeSizeMinimized * zoom * node.customScale * 0.72f;

        private float NodeHoverScale(ResearchNode node) =>
            Juice && node == hoveredNodeLast ? 1f + 0.055f * hoverLift : 1f;

        private Vector2 cameraTarget;
        private bool cameraEasing;
        private const float CameraEaseRate = 12f;

        private void StartGrabPulse(ResearchNode origin)
        {
            grabPulseDepth.Clear();
            grabPulseUpstream.Clear();
            if (origin == null || !Juice) return;

            foreach (var edge in origin.nodeEdges)
            {
                if (edge.to != origin || edge.from.state == NodeState.Hidden) continue;
                grabPulseDepth[edge] = 0;
                grabPulseUpstream.Add(edge);
            }

            var reached = new HashSet<ResearchNode> { origin };
            var frontier = new List<ResearchNode> { origin };
            for (int d = 0; d < GrabPulseMaxDepth && frontier.Count > 0; d++)
            {
                var next = new List<ResearchNode>();
                foreach (var node in frontier)
                {
                    foreach (var edge in node.nodeEdges)
                    {
                        if (edge.from != node) continue;
                        var child = edge.to;
                        if (child.state == NodeState.Hidden) continue;
                        if (!grabPulseDepth.ContainsKey(edge)) grabPulseDepth[edge] = d;
                        if (!reached.Add(child)) continue;
                        next.Add(child);
                    }
                }
                frontier = next;
            }
            grabPulseStart = Time.realtimeSinceStartup;
        }

        private float NodePopScale(ResearchNode node)
        {
            if (nodePopStart.Count == 0 || node.def == null || !Juice) return 1f;
            if (!nodePopStart.TryGetValue(node.def.defName, out float start)) return 1f;
            float t = (Time.realtimeSinceStartup - start) / NodePopTime;
            if (t >= 1f || t < 0f) return 1f;
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            return Mathf.Lerp(0.5f, 1f, ease) + Mathf.Sin(t * Mathf.PI * 2f) * 0.16f * (1f - t);
        }

        private void MarkNodePop(string defName)
        {
            if (defName == null) return;
            nodePopStart[defName] = Time.realtimeSinceStartup;
        }

        private void PruneNodePops()
        {
            if (nodePopStart.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            List<string> done = null;
            foreach (var pair in nodePopStart)
                if (now - pair.Value > NodePopTime) (done ??= new List<string>()).Add(pair.Key);
            if (done == null) return;
            foreach (var key in done) nodePopStart.Remove(key);
        }

        private void MarkPopPulse(string defName, float at)
        {
            if (defName == null || !Juice) return;
            popPulseStart[defName] = at;
        }

        private void PrunePopPulses()
        {
            if (popPulseStart.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            List<string> done = null;
            foreach (var pair in popPulseStart)
                if (now - pair.Value > PopPulseEdgeTime) (done ??= new List<string>()).Add(pair.Key);
            if (done == null) return;
            foreach (var key in done) popPulseStart.Remove(key);
        }

        private void EaseCameraTo(Vector2 target)
        {
            cameraTarget = target;
            if (!Juice)
            {
                cameraOffset = target;
                cameraEasing = false;
                return;
            }
            cameraEasing = true;
        }

        private void SpawnCompletionRing(Vector2 worldPos, Color color)
        {
            if (!Juice) return;
            if (completionRings.Count > 12) completionRings.RemoveAt(0);
            completionRings.Add(new CompletionRing { pos = worldPos, start = Time.realtimeSinceStartup, color = color });
        }

        private void EaseCamera()
        {
            if (!cameraEasing) return;
            cameraOffset = Vector2.Lerp(cameraOffset, cameraTarget,
                1f - Mathf.Exp(-CameraEaseRate * Time.deltaTime));
            if ((cameraOffset - cameraTarget).sqrMagnitude < 0.25f)
            {
                cameraOffset = cameraTarget;
                cameraEasing = false;
            }
        }

        private int queueDragIndex = -1;
        private bool queueDragMoved;
        private float queueDragStartY;
        private float queueDragGrabOffset;
        private float physicsTemperature = 0f;
        private int fastForwardTicks = 0;
        private int fastForwardTotal = 0;
        private int fastForwardPerFrame = 400;
        private bool fastForwardBanner = true;
        private const int LayoutMaxTicks = 5000;
        private const int FastForwardTicksPerFrame = 400;
        private const int FastForwardTotalTicks = 8000;
        private const int EraSwitchBurstTicks = 1200;
        private const int EraSwitchBurstPerFrame = 40;
        private const float EraSwitchBurstTemp = 60f;
        private const float FastForwardTempDecay = 0.9992f;
        private const int FastForwardMinTicks = 300;
        private const int FastForwardQuietTicksNeeded = 120;
        private int fastForwardQuietTicks = 0;
        private const float LayoutFrameBudgetMs = 5f;
        private const float FastForwardFrameBudgetMs = 24f;
        private int layoutTicksRemaining = 0;
        private int layoutTicksDone = 0;
        private int layoutActiveCount = 0;
        private bool pendingCameraFit = false;
        private static bool pendingFastForward = false;

        private const float HintFadeIn = 0.8f;
        private const float HintHold = 4f;
        private const float HintFadeOut = 1.1f;
        private const float HintGap = 0.5f;
        private const float HintSegment = HintFadeIn + HintHold + HintFadeOut + HintGap;
        private static readonly List<string> hintQueue = new List<string>();
        private static float hintStartTime = -1f;
        private static float tutorialEndTime = -1f;
        private bool[] adjacencyMatrixFlat;
        private static bool[] isHiddenCache = new bool[1000];
        private static bool[] isCollapsedCache = new bool[1000];
        private static float[] hubFactorCache = new float[1000];
        private static float[] weightCache = new float[1000];
        private static float[] radiusCache = new float[1000];
        private static float[] pX = new float[1000];
        private static float[] pY = new float[1000];
        private static float[] centerForceBaseCache = new float[1000];
        private static int[] parentCountCache = new int[1000];
        private static float[] invMassCache = new float[1000];
        private bool isPanning;
        private static Vector2 cameraOffset;
        private float zoom = 1f;
        private int lastStateCheckHash = -1;
        private ResearchTabDef lastCurTab;
        private static TechLevel currentEra = TechLevel.Undefined;
        private List<ResearchNode> nodes = [];
        private List<ResearchEdge> edges = [];
        private ResearchNode selectedNode;
        private bool selectionLocked;
        private Vector2 dragOffset;
        private Vector2 dragStartMousePos;
        private bool wasDraggingNode;
        private bool hasSignificantDrag;
        private Rect graphRect;
        private float prevPanelWidth = 0f;
        private Vector2 lastMousePos;
        private static Color currentBgColor = new ColorInt(15, 20, 26).ToColor;
        private static Dictionary<string, Vector2> cachedCameraOffsets = [];
        private bool isFullscreen
        {
            get => State.fullscreen;
            set => State.fullscreen = value;
        }
        private bool autoOpenEnabled
        {
            get => BetterResearchMenuMod.settings.autoOpenEnabled;
            set => BetterResearchMenuMod.settings.autoOpenEnabled = value;
        }
        private float autoOpenTimer = 0f;
        private List<ResearchNode> currentSearchResults = new List<ResearchNode>();
        private int currentSearchIndex = 0;
        private Vector2 searchResultsScroll = Vector2.zero;
        private Rect searchResultsRect;
        private const float SearchResultRowHeight = 26f;
        private const int SearchResultsMaxVisible = 10;
        private const float SearchResultsWidth = 250f;
        private static Color ColorSearchResultsBg = new ColorInt(28, 29, 32).ToColor;
        private static Color ColorSearchResultSelected = new ColorInt(70, 92, 68).ToColor;
        private static Color ColorSearchResultHover = new ColorInt(58, 60, 66).ToColor;
        private static Color ColorSearchResultCost = new ColorInt(150, 170, 200).ToColor;

        public static bool sessionInitialized = false;

        private static bool HasAccessToAnomalyTab()
        {
            return Find.Anomaly.HighestLevelReached > 0 || (!Find.Anomaly.GenerateMonolith && Find.Storyteller.difficulty.AnomalyPlaystyleDef.enableAnomalyContent);
        }

        public static void ResetSession()
        {
            currentEra = TechLevel.Undefined;
            cachedCameraOffsets.Clear();
            sessionInitialized = false;
            hintQueue.Clear();
            hintStartTime = -1f;
            tutorialEndTime = -1f;
        }

        private static Dictionary<ResearchProjectDef, List<Def>> cachedUnlockedDefs = [];
        private static Dictionary<ResearchProjectDef, CachedProjInfo> projInfoCache = new Dictionary<ResearchProjectDef, CachedProjInfo>();
        private static Dictionary<string, Texture2D> cachedCustomTextures = [];
        private static MethodInfo isResearchLockedByDiscoveryMethod;
        private static bool discoveryReflectionInitialized;
        private Dictionary<TechLevel, (List<ResearchProjectDef> all, int finished)> topBarDataCache = [];
        private int topBarCacheStateHash = -1;

        private List<ResearchProjectDef> activeProjectsCache;
        private bool activeProjectsCacheDirty = true;
        private bool lastGodMode = false;
        private Dictionary<ResearchProjectDef, float> descHeightCache = new Dictionary<ResearchProjectDef, float>();

        private List<TechLevel> cachedErasWithProjects;
        private ResearchTabDef lastErasTab;
        private string lastFilterText = "";
        private float lastSearchTypingTime = 0f;
        private bool searchPending = false;

        public override float Margin => 0f;
        public override Vector2 InitialSize
        {
            get
            {
                if (isFullscreen)
                {
                    return new Vector2(UI.screenWidth, UI.screenHeight);
                }
                Vector2 requestedTabSize = RequestedTabSize;
                requestedTabSize.x = UI.screenWidth;
                requestedTabSize.y *= 1.3f;
                if (requestedTabSize.y > (float)(UI.screenHeight - 35))
                {
                    requestedTabSize.y = UI.screenHeight - 35;
                }
                return requestedTabSize;
            }
        }

        public override void SetInitialSizeAndPosition()
        {
            base.SetInitialSizeAndPosition();
            if (isFullscreen)
            {
                windowRect = new Rect(0f, 0f, UI.screenWidth, UI.screenHeight);
            }
        }

        private bool LeftBarVisible =>
            CurTab == DefsOf.Main &&
            BetterResearchMenuMod.settings.enableTechAdvancement;

        private static bool PinRightPanel => BetterResearchMenuMod.settings.pinRightPanel;

        private bool RightPanelHasContent =>
            selectedNode != null && !selectedNode.isPhantom && !selectedNode.isGroupNode;

        private bool RightPanelVisible => PinRightPanel || RightPanelHasContent;

        private string GetCacheKey(ResearchNode node) =>
            node.isGroupNode ? $"group_{node.groupNodeDef.defName}_{(int)currentEra}" :
            node.isHistorical ? $"hist_{node.def.defName}_{(int)currentEra}" :
            node.isPhantom ? $"phantom_{(int)node.phantomEra}_{(int)currentEra}" : GetCacheKey(node.def);

        private string GetCacheKey(ResearchProjectDef def) => $"{def.defName}_{currentEra}";

        private static List<Def> GetCachedUnlockedDefs(ResearchProjectDef proj)
        {
            if (!cachedUnlockedDefs.TryGetValue(proj, out var list))
            {
                try
                {
                    list = proj.UnlockedDefs.ToList();
                }
                catch (Exception ex)
                {
                    Log.ErrorOnce("[BetterResearchMenu] Failed to get unlocked defs for " + proj.defName + ". This project is likely broken by a mod conflict: " + ex, proj.defName.GetHashCode());
                    list = new List<Def>();
                }
                cachedUnlockedDefs[proj] = list;
            }
            return list;
        }

        public static bool IsResearchLockedByDiscovery(ResearchProjectDef proj)
        {
            if (proj == null) return false;
            if (!discoveryReflectionInitialized)
            {
                discoveryReflectionInitialized = true;
                var discoveryTracker = AccessTools.TypeByName("Discoveries.DiscoveryTracker");
                isResearchLockedByDiscoveryMethod = discoveryTracker == null ? null : AccessTools.Method(discoveryTracker, "IsResearchLockedByDiscovery");
            }
            if (isResearchLockedByDiscoveryMethod == null) return false;
            try
            {
                return (bool)isResearchLockedByDiscoveryMethod.Invoke(null, new object[] { proj });
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[BetterResearchMenu] Failed to query Discoveries lock state for " + proj.defName + ": " + ex, proj.defName.GetHashCode() ^ 0x71A4B0);
                return false;
            }
        }

        private static bool ShouldHideDiscoveryLockedNode(ResearchProjectDef proj) =>
            !GodModeReveal && BetterResearchMenuMod.settings.hideDiscoveryLockedNodes
            && !(BetterResearchMenuMod.settings.foundationsAlwaysVisible && proj.IsFoundation())
            && IsResearchLockedByDiscovery(proj);

        private static bool ShouldObscureDiscoveryLockedNode(ResearchProjectDef proj) =>
            !GodModeReveal && BetterResearchMenuMod.settings.obscureDiscoveryLockedNodeDetails && IsResearchLockedByDiscovery(proj);

        private static bool IsCollapsedOpenedNode(ResearchNode node) =>
            node != null && !node.isPhantom && !node.isGroupNode && node.state == NodeState.Minimized && (State.openedNodes?.Contains(node.def.defName) ?? false);

        private static bool ShouldTintCollapsedOpenedNode(ResearchNode node) =>
            BetterResearchMenuMod.settings.makeRecollapsedNodesRed && IsCollapsedOpenedNode(node);

        private static bool ShouldExemptFromAutoOpen(ResearchNode node) =>
            BetterResearchMenuMod.settings.exemptRecollapsedNodesFromAutoOpen && IsCollapsedOpenedNode(node);

        private static bool WasEverOpened(ResearchNode node) =>
            node != null && !node.isPhantom && !node.isGroupNode && (State.openedNodes?.Contains(node.def.defName) ?? false);

        private static Texture2D GetCachedCustomTexture(string texPath)
        {
            if (!cachedCustomTextures.TryGetValue(texPath, out var tex))
            {
                tex = ContentFinder<Texture2D>.Get(texPath, true);
                cachedCustomTextures[texPath] = tex;
            }
            return tex;
        }

        public class CachedProjInfo
        {
            public bool hasEmergence;
            public TechLevel emergenceLevel;
            public bool hasCustomIcon;
            public Texture2D customTex;
            public Texture2D markerTex;
            public Def iconDef;
        }

        private static string BuildNodeSubLabel(ResearchNode node)
        {
            var pts = "BRM_Points".Translate(node.def.Cost);
            if (node.isFoundation) return pts + "\n" + "BRM_Foundation".Translate();
            if (node.isEmergence) return pts + "\n" + "BRM_Emergence".Translate();
            return pts;
        }

        private static CachedProjInfo GetProjInfo(ResearchProjectDef def)
        {
            if (!projInfoCache.TryGetValue(def, out var info))
            {
                info = new CachedProjInfo();
                var ext = def.GetModExtension<ResearchIconExtension>();
                if (ext != null)
                {
                    if (!ext.texPath.NullOrEmpty())
                    {
                        info.hasCustomIcon = true;
                        info.customTex = GetCachedCustomTexture(ext.texPath);
                    }
                    if (!ext.markerTexPath.NullOrEmpty())
                    {
                        info.markerTex = GetCachedCustomTexture(ext.markerTexPath);
                    }
                }

                var emergenceExt = def.GetModExtension<EmergenceExtension>();
                if (emergenceExt != null)
                {
                    info.hasEmergence = true;
                    info.emergenceLevel = emergenceExt.targetLevel;
                }

                var unlocks = GetCachedUnlockedDefs(def);
                if (unlocks.Count > 0) info.iconDef = unlocks[0];

                projInfoCache[def] = info;
            }
            return info;
        }

        private (List<ResearchProjectDef> all, int finished) GetTopBarData(TechLevel techLevel)
        {
            if (topBarCacheStateHash != lastStateCheckHash)
            {
                topBarDataCache.Clear();
                topBarCacheStateHash = lastStateCheckHash;
            }
            if (!topBarDataCache.TryGetValue(techLevel, out var data))
            {
                var all = DefDatabase<ResearchProjectDef>.AllDefs
                    .Where(x => (techLevel == TechLevel.Undefined
                                || x.techLevel == techLevel
                                || (x.techLevel == TechLevel.Undefined && techLevel == Faction.OfPlayer.def.techLevel))
                                && x.tab == CurTab && !x.HasModExtension<EmergenceExtension>())
                    .ToList();
                data = (all, all.Count(x => x.IsFinished));
                topBarDataCache[techLevel] = data;
            }
            return data;
        }

        private List<ResearchProjectDef> GetActiveProjectsCached(ResearchTabDef tab)
        {
            if (!activeProjectsCacheDirty) return activeProjectsCache;
            activeProjectsCache = GetActiveProjectsForTab(tab);
            activeProjectsCacheDirty = false;
            return activeProjectsCache;
        }

        private List<ResearchProjectDef> GetActiveProjectsForTab(ResearchTabDef tab)
        {
            var list = new List<ResearchProjectDef>();
            if (tab == DefsOf.Anomaly)
            {
                if (Find.ResearchManager.CurrentAnomalyKnowledgeProjects != null)
                    foreach (var item in Find.ResearchManager.CurrentAnomalyKnowledgeProjects)
                        if (item.project != null) list.Add(item.project);
            }
            else if (tab == DefsOf.VGE_Gravtech)
            {
                var p = (ResearchProjectDef)currentGravtechProjectField?.GetValue(null);
                if (p != null) list.Add(p);
            }
            else
            {
                if (Find.ResearchManager.currentProj != null && Find.ResearchManager.currentProj.tab == tab)
                    list.Add(Find.ResearchManager.currentProj);
            }
            return list;
        }

        private void CollapseNode(ResearchNode node)
        {
            if (node == null || node.isGroupNode || node.isPhantom) return;
            node.state = NodeState.Minimized;
            MarkNodePop(node.def.defName);
            State.nodeStates[node.def.defName] = node.state;
            State.snoozedNodes ??= new HashSet<string>();
            State.snoozedNodes.Add(node.def.defName);
            node.RefreshRecollapsed();
            node.velocity = Vector2.zero;

            physicsTemperature = Mathf.Max(physicsTemperature, 100f);
            DefsOf.BRM_CollapsingNode.PlayOneShotOnCamera();
        }

        public override void PreOpen()
        {
            Startup.Collapse();
            base.PreOpen();
            MigrateGodModeNodeStates();
            if (CurTab == null) CurTab = DefsOf.Main;
            lastCurTab = CurTab;
            if (!sessionInitialized)
            {
                currentEra = TechLevel.Undefined;
                sessionInitialized = true;
                queueScroll = 0f;
                queueScrollTarget = 0f;
                nodes.Clear();
                edges.Clear();
                selectedNode = null;
                selectedProject = null;
                selectionLocked = false;
                lastStateCheckHash = -1;
                topBarDataCache.Clear();
                topBarCacheStateHash = -1;
                activeProjectsCache = null;
                activeProjectsCacheDirty = true;
                descHeightCache.Clear();
                cachedErasWithProjects = null;
                lastErasTab = null;
                lastFilterText = "";
                quickSearchWidget.Reset();
                lastSearchTypingTime = 0f;
                searchPending = false;
                prevPanelWidth = PinRightPanel ? RightPanelWidth : 0f;
                prevBrowseWidth = 0f;
                browseOpen = false;
                physicsTemperature = 0f;
                fastForwardTicks = 0;
                zoom = 1f;
            }

            InitPhysics(true);

            if (pendingFastForward)
            {
                pendingFastForward = false;
                FastForwardPhysics(false);
            }
        }

        public void ForceEra(TechLevel era, bool fastForward = false)
        {
            currentEra = era;
            selectionLocked = false;
            selectedNode = null;
            selectedProject = null;
            zoom = 1f;
            if (fastForward) FastForwardPhysics();
            else InitPhysics(true);
        }

        public void FastForwardPhysics(bool reinit = true)
        {
            if (reinit) InitPhysics(false);
            NudgePhysics(FastForwardTotalTicks, FastForwardTicksPerFrame, 200f);
        }

        private void NudgePhysics(int ticks, int perFrame, float temperature, bool showBanner = true)
        {
            physicsTemperature = Mathf.Max(physicsTemperature, temperature);
            fastForwardTicks = ticks;
            fastForwardTotal = ticks;
            fastForwardPerFrame = perFrame;
            fastForwardBanner = showBanner;
            fastForwardQuietTicks = 0;
            layoutActiveCount = nodes.Count(n => n.state != NodeState.Hidden);
        }

        public static void RequestFastForward()
        {
            if (Find.WindowStack?.WindowOfType<MainTabWindow_BetterResearch>() is MainTabWindow_BetterResearch win)
                win.FastForwardPhysics();
            else
                pendingFastForward = true;
        }

        public void InitPhysics(bool instant = false)
        {
            layoutTicksRemaining = 0;
            pendingCameraFit = false;
            ResearchProjectDef previouslySelectedDef = selectedNode?.def;

            float techLevelSpacing = 350f;
            float randomOffset = 50f;

            foreach (var node in nodes)
            {
                if ((!node.isPhantom || node.isHistorical) && node.cachedKey != null)
                {
                    if (node.state == NodeState.Hidden)
                    {
                        State.nodePositions.Remove(node.cachedKey);
                    }
                    else
                    {
                        State.nodePositions[node.cachedKey] = node.pos;
                    }
                }
            }

            nodes.Clear();
            edges.Clear();
            phantomEdgeSet.Clear();
            activeGlowNode = null;
            queuedFloats.Clear();
            queueTosses.Clear();
            browseResults.Clear();
            browseDirty = true;

            foreach (var def in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (def.tab != CurTab) continue;
                if (CurTab == DefsOf.Main && currentEra != TechLevel.Undefined && def.techLevel != currentEra) continue;

                var cacheKey = $"{def.defName}_{currentEra}";
                if (ShouldHideDiscoveryLockedNode(def))
                {
                    State.nodePositions.Remove(cacheKey);
                    continue;
                }
                if (!GodModeReveal && BetterResearchMenuMod.settings.restrictViewingFutureProjects && !def.IsFinished && !def.PrerequisitesCompleted
                    && !(BetterResearchMenuMod.settings.foundationsAlwaysVisible && def.IsFoundation()))
                {
                    State.nodePositions.Remove(cacheKey);
                    continue;
                }

                var node = new ResearchNode { def = def };
                node.isFoundation = def.IsFoundation();
                node.isEmergence = def.HasModExtension<EmergenceExtension>();
                node.isAnchor = State.anchoredNodes.Contains(def.defName);
                node.customScale = State.nodeScales.TryGetValue(def.defName, out float s) ? s : 1f;
                node.state = GetNodeState(def);
                node.cachedSearchTerms = new List<string> { def.label.ToLower() };
                var unlocks = GetCachedUnlockedDefs(def);
                for (int j = 0; j < unlocks.Count; j++)
                {
                    node.cachedSearchTerms.Add(unlocks[j].label.ToLower());
                }
                if (node.state == NodeState.Hidden)
                {
                    State.nodePositions.Remove(cacheKey);
                }

                node.isFinishedCache = def.IsFinished;
                node.canStartNowCache = def.CanStartNow;
                node.isLockedCache = !node.canStartNowCache && !node.isFinishedCache;
                node.cachedSubLabel = BuildNodeSubLabel(node);

                if (State.nodePositions.TryGetValue(cacheKey, out var savedPos))
                {
                    node.pos = savedPos;
                }
                else
                {
                    Vector2 avgPos = Vector2.zero;
                    int count = 0;
                    var seedPrereqs = EffectivePrereqs(def);
                    if (seedPrereqs != null)
                    {
                        foreach (var prereq in seedPrereqs)
                        {
                            if (State.nodePositions.TryGetValue(GetCacheKey(prereq), out var pPos))
                            {
                                avgPos += pPos;
                                count++;
                            }
                        }
                    }
                    if (count > 0) avgPos /= count;
                    else avgPos = new Vector2(((int)def.techLevel - (int)currentEra) * techLevelSpacing, 0f);
                    node.pos = avgPos + new Vector2(Rand.Range(-randomOffset, randomOffset), Rand.Range(-randomOffset, randomOffset));
                    State.nodePositions[GetCacheKey(def)] = node.pos;
                }
                node.drawPos = node.pos;

                nodes.Add(node);
                node.nodeIndex = nodes.Count - 1;
                node.cachedKey = node.isPhantom ? $"phantom_{(int)node.phantomEra}_{(int)currentEra}" : $"{def.defName}_{currentEra}";
            }

            foreach (var node in nodes)
            {
                node.edgeCount = 0;
                node.childCount = 0;
                node.nodeEdges.Clear();
            }

            foreach (var node in nodes)
            {
                if (node.isPhantom) continue;
                var nodePrereqs = EffectivePrereqs(node.def);
                if (nodePrereqs == null) continue;
                foreach (var prereq in nodePrereqs)
                {
                    var parentNode = nodes.FirstOrDefault(n => !n.isPhantom && n.def == prereq);
                    if (parentNode != null)
                    {
                        var edge = new ResearchEdge { from = parentNode, to = node };
                        edges.Add(edge);
                        parentNode.nodeEdges.Add(edge);
                        node.nodeEdges.Add(edge);
                        parentNode.edgeCount++;
                        parentNode.childCount++;
                        node.edgeCount++;
                        parentNode.connectedNodes.Add(node);
                        node.connectedNodes.Add(parentNode);
                    }
                }
            }

            {
                int preGroupCount = nodes.Count;
                var activeGroupDefs = new HashSet<GroupNodeDef>();
                for (int gi = 0; gi < preGroupCount; gi++)
                {
                    var node = nodes[gi];
                    if (node.isPhantom || node.isGroupNode || node.def == null) continue;
                    var ext = node.def.GetModExtension<GroupParentExtension>();
                    if (ext?.groupNode == null) continue;
                    var gDef = ext.groupNode;
                    if (gDef.tab != null && gDef.tab != CurTab) continue;
                    activeGroupDefs.Add(gDef);
                }

                var toProcess = new Queue<GroupNodeDef>(activeGroupDefs);
                while (toProcess.Count > 0)
                {
                    var curr = toProcess.Dequeue();
                    if (curr.groupPrerequisites != null)
                    {
                        foreach (var prereq in curr.groupPrerequisites)
                        {
                            if (prereq.tab != null && prereq.tab != CurTab) continue;
                            if (activeGroupDefs.Add(prereq))
                            {
                                toProcess.Enqueue(prereq);
                            }
                        }
                    }
                }

                var groupNodeByDef = new Dictionary<GroupNodeDef, ResearchNode>();
                foreach (var gDef in activeGroupDefs)
                {
                    var groupNode = new ResearchNode
                    {
                        isGroupNode = true,
                        groupNodeDef = gDef,
                        state = NodeState.Minimized,
                    };
                    groupNode.cachedKey = $"group_{gDef.defName}_{(int)currentEra}";
                    groupNode.pos = State.nodePositions.TryGetValue(groupNode.cachedKey, out var savedGroupPos)
                        ? savedGroupPos
                        : new Vector2(Rand.Range(-150f, 150f), Rand.Range(-150f, 150f));
                    groupNode.drawPos = groupNode.pos;
                    groupNodeByDef[gDef] = groupNode;
                    nodes.Add(groupNode);
                    groupNode.nodeIndex = nodes.Count - 1;
                }

                for (int gi = 0; gi < preGroupCount; gi++)
                {
                    var node = nodes[gi];
                    if (node.isPhantom || node.isGroupNode || node.def == null) continue;
                    var ext = node.def.GetModExtension<GroupParentExtension>();
                    if (ext?.groupNode == null) continue;
                    var gDef = ext.groupNode;
                    if (groupNodeByDef.TryGetValue(gDef, out var groupNode))
                    {
                        var gEdge = new ResearchEdge { from = groupNode, to = node, isGroupEdge = true };
                        edges.Add(gEdge);
                        groupNode.nodeEdges.Add(gEdge);
                        node.nodeEdges.Add(gEdge);
                        groupNode.edgeCount++;
                        groupNode.childCount++;
                        node.edgeCount++;
                        groupNode.connectedNodes.Add(node);
                        node.connectedNodes.Add(groupNode);
                    }
                }

                foreach (var groupNode in groupNodeByDef.Values)
                {
                    if (groupNode.groupNodeDef.prerequisites != null)
                    {
                        foreach (var prereq in groupNode.groupNodeDef.prerequisites)
                        {
                            var parentNode = nodes.FirstOrDefault(n => !n.isPhantom && !n.isGroupNode && n.def == prereq);
                            if (parentNode != null)
                            {
                                var edge = new ResearchEdge { from = parentNode, to = groupNode, isGroupEdge = true };
                                edges.Add(edge);
                                parentNode.nodeEdges.Add(edge);
                                groupNode.nodeEdges.Add(edge);
                                parentNode.edgeCount++;
                                parentNode.childCount++;
                                groupNode.edgeCount++;
                                parentNode.connectedNodes.Add(groupNode);
                                groupNode.connectedNodes.Add(parentNode);
                            }
                        }
                    }

                    if (groupNode.groupNodeDef.groupPrerequisites != null)
                    {
                        foreach (var prereq in groupNode.groupNodeDef.groupPrerequisites)
                        {
                            if (groupNodeByDef.TryGetValue(prereq, out var parentGroupNode))
                            {
                                var edge = new ResearchEdge { from = parentGroupNode, to = groupNode, isGroupEdge = true };
                                edges.Add(edge);
                                parentGroupNode.nodeEdges.Add(edge);
                                groupNode.nodeEdges.Add(edge);
                                parentGroupNode.edgeCount++;
                                parentGroupNode.childCount++;
                                groupNode.edgeCount++;
                                parentGroupNode.connectedNodes.Add(groupNode);
                                groupNode.connectedNodes.Add(parentGroupNode);
                            }
                        }
                    }
                }
            }

            foreach (var groupNode in nodes.Where(n => n.isGroupNode))
            {
                if (!HasVisibleResearch(groupNode, new HashSet<ResearchNode>()))
                    groupNode.state = NodeState.Hidden;
            }

            if (CurTab == DefsOf.Main && currentEra != TechLevel.Undefined)
            {
                phantomEdgeSet.Clear();
                var phantomNodeByEra = new Dictionary<TechLevel, ResearchNode>();
                var historicalNodeByDef = new Dictionary<ResearchProjectDef, ResearchNode>();
                var historicalCountByEra = new Dictionary<TechLevel, int>();
                bool showHistorical = BetterResearchMenuMod.settings.showHistoricalPrerequisites;
                int nonPhantomCount = nodes.Count;
                for (int pi = 0; pi < nonPhantomCount; pi++)
                {
                    var node = nodes[pi];
                    if (node.isPhantom) continue;

                    List<ResearchProjectDef> prereqs = null;
                    if (node.isGroupNode && node.groupNodeDef.prerequisites != null)
                        prereqs = node.groupNodeDef.prerequisites;
                    else if (node.def != null)
                        prereqs = EffectivePrereqs(node.def);

                    if (prereqs == null) continue;

                    foreach (var prereq in prereqs)
                    {
                        if (prereq.techLevel == currentEra || prereq.techLevel == TechLevel.Undefined) continue;

                        var era = prereq.techLevel;
                        if (!phantomNodeByEra.TryGetValue(era, out var phantom))
                        {
                            phantom = new ResearchNode
                            {
                                isPhantom = true,
                                phantomEra = era,
                                state = NodeState.Minimized,
                                isFoundation = false,
                                isEmergence = false
                            };
                            phantom.cachedKey = $"phantom_{(int)era}_{(int)currentEra}";
                            if (State.nodePositions.TryGetValue(phantom.cachedKey, out var savedPos))
                                phantom.pos = savedPos;
                            else
                                phantom.pos = new Vector2(((int)era - (int)currentEra) * techLevelSpacing, 0f);
                            phantom.drawPos = phantom.pos;
                            phantomNodeByEra[era] = phantom;
                            nodes.Add(phantom);
                            phantom.nodeIndex = nodes.Count - 1;
                        }

                        var parent = phantom;
                        if (showHistorical)
                        {
                            if (!historicalNodeByDef.TryGetValue(prereq, out var historical))
                            {
                                historical = new ResearchNode
                                {
                                    def = prereq,
                                    isPhantom = true,
                                    isHistorical = true,
                                    phantomEra = era,
                                    state = NodeState.Minimized,
                                    isFoundation = false,
                                    isEmergence = false
                                };
                                historical.cachedKey = $"hist_{prereq.defName}_{(int)currentEra}";
                                historical.isFinishedCache = prereq.IsFinished;
                                historical.canStartNowCache = false;
                                historical.isLockedCache = false;
                                historical.matchesSearchCache = true;
                                historical.cachedSearchTerms = new List<string> { prereq.label.ToLower() };
                                historicalCountByEra.TryGetValue(era, out int ringIndex);
                                historicalCountByEra[era] = ringIndex + 1;
                                if (State.nodePositions.TryGetValue(historical.cachedKey, out var histPos))
                                    historical.pos = histPos;
                                else
                                {
                                    float ringAngle = ringIndex * 2.39996f;
                                    float ringRadius = 110f + 30f * Mathf.Sqrt(ringIndex);
                                    historical.pos = phantom.pos + new Vector2(Mathf.Cos(ringAngle) * ringRadius, Mathf.Sin(ringAngle) * ringRadius);
                                }
                                historical.drawPos = historical.pos;
                                historicalNodeByDef[prereq] = historical;
                                nodes.Add(historical);
                                historical.nodeIndex = nodes.Count - 1;
                                LinkPhantomEdge(phantom, historical);
                            }
                            parent = historical;
                        }

                        LinkPhantomEdge(parent, node);
                    }
                }
            }

            LinkMissingPrerequisites();

            for (int i = 0; i < nodes.Count; i++) nodes[i].nodeIndex = i;
            adjacencyMatrixFlat = new bool[nodes.Count * nodes.Count];
            foreach (var edge in edges)
            {
                adjacencyMatrixFlat[edge.from.nodeIndex * nodes.Count + edge.to.nodeIndex] = true;
                adjacencyMatrixFlat[edge.to.nodeIndex * nodes.Count + edge.from.nodeIndex] = true;
            }

            foreach (var node in nodes)
            {
                node.cachedMass = 1f + Mathf.Pow(node.edgeCount, 1.2f) * 0.5f;
                node.cachedPhase = StableAngle(node.cachedKey);
            }
            RefreshExpandedChildCounts();
            AssignChildSlots();
            AssignClusters();

            string layoutKey = $"{CurTab?.defName}_{(int)currentEra}_{(ResearchNode.DynamicScalingMode ? "dynamic" : "classic")}_v4";
            bool wasSeeded = State.seededLayoutKeys.Contains(layoutKey);
            if (!wasSeeded)
            {
                SeedHierarchicalPositions();
                State.seededLayoutKeys.Add(layoutKey);
            }

            var anchor = nodes.FirstOrDefault(n => n.isPhantom && !n.isHistorical);

            if (anchor == null)
            {
                anchor = nodes.Where(n => !n.isPhantom && !n.isGroupNode && n.def.IsFinished)
                              .OrderBy(n => n.def.prerequisites?.Count ?? 0)
                              .FirstOrDefault();
            }

            if (anchor == null)
            {
                anchor = nodes.Where(n => !n.isPhantom && !n.isGroupNode)
                              .OrderBy(n => n.def.prerequisites?.Count ?? 0)
                              .FirstOrDefault();
            }

            if (previouslySelectedDef != null)
            {
                selectedNode = nodes.FirstOrDefault(n => !n.isPhantom && n.def == previouslySelectedDef);
            }

            if (selectedNode == null && selectedProject != null)
            {
                selectedNode = nodes.FirstOrDefault(n => !n.isPhantom && n.def == selectedProject);
            }
            else if (selectedNode == null && Find.ResearchManager.currentProj != null)
            {
                selectedNode = nodes.FirstOrDefault(n => !n.isPhantom && n.def == Find.ResearchManager.currentProj);
            }

            if (instant)
            {
                if (!wasSeeded)
                {
                    InitPhysicsLayout();
                    pendingCameraFit = true;
                }
                if (layoutTicksRemaining <= 0) FitInitialCamera();
            }

            UpdateCustomSearch();
        }

        private void FitInitialCamera()
        {
            cameraEasing = false;
            string key = $"{CurTab.defName}_{currentEra}_{GodModeReveal}";
            if (cachedCameraOffsets.TryGetValue(key, out var savedOffset))
            {
                cameraOffset = savedOffset;

                if (nodes.Any())
                {
                    var min = new Vector2(nodes.Min(n => n.pos.x), nodes.Min(n => n.pos.y));
                    var max = new Vector2(nodes.Max(n => n.pos.x), nodes.Max(n => n.pos.y));
                    var bounds = new Rect(min.x, min.y, max.x - min.x, max.y - min.y).ExpandedBy(1000f);
                    if (!bounds.Contains(-cameraOffset))
                    {
                        cameraOffset = ComputeCentroidOffset();
                        cachedCameraOffsets[key] = cameraOffset;
                    }
                }
            }
            else
            {
                cameraOffset = ComputeCentroidOffset();
                cachedCameraOffsets[key] = cameraOffset;
            }
        }

        private static void SeedRootPositions(List<ResearchNode> roots)
        {
            if (roots.Count == 1)
            {
                roots[0].pos = Vector2.zero;
                return;
            }

            if (!ResearchNode.DynamicScalingMode)
            {
                float ringRadius = 910f * Mathf.Sqrt(roots.Count);
                for (int i = 0; i < roots.Count; i++)
                {
                    float angle = (float)i / roots.Count * Mathf.PI * 2f;
                    roots[i].pos = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * ringRadius;
                }
                return;
            }

            const float rootSpacing = 380f;
            const float goldenAngle = 2.39996323f;
            for (int i = 0; i < roots.Count; i++)
            {
                float radius = rootSpacing * Mathf.Sqrt(i);
                float angle = i * goldenAngle;
                roots[i].pos = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
        }

        private void SeedHierarchicalPositions()
        {
            var candidates = nodes.Where(n => !n.isPhantom && !n.isGroupNode).ToList();
            var nodeSet = new HashSet<ResearchNode>(candidates);

            var parentCounts = new Dictionary<ResearchNode, int>(candidates.Count);
            foreach (var node in candidates)
            {
                int inCount = 0;
                foreach (var edge in node.nodeEdges)
                    if (edge.to == node && nodeSet.Contains(edge.from)) inCount++;
                parentCounts[node] = inCount;
            }

            List<ResearchNode> roots = ResearchNode.DynamicScalingMode
                ? candidates.Where(n => parentCounts[n] == 0).ToList()
                : candidates.Where(n => n.isFoundation).ToList();
            if (roots.Count == 0) roots = candidates.Where(n => parentCounts[n] == 0).ToList();
            if (roots.Count == 0) return;

            SeedRootPositions(roots);

            var rootSet = new HashSet<ResearchNode>(roots);
            var placed = new HashSet<ResearchNode>();
            var pendingParentCount = new Dictionary<ResearchNode, int>();

            foreach (var node in candidates)
            {
                if (rootSet.Contains(node)) { placed.Add(node); continue; }
                pendingParentCount[node] = parentCounts[node];
            }

            var ready = new Queue<ResearchNode>(roots);

            while (ready.Count > 0)
            {
                var current = ready.Dequeue();

                foreach (var edge in current.nodeEdges)
                {
                    if (edge.from != current) continue;
                    var child = edge.to;
                    if (!nodeSet.Contains(child) || placed.Contains(child)) continue;

                    pendingParentCount[child]--;
                    if (pendingParentCount[child] > 0) continue;

                    Vector2 parentCentroid = Vector2.zero;
                    int parentCount = 0;
                    foreach (var ce in child.nodeEdges)
                    {
                        if (!placed.Contains(ce.from)) continue;
                        parentCentroid += ce.from.pos;
                        parentCount++;
                    }
                    if (parentCount > 0) parentCentroid /= parentCount;

                    Vector2 outwardDir = GetFlowerDirection(edge, parentCentroid);

                    child.pos = parentCentroid + outwardDir * 260f
                        + new Vector2(Rand.Range(-20f, 20f), Rand.Range(-20f, 20f));
                    placed.Add(child);
                    ready.Enqueue(child);
                }
            }

            foreach (var node in nodeSet)
            {
                if (placed.Contains(node)) continue;
                node.pos = new Vector2(Rand.Range(-200f, 200f), Rand.Range(-200f, 200f));
            }

            foreach (var node in nodes)
                if (!node.isPhantom || node.isHistorical)
                    State.nodePositions[node.cachedKey] = node.pos;
        }

        private void AssignChildSlots()
        {
            foreach (var parent in nodes)
            {
                var childEdges = parent.nodeEdges
                    .Where(e => e.from == parent && e.to.state != NodeState.Hidden)
                    .OrderBy(e => e.to.cachedKey)
                    .ToList();
                int count = childEdges.Count;
                for (int i = 0; i < count; i++)
                {
                    childEdges[i].childSlot = i;
                    childEdges[i].siblingCount = Mathf.Max(1, count);
                }
            }
        }

        private Vector2 GetFlowerDirection(ResearchEdge edge, Vector2 parentPos)
        {
            int count = Mathf.Max(1, edge.siblingCount);
            if (count == 1 && parentPos.sqrMagnitude > 1f)
                return parentPos.normalized;

            float phase = edge.from.cachedPhase;
            float angle = phase + (Mathf.PI * 2f * edge.childSlot / count);
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        private static float StableAngle(string key)
        {
            unchecked
            {
                uint hash = 2166136261u;
                if (key != null)
                {
                    for (int i = 0; i < key.Length; i++)
                    {
                        hash ^= key[i];
                        hash *= 16777619u;
                    }
                }
                return (hash / (float)uint.MaxValue) * Mathf.PI * 2f;
            }
        }

        private bool IsNormallyHidden(ResearchProjectDef def)
        {
            if (def.IsHidden) return true;

            if (BetterResearchMenuMod.settings.restrictViewingFutureTechLevels && def.techLevel > Faction.OfPlayer.def.techLevel)
                return true;

            if (BetterResearchMenuMod.settings.restrictViewingFutureProjects && !def.IsFinished && !def.PrerequisitesCompleted
                && !(BetterResearchMenuMod.settings.foundationsAlwaysVisible && def.IsFoundation()))
                return true;

            if (ShouldHideDiscoveryLockedNode(def)) return true;

            if (def.HasModExtension<EmergenceExtension>())
            {
                if (!BetterResearchMenuMod.settings.enableEmergence) return true;
                if (BetterResearchMenuMod.settings.hideFinishedEmergenceNodes && def.IsFinished) return true;
                if (def.techLevel < State.startingScenarioTechLevel) return true;
                var ext = def.GetModExtension<EmergenceExtension>();
                if (ext.targetLevel <= State.startingScenarioTechLevel) return true;
                if (def.techLevel != currentEra && currentEra != TechLevel.Undefined) return true;
                if (BetterResearchMenuMod.settings.advancementTiedTo == AdvancementType.EraCompletion)
                {
                    var progress = GetAdvancementProgressRaw(def.techLevel, DefsOf.Main, out _, out _);
                    if (progress < 1f) return true;
                }
            }
            return false;
        }

        private NodeState GetNodeState(ResearchProjectDef def)
        {
            bool normallyHidden = IsNormallyHidden(def);
            if (!GodModeReveal && normallyHidden)
                return NodeState.Hidden;

            if (State.nodeStates.TryGetValue(def.defName, out var state))
                return state;

            if (normallyHidden)
                return NodeState.Expanded;

            if (def.IsFinished)
            {
                if (BetterResearchMenuMod.settings.neverCollapseFoundations && def.IsFoundation()) return NodeState.Expanded;
                return BetterResearchMenuMod.settings.startCollapsed ? NodeState.Minimized : NodeState.Expanded;
            }
            bool isOrphan = def.prerequisites.NullOrEmpty() && def.hiddenPrerequisites.NullOrEmpty();
            if (isOrphan && !def.IsFinished)
            {
                if (BetterResearchMenuMod.settings.neverCollapseFoundations && def.IsFoundation()) return NodeState.Expanded;
                return NodeState.Minimized;
            }
            if (def.PrerequisitesCompleted) return NodeState.Dot;

            return NodeState.Expanded;
        }

        private void InitPhysicsLayout()
        {
            physicsTemperature = 200f;
            layoutActiveCount = nodes.Count(n => n.state != NodeState.Hidden);
            layoutTicksDone = 0;
            layoutTicksRemaining = layoutActiveCount == 0 ? 0 : LayoutMaxTicks;
        }

        private void AdvanceLayoutSettle()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (layoutTicksRemaining > 0)
            {
                PhysicsTick(0.04f, true);
                layoutTicksRemaining--;
                layoutTicksDone++;

                if (layoutTicksDone > 150 && (velocitySum / layoutActiveCount) < 0.001f)
                {
                    layoutTicksRemaining = 0;
                    break;
                }
                if (watch.Elapsed.TotalMilliseconds >= LayoutFrameBudgetMs) break;
            }

            if (layoutTicksRemaining > 0) return;

            physicsTemperature = 0f;
            foreach (var node in nodes)
            {
                node.velocity = Vector2.zero;
                node.drawPos = node.pos;
                if (!node.isPhantom || node.isHistorical) State.nodePositions[node.cachedKey] = node.pos;
            }
            if (pendingCameraFit)
            {
                pendingCameraFit = false;
                FitInitialCamera();
            }
        }

        public override void WindowUpdate()
        {
            var filterText = quickSearchWidget.filter.Text;
            if (filterText != lastFilterText)
            {
                lastFilterText = filterText;
                if (string.IsNullOrEmpty(filterText))
                {
                    searchPending = false;
                    UpdateCustomSearch();
                }
                else
                {
                    lastSearchTypingTime = Time.realtimeSinceStartup;
                    searchPending = true;
                }
            }
            if (searchPending && Time.realtimeSinceStartup - lastSearchTypingTime >= 0.8f)
            {
                searchPending = false;
                UpdateCustomSearch();
            }

            if (autoOpenEnabled)
            {
                autoOpenTimer -= Time.deltaTime;
                if (autoOpenTimer <= 0f)
                {
                    autoOpenTimer = BetterResearchMenuMod.settings.autoOpenRate;
                    var candidates = nodes.Where(n => IsAutoOpenCandidate(n) && !ShouldExemptFromAutoOpen(n)).ToList();
                    if (candidates.Count > 0)
                    {
                        var toExpand = candidates.RandomElement();
                        toExpand.state = NodeState.Expanded;
                        State.nodeStates[toExpand.def.defName] = NodeState.Expanded;
                        State.snoozedNodes?.Remove(toExpand.def.defName);
                        MarkNodePop(toExpand.def.defName);
                        MarkPopPulse(toExpand.def.defName, Time.realtimeSinceStartup);
                        physicsTemperature = Mathf.Max(physicsTemperature, 100f);
                        DefsOf.BRM_ExpandingNode.PlayOneShotOnCamera();
                    }
                }
            }
            if (lastCurTab != CurTab)
            {
                lastCurTab = CurTab;
                zoom = 1f;
                InitPhysics(true);
            }

            bool currentGodMode = GodModeReveal;
            if (currentGodMode != lastGodMode)
            {
                lastGodMode = currentGodMode;
                OnGodModeChanged(currentGodMode);
            }

            if (selectedProject != null && (selectedNode == null || selectedNode.isGroupNode || selectedNode.isPhantom || selectedNode.def != selectedProject))
            {
                selectedNode = nodes.FirstOrDefault(n => !n.isPhantom && !n.isGroupNode && n.def == selectedProject);
            }
            else if (selectedNode != null && !selectedNode.isGroupNode && !selectedNode.isPhantom && selectedProject != selectedNode.def)
            {
                selectedProject = selectedNode.def;
            }

            int currentStateHash = 0;
            var allDefs = DefDatabase<ResearchProjectDef>.AllDefsListForReading;
            for (int i = 0; i < allDefs.Count; i++)
            {
                if (allDefs[i].IsFinished) currentStateHash++;
                if (allDefs[i].PrerequisitesCompleted) currentStateHash++;
                if (ShouldHideDiscoveryLockedNode(allDefs[i])) currentStateHash += 3;
            }

            if (lastStateCheckHash != currentStateHash)
            {
                if (lastStateCheckHash != -1)
                {
                    InitPhysics(false);
                    physicsTemperature = Mathf.Max(physicsTemperature, 100f);
                }
                lastStateCheckHash = currentStateHash;
                foreach (var node in nodes)
                {
                    if (node.isPhantom || node.isGroupNode) continue;
                    node.isFinishedCache = node.def.IsFinished;
                    node.canStartNowCache = node.def.CanStartNow;
                    node.isLockedCache = !node.canStartNowCache && !node.isFinishedCache;
                }
            }

            currentBgColor = Color.Lerp(currentBgColor, CurTab == DefsOf.Anomaly ? ColorAnomalyBackground : CurTab == DefsOf.VGE_Gravtech ? ColorVGEBackground : ColorGraphBackground, Time.deltaTime * 5f);

            if (wasDraggingNode && hasSignificantDrag)
            {
                physicsTemperature = Mathf.Max(physicsTemperature, 100f);
            }

            if (layoutTicksRemaining > 0)
            {
                AdvanceLayoutSettle();
                foreach (var node in nodes) node.drawPos = node.pos;
                return;
            }

            bool isFastForwarding = fastForwardTicks > 0;
            int ticksThisFrame = isFastForwarding ? Mathf.Min(fastForwardPerFrame, fastForwardTicks) : 1;

            RefreshExpandedChildCounts();
            float scaleDt = isFastForwarding ? 1f : Time.deltaTime;
            for (int i = 0; i < nodes.Count; i++)
            {
                nodes[i].UpdateSmoothedScale(scaleDt);
            }

            var budget = isFastForwarding ? System.Diagnostics.Stopwatch.StartNew() : null;
            for (int i = 0; i < ticksThisFrame; i++)
            {
                PhysicsTick(0.02f, isFastForwarding);
                if (!isFastForwarding) continue;
                fastForwardTicks--;
                int ticksDone = fastForwardTotal - fastForwardTicks;
                if (layoutActiveCount > 0 && (velocitySum / layoutActiveCount) < 0.001f) fastForwardQuietTicks++;
                else fastForwardQuietTicks = 0;
                bool annealedOut = physicsTemperature < 0.02f;
                bool trulySettled = ticksDone > FastForwardMinTicks && fastForwardQuietTicks >= FastForwardQuietTicksNeeded;
                if (annealedOut || trulySettled)
                {
                    fastForwardTicks = 0;
                    break;
                }
                if (budget.Elapsed.TotalMilliseconds >= FastForwardFrameBudgetMs) break;
            }

            foreach (var node in nodes)
            {
                if (node.isDragging)
                {
                    node.drawPos = node.pos;
                    node.dampVelocity = Vector2.zero;
                }
                else
                {
                    node.drawPos = Vector2.SmoothDamp(node.drawPos, node.pos, ref node.dampVelocity, 0.05f);
                }
            }

            if (physicsTemperature <= 0.5f)
            {
                foreach (var node in nodes)
                    node.drawPos = node.pos;
            }
        }

        private void MigrateGodModeNodeStates()
        {
            if (State.migratedGodModeStates) return;
            State.migratedGodModeStates = true;
            if (State.nodeStates == null || State.nodeStates.Count == 0) return;

            var stale = new List<string>();
            foreach (var pair in State.nodeStates)
            {
                if (pair.Value != NodeState.Expanded) continue;
                var def = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(pair.Key);
                if (def == null) continue;
                if (def.IsFinished || def.PrerequisitesCompleted) continue;
                stale.Add(pair.Key);
            }
            if (stale.Count == 0) return;
            foreach (var key in stale)
            {
                State.nodeStates.Remove(key);
                State.expandedNodeOrder?.Remove(key);
            }
            if (Prefs.DevMode)
                Log.Message($"[BRM] cleared {stale.Count} stale god-mode node states");
        }

        private void OnGodModeChanged(bool godModeOn)
        {
            bool anyChanged = true;

            if (!godModeOn)
            {
                bool hasAccessToTab = true;
                if (CurTab == DefsOf.Anomaly)
                {
                    hasAccessToTab = HasAccessToAnomalyTab();
                }
                else if (CurTab == DefsOf.VGE_Gravtech)
                {
                    hasAccessToTab = DefsOf.VGE_Gravtech != null && DefsOf.BasicGravtech.IsFinished;
                }

                bool hasAccessToEra = true;
                if (CurTab == DefsOf.Main && currentEra != TechLevel.Undefined && BetterResearchMenuMod.settings.restrictResearchToTechLevel)
                {
                    if (currentEra > Faction.OfPlayer.def.techLevel)
                    {
                        hasAccessToEra = false;
                    }
                }

                if (!hasAccessToTab || !hasAccessToEra)
                {
                    CurTab = DefsOf.Main;
                    lastCurTab = DefsOf.Main;
                    currentEra = TechLevel.Undefined;
                    selectionLocked = false;
                    selectedNode = null;
                    selectedProject = null;
                    zoom = 1f;
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                FastForwardPhysics();
            }
        }

        private void RefreshExpandedChildCounts()
        {
            for (int i = 0; i < nodes.Count; i++)
                nodes[i].expandedChildCount = 0;

            for (int i = 0; i < edges.Count; i++)
            {
                var edge = edges[i];
                if (edge.to.state == NodeState.Expanded)
                    edge.from.expandedChildCount++;
            }

            bool dynamicMode = ResearchNode.DynamicScalingMode;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                n.cachedWeight = 1f + Mathf.Sqrt(dynamicMode ? n.expandedChildCount : n.childCount) * 0.5f;
                n.RefreshRecollapsed();
            }
        }

        private void EnsureRepulsionBuffers(int nodeCount)
        {
            if (repSumX != null && repSumX.Length >= nodeCount) return;
            int cap = nodeCount + 200;
            repAccStride = cap;
            repSumX = new float[cap];
            repSumY = new float[cap];
            repAccXFlat = new float[cap * MaxRepulsionPartitions];
            repAccYFlat = new float[cap * MaxRepulsionPartitions];
        }

        private void ComputeRepulsionPartition(int p)
        {
            int n = tickNodeCount;
            int baseOff = p * repAccStride;
            var ax = repAccXFlat;
            var ay = repAccYFlat;
            int rowStart = 0;
            int rowEnd = 0;

            while (true)
            {
                if (rowStart >= rowEnd)
                {
                    rowStart = System.Threading.Interlocked.Add(ref repRowCursor, RepulsionRowChunk) - RepulsionRowChunk;
                    if (rowStart >= n) break;
                    rowEnd = Mathf.Min(rowStart + RepulsionRowChunk, n);
                }
                int ni = rowStart++;
                if (isHiddenCache[ni]) continue;

                float nx = pX[ni];
                float ny = pY[ni];
                bool isCollapsed = isCollapsedCache[ni];
                float nodeRadius = radiusCache[ni];
                float nodeHub = hubFactorCache[ni];
                float nodeHubRepulsion = (HubPairRepulsion - 1f) * nodeHub;
                float nodeHubBuffer = tickHubBufferSpan * nodeHub;
                float mulIfOtherColl = isCollapsed ? 2.0f : 0.15f;
                float mulIfOtherNotColl = isCollapsed ? 0.15f : 1f;
                float baseRepWeight = tickBaseRep * weightCache[ni];
                int niRow = ni * n;
                float accX = 0f;
                float accY = 0f;

                for (int oi = ni + 1; oi < n; oi++)
                {
                    if (isHiddenCache[oi]) continue;

                    float dx = nx - pX[oi];
                    float dy = ny - pY[oi];
                    float distSq = dx * dx + dy * dy;

                    if (!(distSq >= 1f))
                    {
                        int jn = (ni * 7919 + oi) & (JitterNoiseCount - 1);
                        dx = jitterNoise[jn];
                        dy = jitterNoise[(jn + 512) & (JitterNoiseCount - 1)];
                        if (dx == 0f && dy == 0f) dx = 0.01f;
                        distSq = dx * dx + dy * dy;
                    }

                    float forceMagSq = baseRepWeight * weightCache[oi] / distSq;

                    if (adjacencyMatrixFlat[niRow + oi]) forceMagSq *= 0.4f;

                    float otherHub = hubFactorCache[oi];

                    forceMagSq *= 1f + nodeHubRepulsion * otherHub;
                    forceMagSq *= isCollapsedCache[oi] ? mulIfOtherColl : mulIfOtherNotColl;

                    float minDist = nodeRadius + radiusCache[oi] + BaseCollisionBuffer + nodeHubBuffer * otherHub;
                    if (distSq < minDist * minDist)
                    {
                        float dist = Mathf.Sqrt(distSq);
                        forceMagSq += (minDist - dist) * 2000f / dist;
                    }

                    float fx = dx * forceMagSq;
                    float fy = dy * forceMagSq;
                    accX += fx;
                    accY += fy;
                    ax[baseOff + oi] -= fx;
                    ay[baseOff + oi] -= fy;
                }

                ax[baseOff + ni] += accX;
                ay[baseOff + ni] += accY;
            }
        }

        private float ComputeNodeForces(int ni)
        {
            var node = nodes[ni];
            if (node.isDragging || isHiddenCache[ni] || (node.isPhantom && !node.isHistorical) || node.isAnchor)
            {
                node.velocity = Vector2.zero;
                return 0f;
            }

            float nx = pX[ni];
            float ny = pY[ni];

            float repX = repSumX[ni];
            float repY = repSumY[ni];

            float attX = 0f;
            float attY = 0f;
            float branchX = 0f;
            float branchY = 0f;

            int edgeCount = node.nodeEdges.Count;
            for (int e = 0; e < edgeCount; e++)
            {
                var edge = node.nodeEdges[e];
                var other = (edge.from == node) ? edge.to : edge.from;
                int oi = other.nodeIndex;
                if (isHiddenCache[oi]) continue;

                float dx = pX[oi] - nx;
                float dy = pY[oi] - ny;
                float distSq = dx * dx + dy * dy;

                if (!(distSq >= 100f)) continue;

                float dist = Mathf.Sqrt(distSq);

                const float k_att = 200f;
                float attMul = 1f;

                bool fromCollapsed = isCollapsedCache[edge.from.nodeIndex];
                bool toCollapsed = isCollapsedCache[edge.to.nodeIndex];
                if (toCollapsed) attMul = 30f;
                else if (fromCollapsed) attMul = 6f;

                float slack = ClusterEdgeSlack(ni, oi);
                float mul = (dist / k_att) * attMul * tickContForce * slack;
                attX += dx * mul;
                attY += dy * mul;

                var parent = edge.from;
                var child = edge.to;
                float px = pX[parent.nodeIndex];
                float py = pY[parent.nodeIndex];
                Vector2 branchDir = GetFlowerDirection(edge, new Vector2(px, py));
                float radialX = branchDir.x;
                float radialY = branchDir.y;

                float desiredLength = edge.isGroupEdge ? 320f : 280f;
                if (toCollapsed) desiredLength *= 0.85f;
                else if (fromCollapsed) desiredLength *= 1.15f;

                if (ResearchNode.DynamicScalingMode)
                    desiredLength += Mathf.Max(0f, radiusCache[parent.nodeIndex] - 40f);

                float desiredChildX = px + radialX * desiredLength;
                float desiredChildY = py + radialY * desiredLength;
                float branchMul = 0.9f * tickContForce * slack;

                if (node == child)
                {
                    float childForceX = (desiredChildX - nx) * branchMul;
                    float childForceY = (desiredChildY - ny) * branchMul;
                    float outwardProgress = ((nx - px) * radialX) + ((ny - py) * radialY);
                    if (outwardProgress < desiredLength * 0.6f)
                    {
                        float push = (desiredLength * 0.6f - outwardProgress) * 3f * tickContForce;
                        childForceX += radialX * push;
                        childForceY += radialY * push;
                    }
                    branchX += childForceX;
                    branchY += childForceY;
                }
                else if (node == parent)
                {
                    branchX += (nx - desiredChildX) * branchMul * 0.15f;
                    branchY += (ny - desiredChildY) * branchMul * 0.15f;
                }
            }

            float distToCenterSq = nx * nx + ny * ny;
            float distanceMultiplier = 1f + Mathf.Max(0f, distToCenterSq - tickGraphRadiusBoundSq) / tickGraphRadiusBoundSq;
            float centerForceFactor = centerForceBaseCache[ni] * distanceMultiplier;

            float cx = -nx * centerForceFactor;
            float cy = -ny * centerForceFactor;

            ApplyClusterForce(ni, nx, ny, ref cx, ref cy);

            float outwardPushFactor = 1f - hubFactorCache[ni];
            if (parentCountCache[ni] > 0 && outwardPushFactor > 0f)
            {
                float minChildRadius = tickGraphRadiusBound * 0.45f;
                if (distToCenterSq > 1f && distToCenterSq < minChildRadius * minChildRadius)
                {
                    float distToCenter = Mathf.Sqrt(distToCenterSq);
                    float push = (minChildRadius - distToCenter) * 0.25f * tickCenterForceMul * outwardPushFactor;
                    cx += (nx / distToCenter) * push;
                    cy += (ny / distToCenter) * push;
                }
            }

            float leashRadius = tickGraphRadiusBound * 1.8f;
            if (distToCenterSq > leashRadius * leashRadius)
            {
                float distToCenter = Mathf.Sqrt(distToCenterSq);
                float leashPull = (distToCenter - leashRadius) * 0.8f * tickCenterForceMul;
                cx -= (nx / distToCenter) * leashPull;
                cy -= (ny / distToCenter) * leashPull;
            }

            float totalForceX = repX + attX + branchX + cx;
            float totalForceY = repY + attY + branchY + cy;

            node.lastRepulsionForce = new Vector2(repX, repY);
            node.lastAttractionForce = new Vector2(attX, attY);
            node.lastCenterForce = new Vector2(cx, cy);

            float vx = node.velocity.x;
            float vy = node.velocity.y;
            float invMass = invMassCache[ni];

            vx = (vx + totalForceX * invMass * tickDt) * 0.75f;
            vy = (vy + totalForceY * invMass * tickDt) * 0.75f;

            float speedSq = vx * vx + vy * vy;
            float physTempSq = physicsTemperature * physicsTemperature;

            if (speedSq > physTempSq)
            {
                float speed = Mathf.Sqrt(speedSq);
                float shrink = physicsTemperature / speed;
                vx *= shrink;
                vy *= shrink;
                speedSq = physTempSq;
            }
            else if (speedSq < 0.0025f && !tickIgnoreSettings)
            {
                vx = 0f;
                vy = 0f;
                speedSq = 0f;
            }

            node.velocity = new Vector2(vx, vy);
            return speedSq;
        }

        private void PhysicsTick(float dt, bool ignoreSettings = false)
        {
            if (!BetterResearchMenuMod.settings.physicsEnabled && !ignoreSettings) { physicsTemperature = 0f; return; }
            if (physicsTemperature < 0.01f) { physicsTemperature = 0f; velocitySum = 0f; return; }

            velocitySum = 0f;
            int nodeCount = nodes.Count;
            float k_rep = 500f * BetterResearchMenuMod.settings.spacingForceMultiplier;
            float baseRep = (k_rep * k_rep) * 0.2f;
            float contForce = BetterResearchMenuMod.settings.contractingForceMultiplier;
            float centerForceMul = BetterResearchMenuMod.settings.centerForceMultiplier;

            float graphRadiusBound = Mathf.Max(300f, Mathf.Sqrt(nodeCount) * 120f);
            float graphRadiusBoundSq = graphRadiusBound * graphRadiusBound;
            float dynamicHubBuffer = Mathf.Clamp(12000f / Mathf.Max(1, nodeCount), 150f, 600f);
            float hubBufferSpan = dynamicHubBuffer - BaseCollisionBuffer;
            float invDynamicScaleSpan = 1f / (ResearchNode.DynamicScaleMax - 1f);
            bool dynamicMode = ResearchNode.DynamicScalingMode;

            tickNodeCount = nodeCount;
            tickBaseRep = baseRep;
            tickContForce = contForce;
            tickCenterForceMul = centerForceMul;
            tickGraphRadiusBound = graphRadiusBound;
            tickGraphRadiusBoundSq = graphRadiusBoundSq;
            tickHubBufferSpan = hubBufferSpan;
            tickDt = dt;
            tickIgnoreSettings = ignoreSettings;

            if (jitterNoise == null)
            {
                jitterNoise = new float[JitterNoiseCount];
                for (int i = 0; i < JitterNoiseCount; i++) jitterNoise[i] = Rand.Value - 0.5f;
            }

            if (isHiddenCache.Length < nodeCount)
            {
                int newSize = nodeCount + 200;
                isHiddenCache = new bool[newSize];
                isCollapsedCache = new bool[newSize];
                hubFactorCache = new float[newSize];
                weightCache = new float[newSize];
                radiusCache = new float[newSize];
                pX = new float[newSize];
                pY = new float[newSize];
                centerForceBaseCache = new float[newSize];
                parentCountCache = new int[newSize];
                invMassCache = new float[newSize];
            }

            for (int i = 0; i < nodeCount; i++)
            {
                var n = nodes[i];
                bool hidden = n.state == NodeState.Hidden;
                isHiddenCache[i] = hidden;
                if (hidden) continue;

                bool coll = n.state == NodeState.Dot || n.state == NodeState.Minimized;
                isCollapsedCache[i] = coll;
                float dynScale = n.DynamicScale;

                float hubFactor;
                if (n.isGroupNode) hubFactor = 1f;
                else if (!dynamicMode) hubFactor = n.isFoundation ? 1f : 0f;
                else hubFactor = (dynScale - 1f) * invDynamicScaleSpan;
                hubFactorCache[i] = hubFactor;
                weightCache[i] = n.cachedWeight;

                if (n.isGroupNode) n.collisionRadius = 25f;
                else if (coll)
                {
                    if (n.UsesLargeNodeStyle) n.collisionRadius = 52f;
                    else n.collisionRadius = 20f * Mathf.Sqrt(dynScale);
                    n.collisionRadius *= n.CollapsedShrink;
                }
                else
                {
                    if (n.UsesLargeNodeStyle) n.collisionRadius = 104f;
                    else n.collisionRadius = 40f * dynScale;
                }
                radiusCache[i] = n.collisionRadius * n.customScale;
                pX[i] = n.pos.x;
                pY[i] = n.pos.y;
                if (float.IsNaN(pX[i]) || float.IsNaN(pY[i]))
                {
                    pX[i] = Rand.Range(-10f, 10f);
                    pY[i] = Rand.Range(-10f, 10f);
                    n.pos = new Vector2(pX[i], pY[i]);
                    n.velocity = Vector2.zero;
                }
                int parentCount = Mathf.Max(0, n.edgeCount - n.childCount);
                parentCountCache[i] = parentCount;
                float centerWeight;
                if (n.edgeCount == 0)
                    centerWeight = 2.8f;
                else
                {
                    int scaleChildCount = dynamicMode ? n.expandedChildCount : n.childCount;
                    if (parentCount == 0 && n.childCount > 0)
                        centerWeight = 0.7f;
                    else if (scaleChildCount >= 3)
                        centerWeight = 0.22f;
                    else
                        centerWeight = 0.04f;

                    if (hubFactor > 0f)
                        centerWeight += (HubCenterWeight - centerWeight) * hubFactor;
                }
                centerForceBaseCache[i] = 1.5f * centerForceMul * centerWeight;
                invMassCache[i] = 1f / n.cachedMass;
            }

            PrepareClusterForces(nodeCount);

            EnsureRepulsionBuffers(nodeCount);
            tickPartitions = nodeCount >= ParallelNodeThreshold
                ? Mathf.Clamp(Environment.ProcessorCount, 1, MaxRepulsionPartitions)
                : 1;
            int clearLen = tickPartitions * repAccStride;
            Array.Clear(repAccXFlat, 0, clearLen);
            Array.Clear(repAccYFlat, 0, clearLen);

            repRowCursor = 0;
            if (tickPartitions > 1) Parallel.For(0, tickPartitions, ComputeRepulsionPartition);
            else ComputeRepulsionPartition(0);

            for (int i = 0; i < nodeCount; i++)
            {
                float sx = 0f;
                float sy = 0f;
                for (int p = 0; p < tickPartitions; p++)
                {
                    int o = p * repAccStride + i;
                    sx += repAccXFlat[o];
                    sy += repAccYFlat[o];
                }
                repSumX[i] = sx;
                repSumY[i] = sy;
            }

            if (nodeCount >= ParallelNodeThreshold)
            {
                float velTotal = 0f;
                object velGate = new object();
                Parallel.For(0, nodeCount, () => 0f,
                    (ni, loopState, local) => local + ComputeNodeForces(ni),
                    local => { lock (velGate) velTotal += local; });
                velocitySum = velTotal;
            }
            else
            {
                float velTotal = 0f;
                for (int ni = 0; ni < nodeCount; ni++) velTotal += ComputeNodeForces(ni);
                velocitySum = velTotal;
            }

            for (int i = 0; i < nodeCount; i++)
            {
                var node = nodes[i];
                if (node.isDragging || isHiddenCache[node.nodeIndex] || node.isAnchor) continue;

                node.pos.x += node.velocity.x * dt * 8f;
                node.pos.y += node.velocity.y * dt * 8f;
            }

            if (ignoreSettings) physicsTemperature *= FastForwardTempDecay;
            else
            {
                physicsTemperature *= 0.98f;
                if (wasDraggingNode || hasSignificantDrag)
                {
                    physicsTemperature = Mathf.Max(physicsTemperature, 20f);
                }
            }
        }

        private float velocitySum = 0f;
        private const int ParallelNodeThreshold = 250;
        private const int MaxRepulsionPartitions = 16;
        private const int RepulsionRowChunk = 8;
        private int repRowCursor;
        private float[] repAccXFlat;
        private float[] repAccYFlat;
        private float[] repSumX;
        private float[] repSumY;
        private int repAccStride;
        private int tickPartitions;
        private const int JitterNoiseCount = 1024;
        private static float[] jitterNoise;
        private int tickNodeCount;
        private float tickBaseRep;
        private float tickContForce;
        private float tickCenterForceMul;
        private float tickGraphRadiusBound;
        private float tickGraphRadiusBoundSq;
        private float tickHubBufferSpan;
        private float tickDt;
        private bool tickIgnoreSettings;
        private HashSet<(ResearchNode, ResearchNode)> phantomEdgeSet = new HashSet<(ResearchNode, ResearchNode)>();

        public static List<ResearchProjectDef> EffectivePrereqs(ResearchProjectDef def)
        {
            if (def == null) return null;
            if (def.hiddenPrerequisites.NullOrEmpty()) return def.prerequisites;
            if (def.prerequisites.NullOrEmpty()) return def.hiddenPrerequisites;
            var merged = new List<ResearchProjectDef>(def.prerequisites);
            for (int i = 0; i < def.hiddenPrerequisites.Count; i++)
            {
                var hp = def.hiddenPrerequisites[i];
                if (hp != null && !merged.Contains(hp)) merged.Add(hp);
            }
            return merged;
        }

        private void LinkMissingPrerequisites()
        {
            var realByDef = new Dictionary<ResearchProjectDef, ResearchNode>();
            var stubByDef = new Dictionary<ResearchProjectDef, ResearchNode>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.isGroupNode || n.def == null) continue;
                if (!n.isPhantom) realByDef[n.def] = n;
                else if (n.isHistorical) stubByDef[n.def] = n;
            }

            bool eraPassRan = CurTab == DefsOf.Main && currentEra != TechLevel.Undefined;
            bool showStubs = BetterResearchMenuMod.settings.showHistoricalPrerequisites;
            List<string> unresolved = Prefs.DevMode ? new List<string>() : null;
            int stubsAdded = 0;
            int realCount = nodes.Count;

            for (int i = 0; i < realCount; i++)
            {
                var node = nodes[i];
                if (node.isPhantom || node.isGroupNode || node.def == null) continue;
                var prereqs = EffectivePrereqs(node.def);
                if (prereqs == null) continue;

                foreach (var prereq in prereqs)
                {
                    if (prereq == null) continue;

                    if (realByDef.TryGetValue(prereq, out var existing))
                    {
                        if (existing.state == NodeState.Hidden)
                            unresolved?.Add(node.def.defName + " <- " + prereq.defName + " (parent hidden)");
                        else if (!node.connectedNodes.Contains(existing))
                        {
                            LinkRealEdge(existing, node);
                            unresolved?.Add(node.def.defName + " <- " + prereq.defName + " (edge repaired)");
                        }
                        continue;
                    }
                    if (eraPassRan && prereq.techLevel != currentEra && prereq.techLevel != TechLevel.Undefined) continue;

                    if (!GodModeReveal && IsNormallyHidden(prereq))
                    {
                        unresolved?.Add(node.def.defName + " <- " + prereq.defName + " (parent suppressed)");
                        continue;
                    }
                    if (!showStubs)
                    {
                        unresolved?.Add(node.def.defName + " <- " + prereq.defName + " (stubs off)");
                        continue;
                    }

                    if (!stubByDef.TryGetValue(prereq, out var stub))
                    {
                        stub = CreateHistoricalStub(prereq, node);
                        stubByDef[prereq] = stub;
                        stubsAdded++;
                        unresolved?.Add(node.def.defName + " <- " + prereq.defName
                            + " (stub added, prereq tab " + (prereq.tab?.defName ?? "null") + ")");
                    }
                    LinkPhantomEdge(stub, node);
                }
            }

            if (unresolved == null) return;

            int unlinked = 0;
            int farParent = 0;
            var examples = new List<string>();
            for (int i = 0; i < realCount; i++)
            {
                var node = nodes[i];
                if (node.isPhantom || node.isGroupNode || node.def == null) continue;
                var checkPrereqs = EffectivePrereqs(node.def);
                if (checkPrereqs.NullOrEmpty()) continue;

                float nearest = -1f;
                for (int e = 0; e < node.nodeEdges.Count; e++)
                {
                    var edge = node.nodeEdges[e];
                    if (edge.isGroupEdge || edge.to != node || edge.from.state == NodeState.Hidden) continue;
                    float d = (edge.from.pos - node.pos).magnitude;
                    if (nearest < 0f || d < nearest) nearest = d;
                }

                if (nearest < 0f)
                {
                    unlinked++;
                    if (examples.Count < 15)
                        examples.Add(node.def.defName + ": no visible parent (prereqs "
                            + string.Join(",", checkPrereqs.Select(x => x.defName)) + ")");
                }
                else if (nearest > 1500f)
                {
                    farParent++;
                    if (examples.Count < 15)
                        examples.Add(node.def.defName + ": nearest parent " + nearest.ToString("F0") + " units away");
                }
            }

            Log.Message("[BetterResearchMenu] graph tab=" + (CurTab?.defName ?? "null") + " era=" + currentEra
                + " nodes=" + nodes.Count + " edges=" + edges.Count + " stubsAdded=" + stubsAdded
                + " noVisibleParent=" + unlinked + " farParent=" + farParent
                + " godReveal=" + GodModeReveal + " physics=" + BetterResearchMenuMod.settings.physicsEnabled
                + (unresolved.Count > 0 ? "\n  " + string.Join("\n  ", unresolved.Take(15)) : "")
                + (examples.Count > 0 ? "\n  " + string.Join("\n  ", examples) : ""));
        }

        private void LinkRealEdge(ResearchNode parentNode, ResearchNode node)
        {
            var edge = new ResearchEdge { from = parentNode, to = node };
            edges.Add(edge);
            parentNode.nodeEdges.Add(edge);
            node.nodeEdges.Add(edge);
            parentNode.edgeCount++;
            parentNode.childCount++;
            node.edgeCount++;
            parentNode.connectedNodes.Add(node);
            node.connectedNodes.Add(parentNode);
        }

        private ResearchNode CreateHistoricalStub(ResearchProjectDef prereq, ResearchNode child)
        {
            var stub = new ResearchNode
            {
                def = prereq,
                isPhantom = true,
                isHistorical = true,
                phantomEra = prereq.techLevel,
                state = NodeState.Minimized,
                isFoundation = false,
                isEmergence = false
            };
            stub.cachedKey = $"hist_{prereq.defName}_{(int)currentEra}";
            stub.isFinishedCache = prereq.IsFinished;
            stub.canStartNowCache = false;
            stub.isLockedCache = false;
            stub.matchesSearchCache = true;
            stub.cachedSearchTerms = new List<string> { prereq.label.ToLower() };

            if (State.nodePositions.TryGetValue(stub.cachedKey, out var saved)) stub.pos = saved;
            else
            {
                float angle = StableAngle(stub.cachedKey);
                stub.pos = child.pos + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 130f;
            }
            stub.drawPos = stub.pos;
            nodes.Add(stub);
            stub.nodeIndex = nodes.Count - 1;
            return stub;
        }

        private void LinkPhantomEdge(ResearchNode from, ResearchNode to)
        {
            if (!phantomEdgeSet.Add((from, to))) return;
            var edge = new ResearchEdge { from = from, to = to };
            edges.Add(edge);
            from.nodeEdges.Add(edge);
            to.nodeEdges.Add(edge);
            from.edgeCount++;
            from.childCount++;
            to.edgeCount++;
            from.connectedNodes.Add(to);
            to.connectedNodes.Add(from);
        }

        private Vector2 ComputeCentroidOffset()
        {
            var visible = nodes.Where(n => (!n.isPhantom || n.isHistorical) && n.state != NodeState.Hidden).ToList();
            if (visible.Count == 0) return Vector2.zero;
            float cx = 0f, cy = 0f;
            for (int i = 0; i < visible.Count; i++) { cx += visible[i].pos.x; cy += visible[i].pos.y; }
            return new Vector2(-cx / visible.Count, -cy / visible.Count);
        }

        private void UpdateCustomSearch()
        {
            currentSearchResults.Clear();
            searchResultsScroll = Vector2.zero;
            var filterText = quickSearchWidget.filter.Text;
            if (string.IsNullOrEmpty(filterText))
            {
                foreach (var node in nodes)
                {
                    node.matchesSearchCache = true;
                }
                quickSearchWidget.noResultsMatched = false;
            }
            else
            {
                string lower = filterText.ToLower();
                foreach (var node in nodes)
                {
                    if (node.isPhantom || node.isGroupNode)
                    {
                        node.matchesSearchCache = true;
                    }
                    else
                    {
                        bool matches = false;
                        if (node.cachedSearchTerms != null)
                        {
                            for (int i = 0; i < node.cachedSearchTerms.Count; i++)
                            {
                                if (node.cachedSearchTerms[i].Contains(lower))
                                {
                                    matches = true;
                                    break;
                                }
                            }
                        }
                        node.matchesSearchCache = matches;
                        if (matches && node.state != NodeState.Hidden)
                        {
                            currentSearchResults.Add(node);
                        }
                    }
                }
                currentSearchIndex = 0;
                quickSearchWidget.noResultsMatched = currentSearchResults.Count == 0;
            }
        }

        private void CenterOnSearchResult(bool scrollIntoView = true)
        {
            if (currentSearchResults.Count == 0) return;
            if (scrollIntoView) ScrollSearchResultIntoView();
            var targetNode = currentSearchResults[currentSearchIndex];
            selectedNode = targetNode;
            selectedProject = (targetNode.isGroupNode || targetNode.isPhantom) ? null : targetNode.def;
            EaseCameraTo(-targetNode.pos);
            cachedCameraOffsets[$"{CurTab.defName}_{currentEra}_{GodModeReveal}"] = cameraTarget;
        }

        private void ScrollSearchResultIntoView()
        {
            float maxScroll = Mathf.Max(0f, currentSearchResults.Count * SearchResultRowHeight - SearchResultsMaxVisible * SearchResultRowHeight);
            float target = currentSearchIndex * SearchResultRowHeight - (SearchResultsMaxVisible - 1) * SearchResultRowHeight * 0.5f;
            searchResultsScroll.y = Mathf.Clamp(target, 0f, maxScroll);
        }

        private Rect ComputeSearchResultsRect(Rect searchBarRect)
        {
            if (!quickSearchWidget.filter.Active || currentSearchResults.Count == 0) return default;
            int shown = Mathf.Min(currentSearchResults.Count, SearchResultsMaxVisible);
            return new Rect(searchBarRect.xMax - SearchResultsWidth, searchBarRect.yMax + 2f, SearchResultsWidth, shown * SearchResultRowHeight + 4f);
        }

        private void DrawResultRow(Rect rowRect, ResearchNode node, bool selected, List<ResearchProjectDef> activeProjects)
        {
            if (selected) Widgets.DrawBoxSolid(rowRect, ColorSearchResultSelected);
            else if (Mouse.IsOver(rowRect)) Widgets.DrawBoxSolid(rowRect, ColorSearchResultHover);

            var iconRect = new Rect(rowRect.x + 2f, rowRect.y + 2f, SearchResultRowHeight - 4f, SearchResultRowHeight - 4f);
            DrawBubble(iconRect, node.def, 3f, activeProjects, square: node.DrawAsSquare);

            var costRect = new Rect(rowRect.xMax - 46f, rowRect.y, 44f, rowRect.height);
            Text.Anchor = TextAnchor.MiddleRight;
            Text.Font = GameFont.Tiny;
            GUI.color = ColorSearchResultCost;
            Widgets.Label(costRect, node.def.Cost.ToString("F0"));
            GUI.color = Color.white;

            bool rowIsCurrent = Find.ResearchManager?.currentProj == node.def;
            int rowQueueIndex = rowIsCurrent ? -1 : ResearchQueue.DefNames.IndexOf(node.def.defName);
            float badgeWidth = rowIsCurrent || rowQueueIndex >= 0 ? 22f : 0f;
            if (badgeWidth > 0f)
            {
                var badgeRect = new Rect(costRect.x - badgeWidth, rowRect.y, badgeWidth, rowRect.height);
                Text.Anchor = TextAnchor.MiddleRight;
                Text.Font = GameFont.Tiny;
                GUI.color = rowIsCurrent ? ColorQueueCurrent : ColorQueuedBadge;
                Widgets.Label(badgeRect, rowIsCurrent ? "\u25b6" : (rowQueueIndex + 1).ToString());
                GUI.color = Color.white;
            }

            var labelRect = new Rect(iconRect.xMax + 5f, rowRect.y, costRect.x - badgeWidth - iconRect.xMax - 8f, rowRect.height);
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.Font = GameFont.Small;
            if (node.isFinishedCache) GUI.color = ColorEdgeFinished;
            Widgets.Label(labelRect, ((string)node.def.LabelCap).Truncate(labelRect.width));
            GUI.color = Color.white;

            TooltipHandler.TipRegion(rowRect, new TipSignal(
                () => "BRM_ResultRowTip".Translate(node.def.LabelCap), node.def.GetHashCode() ^ 0x5B12));
        }

        private bool ResultRowModifierAction(ResearchNode node)
        {
            if (node?.def == null) return false;
            if (IsResearchNowModifier())
            {
                if (node.isEmergence) return false;
                TryResearchNow(node.def);
                return true;
            }
            if (!Event.current.shift) return false;
            ToggleQueueEntry(node.def);
            return true;
        }

        private void DrawSearchResults(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, ColorSearchResultsBg);
            Widgets.DrawBox(rect, 1);

            var inner = rect.ContractedBy(2f);
            int count = currentSearchResults.Count;
            float contentHeight = count * SearchResultRowHeight;
            bool needsScroll = contentHeight > inner.height;
            var viewRect = new Rect(0f, 0f, inner.width - (needsScroll ? 16f : 0f), contentHeight);
            var activeProjects = GetActiveProjectsCached(CurTab);

            Widgets.BeginScrollView(inner, ref searchResultsScroll, viewRect);
            for (int i = 0; i < count; i++)
            {
                var node = currentSearchResults[i];
                var rowRect = new Rect(0f, i * SearchResultRowHeight, viewRect.width, SearchResultRowHeight);
                DrawResultRow(rowRect, node, i == currentSearchIndex, activeProjects);

                if (Widgets.ButtonInvisible(rowRect))
                {
                    if (ResultRowModifierAction(node)) continue;
                    currentSearchIndex = i;
                    CenterOnSearchResult(false);
                    selectionLocked = true;
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            Widgets.EndScrollView();
        }

        public override void DoWindowContents(Rect inRect)
        {
            activeProjectsCacheDirty = true;

            GUI.color = currentBgColor;
            GUI.DrawTexture(inRect, texGradient);
            GUI.color = Color.white;

            float browseShift = LayoutBrowse(inRect);
            if (prevBrowseWidth != browseShift)
            {
                cameraOffset.x -= (browseShift - prevBrowseWidth) / 2f / zoom;
                prevBrowseWidth = browseShift;
            }

            var panelWidth = RightPanelVisible ? RightPanelWidth : 0f;
            if (prevPanelWidth != panelWidth)
            {
                cameraOffset.x += (panelWidth - prevPanelWidth) / 2f / zoom;
                prevPanelWidth = panelWidth;
            }
            graphRect = new Rect(browseShift, TopBarHeight, inRect.width - panelWidth - browseShift, inRect.height - TopBarHeight - BottomBarHeight);

            float leftBarShift = LeftBarVisible && browseShift <= 0f ? 45f : 5f;

            var controlAreaRect = new Rect(leftBarShift + 5f, graphRect.height - 145f, 250f, 160f);
            float searchBarWidth = 200f;
            float searchBarHeight = 24f;
            var searchBarRect = new Rect(graphRect.width - searchBarWidth - 34f, 4f, searchBarWidth, searchBarHeight);
            var searchAreaExcl = new Rect(searchBarRect.x - 70f, searchBarRect.y, searchBarWidth + 104f, searchBarHeight);
            searchResultsRect = ComputeSearchResultsRect(searchBarRect);
            var pivot = graphPivot = GraphPivot(graphRect, inRect);

            var panelRect = new Rect(inRect.width - RightPanelWidth, TopBarHeight, RightPanelWidth, graphRect.height);

            ResearchQueueGroups.Sync();
            var activeProj = Find.ResearchManager?.currentProj;
            if (activeProj != lastAutoPoppedProj)
            {
                lastAutoPoppedProj = activeProj;
                TryPopOpenGroupChild(activeProj);
                if (activeProj != null)
                {
                    var startedNode = nodes.FirstOrDefault(n => !n.isPhantom && !n.isGroupNode && n.def == activeProj);
                    if (startedNode != null && startedNode.state != NodeState.Hidden)
                        SpawnCompletionRing(startedNode.drawPos, ColorRingStarted);
                }
            }
            var queueProjects = ResearchQueue.Projects();
            BuildQueueRows(queueProjects);
            queueCompactRect = GetQueueStripRect(inRect, queueRows.Count, panelWidth);
            queueHoverRect = GetQueueHoverRect(queueCompactRect);
            var searchOverlay = SearchResultsWindowRect;
            bool searchCoversMouse = searchOverlay.width > 0f && searchOverlay.Contains(Event.current.mousePosition);
            queueExpanded = queueCompactRect.width > 0f && !searchCoversMouse &&
                (queueCompactRect.Contains(Event.current.mousePosition) ||
                 (queueExpanded && queueHoverRect.Contains(Event.current.mousePosition)));
            queueStripRect = queueExpanded ? queueHoverRect : queueCompactRect;

            HandleInputs(graphRect, controlAreaRect, panelRect, searchAreaExcl, inRect, queueStripRect);

            var mousePos = Event.current.mousePosition;
            var localMousePos = mousePos - new Vector2(graphRect.x, graphRect.y);

            bool mouseInPanel = (PinRightPanel || selectedNode != null) && panelRect.Contains(Event.current.mousePosition);
            bool mouseOverQueue = queueStripRect.width > 0f && queueStripRect.Contains(mousePos);
            bool mouseOverLeftBar = LeftBarVisible && new Rect(0f, TopBarHeight, 55f, inRect.height - TopBarHeight - BottomBarHeight).Contains(mousePos);
            bool mouseOverAdvance = false;
            if (LeftBarVisible)
            {
                var advanceBtnRect = new Rect(50f + 15f, TopBarHeight + 15f, 200f, 40f);
                if (advanceBtnRect.Contains(mousePos)) mouseOverAdvance = true;
            }

            bool mouseOverSearchResults = searchResultsRect.width > 0f && searchResultsRect.Contains(localMousePos);
            bool mouseOverBrowse = browseExclRect.width > 0f && browseExclRect.Contains(mousePos);
            if (!mouseInPanel && !mouseOverQueue && !mouseOverLeftBar && !mouseOverAdvance && !mouseOverSearchResults && !mouseOverBrowse && !controlAreaRect.Contains(localMousePos) && !searchAreaExcl.Contains(localMousePos) && graphRect.Contains(mousePos))
            {
                ResearchNode hoveredNode = null;
                for (var i = nodes.Count - 1; i >= 0; i--)
                {
                    var node = nodes[i];
                    if (node.state == NodeState.Hidden) continue;
                    if (!node.matchesSearchCache) continue;
                    var screenPos = (node.drawPos + cameraOffset) * zoom + pivot;

                    bool isEmergence = node.isEmergence;
                    float nodeSize;

                    if (node.state == NodeState.Dot || node.state == NodeState.Minimized)
                    {
                        var hitSize = NodeSizeMinimized * zoom * node.CollapsedShrink;
                        var isHovering = IsOverNode(screenPos, localMousePos, hitSize, node.DrawAsSquare);
                        bool isLocked = node.isLockedCache;
                        var drawState = (node.state == NodeState.Minimized || isHovering || isLocked) ? NodeState.Minimized : NodeState.Dot;

                        float baseSize = drawState == NodeState.Minimized ? NodeSizeMinimized : NodeSizeDot;
                        nodeSize = node.GetNodeSize(baseSize, drawState) * zoom * node.customScale;
                        if (isEmergence && drawState == NodeState.Minimized) nodeSize *= 1.5f;
                    }
                    else
                    {
                        nodeSize = GetExpandedNodeSize(node);
                    }

                    if (IsOverNode(screenPos, localMousePos, nodeSize, node.DrawAsSquare))
                    {
                        hoveredNode = node;
                        break;
                    }
                }

                hoveredNodeFrame = hoveredNode;

                if (!selectionLocked && hoveredNode != null && !isPanning && !wasDraggingNode)
                {
                    if (!IsMysteryNode(hoveredNode) || BetterResearchMenuMod.settings.revealMysteryNodeOnHover)
                    {
                        selectedNode = hoveredNode;
                        selectedProject = (hoveredNode.isGroupNode || hoveredNode.isPhantom) ? null : hoveredNode.def;
                    }
                }

                if (Event.current.type == EventType.MouseDown && (Event.current.button == 0 || Event.current.button == 1 || Event.current.button == 2))
                {
                    if (hoveredNode != null && Event.current.button != 2)
                    {
                        if (IsResearchNowModifier() && !hoveredNode.isGroupNode && !hoveredNode.isPhantom && !hoveredNode.isEmergence)
                        {
                            TryResearchNow(hoveredNode.def);
                        }
                        else if (Event.current.button == 0 && Event.current.shift && !hoveredNode.isGroupNode && !hoveredNode.isPhantom)
                        {
                            ToggleQueueEntry(hoveredNode.def);
                        }
                        else if (Event.current.button == 0)
                        {
                            selectedNode = hoveredNode;
                            selectedProject = (hoveredNode.isGroupNode || hoveredNode.isPhantom) ? null : hoveredNode.def;

                            hoveredNode.isDragging = true;
                            StartGrabPulse(hoveredNode);
                            wasDraggingNode = true;
                            hasSignificantDrag = false;
                            dragStartMousePos = localMousePos;
                            var worldMousePos = ((localMousePos - pivot) / zoom) - cameraOffset;
                            dragOffset = hoveredNode.pos - worldMousePos;
                        }
                        else if (Event.current.button == 1 && Event.current.shift && !hoveredNode.isGroupNode && !hoveredNode.isPhantom)
                        {
                            TryFollowProject(hoveredNode.def);
                        }
                        else if (Event.current.button == 1)
                        {
                            if (!hoveredNode.isGroupNode && !hoveredNode.isPhantom)
                                CollapseNode(hoveredNode);
                        }
                        Event.current.Use();
                    }
                    else if (Event.current.button != 1)
                    {
                        if (Event.current.button == 0 && hoveredNode == null)
                        {
                            selectionLocked = false;
                            selectedNode = null;
                            selectedProject = null;
                        }
                        isPanning = true;
                        Event.current.Use();
                    }
                }
            }

            if (Event.current.rawType == EventType.MouseUp)
            {
                isPanning = false;
                if (wasDraggingNode)
                {
                    if (Event.current.button == 0 && selectedNode != null && !selectedNode.isGroupNode && !selectedNode.isPhantom && Vector2.Distance(localMousePos, dragStartMousePos) < 5f)
                    {
                        selectionLocked = true;
                        if (selectedNode.state == NodeState.Minimized || selectedNode.state == NodeState.Dot)
                        {
                            if (!GodModeReveal && selectedNode.isLockedCache)
                            {
                                var reasons = GetLockedReasons(selectedNode.def);
                                Messages.Message("Locked".Translate() + (reasons.Count > 0 ? ": " + reasons[0] : ""), MessageTypeDefOf.RejectInput, false);
                            }
                            else
                            {
                                selectedNode.state = NodeState.Expanded;
                                State.nodeStates[selectedNode.def.defName] = selectedNode.state;
                                State.snoozedNodes?.Remove(selectedNode.def.defName);
                                MarkNodePop(selectedNode.def.defName);
                                MarkPopPulse(selectedNode.def.defName, Time.realtimeSinceStartup);
                                selectedNode.RefreshRecollapsed();

                                if (BetterResearchMenuMod.settings.maxExpandedNodes > 0)
                                {
                                    State.expandedNodeOrder.Remove(selectedNode.def.defName);
                                    State.expandedNodeOrder.Add(selectedNode.def.defName);

                                    while (State.expandedNodeOrder.Count > BetterResearchMenuMod.settings.maxExpandedNodes)
                                    {
                                        var oldestDefName = State.expandedNodeOrder[0];
                                        State.expandedNodeOrder.RemoveAt(0);
                                        if (State.nodeStates.TryGetValue(oldestDefName, out var s) && s == NodeState.Expanded)
                                        {
                                            State.nodeStates[oldestDefName] = NodeState.Minimized;
                                            var oldNode = nodes.FirstOrDefault(n => !n.isPhantom && n.def.defName == oldestDefName);
                                            if (oldNode != null) oldNode.state = NodeState.Minimized;
                                        }
                                    }
                                }

                                physicsTemperature = Mathf.Max(physicsTemperature, 100f);
                                DefsOf.BRM_ExpandingNode.PlayOneShotOnCamera();
                                AnnounceFirstPopOut(selectedNode);
                                TriggerTutorialHints();

                                var visibleChildren = selectedNode.nodeEdges.Where(e => e.from == selectedNode && e.to.state != NodeState.Hidden).Select(e => e.to).ToList();
                                for (int i = 0; i < visibleChildren.Count; i++)
                                {
                                    var child = visibleChildren[i];
                                    var outDir = (child.pos - selectedNode.pos);
                                    if (outDir.sqrMagnitude < 0.01f)
                                    {
                                        float angle = ((float)i / visibleChildren.Count) * Mathf.PI * 2f;
                                        outDir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                                    }
                                    else
                                    {
                                        outDir = outDir.normalized;
                                    }
                                    child.velocity += outDir * 300f;
                                }
                            }
                        }
                        else if (selectedNode.state == NodeState.Expanded)
                        {
                            if (!GodModeReveal && selectedNode.isLockedCache)
                            {
                                var reasons = GetLockedReasons(selectedNode.def);
                                Messages.Message("Locked".Translate() + (reasons.Count > 0 ? ": " + reasons[0] : ""), MessageTypeDefOf.RejectInput, false);
                            }
                            else if (selectedNode.canStartNowCache && !GetActiveProjectsCached(CurTab).Contains(selectedNode.def))
                            {
                                if (selectedNode.def.HasModExtension<EmergenceExtension>() && selectedNode.def.techLevel == TechLevel.Animal)
                                {
                                    var emergenceDef = selectedNode.def;
                                    if (!ThemingCompat.TryWarnBeforeEmergence(emergenceDef, () => StartEmergenceProject(emergenceDef)))
                                        StartEmergenceProject(emergenceDef);
                                }
                                else
                                {
                                    AttemptBeginResearch(selectedNode.def);
                                }
                            }
                        }
                    }
                    if (hasSignificantDrag)
                    {
                        physicsTemperature = Mathf.Max(physicsTemperature, 100f);
                    }
                }

                wasDraggingNode = false;
                hasSignificantDrag = false;
                foreach (var node in nodes)
                    node.isDragging = false;
            }

            foreach (var node in nodes)
            {
                if (node.isDragging && Event.current.type == EventType.MouseDrag)
                {
                    hasSignificantDrag = true;
                    node.pos = ((localMousePos - pivot) / zoom) - cameraOffset + dragOffset;
                    node.velocity = Vector2.zero;
                    node.dampVelocity = Vector2.zero;
                    State.nodePositions[node.cachedKey] = node.pos;
                    physicsTemperature = Mathf.Max(physicsTemperature, 100f);
                }
            }

            EaseCamera();
            PruneNodePops();
            PrunePopPulses();
            if (hoveredNodeFrame != hoveredNodeLast)
            {
                hoveredNodeLast = hoveredNodeFrame;
                hoverLift = 0f;
            }
            hoveredNodeFrame = null;
            hoverLift = Mathf.Lerp(hoverLift, 1f, 1f - Mathf.Exp(-14f * Time.deltaTime));

            Widgets.BeginGroup(graphRect);

            Vector2 WorldToScreen(Vector2 worldPos)
            {
                return (worldPos + cameraOffset) * zoom + pivot;
            }

            DrawGroupClouds(cameraOffset, zoom, pivot, graphRect);

            var viewPort = new Rect(-200f, -200f, graphRect.width + 400f, graphRect.height + 400f);
            var activeProjects = GetActiveProjectsCached(CurTab);
            float pulseLifetime = GrabPulseMaxDepth * GrabPulseHopDelay + GrabPulseEdgeTime;
            float pulseAge = grabPulseDepth.Count == 0 ? -1f : Time.realtimeSinceStartup - grabPulseStart;
            if (pulseAge > pulseLifetime)
            {
                grabPulseDepth.Clear();
                grabPulseUpstream.Clear();
                pulseAge = -1f;
            }
            var activeFlowTarget = Juice ? Find.ResearchManager?.currentProj : null;
            foreach (var edge in edges)
            {
                if (edge.from.state == NodeState.Hidden || edge.to.state == NodeState.Hidden)
                    continue;
                if (!edge.from.matchesSearchCache || !edge.to.matchesSearchCache) continue;

                Color edgeColor;
                float edgeThickness;
                if (edge.isGroupEdge)
                {
                    edgeColor = new Color(0.65f, 0.65f, 0.45f, 0.35f);
                    edgeThickness = Mathf.Max(MinEdgeThickness, 1f * zoom);
                }
                else
                {
                    var isFinished = edge.from.def != null && edge.from.isFinishedCache;
                    edgeColor = isFinished ? ColorEdgeFinished : ColorEdgeUnfinished;
                    edgeThickness = Mathf.Max(MinEdgeThickness, (isFinished ? ThicknessFinished : ThicknessUnfinished) * zoom);
                }

                Vector2 fromPos = WorldToScreen(edge.from.drawPos);
                Vector2 toPos = WorldToScreen(edge.to.drawPos);
                Rect edgeBounds = new Rect(Mathf.Min(fromPos.x, toPos.x), Mathf.Min(fromPos.y, toPos.y), Mathf.Abs(fromPos.x - toPos.x), Mathf.Abs(fromPos.y - toPos.y));
                if (!viewPort.Overlaps(edgeBounds)) continue;

                Widgets.DrawLine(fromPos, toPos, edgeColor, edgeThickness);

                if (pulseAge >= 0f && pulseAge <= pulseLifetime &&
                    grabPulseDepth.TryGetValue(edge, out int pulseHop))
                {
                    float local = pulseAge - pulseHop * GrabPulseHopDelay;
                    if (local >= 0f && local <= GrabPulseEdgeTime)
                    {
                        float t = local / GrabPulseEdgeTime;
                        float fade = 1f - t;
                        bool upstream = grabPulseUpstream.Contains(edge);
                        Vector2 beamFrom = upstream ? toPos : fromPos;
                        Vector2 beamTo = upstream ? fromPos : toPos;
                        Widgets.DrawLine(fromPos, toPos, new Color(0.72f, 0.90f, 1f, 0.30f * fade), edgeThickness + 1.2f * zoom);
                        float head = Mathf.Clamp01(t);
                        float tail = Mathf.Max(0f, head - 0.30f);
                        Widgets.DrawLine(Vector2.Lerp(beamFrom, beamTo, tail), Vector2.Lerp(beamFrom, beamTo, head),
                            new Color(0.88f, 0.97f, 1f, 0.95f * fade), edgeThickness + 2.2f * zoom);
                    }
                }

                if (popPulseStart.Count > 0 && !edge.to.isPhantom && edge.to.def != null &&
                    popPulseStart.TryGetValue(edge.to.def.defName, out float popStart))
                {
                    float local = Time.realtimeSinceStartup - popStart;
                    if (local >= 0f && local <= PopPulseEdgeTime)
                    {
                        float t = local / PopPulseEdgeTime;
                        float fade = 1f - t * t;
                        float head = 1f - Mathf.Pow(1f - t, 2f);
                        float tail = Mathf.Max(0f, head - 0.34f);
                        Widgets.DrawLine(fromPos, toPos, new Color(0.78f, 0.93f, 1f, 0.26f * fade), edgeThickness + 1.4f * zoom);
                        Widgets.DrawLine(Vector2.Lerp(fromPos, toPos, tail), Vector2.Lerp(fromPos, toPos, head),
                            new Color(0.92f, 0.98f, 1f, 0.95f * fade), edgeThickness + 2.4f * zoom);
                    }
                }

                if (activeFlowTarget != null && !edge.isGroupEdge && edge.to.def == activeFlowTarget)
                {
                    float t = Mathf.Repeat(Time.realtimeSinceStartup * 0.6f, 1f);
                    float head = t;
                    float tail = Mathf.Max(0f, head - 0.22f);
                    Widgets.DrawLine(Vector2.Lerp(fromPos, toPos, tail), Vector2.Lerp(fromPos, toPos, head),
                        new Color(1f, 0.82f, 0.38f, 0.75f * (1f - Mathf.Abs(t * 2f - 1f))),
                        edgeThickness + 1.6f * zoom);
                }
            }

            for (int i = completionRings.Count - 1; i >= 0; i--)
            {
                float age = Time.realtimeSinceStartup - completionRings[i].start;
                if (age > CompletionRingTime) { completionRings.RemoveAt(i); continue; }
                Vector2 ringCenter = WorldToScreen(completionRings[i].pos);
                for (int wave = 0; wave < 2; wave++)
                {
                    float t = (age - wave * 0.16f) / CompletionRingTime;
                    if (t < 0f || t > 1f) continue;
                    float radius = Mathf.Lerp(NodeSizeMinimized * 0.4f, NodeSizeMinimized * 2.6f, 1f - Mathf.Pow(1f - t, 2f)) * zoom;
                    var ringColor = completionRings[i].color;
                    ringColor.a *= 1f - t;
                    GUI.color = ringColor;
                    GUI.DrawTexture(new Rect(ringCenter.x - radius, ringCenter.y - radius, radius * 2f, radius * 2f), TexBubble);
                }
                GUI.color = Color.white;
            }

            if (activeFlowTarget != null)
            {
                if (activeGlowNode == null || activeGlowNode.def != activeFlowTarget)
                    activeGlowNode = nodes.FirstOrDefault(n => !n.isPhantom && !n.isGroupNode && n.def == activeFlowTarget);
                if (activeGlowNode != null && activeGlowNode.state != NodeState.Hidden && activeGlowNode.matchesSearchCache)
                {
                    Vector2 glowCenter = WorldToScreen(activeGlowNode.drawPos);
                    float breathe = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 2.4f);
                    float glowRadius = NodeHaloRadius(activeGlowNode) * Mathf.Lerp(1.05f, 1.28f, breathe);
                    GUI.color = new Color(1f, 0.78f, 0.34f, Mathf.Lerp(0.14f, 0.30f, breathe));
                    GUI.DrawTexture(new Rect(glowCenter.x - glowRadius, glowCenter.y - glowRadius, glowRadius * 2f, glowRadius * 2f),
                        activeGlowNode.DrawAsSquare ? TexSquare : TexBubble);
                    GUI.color = Color.white;
                }
            }
            else activeGlowNode = null;

            if (Juice && selectedNode != null && selectedNode.isDragging && selectedNode.state != NodeState.Hidden)
            {
                Vector2 dragCenter = WorldToScreen(selectedNode.drawPos);
                float dragRadius = NodeHaloRadius(selectedNode) * 1.22f;
                GUI.color = new Color(0.70f, 0.90f, 1f, 0.22f);
                GUI.DrawTexture(new Rect(dragCenter.x - dragRadius, dragCenter.y - dragRadius, dragRadius * 2f, dragRadius * 2f),
                    selectedNode.DrawAsSquare ? TexSquare : TexBubble);
                GUI.color = Color.white;
            }

            DrawQueuedNodeGlows(cameraOffset, zoom, pivot, viewPort);

            foreach (var node in nodes)
            {
                if (node.state == NodeState.Hidden)
                    continue;
                if (!node.matchesSearchCache) continue;
                Vector2 screenPos = WorldToScreen(node.drawPos);
                if (!viewPort.Contains(screenPos)) continue;

                if (node.isGroupNode)
                {
                    var gSize = NodeSizeMinimized * zoom;
                    var gRect = new Rect(screenPos.x - gSize / 2f, screenPos.y - gSize / 2f, gSize, gSize);
                    GUI.color = new Color(0.75f, 0.75f, 0.5f, 0.75f);
                    GUI.DrawTexture(gRect, TexBubble);
                    GUI.color = Color.white;
                    var gTex = node.groupNodeDef.GetTexture();
                    if (gTex != null)
                        GUI.DrawTexture(gRect.ContractedBy(6f * zoom), gTex);
                    if (zoom > ZoomThreshold)
                    {
                        DrawScaledLabel(new Rect(screenPos.x - (150f * zoom) / 2f, screenPos.y + gSize / 2f + 2f * zoom, 150f * zoom, 40f * zoom), node.groupNodeDef.LabelCap, zoom);
                    }
                    continue;
                }

                if (node.isPhantom)
                {
                    if (node.isHistorical && node.def != null)
                    {
                        var hSize = NodeSizeMinimized * zoom * HistoricalNodeScale;
                        var hRect = new Rect(screenPos.x - hSize / 2f, screenPos.y - hSize / 2f, hSize, hSize);
                        DrawBubble(hRect, node.def, IconPadding * zoom, activeProjects, bubbleTint: ColorHistoricalBubble, iconTint: ColorHistoricalIcon);
                        if (zoom > ZoomThreshold)
                        {
                            GUI.color = ColorHistoricalLabel;
                            DrawScaledLabel(new Rect(screenPos.x - (150f * zoom) / 2f, screenPos.y + hSize / 2f + 2f * zoom, 150f * zoom, 40f * zoom), node.def.LabelCap, zoom);
                            GUI.color = Color.white;
                            Text.Anchor = TextAnchor.UpperLeft;
                        }
                        continue;
                    }

                    var size = NodeSizeMinimized * zoom;
                    var bubbleRect = new Rect(screenPos.x - size / 2f, screenPos.y - size / 2f, size, size);
                    GUI.color = new Color(0.6f, 0.7f, 1f, 0.85f);
                    GUI.DrawTexture(bubbleRect, TexBubble);
                    GUI.color = Color.white;
                    if (TechLevelIcons.TryGetValue(node.phantomEra, out var eraIcon))
                        GUI.DrawTexture(bubbleRect.ContractedBy(7f * zoom), eraIcon);
                    if (zoom > ZoomThreshold)
                    {
                        DrawScaledLabel(new Rect(screenPos.x - (150f * zoom) / 2f, screenPos.y + size / 2f + 2f * zoom, 150f * zoom, 40f * zoom), node.phantomEra.ToStringHuman().CapitalizeFirst(), zoom);
                    }
                    continue;
                }

                bool isEmergence = node.isEmergence;
                bool isLocked = node.isLockedCache;
                bool isSquare = node.DrawAsSquare;

                if (node.state == NodeState.Dot || node.state == NodeState.Minimized)
                {
                    var hitSize = NodeSizeMinimized * zoom * node.CollapsedShrink;
                    var isHovering = IsOverNode(screenPos, localMousePos, hitSize, isSquare);
                    var drawState = (node.state == NodeState.Minimized || isHovering || isLocked) ? NodeState.Minimized : NodeState.Dot;

                    float baseSize = drawState == NodeState.Minimized ? NodeSizeMinimized : NodeSizeDot;
                    var size = node.GetNodeSize(baseSize, drawState) * zoom * node.customScale * NodePopScale(node) * NodeHoverScale(node);
                    if (isEmergence && drawState == NodeState.Minimized) size *= 1.5f;
                    var buttonRect = new Rect(screenPos.x - size / 2f, screenPos.y - size / 2f, size, size);

                    if (node.isFinishedCache)
                    {
                        GUI.color = Color.green;
                        GUI.DrawTexture(buttonRect, isSquare ? TexGreenSquare : TexGreenBubble);
                        GUI.color = Color.white;
                        Text.Anchor = TextAnchor.MiddleCenter;
                        Text.Font = zoom < 0.6f ? GameFont.Tiny : GameFont.Medium;
                        Widgets.Label(buttonRect, "✓");
                    }
                    else
                    {
                        bool tintCollapsedOpened = ShouldTintCollapsedOpenedNode(node);
                        GUI.color = tintCollapsedOpened ? ColorNodeCollapsedOpened : drawState == NodeState.Minimized ? ColorNodeMinimized : ColorNodeDot;
                        GUI.DrawTexture(buttonRect, isSquare ? TexSquare : TexBubble);
                        GUI.color = Color.white;

                        if (drawState == NodeState.Minimized)
                        {
                            State.openedNodes ??= new HashSet<string>();
                            if (isLocked)
                            {
                                GUI.DrawTexture(buttonRect.ContractedBy(4f * zoom), TexLock);
                            }
                            else if (node.isPhantom is false && State.openedNodes.Contains(node.def.defName))
                            {
                                DrawBubble(buttonRect, node.def, 4f * zoom, activeProjects, drawSilhouette: true, bubbleTint: tintCollapsedOpened ? ColorNodeCollapsedOpened : null, square: isSquare);
                            }
                            else
                            {
                                Text.Anchor = TextAnchor.MiddleCenter;
                                Text.Font = zoom < 0.6f ? GameFont.Tiny : GameFont.Medium;
                                Widgets.Label(buttonRect, "?");
                            }
                        }
                    }
                    Text.Font = GameFont.Small;
                    Text.Anchor = TextAnchor.UpperLeft;
                    continue;
                }

                var nodeSize = GetExpandedNodeSize(node) * NodePopScale(node) * NodeHoverScale(node);
                var nodeRect = new Rect(screenPos.x - nodeSize / 2f, screenPos.y - nodeSize / 2f, nodeSize, nodeSize);

                if (node == selectedNode)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(nodeRect.ExpandedBy(10f * zoom), isSquare ? TexSquare : TexBubble);
                    GUI.color = Color.white;
                }
                if (node.isPhantom is false && !GodModeReveal)
                    State.openedNodes.Add(node.def.defName);
                var padding = node.UsesLargeNodeStyle ? IconPadding * 3f : IconPadding * node.DynamicScale;
                bool isSilhouetted = !node.isFinishedCache;
                DrawBubble(nodeRect, node.def, padding * zoom, activeProjects, drawSilhouette: isSilhouetted, square: isSquare);

                if (zoom > ZoomThreshold)
                {
                    DrawScaledResearchLabels(node, screenPos, nodeSize, zoom);
                }
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
            }

            DrawQueuedNodeBadges(cameraOffset, zoom, pivot, viewPort);

            DrawQueuedFloaters(cameraOffset, zoom, pivot);

            DrawGraphControls(controlAreaRect);

            var fullscreenRect = new Rect(searchBarRect.xMax + 4f, searchBarRect.y, 24f, 24f);
            if (Widgets.ButtonImage(fullscreenRect, TexFullscreen, isFullscreen ? Color.white : Color.gray))
            {
                isFullscreen = !isFullscreen;
                if (isFullscreen) windowRect = new Rect(0, 0, UI.screenWidth, UI.screenHeight);
                else SetInitialSizeAndPosition();
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            TooltipHandler.TipRegion(fullscreenRect, "BRM_ToggleFullscreen".Translate());

            quickSearchWidget.OnGUI(searchBarRect, UpdateCustomSearch, UpdateCustomSearch);


            if (quickSearchWidget.filter.Active && currentSearchResults.Count > 0)
            {
                var nextRect = new Rect(searchBarRect.x - 18f, searchBarRect.y + 3f, 18f, 18f);
                var prevRect = new Rect(nextRect.x - 18f, searchBarRect.y + 3f, 18f, 18f);
                if (Widgets.ButtonImage(prevRect, TexPreviousResult))
                {
                    currentSearchIndex--;
                    if (currentSearchIndex < 0) currentSearchIndex = Mathf.Max(0, currentSearchResults.Count - 1);
                    CenterOnSearchResult();
                }
                if (Widgets.ButtonImage(nextRect, TexNextResult))
                {
                    currentSearchIndex++;
                    if (currentSearchIndex >= currentSearchResults.Count) currentSearchIndex = 0;
                    CenterOnSearchResult();
                }
            }

            if (layoutTicksRemaining > 0 || (fastForwardTicks > 0 && fastForwardBanner))
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Medium;
                GUI.color = new Color(0.82f, 0.82f, 0.82f, 0.9f);
                Widgets.Label(new Rect(0f, graphRect.height / 2f - 20f, graphRect.width, 40f), "BRM_SettlingLayout".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }

            Widgets.EndGroup();

            if (CurTab == DefsOf.Main)
            {
                DrawAdvanceButton(inRect);
                DrawTopBar(inRect);
                DrawLeftBar(inRect);
            }
            DrawBrowse(inRect);
            DrawBottomBar(inRect);
            DrawResearchQueue(queueProjects);
            DrawQueueTosses();

            if (searchResultsRect.width > 0f)
            {
                Widgets.BeginGroup(graphRect);
                DrawSearchResults(searchResultsRect);
                Widgets.EndGroup();
            }
            DrawHintOverlay(inRect);
            if (RightPanelVisible)
            {
                var panelKey = selectedNode?.def?.defName ?? "none";
                try
                {
                    DrawRightPanel(inRect);
                }
                catch (Exception ex)
                {
                    Log.ErrorOnce("[BetterResearchMenu] Error drawing right panel for " + panelKey + ": " + ex, panelKey.GetHashCode());
                    selectedNode = null;
                    selectedProject = null;
                }
            }
        }

        private Vector2 GraphPivot(Rect graphRect, Rect inRect) =>
            new Vector2(graphRect.width / 2f, (inRect.height - TopBarHeight - 40f) / 2f);

        private void HandleInputs(Rect graphRect, Rect sliderExcl, Rect panelExcl, Rect searchBarExcl, Rect inRect, Rect queueExcl = default)
        {
            float zoomSensitivity = 0.05f;
            float minZoom = 0.025f;
            float maxZoom = 3f;

            Vector2 mousePos = Event.current.mousePosition;
            if (panelExcl.Contains(mousePos)) return;
            if (browseExclRect.width > 0f && browseExclRect.Contains(mousePos)) return;
            if (searchResultsRect.width > 0f && searchResultsRect.Contains(mousePos - new Vector2(graphRect.x, graphRect.y))) return;
            if (queueExcl.width > 0f && queueExcl.Contains(mousePos)) return;

            if (LeftBarVisible)
            {
                float leftBarWidth = 35f;
                var leftBarRect = new Rect(0f, TopBarHeight, leftBarWidth + 5f, inRect.height - TopBarHeight - BottomBarHeight);
                var advanceBtnRect = new Rect(leftBarWidth + 15f, TopBarHeight + 15f, 200f, 40f);
                if (leftBarRect.Contains(mousePos) || advanceBtnRect.Contains(mousePos))
                {
                    return;
                }
            }

            Vector2 localMousePos = mousePos - new Vector2(graphRect.x, graphRect.y);

            if (searchResultsRect.width > 0f && searchResultsRect.Contains(localMousePos)) return;

            if (Event.current.type == EventType.MouseDown)
                lastMousePos = localMousePos;
            if (Event.current.type == EventType.ScrollWheel && graphRect.Contains(Event.current.mousePosition))
            {
                float scroll = Event.current.delta.y * zoomSensitivity;
                float nextZoom = zoom < ZoomFalloffStart
                    ? zoom * Mathf.Exp(-scroll / ZoomFalloffStart)
                    : zoom - scroll;
                nextZoom = Mathf.Clamp(nextZoom, minZoom, maxZoom);

                if (BetterResearchMenuMod.settings.zoomToCursor && !Mathf.Approximately(nextZoom, zoom))
                {
                    var anchor = localMousePos - GraphPivot(graphRect, inRect);
                    cameraOffset += anchor * (1f / nextZoom - 1f / zoom);
                    cachedCameraOffsets[$"{CurTab.defName}_{currentEra}_{GodModeReveal}"] = cameraOffset;
                }

                zoom = nextZoom;
                Event.current.Use();
            }

            if (!sliderExcl.Contains(localMousePos) && !searchBarExcl.Contains(localMousePos) && isPanning && Event.current.type == EventType.MouseDrag)
            {
                cameraEasing = false;
                cameraOffset += (localMousePos - lastMousePos) / zoom;
                lastMousePos = localMousePos;
                cachedCameraOffsets[$"{CurTab.defName}_{currentEra}_{GodModeReveal}"] = cameraOffset;
                Event.current.Use();
            }
            else if (Event.current.type == EventType.MouseDrag)
            {
                lastMousePos = localMousePos;
            }
        }

        private void DrawTopBar(Rect inRect)
        {
            float padding = 5f;
            float iconSize = TopBarHeight - 10;
            float iconMargin = 10f;
            float textOffset = 60f;

            if (cachedErasWithProjects == null || lastErasTab != CurTab)
            {
                cachedErasWithProjects = AllTechLevels.Where(tl => DefDatabase<ResearchProjectDef>.AllDefs.Any(x => (x.techLevel == tl || x.techLevel == TechLevel.Undefined && tl == Faction.OfPlayer.def.techLevel) && x.tab == CurTab)).ToList();
                cachedErasWithProjects.Insert(0, TechLevel.Undefined);
                lastErasTab = CurTab;
            }

            var erasWithProjects = cachedErasWithProjects;
            var topRect = new Rect(0f, 0f, inRect.width, TopBarHeight - 5);
            Widgets.DrawBoxSolid(topRect, ColorBoxBackground);
            float totalWeights = erasWithProjects.Count - 0.5f;
            var segWidth = inRect.width / totalWeights;
            float currentX = 0f;
            for (int i = 0; i < erasWithProjects.Count; i++)
            {
                var techLevel = erasWithProjects[i];
                float weight = techLevel == TechLevel.Undefined ? 0.5f : 1f;
                float width = segWidth * weight;
                var segRect = new Rect(currentX, 0f, width, TopBarHeight - 5);
                if (techLevel == currentEra)
                {
                    Widgets.DrawBoxSolid(segRect, ColorTechLevelTabSelected);
                }
                else
                {
                    Widgets.DrawBoxSolid(segRect, ColorTechLevelTab);
                }
                var innerRect = segRect.ContractedBy(padding);
                var (allProjectsInEra, finishedInEra) = GetTopBarData(techLevel);
                if (TechLevelIcons.TryGetValue(techLevel, out var icon))
                    GUI.DrawTexture(new Rect(innerRect.x + iconMargin, innerRect.y, iconSize, iconSize), icon);
                Text.Anchor = TextAnchor.MiddleLeft;
                if (Widgets.ButtonInvisible(segRect))
                {
                    if (techLevel != TechLevel.Undefined && BetterResearchMenuMod.settings.restrictResearchToTechLevel && techLevel > Faction.OfPlayer.def.techLevel && !GodModeReveal)
                    {
                        Messages.Message("BRM_CannotAccessEra".Translate(), MessageTypeDefOf.RejectInput, false);
                    }
                    else if (techLevel != currentEra)
                    {
                        currentEra = techLevel;
                        selectionLocked = false;
                        zoom = 1f;
                        InitPhysics(true);
                        if (layoutTicksRemaining <= 0)
                            NudgePhysics(EraSwitchBurstTicks, EraSwitchBurstPerFrame, EraSwitchBurstTemp, false);
                        SoundDefOf.TabOpen.PlayOneShotOnCamera();
                    }
                }
                Text.Font = GameFont.Small;
                string label = techLevel == TechLevel.Undefined ? "BRM_AllEras".Translate() : techLevel.ToStringHuman().CapitalizeFirst();
                Widgets.Label(new Rect(innerRect.x + textOffset, innerRect.y + 2f, innerRect.width - textOffset, 20f), label);
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(innerRect.x + textOffset, innerRect.y + 18f, innerRect.width - textOffset, 16f), $"{finishedInEra}/{allProjectsInEra.Count}");

                var barRect = new Rect(currentX, TopBarHeight - 5, width, 5);
                Widgets.FillableBar(barRect, allProjectsInEra.Count > 0 ? finishedInEra / (float)allProjectsInEra.Count : 0f, TexBarFill, TexBarBg, doBorder: false);
                currentX += width;
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        }

        private void DrawAdvanceButton(Rect inRect)
        {
            if (!LeftBarVisible) return;
            if (BetterResearchMenuMod.settings.enableEmergence) return;

            float leftBarWidth = 35f;
            var playerEra = Faction.OfPlayer.def.techLevel;
            var leftRect = new Rect(0f, TopBarHeight, leftBarWidth, inRect.height - TopBarHeight - BottomBarHeight);
            var progress = GetAdvancementProgress(out var finished, out var total);

            if (progress >= 1f && playerEra < TechLevel.Archotech)
            {
                var nextEra = (TechLevel)((int)playerEra + 1);
                var advanceBtnRect = new Rect(leftRect.xMax + 15f, leftRect.y + 15f, 200f, 40f);
                if (Widgets.ButtonText(advanceBtnRect, "BRM_AdvanceTo".Translate(nextEra.ToStringHuman().CapitalizeFirst())))
                {
                    Faction.OfPlayer.def.techLevel = nextEra;
                    Find.WindowStack.Add(new Window_TechAdvance(nextEra));
                    var hasProjectsInNextEra = DefDatabase<ResearchProjectDef>.AllDefs.Any(x => x.techLevel == nextEra && x.tab == CurTab);
                    if (hasProjectsInNextEra)
                        currentEra = nextEra;
                    FastForwardPhysics();
                    DefsOf.BRM_Advancement.PlayOneShotOnCamera();
                    VFETribalsCompat.GrantCornerstonePoint();
                }
            }
        }

        private void RefreshNodeStateCounts()
        {
            nodesReadyToPop = 0;
            nodesSnoozed = 0;
            nodesLocked = 0;
            bool seedFinished = juiceFinishedSeen == null;
            juiceFinishedSeen ??= new HashSet<string>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.isPhantom || n.isGroupNode || n.def == null) continue;
                if (n.isFinishedCache && juiceFinishedSeen.Add(n.def.defName) && !seedFinished
                    && n.state != NodeState.Hidden)
                    SpawnCompletionRing(n.drawPos, ColorRingFinished);
                if (n.state == NodeState.Hidden || n.isFinishedCache) continue;
                if (IsLockedNode(n))
                {
                    nodesLocked++;
                    continue;
                }
                if (!IsCollapsedNode(n)) continue;
                if (WasEverOpened(n)) nodesSnoozed++;
                else nodesReadyToPop++;
            }
        }

        private void DrawLeftBar(Rect inRect)
        {
            if (LeftBarVisible)
            {
                float leftBarWidth = 35f;
                float iconSize = 40f;
                float iconMargin = 5f;
                float labelWidth = 200f;
                float labelHeight = 50f;

                var playerEra = Faction.OfPlayer.def.techLevel;
                var leftRect = new Rect(0f, TopBarHeight, leftBarWidth, inRect.height - TopBarHeight - BottomBarHeight);
                Widgets.DrawBoxSolid(leftRect, ColorLeftBarBackground);
                var progress = GetAdvancementProgress(out var finished, out var total);

                GUI.DrawTexture(leftRect, TexBarBg);
                var fillHeight = leftRect.height * progress;
                GUI.DrawTexture(new Rect(leftRect.x, leftRect.yMax - fillHeight, leftRect.width, fillHeight), TexBarFill);

                var nextEra = (TechLevel)((int)playerEra + 1);
                if (TechLevelIcons.TryGetValue(nextEra, out var nextIcon))
                {
                    var nextIconRect = new Rect(leftRect.center.x - iconSize / 2f, leftRect.y + iconMargin, iconSize, iconSize);
                    GUI.DrawTexture(nextIconRect, nextIcon);
                }

                if (TechLevelIcons.TryGetValue(playerEra, out var currentIcon))
                {
                    var currentIconRect = new Rect(leftRect.center.x - iconSize / 2f, leftRect.yMax - iconSize - iconMargin, iconSize, iconSize);
                    GUI.DrawTexture(currentIconRect, currentIcon);
                }

                Text.Font = GameFont.Small;
                if (progress < 1f)
                {
                    string transKey = BetterResearchMenuMod.settings.advancementTiedTo == AdvancementType.EraCompletion
                        ? "BRM_ProjectsComplete"
                        : "BRM_FoundationsComplete";

                    if (total == 0)
                    {
                        Widgets.Label(new Rect(leftRect.xMax + 5, leftRect.y, labelWidth, labelHeight), transKey.Translate(0, 0));
                    }
                    else
                    {
                        Widgets.Label(new Rect(leftRect.xMax + 5, leftRect.y, labelWidth, labelHeight), transKey.Translate(finished, total));
                    }
                }
            }
        }

        private void DrawEmptyRightPanel(Rect inRect)
        {
            var panelRect = new Rect(inRect.width - RightPanelWidth, TopBarHeight, RightPanelWidth, inRect.height - TopBarHeight - BottomBarHeight);
            Widgets.DrawBoxSolid(panelRect, Widgets.WindowBGFillColor);
            GUI.color = ColorNodeStateSummary;
            using (new TextBlock(GameFont.Small, TextAnchor.MiddleCenter))
                Widgets.Label(panelRect.ContractedBy(24f), "BRM_PinnedPanelEmpty".Translate());
            GUI.color = Color.white;
        }

        private void DrawRightPanel(Rect inRect)
        {
            float btnMargin = 5f;
            float btnSize = 24f;

            if (!RightPanelHasContent)
            {
                if (PinRightPanel) DrawEmptyRightPanel(inRect);
                return;
            }

            var panelRect = new Rect(inRect.width - RightPanelWidth, TopBarHeight, RightPanelWidth, inRect.height - TopBarHeight - BottomBarHeight);
            Widgets.DrawBoxSolid(panelRect, Widgets.WindowBGFillColor);
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Medium;
            if (Widgets.ButtonText(new Rect(panelRect.x + btnMargin, panelRect.y + btnMargin, btnSize, btnSize), "—", drawBackground: false, textColor: Color.white, doMouseoverSound: true))
            {
                CollapseNode(selectedNode);
                selectedNode = null;
                selectedProject = null;
            }
            if (!PinRightPanel && Widgets.ButtonText(new Rect(panelRect.xMax - btnSize - 5, panelRect.y + btnMargin, btnSize, btnSize), "x", drawBackground: false, textColor: Color.white, doMouseoverSound: true))
            {
                selectedNode = null;
                selectedProject = null;
            }

            var anchorRect = new Rect(panelRect.xMax - btnSize * 2 - 15f, panelRect.y + btnMargin, btnSize, btnSize);
            if (Widgets.ButtonImage(anchorRect, TexAnchor, selectedNode.isAnchor ? Color.white : Color.gray))
            {
                selectedNode.isAnchor = !selectedNode.isAnchor;
                if (selectedNode.isAnchor) State.anchoredNodes.Add(selectedNode.def.defName);
                else State.anchoredNodes.Remove(selectedNode.def.defName);
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            var scaleRect = new Rect(panelRect.xMax - btnSize * 2 - 130f, panelRect.y + btnMargin + 8f, 100f, 16f);
            Color oldColor = GUI.color;
            GUI.color = (selectedNode.customScale > 1.01f) ? Color.white : Color.gray;
            GUI.DrawTexture(new Rect(scaleRect.x - 25f, scaleRect.y - 4f, 24f, 24f), TexScale);
            GUI.color = oldColor;
            float newScale = Widgets.HorizontalSlider(scaleRect, selectedNode.customScale, 1f, 3f);
            if (!Mathf.Approximately(newScale, selectedNode.customScale))
            {
                selectedNode.customScale = newScale;
                State.nodeScales[selectedNode.def.defName] = newScale;
                physicsTemperature = Mathf.Max(physicsTemperature, 100f);
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            if (selectedProject != selectedNode.def)
            {
                selectedProject = selectedNode.def;
                descHeightCache.Clear();
            }
            var proj = selectedProject;
            bool obscureDiscoveryDetails = ShouldObscureDiscoveryLockedNode(proj);

            float subY = panelRect.y + 50f;
            using (new TextBlock(GameFont.Medium, TextAnchor.MiddleLeft))
            {
                Widgets.Label(new Rect(panelRect.x + 10f, subY, panelRect.width - 20f, 50f), ref subY, obscureDiscoveryDetails ? "BRM_Undiscovered".Translate() : selectedProject.LabelCap);
            }
            if (obscureDiscoveryDetails)
            {
                subY += 10f;
                Widgets.DrawLineHorizontal(panelRect.x + 2f, subY, panelRect.width - 4f, Color.gray);
                return;
            }
            subY += 10f;
            if (!descHeightCache.TryGetValue(proj, out float dHeight))
            {
                string text = proj.Description;
                if (ModsConfig.AnomalyActive && proj.knowledgeCategory != null)
                    text += "\n\n" + "AnomalyResearchDescriptionHelpText".Translate().Colorize(ColoredText.SubtleGrayColor);
                dHeight = Text.CalcHeight(text, panelRect.width - 20f);
                descHeightCache[proj] = dHeight;
            }

            var descRect = new Rect(panelRect.x + 10f, subY, panelRect.width - 20f, dHeight);
            Widgets.Label(descRect, proj.Description);
            subY += dHeight;
            subY += 10f;
            Widgets.DrawLineHorizontal(panelRect.x + 2f, subY, panelRect.width - 4f, Color.gray);
            subY += 10f;
            if (ModsConfig.AnomalyActive && selectedProject.knowledgeCategory != null)
            {
                Widgets.Label(panelRect.x + 10f, ref subY, panelRect.width - 20f, "KnowledgeCategory".Translate() + ": " + selectedProject.knowledgeCategory.LabelCap);
            }
            var rect2 = new Rect(panelRect.x + 10f, subY, panelRect.width - 20f, 500f);
            DrawTechprintInfo(rect2, ref subY);

            var outRect = new Rect(panelRect.x + 10f, subY, panelRect.width - 20f, panelRect.height - subY - 70f);
            SuppressUnlockedWithGroups = BetterResearchMenuMod.settings.hideUnlockedWithSection;
            try
            {
                DrawProjectScrollView(outRect);
            }
            finally
            {
                SuppressUnlockedWithGroups = false;
            }

            var btnRect = new Rect(panelRect.x + 10f, panelRect.yMax - 60f, panelRect.width - 20f, 40f);
            DrawStartButton(btnRect);

            if (Prefs.DevMode && !proj.IsFinished)
            {
                if (Widgets.ButtonText(new Rect(btnRect.x, btnRect.y - 30f, btnRect.width, 25f), "Debug: Finish now"))
                {
                    Find.ResearchManager.FinishProject(proj);
                }
            }
        }

        private void DrawResearchTabs(Rect rect)
        {
            float tabWidth = 120f;
            float tabHeight = 30f;
            float tabsMargin = 10f;
            float tabsYOffset = 5f;

            var hasAnomaly = DefsOf.Anomaly != null && (DebugSettings.godMode || HasAccessToAnomalyTab());
            var hasGravtech = DefsOf.VGE_Gravtech != null && (DebugSettings.godMode || DefsOf.BasicGravtech.IsFinished);
            var tabCount = 1 + (hasAnomaly ? 1 : 0) + (hasGravtech ? 1 : 0);
            var tabsWidth = tabWidth * tabCount;
            var tabsRect = new Rect(rect.xMax - tabsWidth - tabsMargin, rect.yMax - tabHeight - tabsYOffset, tabsWidth, tabHeight);
            var currX = tabsRect.x;
            if (Widgets.ButtonText(new Rect(currX, tabsRect.y, tabWidth, tabsRect.height), "BRM_StandardStudy".Translate())) SetType(DefsOf.Main);
            currX += tabWidth;
            if (hasAnomaly)
            {
                if (Widgets.ButtonText(new Rect(currX, tabsRect.y, tabWidth, tabsRect.height), "BRM_DarkStudy".Translate())) SetType(DefsOf.Anomaly);
                currX += tabWidth;
            }
            if (hasGravtech)
            {
                if (Widgets.ButtonText(new Rect(currX, tabsRect.y, tabWidth, tabsRect.height), "BRM_GravStudy".Translate())) SetType(DefsOf.VGE_Gravtech);
            }
        }

        private void StartEmergenceProject(ResearchProjectDef def)
        {
            SoundDefOf.ResearchStart.PlayOneShotOnCamera();
            Find.ResearchManager.SetCurrentProject(def);
            TutorSystem.Notify_Event("StartResearchProject");
        }

        private void QueueHint(string text)
        {
            if (text.NullOrEmpty()) return;
            hintQueue.Add(text);
            if (hintQueue.Count == 1) hintStartTime = Time.realtimeSinceStartup;
        }

        private void TriggerTutorialHints()
        {
            if (State.seenNodeTutorial) return;
            State.seenNodeTutorial = true;
            QueueHint("BRM_TutorialHintCollapse".Translate());
            QueueHint("BRM_TutorialHintQueue".Translate());
            tutorialEndTime = hintStartTime + hintQueue.Count * HintSegment;
        }

        private void AnnounceFirstPopOut(ResearchNode node)
        {
            if (node == null || node.isPhantom || node.isGroupNode) return;
            if (!node.isFoundation && !node.isEmergence) return;

            if (!node.isEmergence && (!State.seenNodeTutorial || Time.realtimeSinceStartup < tutorialEndTime)) return;
            State.announcedNodes ??= new HashSet<string>();
            if (!State.announcedNodes.Add(node.def.defName)) return;
            QueueHint((node.isEmergence ? "BRM_HintReadyToEmerge" : "BRM_HintFoundationDiscovered").Translate());
        }

        private void DrawHintOverlay(Rect inRect)
        {
            if (hintQueue.Count == 0) return;

            float t = Time.realtimeSinceStartup - hintStartTime;
            while (t >= HintSegment)
            {
                hintQueue.RemoveAt(0);
                hintStartTime += HintSegment;
                t -= HintSegment;
                if (hintQueue.Count == 0) return;
            }

            float alpha;
            if (t < HintFadeIn) alpha = t / HintFadeIn;
            else if (t < HintFadeIn + HintHold) alpha = 1f;
            else if (t < HintFadeIn + HintHold + HintFadeOut) alpha = 1f - (t - HintFadeIn - HintHold) / HintFadeOut;
            else alpha = 0f;
            if (alpha <= 0.001f) return;

            var oldColor = GUI.color;
            GUI.color = new Color(0.78f, 0.78f, 0.78f, Mathf.SmoothStep(0f, 1f, alpha));
            var rect = new Rect(60f, TopBarHeight + 55f, Mathf.Min(620f, inRect.width - 120f), 60f);
            using (new TextBlock(GameFont.Medium, TextAnchor.UpperLeft))
                Widgets.Label(rect, hintQueue[0]);
            GUI.color = oldColor;
        }

        private void DrawBottomBar(Rect inRect)
        {
            float iconMargin = 10f;
            float iconSize = 60f;
            float iconPadding = 8f;
            float labelHeight = 30f;
            float barHeight = 24f;

            var bottomRect = new Rect(0f, inRect.height - BottomBarHeight, inRect.width, BottomBarHeight);
            Widgets.DrawBoxSolid(bottomRect, ColorBoxBackground);

            var activeProjs = GetActiveProjectsCached(CurTab);

            bool hasAnomaly = DefsOf.Anomaly != null && (DebugSettings.godMode || HasAccessToAnomalyTab());
            bool hasGravtech = DefsOf.VGE_Gravtech != null && (DebugSettings.godMode || DefsOf.BasicGravtech.IsFinished);
            int tabCount = 1 + (hasAnomaly ? 1 : 0) + (hasGravtech ? 1 : 0);
            float tabsWidth = 120f * tabCount;
            float availableWidth = bottomRect.width - tabsWidth - 20f;

            for (int i = 0; i < activeProjs.Count; i++)
            {
                var proj = activeProjs[i];
                float segWidth = availableWidth / activeProjs.Count;
                float startX = i * segWidth;

                var bubbleRect = new Rect(startX + iconMargin, bottomRect.y + 10f, iconSize, iconSize);
                DrawBubble(bubbleRect, proj, iconPadding, activeProjs, square: ResearchNode.DynamicScalingMode && proj.IsFoundation());

                Text.Anchor = TextAnchor.MiddleLeft;
                Text.Font = GameFont.Small;

                string labelText;
                if (CurTab == DefsOf.Anomaly && proj.knowledgeCategory != null)
                {
                    string key = proj.knowledgeCategory == KnowledgeCategoryDefOf.Advanced ? "BRM_ActiveAdvancedResearch" : "BRM_ActiveBasicResearch";
                    labelText = key.Translate(proj.LabelCap);
                }
                else
                {
                    labelText = "BRM_CurrentlyResearching".Translate(proj.LabelCap);
                }

                Widgets.Label(new Rect(startX + 80f, bottomRect.y + 10f, segWidth - 80f, labelHeight), labelText);

                var progRect = new Rect(startX + 80f, bottomRect.y + 40f, segWidth - 100f, barHeight);
                Widgets.FillableBar(progRect, proj.ProgressPercent, TexBarFill, TexBarBg, true);

                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(progRect, $"{proj.ProgressApparent:F0} / {proj.CostApparent:F0}");
                Text.Anchor = TextAnchor.UpperLeft;
            }
            DrawResearchTabs(bottomRect);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        }

        private static bool IsAutoOpenCandidate(ResearchNode n) =>
            (n.state == NodeState.Minimized || n.state == NodeState.Dot) && !n.isPhantom && !n.isGroupNode
            && !n.isFinishedCache && !n.isLockedCache && !IsResearchLockedByDiscovery(n.def) && n.matchesSearchCache;

        private void RevealAllNodes()
        {
            var candidates = nodes.Where(n => IsAutoOpenCandidate(n) && !WasEverOpened(n)).ToList();
            if (candidates.Count == 0)
            {
                Messages.Message("BRM_RevealAllNothing".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            float revealNow = Time.realtimeSinceStartup;
            float revealSpread = Mathf.Min(0.03f, 1.5f / candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                var node = candidates[i];
                node.state = NodeState.Expanded;
                State.nodeStates[node.def.defName] = NodeState.Expanded;
                State.snoozedNodes?.Remove(node.def.defName);
                MarkNodePop(node.def.defName);
                MarkPopPulse(node.def.defName, revealNow + i * revealSpread);
            }
            RefreshExpandedChildCounts();
            FastForwardPhysics(false);
            DefsOf.BRM_ExpandingNode.PlayOneShotOnCamera();
        }

        private void DrawGraphControls(Rect controlAreaRect)
        {
            if (Time.realtimeSinceStartup - lastNodeStateCountTime > NodeStateCountInterval)
            {
                lastNodeStateCountTime = Time.realtimeSinceStartup;
                RefreshNodeStateCounts();
            }

            nodeStateSummaryStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = NodeStateSummaryFontSize,
                alignment = TextAnchor.LowerLeft,
                wordWrap = false
            };
            nodeStateSummaryStyle.normal.textColor = ColorNodeStateSummary;
            GUI.Label(new Rect(controlAreaRect.x, controlAreaRect.y - 19f, controlAreaRect.width, 14f),
                "BRM_NodeStateSummary".Translate(nodesReadyToPop, nodesSnoozed, nodesLocked), nodeStateSummaryStyle);

            var physicsBtnRect = new Rect(controlAreaRect.x, controlAreaRect.y, ControlBtnSize, ControlBtnSize);
            var vanillaBtnRect = new Rect(physicsBtnRect.xMax + ControlBtnGap, controlAreaRect.y, ControlBtnSize, ControlBtnSize);

            bool physicsRightClicked = Event.current.type == EventType.MouseDown && Event.current.button == 1 && physicsBtnRect.Contains(Event.current.mousePosition);
            if (physicsRightClicked) Event.current.Use();
            if (Widgets.ButtonImage(physicsBtnRect, TexPhysics, BetterResearchMenuMod.settings.physicsEnabled ? Color.white : Color.gray))
            {
                BetterResearchMenuMod.settings.physicsEnabled = !BetterResearchMenuMod.settings.physicsEnabled;
                if (!BetterResearchMenuMod.settings.physicsEnabled)
                {
                    physicsTemperature = 0f;
                    foreach (var node in nodes)
                    {
                        node.velocity = Vector2.zero;
                        node.dampVelocity = Vector2.zero;
                        node.drawPos = node.pos;
                    }
                }
                else
                {
                    physicsTemperature = Mathf.Max(physicsTemperature, 100f);
                }
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            if (physicsRightClicked)
            {
                Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
                {
                    new FloatMenuOption("BRM_AccelerateSimulation".Translate(), () => FastForwardPhysics())
                }));
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            TooltipHandler.TipRegion(physicsBtnRect, "BRM_TogglePhysics".Translate());

            if (!BetterResearchMenuMod.settings.forbidVanillaMenu && Widgets.ButtonImage(vanillaBtnRect, TexVanilla))
            {
                Close();
                Startup.Restore();
                var vanillaWindow = new MainTabWindow_Research();
                vanillaWindow.def = MainButtonDefOf.Research;
                Find.WindowStack.Add(vanillaWindow);
                SoundDefOf.TabOpen.PlayOneShotOnCamera();
            }
            TooltipHandler.TipRegion(vanillaBtnRect, "BRM_OpenVanillaMenu".Translate());

            var settingsBtnRect = new Rect(vanillaBtnRect.xMax + ControlBtnGap, controlAreaRect.y, ControlBtnSize, ControlBtnSize);
            if (Widgets.ButtonImage(settingsBtnRect, TexSettings))
            {
                Find.WindowStack.Add(new Dialog_ModSettings(LoadedModManager.GetMod<BetterResearchMenuMod>()));
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            TooltipHandler.TipRegion(settingsBtnRect, "BRM_OpenSettings".Translate());

            var autoOpenBtnRect = new Rect(settingsBtnRect.xMax + ControlBtnGap, controlAreaRect.y, ControlBtnSize, ControlBtnSize);
            bool autoOpenRightClicked = Event.current.type == EventType.MouseDown && Event.current.button == 1 && autoOpenBtnRect.Contains(Event.current.mousePosition);
            if (autoOpenRightClicked) Event.current.Use();
            if (Widgets.ButtonImage(autoOpenBtnRect, TexAutoOpen, autoOpenEnabled ? Color.white : Color.gray))
            {
                autoOpenEnabled = !autoOpenEnabled;
                if (autoOpenEnabled) autoOpenTimer = BetterResearchMenuMod.settings.autoOpenRate;
                BetterResearchMenuMod.instance?.WriteSettings();
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            if (autoOpenRightClicked)
            {
                Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
                {
                    new FloatMenuOption("BRM_RevealAllNow".Translate(), RevealAllNodes)
                }));
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
            TooltipHandler.TipRegion(autoOpenBtnRect, "BRM_ToggleAutoOpen".Translate());

            float oldGrav = BetterResearchMenuMod.settings.centerForceMultiplier;
            float oldSpace = BetterResearchMenuMod.settings.spacingForceMultiplier;
            float oldCont = BetterResearchMenuMod.settings.contractingForceMultiplier;

            float sliderHeight = 22f;
            float verticalSpacing = 6f;
            float iconSize = 16f;
            float sliderWidth = controlAreaRect.width - 25f;

            var gravityRect = new Rect(controlAreaRect.x + 25f, controlAreaRect.y + ControlBtnSize + verticalSpacing, sliderWidth, sliderHeight);
            var spacingRect = new Rect(controlAreaRect.x + 25f, gravityRect.yMax + verticalSpacing, sliderWidth, sliderHeight);
            var contractingRect = new Rect(controlAreaRect.x + 25f, spacingRect.yMax + verticalSpacing, sliderWidth, sliderHeight);

            GUI.DrawTexture(new Rect(gravityRect.x - 24f, gravityRect.y + 1f, 16f, 16f), TexCenter);
            BetterResearchMenuMod.settings.centerForceMultiplier = Widgets.HorizontalSlider(gravityRect, BetterResearchMenuMod.settings.centerForceMultiplier, 0.1f, 5.0f, true);

            GUI.DrawTexture(new Rect(spacingRect.x - 24f, spacingRect.y + 1f, iconSize, iconSize), TexSpacing);
            BetterResearchMenuMod.settings.spacingForceMultiplier = Widgets.HorizontalSlider(spacingRect, BetterResearchMenuMod.settings.spacingForceMultiplier, 0.1f, 10.0f, true);

            GUI.DrawTexture(new Rect(contractingRect.x - 24f, contractingRect.y + 1f, iconSize, iconSize), TexContracting);
            BetterResearchMenuMod.settings.contractingForceMultiplier = Widgets.HorizontalSlider(contractingRect, BetterResearchMenuMod.settings.contractingForceMultiplier, 0.1f, 5.0f, true);

            if (!Mathf.Approximately(oldGrav, BetterResearchMenuMod.settings.centerForceMultiplier) ||
                !Mathf.Approximately(oldSpace, BetterResearchMenuMod.settings.spacingForceMultiplier) ||
                !Mathf.Approximately(oldCont, BetterResearchMenuMod.settings.contractingForceMultiplier))
            {
                BetterResearchMenuMod.instance.WriteSettings();
                physicsTemperature = Mathf.Max(physicsTemperature, 100f);
            }
        }

        private void SetType(ResearchTabDef newTab)
        {
            if (CurTab == newTab) return;
            CurTab = newTab;
            lastCurTab = newTab;
            selectionLocked = false;
            zoom = 1f;
            InitPhysics(true);
        }

        private static bool IsResearchNowModifier() => Event.current.control || Event.current.command;

        private void TryResearchNow(ResearchProjectDef def)
        {
            if (def == null) return;
            if (def.IsFinished)
            {
                Messages.Message("BRM_QueueAlreadyFinished".Translate(def.LabelCap), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (def == Find.ResearchManager.currentProj)
            {
                Messages.Message("BRM_QueueAlreadyActive".Translate(def.LabelCap), MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (!def.CanStartNow)
            {
                var reasons = GetLockedReasons(def);
                Messages.Message("Locked".Translate() + (reasons.Count > 0 ? ": " + reasons[0] : ""), MessageTypeDefOf.RejectInput, false);
                return;
            }

            var previous = Find.ResearchManager.currentProj;
            AttemptBeginResearch(def);
            if (Find.ResearchManager.currentProj != def) return;
            ResearchQueue.Remove(def);

            if (previous != null && previous != def && ResearchQueue.CanQueue(previous, out _))
            {
                ResearchQueue.InsertFront(previous);
                Messages.Message("BRM_ResearchNowRequeued".Translate(def.LabelCap, previous.LabelCap), MessageTypeDefOf.TaskCompletion, false);
            }
        }

        private void ToggleQueueEntry(ResearchProjectDef def)
        {
            if (ResearchQueue.Contains(def))
            {
                ResearchQueue.Remove(def);
                SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                return;
            }
            if (!ResearchQueue.CanQueue(def, out string reason))
            {
                if (!reason.NullOrEmpty()) Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (TryStartEmptyQueue(def)) return;

            ResearchQueue.Add(def);
            QueueAddedEffect(def);
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }

        private bool TryStartEmptyQueue(ResearchProjectDef def)
        {
            var manager = Find.ResearchManager;
            if (manager == null || manager.currentProj != null || !def.CanStartNow) return false;

            ResearchQueue.Prune();
            if (ResearchQueue.Count > 0) return false;

            AttemptBeginResearch(def);
            return manager.currentProj == def;
        }

        private struct QueueRow
        {
            public ResearchProjectDef def;
            public string groupRoot;
            public bool isHeader;
            public bool isCurrent;
            public int hiddenCount;
        }

        private readonly List<QueueRow> queueRows = new List<QueueRow>();
        private float queueScroll;
        private float queueScrollTarget;

        private void BuildQueueRows(List<ResearchProjectDef> queue)
        {
            queueRows.Clear();
            var emittedGroups = new HashSet<string>();
            var current = Find.ResearchManager?.currentProj;
            if (current != null)
                queueRows.Add(new QueueRow { def = current, isCurrent = true });

            void EmitGroup(string root, ResearchProjectDef rootDef, List<ResearchProjectDef> members)
            {
                bool collapsed = ResearchQueueGroups.IsCollapsed(root);
                queueRows.Add(new QueueRow
                {
                    def = rootDef,
                    groupRoot = root,
                    isHeader = true,
                    hiddenCount = collapsed ? members.Count : 0
                });

                if (collapsed) return;
                foreach (var member in members)
                    queueRows.Add(new QueueRow { def = member, groupRoot = root });
            }

            foreach (var proj in queue)
            {
                string root = ResearchQueueGroups.GroupRootOf(proj);
                if (root == null)
                {
                    queueRows.Add(new QueueRow { def = proj });
                    continue;
                }

                if (!emittedGroups.Add(root)) continue;

                var rootDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(root);
                if (rootDef == null) continue;

                var members = new List<ResearchProjectDef>();
                foreach (var other in queue)
                    if (ResearchQueueGroups.GroupRootOf(other) == root) members.Add(other);

                EmitGroup(root, rootDef, members);
            }

            foreach (var root in ResearchQueueGroups.Roots)
            {
                if (!emittedGroups.Add(root)) continue;
                var rootDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(root);
                if (rootDef == null) continue;
                EmitGroup(root, rootDef, new List<ResearchProjectDef>());
            }
        }

        private Rect GetQueueStripRect(Rect inRect, int count, float panelWidth)
        {
            if (count <= 0) return default;
            float width = QueueEntrySize + QueuePad * 2f;

            float x = inRect.width - panelWidth - width - 6f;

            float y = TopBarHeight + 36f;
            float maxHeight = Mathf.Max(QueueEntrySize + QueuePad * 2f, inRect.height - y - BottomBarHeight - 10f);
            float height = Mathf.Min(QueuePad + count * (QueueEntrySize + QueuePad), maxHeight);
            return new Rect(x, y, width, height);
        }

        private Rect GetQueueHoverRect(Rect compact)
        {
            if (compact.width <= 0f) return default;
            return new Rect(compact.x - QueueExtensionWidth, compact.y,
                QueueExtensionWidth + compact.width, compact.height);
        }

        private static int QueueSlotOf(int index, int dragIndex, int dragTarget, int dragSpan)
        {
            if (dragIndex < 0 || dragTarget < 0) return index;
            if (index >= dragIndex && index < dragIndex + dragSpan)
                return dragTarget + (index - dragIndex);
            int shifted = index > dragIndex ? index - dragSpan : index;
            return shifted >= dragTarget ? shifted + dragSpan : shifted;
        }

        private bool HasPinnedCurrentRow => queueRows.Count > 0 && queueRows[0].isCurrent;

        private bool CanPromoteToCurrent(ResearchProjectDef def) =>
            def != null && !def.IsFinished && def != Find.ResearchManager?.currentProj && def.CanStartNow;

        private int QueueDragSpan(int index)
        {
            if (index < 0 || index >= queueRows.Count || !queueRows[index].isHeader) return 1;
            string root = queueRows[index].groupRoot;
            int span = 1;
            while (index + span < queueRows.Count && !queueRows[index + span].isHeader
                   && queueRows[index + span].groupRoot == root) span++;
            return span;
        }

        private void QueueDragBounds(int index, int first, int shown, out int lo, out int hi)
        {
            lo = Mathf.Max(first, HasPinnedCurrentRow && !CanPromoteToCurrent(queueRows[index].def) ? 1 : 0);
            hi = first + shown - 1;
            string root = queueRows[index].groupRoot;

            if (queueRows[index].isHeader)
            {
                lo = Mathf.Max(first, HasPinnedCurrentRow ? 1 : 0);
                hi = Mathf.Max(lo, first + shown - QueueDragSpan(index));
                return;
            }

            if (root != null)
            {
                lo = hi = index;
                while (lo - 1 >= first && !queueRows[lo - 1].isHeader && queueRows[lo - 1].groupRoot == root) lo--;
                while (hi + 1 < first + shown && !queueRows[hi + 1].isHeader && queueRows[hi + 1].groupRoot == root) hi++;
                return;
            }

        }

        private int SnapQueueDragTarget(int dragIndex, int raw, int first, int shown)
        {
            if (queueRows[dragIndex].groupRoot != null && !queueRows[dragIndex].isHeader) return raw;

            bool canPromote = HasPinnedCurrentRow && CanPromoteToCurrent(queueRows[dragIndex].def);
            int best = dragIndex;
            int bestDist = int.MaxValue;
            for (int i = first; i < first + shown; i++)
            {
                var row = queueRows[i];
                if (row.isCurrent && !(i == 0 && canPromote)) continue;
                if (row.groupRoot != null && !row.isHeader) continue;
                int dist = Mathf.Abs(i - raw);
                if (dist >= bestDist) continue;
                bestDist = dist;
                best = i;
            }
            return best;
        }

        private bool QueueRowClicked(QueueRow row, Rect rowRect, Vector2 mousePos)
        {
            if (Event.current.type != EventType.MouseDown || !rowRect.Contains(mousePos)) return false;

            if (row.isCurrent)
            {
                if (Event.current.button == 0) JumpToProject(row.def);
                Event.current.Use();
                return true;
            }

            if (row.isHeader)
            {
                if (Event.current.button != 1) return false;
                ResearchQueueGroups.RemoveGroup(row.groupRoot);
                SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                Event.current.Use();
                return true;
            }

            if (Event.current.button != 2 && IsResearchNowModifier())
            {
                TryResearchNow(row.def);
                Event.current.Use();
                return true;
            }
            if (Event.current.button == 1)
            {
                if (row.groupRoot != null) SnoozeProject(row.def);
                else ResearchQueue.Remove(row.def);
                SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                Event.current.Use();
                return true;
            }
            return false;
        }

        private void DrawQueueRowLabel(QueueRow row, float entryY)
        {
            var labelArea = new Rect(queueHoverRect.x, entryY, QueueExtensionWidth, QueueEntrySize);
            Widgets.DrawBoxSolid(labelArea, row.isCurrent ? ColorQueueCurrentRow : ColorSearchResultsBg);

            float indent = row.groupRoot != null && !row.isHeader ? QueueGroupIndent : 0f;

            var costRect = new Rect(labelArea.xMax - 52f, labelArea.y, 46f, labelArea.height);
            using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleRight))
            {
                GUI.color = ColorSearchResultCost;
                Widgets.Label(costRect, row.isHeader && row.hiddenCount > 0
                    ? "+" + row.hiddenCount
                    : row.def.Cost.ToString("F0"));
                GUI.color = Color.white;
            }

            var textRect = new Rect(labelArea.x + 6f + indent, labelArea.y, costRect.x - labelArea.x - 10f - indent, labelArea.height);
            using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft))
            {
                if (row.isHeader) GUI.color = ColorQueueGroupHeader;
                else if (row.isCurrent) GUI.color = ColorQueueCurrent;
                else if (row.def.IsFinished) GUI.color = ColorEdgeFinished;
                string label = row.isHeader
                    ? (ResearchQueueGroups.IsCollapsed(row.groupRoot) ? "\u25b8 " : "\u25be ") + row.def.LabelCap
                    : (string)row.def.LabelCap;
                Widgets.Label(textRect, label.Truncate(textRect.width));
                GUI.color = Color.white;
            }
        }

        private void DrawResearchQueue(List<ResearchProjectDef> queue)
        {
            queueSlotRects.Clear();
            if (queueRows.Count == 0 || queueStripRect.width <= 0f)
            {
                queueDragIndex = -1;
                return;
            }

            var rect = queueCompactRect;
            Widgets.DrawBoxSolid(rect, new Color(0f, 0f, 0f, 0.5f));
            GUI.color = new Color(1f, 1f, 1f, 0.12f);
            Widgets.DrawBox(rect);
            GUI.color = Color.white;

            var activeProjects = GetActiveProjectsCached(CurTab);
            bool pinnedCurrent = HasPinnedCurrentRow;
            float stride = QueueEntrySize + QueuePad;
            float firstSlotY = rect.y + QueuePad;
            int slots = Mathf.Max(1, Mathf.FloorToInt((rect.height - QueuePad) / stride));
            int shown = Mathf.Min(slots, queueRows.Count);

            Vector2 mousePos = Event.current.mousePosition;
            var searchOverlay = SearchResultsWindowRect;
            bool inputBlocked = searchOverlay.width > 0f && searchOverlay.Contains(mousePos);
            if (inputBlocked) mousePos = new Vector2(-9999f, -9999f);

            int maxQueueScroll = Mathf.Max(0, queueRows.Count - shown);
            if (queueDragIndex < 0 && maxQueueScroll > 0 && Event.current.type == EventType.ScrollWheel
                && queueStripRect.Contains(mousePos))
            {
                queueScrollTarget += Mathf.Sign(Event.current.delta.y);
                Event.current.Use();
            }
            queueScrollTarget = Mathf.Clamp(queueScrollTarget, 0f, maxQueueScroll);
            if (Event.current.type == EventType.Repaint)
            {
                queueScroll = Mathf.Lerp(queueScroll, queueScrollTarget,
                    1f - Mathf.Exp(-Time.deltaTime * QueueScrollSmoothing));
                if (Mathf.Abs(queueScroll - queueScrollTarget) < 0.002f) queueScroll = queueScrollTarget;
            }
            queueScroll = Mathf.Clamp(queueScroll, 0f, maxQueueScroll);

            int dragFirst = Mathf.Clamp(Mathf.RoundToInt(queueScroll), 0, maxQueueScroll);
            int firstRow = Mathf.Clamp(Mathf.FloorToInt(queueScroll), 0, Mathf.Max(0, queueRows.Count - 1));
            int renderCount = Mathf.Min(shown + 1, queueRows.Count - firstRow);

            if (queueDragIndex >= 0 && (queueDragIndex < dragFirst || queueDragIndex >= dragFirst + shown)) queueDragIndex = -1;
            if (queueDragIndex >= 0 && queueRows[queueDragIndex].isCurrent)
                queueDragIndex = -1;

            float carriedY = 0f;
            int dragTarget = -1;
            int dragLo = dragFirst;
            int dragHi = dragFirst + shown - 1;
            int dragSpan = 1;
            if (queueDragIndex >= 0)
            {
                dragSpan = QueueDragSpan(queueDragIndex);
                QueueDragBounds(queueDragIndex, dragFirst, shown, out dragLo, out dragHi);
                carriedY = Mathf.Clamp(mousePos.y - queueDragGrabOffset,
                    firstSlotY + (dragLo - queueScroll) * stride, firstSlotY + (dragHi - queueScroll) * stride);
                dragTarget = Mathf.Clamp(Mathf.RoundToInt((carriedY - firstSlotY) / stride + queueScroll), dragLo, dragHi);
                dragTarget = Mathf.Clamp(SnapQueueDragTarget(queueDragIndex, dragTarget, dragFirst, shown), dragLo, dragHi);
                if (Mathf.Abs(mousePos.y - queueDragStartY) > 4f) queueDragMoved = true;
            }

            var clipRect = new Rect(queueHoverRect.x, rect.y, queueHoverRect.width, rect.height);
            GUI.BeginClip(clipRect, new Vector2(-clipRect.x, -clipRect.y), Vector2.zero, false);
            try
            {
                for (int i = firstRow; i < firstRow + renderCount; i++)
                {
                    var row = queueRows[i];
                    int slot = QueueSlotOf(i, queueDragIndex, dragTarget, dragSpan);
                    bool inBlock = queueDragIndex >= 0 && i >= queueDragIndex && i < queueDragIndex + dragSpan;
                    bool carried = inBlock && queueDragMoved;
                    float entryY = carried
                        ? carriedY + (i - queueDragIndex) * stride
                        : firstSlotY + (slot - queueScroll) * stride;
                    var entryRect = new Rect(rect.x + QueuePad, entryY, QueueEntrySize, QueueEntrySize);
                    if (!row.isHeader) queueSlotRects[row.def] = entryRect;

                    if (queueExpanded) DrawQueueRowLabel(row, entryY);

                    bool promoting = carried && dragTarget == 0 && pinnedCurrent
                        && !row.isCurrent && !row.isHeader;
                    bool squareEntry = ResearchNode.DynamicScalingMode && row.def.IsFoundation();
                    if (TossInFlight(row.def))
                    {
                        GUI.color = new Color(1f, 1f, 1f, 0.14f);
                        GUI.DrawTexture(entryRect, squareEntry ? TexSquare : TexBubble);
                        GUI.color = Color.white;
                    }
                    else
                    {
                        Color? entryTint = row.isCurrent || promoting ? ColorQueueCurrent
                            : row.isHeader ? ColorQueueGroupHeader : (Color?)null;
                        DrawBubble(ScaledAbout(entryRect, QueueLandPopScale(row.def)), row.def, 7f, activeProjects,
                            drawSilhouette: false,
                            bubbleTint: entryTint,
                            square: squareEntry,
                            plainTex: row.isCurrent || promoting);
                    }

                    if (row.groupRoot != null && !row.isHeader)
                    {
                        var tieRect = new Rect(rect.x + 1f, entryY, 2f, QueueEntrySize);
                        Widgets.DrawBoxSolid(tieRect, ColorQueueGroupTie);
                    }

                    string badgeText = row.isCurrent || promoting ? "\u25b6"
                        : row.isHeader && row.hiddenCount > 0 ? "+" + row.hiddenCount
                        : (pinnedCurrent ? slot + 1 : slot + 2).ToString();
                    Color badgeColor = row.isCurrent || promoting ? ColorQueueCurrent
                        : row.isHeader ? ColorQueueGroupHeader
                        : ColorQueueBadgeText;
                    float badgeSize = QueueEntrySize * 0.44f;
                    DrawQueueBadge(new Vector2(entryRect.xMax - QueueBadgeWidth(badgeText, badgeSize) * 0.5f,
                        entryRect.yMax - badgeSize * 0.5f), badgeSize, badgeText, badgeColor);

                    var hitRect = queueExpanded
                        ? new Rect(queueHoverRect.x, entryY, queueHoverRect.width, QueueEntrySize)
                        : entryRect;

                    if (carried) Widgets.DrawHighlight(entryRect);
                    else if (queueDragIndex < 0 && hitRect.Contains(mousePos)) Widgets.DrawHighlight(hitRect);

                    if (QueueRowClicked(row, hitRect, mousePos)) break;
                    if (Event.current.type == EventType.MouseDown && hitRect.Contains(mousePos) && Event.current.button == 0)
                    {
                        queueDragIndex = i;
                        queueDragMoved = false;
                        queueDragStartY = mousePos.y;
                        queueDragGrabOffset = mousePos.y - entryRect.y;
                        Event.current.Use();
                    }
                }
            }
            finally
            {
                GUI.EndClip();
            }

            if (queueDragIndex >= 0 && Event.current.rawType == EventType.MouseUp)
            {
                if (queueDragMoved)
                {
                    if (dragTarget == 0 && HasPinnedCurrentRow
                        && !queueRows[queueDragIndex].isCurrent && !queueRows[queueDragIndex].isHeader)
                        PromoteQueueRowToCurrent(queueRows[queueDragIndex].def);
                    else
                        MoveQueueRow(queueDragIndex, dragTarget);
                }
                else if (queueRows[queueDragIndex].isHeader)
                {
                    ResearchQueueGroups.ToggleCollapsed(queueRows[queueDragIndex].groupRoot);
                    SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                }
                else
                {
                    JumpToProject(queueRows[queueDragIndex].def);
                }
                queueDragIndex = -1;
                queueDragMoved = false;
                if (Event.current.type == EventType.MouseUp) Event.current.Use();
            }
        }

        private void TryPopOpenGroupChild(ResearchProjectDef def)
        {
            if (def == null) return;
            if (ResearchQueueGroups.GroupRootOf(def) == null) return;

            if (State.snoozedNodes != null && State.snoozedNodes.Contains(def.defName)) return;
            if (State.nodeStates.TryGetValue(def.defName, out var existing) && existing == NodeState.Expanded) return;

            State.openedNodes ??= new HashSet<string>();
            State.openedNodes.Add(def.defName);
            State.nodeStates[def.defName] = NodeState.Expanded;

            if (BetterResearchMenuMod.settings.maxExpandedNodes > 0)
            {
                State.expandedNodeOrder.Remove(def.defName);
                State.expandedNodeOrder.Add(def.defName);

                while (State.expandedNodeOrder.Count > BetterResearchMenuMod.settings.maxExpandedNodes)
                {
                    var oldestDefName = State.expandedNodeOrder[0];
                    State.expandedNodeOrder.RemoveAt(0);
                    if (State.nodeStates.TryGetValue(oldestDefName, out var old) && old == NodeState.Expanded)
                    {
                        State.nodeStates[oldestDefName] = NodeState.Minimized;
                        var oldNode = nodes.FirstOrDefault(n => !n.isPhantom && n.def.defName == oldestDefName);
                        if (oldNode != null) oldNode.state = NodeState.Minimized;
                    }
                }
            }

            var node = nodes.FirstOrDefault(n => !n.isPhantom && !n.isGroupNode && n.def == def);
            if (node != null && node.state != NodeState.Hidden)
            {
                node.state = NodeState.Expanded;
                MarkNodePop(def.defName);
                MarkPopPulse(def.defName, Time.realtimeSinceStartup);
                node.RefreshRecollapsed();
                RefreshExpandedChildCounts();
                physicsTemperature = Mathf.Max(physicsTemperature, 100f);
                DefsOf.BRM_ExpandingNode.PlayOneShotOnCamera();
            }
        }

        private void SnoozeProject(ResearchProjectDef def)
        {
            if (def == null) return;
            State.nodeStates[def.defName] = NodeState.Minimized;
            State.snoozedNodes ??= new HashSet<string>();
            State.snoozedNodes.Add(def.defName);
            var node = nodes.FirstOrDefault(n => !n.isPhantom && !n.isGroupNode && n.def == def);
            if (node != null)
            {
                node.state = NodeState.Minimized;
                node.RefreshRecollapsed();
            }
            ResearchQueue.Remove(def);
            ResearchQueueGroups.GroupOf.Remove(def.defName);
        }

        private void TryFollowProject(ResearchProjectDef def)
        {
            if (def == null) return;

            if (ResearchQueueGroups.IsFollowed(def))
            {
                ResearchQueueGroups.RemoveGroup(def.defName);
                Messages.Message("BRM_QueueFollowStopped".Translate(def.LabelCap), MessageTypeDefOf.TaskCompletion, false);
                SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                return;
            }

            if (!ResearchQueueGroups.HasChildren(def))
            {
                ToggleQueueEntry(def);
                return;
            }

            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                "BRM_QueueFollowConfirm".Translate(def.LabelCap),
                delegate
                {
                    ResearchQueueGroups.AddGroup(def);
                    SoundDefOf.Tick_High.PlayOneShotOnCamera();
                }, false));
        }

        private void PromoteQueueRowToCurrent(ResearchProjectDef def)
        {
            var previous = Find.ResearchManager?.currentProj;
            TryResearchNow(def);
            if (Find.ResearchManager?.currentProj != def) return;

            float now = Time.realtimeSinceStartup;
            queueLandPop[def.defName] = now;
            if (previous != null) queueLandPop[previous.defName] = now;
        }

        private void MoveQueueRow(int fromRow, int toRow)
        {
            if (fromRow < 0 || toRow < 0 || fromRow == toRow) return;
            if (fromRow >= queueRows.Count || toRow >= queueRows.Count) return;

            var rows = new List<QueueRow>(queueRows);
            int span = Mathf.Min(QueueDragSpan(fromRow), rows.Count - fromRow);
            var moved = rows.GetRange(fromRow, span);
            rows.RemoveRange(fromRow, span);
            rows.InsertRange(Mathf.Clamp(toRow, 0, rows.Count), moved);

            var names = ResearchQueue.DefNames;
            var membersByRoot = new Dictionary<string, List<string>>();
            foreach (var name in names)
            {
                if (!ResearchQueueGroups.GroupOf.TryGetValue(name, out var root)) continue;
                if (!membersByRoot.TryGetValue(root, out var list))
                {
                    list = new List<string>();
                    membersByRoot[root] = list;
                }
                list.Add(name);
            }

            var rebuilt = new List<string>();
            var emitted = new HashSet<string>();
            foreach (var row in rows)
            {
                if (row.isHeader)
                {
                    if (!ResearchQueueGroups.IsCollapsed(row.groupRoot)) continue;
                    if (!membersByRoot.TryGetValue(row.groupRoot, out var members)) continue;
                    foreach (var member in members)
                        if (emitted.Add(member)) rebuilt.Add(member);
                    continue;
                }
                if (row.isCurrent) continue;
                if (emitted.Add(row.def.defName)) rebuilt.Add(row.def.defName);
            }
            foreach (var name in names)
                if (emitted.Add(name)) rebuilt.Add(name);

            names.Clear();
            names.AddRange(rebuilt);
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }

        private void JumpToProject(ResearchProjectDef proj)
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            var node = nodes.FirstOrDefault(n => !n.isPhantom && !n.isGroupNode && n.def == proj);
            if (node == null) return;

            selectedNode = node;
            selectedProject = proj;
            selectionLocked = true;
            EaseCameraTo(-node.pos);
            cachedCameraOffsets[$"{CurTab.defName}_{currentEra}_{GodModeReveal}"] = cameraTarget;
        }

        private float GetExpandedNodeSize(ResearchNode node)
        {
            float baseSize = node.UsesLargeNodeStyle ? NodeSizeExpanded * 2.6f : NodeSizeExpanded * node.DynamicScale;
            return baseSize * zoom * node.customScale;
        }

        private static bool IsOverNode(Vector2 screenPos, Vector2 mousePos, float size, bool square)
        {
            if (!square) return Vector2.Distance(screenPos, mousePos) < size / 2f;
            return Mathf.Abs(mousePos.x - screenPos.x) < size / 2f && Mathf.Abs(mousePos.y - screenPos.y) < size / 2f;
        }

        private void DrawBubble(Rect rect, ResearchProjectDef proj, float iconPadding, List<ResearchProjectDef> activeProjs, bool drawSilhouette = false, Color? bubbleTint = null, bool square = false, Color? iconTint = null, bool plainTex = false)
        {
            var tex = plainTex || !proj.IsFinished && !activeProjs.Contains(proj) ? (square ? TexSquare : TexBubble)
                : proj.IsFinished ? (square ? TexGreenSquare : TexGreenBubble) : (square ? TexOrangeSquare : TexOrangeBubble);
            if (bubbleTint.HasValue) GUI.color = bubbleTint.Value;
            GUI.DrawTexture(rect, tex);
            if (bubbleTint.HasValue) GUI.color = Color.white;

            if (proj.ProgressPercent > 0f && !proj.IsFinished)
            {
                var progressPercent = proj.ProgressPercent;
                GUI.color = ColorBubbleProgress;
                var fillRect = new Rect(rect.x, rect.y + rect.height * (1f - progressPercent), rect.width, rect.height * progressPercent);
                GUI.DrawTextureWithTexCoords(fillRect, square ? TexSquare : TexBubble, new Rect(0f, 0f, 1f, progressPercent));
                GUI.color = Color.white;
            }

            var info = GetProjInfo(proj);
            var iconRect = rect.ContractedBy(iconPadding);
            Color? iconColor = drawSilhouette ? new Color(0.1f, 0.1f, 0.1f, 0.8f) : iconTint;

            if (info.hasEmergence && TechLevelIcons.TryGetValue(info.emergenceLevel, out var tIcon))
            {
                if (iconColor.HasValue) GUI.color = iconColor.Value;
                Widgets.DrawTextureFitted(iconRect, tIcon, 1f);
                if (iconColor.HasValue) GUI.color = Color.white;
            }
            else if (info.hasCustomIcon && info.customTex != null)
            {
                if (iconColor.HasValue) GUI.color = iconColor.Value;
                Widgets.DrawTextureFitted(iconRect, info.customTex, 1f);
                if (iconColor.HasValue) GUI.color = Color.white;
            }
            else
            {
                Def iconDef = info.iconDef;
                if (iconDef != null)
                {
                    var oldColor = Color.white;
                    var terrain = iconDef as TerrainDef;
                    var thingDef = iconDef as ThingDef;
                    List<StuffCategoryDef> oldStuff = null;
                    Material oldMat = null;
                    if (terrain != null)
                    {
                        oldColor = terrain.uiIconColor;
                        terrain.uiIconColor = iconColor ?? oldColor;
                    }
                    else if (thingDef != null)
                    {
                        oldColor = thingDef.uiIconColor;
                        thingDef.uiIconColor = iconColor ?? oldColor;
                        if (iconColor.HasValue)
                        {
                            oldStuff = thingDef.stuffCategories;
                            thingDef.stuffCategories = null;
                            oldMat = thingDef.uiIconMaterial;
                            thingDef.uiIconMaterial = null;
                        }
                    }
                    if (iconColor.HasValue) GUI.color = iconColor.Value;
                    if (!TryDrawHalfTurnIcon(iconRect, iconDef, iconColor))
                        Widgets.DefIcon(iconRect, iconDef, null, 1f, null, false, iconColor, null);
                    if (iconColor.HasValue) GUI.color = Color.white;
                    if (terrain != null)
                    {
                        terrain.uiIconColor = oldColor;
                    }
                    else if (thingDef != null)
                    {
                        thingDef.uiIconColor = oldColor;
                        if (oldStuff != null)
                        {
                            thingDef.stuffCategories = oldStuff;
                        }
                        if (iconColor.HasValue)
                        {
                            thingDef.uiIconMaterial = oldMat;
                        }
                    }
                }
            }

            if (info.markerTex != null)
            {
                float mSize = rect.width * 0.45f;
                GUI.DrawTexture(new Rect(rect.xMax - mSize * 0.9f, rect.y - mSize * 0.1f, mSize, mSize), info.markerTex);
            }
        }

        private static bool TryDrawHalfTurnIcon(Rect rect, Def iconDef, Color? iconColor)
        {
            if (!(iconDef is ThingDef thingDef) || thingDef.IsFrame) return false;
            if (thingDef.uiIconAngle == 0f || Mathf.Abs(Mathf.DeltaAngle(thingDef.uiIconAngle, 180f)) > 0.01f) return false;
            if (thingDef.uiIcon == null || thingDef.uiIcon == BaseContent.BadTex) return false;
            if (Event.current.type != EventType.Repaint) return true;

            var tex = Widgets.GetIconFor(thingDef, out var mat);
            if (tex == null) return true;

            rect.position += new Vector2(thingDef.uiIconOffset.x * rect.size.x, thingDef.uiIconOffset.y * rect.size.y);

            var oldColor = GUI.color;
            if (iconColor.HasValue) GUI.color = iconColor.Value;
            else if (mat != null) GUI.color = Color.white;
            else GUI.color = thingDef.MadeFromStuff ? thingDef.GetColorForStuff(GenStuff.DefaultStuffFor(thingDef)) : thingDef.uiIconColor;

            float aspect = (float)tex.width / tex.height;
            rect = aspect < 1f ? rect.MiddlePart(aspect, 1f) : rect.MiddlePart(1f, aspect);

            var rot = thingDef.defaultPlacingRot;
            var texProportions = new Vector2(tex.width, tex.height);
            var texCoords = new Rect(0f, 0f, 1f, 1f);
            if (thingDef.graphicData != null)
            {
                texProportions = rot.IsHorizontal ? thingDef.graphicData.drawSize.Rotated() : thingDef.graphicData.drawSize;
                if (thingDef.uiIconPath.NullOrEmpty() && thingDef.graphicData.linkFlags != LinkFlags.None)
                    texCoords = new Rect(0f, 0.5f, 0.25f, 0.25f);
            }

            var inner = new Rect(0f, 0f, texProportions.x, texProportions.y);
            float fit = inner.width / inner.height < rect.width / rect.height ? rect.height / inner.height : rect.width / inner.width;
            fit *= GenUI.IconDrawScale(thingDef);
            inner.width *= fit;
            inner.height *= fit;
            inner.x = rect.x + rect.width / 2f - inner.width / 2f;
            inner.y = rect.y + rect.height / 2f - inner.height / 2f;

            GenUI.DrawTextureWithMaterial(inner, tex, mat, new Rect(texCoords.x + texCoords.width, texCoords.y + texCoords.height, -texCoords.width, -texCoords.height));
            GUI.color = oldColor;
            return true;
        }

        public override void Notify_ClickOutsideWindow()
        {
            base.Notify_ClickOutsideWindow();
            quickSearchWidget.Unfocus();
        }

        public static float GetAdvancementProgressRaw(TechLevel playerEra, ResearchTabDef tab, out int finished, out int total)
        {
            if (BetterResearchMenuMod.settings.advancementTiedTo == AdvancementType.Foundations)
            {
                var foundations = DefDatabase<ResearchProjectDef>.AllDefs.Where(x => x.techLevel == playerEra && x.tab == tab && x.HasModExtension<ResearchFoundationExtension>()).ToList();
                total = foundations.Count;
                finished = foundations.Count(x => x.IsFinished);
            }
            else
            {
                var eraProjects = DefDatabase<ResearchProjectDef>.AllDefs.Where(x => x.techLevel == playerEra && x.tab == tab && !x.HasModExtension<EmergenceExtension>()).ToList();
                total = Mathf.Max(1, Mathf.RoundToInt(eraProjects.Count * BetterResearchMenuMod.settings.eraCompletionPercentage));
                finished = eraProjects.Count(x => x.IsFinished);
            }
            return total > 0 ? Mathf.Clamp01((float)finished / total) : 1f;
        }

        private float GetAdvancementProgress(out int finished, out int total) => GetAdvancementProgressRaw(Faction.OfPlayer.def.techLevel, this.CurTab, out finished, out total);

        private List<string> GetLockedReasons(ResearchProjectDef proj)
        {
            var list = new List<string>();
            if (BetterResearchMenuMod.settings.restrictResearchToTechLevel && proj.techLevel > Faction.OfPlayer.def.techLevel && proj.tab != DefsOf.Anomaly && proj.tab != DefsOf.VGE_Gravtech)
            {
                list.Add("BRM_CannotAccessEra".Translate());
                return list;
            }

            if (proj.HasModExtension<EmergenceExtension>())
            {
                var progress = GetAdvancementProgressRaw(proj.techLevel, DefsOf.Main, out _, out _);
                if (progress < 1f)
                {
                    if (BetterResearchMenuMod.settings.advancementTiedTo == AdvancementType.Foundations) list.Add("BRM_RequiresAllFoundations".Translate());
                    else list.Add("BRM_RequiresEraCompletion".Translate(BetterResearchMenuMod.settings.eraCompletionPercentage.ToStringPercent()));
                }
            }

            var oldProj = selectedProject;
            var oldTab = curTabInt;
            selectedProject = proj;
            curTabInt = proj.tab;

            GUI.BeginGroup(new Rect(-9999f, -9999f, 1f, 1f));
            DrawStartButton(new Rect(0f, 0f, 1f, 1f));
            GUI.EndGroup();

            selectedProject = oldProj;
            curTabInt = oldTab;

            var reasons = lockedReasons;
            if (reasons != null && reasons.Count > 0)
                list.AddRange(reasons);

            return list;
        }

        private static bool IsMysteryNode(ResearchNode node)
        {
            if (node.isPhantom || node.isGroupNode) return false;
            if (node.state == NodeState.Expanded) return false;
            return !(State.openedNodes?.Contains(node.def.defName) ?? false);
        }

        private bool HasVisibleResearch(ResearchNode node, HashSet<ResearchNode> visited)
        {
            if (!visited.Add(node)) return false;
            foreach (var edge in node.nodeEdges)
            {
                var other = edge.from == node ? edge.to : edge.from;
                if (other.isPhantom) continue;
                if (!other.isGroupNode)
                {
                    if (other.state != NodeState.Hidden) return true;
                }
                else
                {
                    if (HasVisibleResearch(other, visited)) return true;
                }
            }
            return false;
        }
        private void DrawScaledLabel(Rect rect, string text, float zoom, float baseFontSize = 12f)
        {
            if (zoom < 0.4f)
            {
                int fontSize = Mathf.RoundToInt(baseFontSize * (zoom / 0.4f));
                GUIStyle style = new GUIStyle(GUI.skin.label) { fontSize = fontSize, alignment = TextAnchor.UpperCenter, wordWrap = true };
                style.normal.textColor = Color.white;
                GUI.Label(rect, text, style);
            }
            else
            {
                Text.Anchor = TextAnchor.UpperCenter;
                Text.Font = GameFont.Tiny;
                Widgets.Label(rect, text);
            }
        }

        private void DrawScaledResearchLabels(ResearchNode node, Vector2 screenPos, float nodeSize, float zoom)
        {
            GameFont currentFont = zoom < 0.6f ? GameFont.Tiny : (zoom > 1.2f ? GameFont.Medium : GameFont.Small);
            float labelWidth = 200f * zoom;
            Rect labelRect = new Rect(screenPos.x - (labelWidth / 2f), screenPos.y + (nodeSize / 2f) + 2f * zoom, labelWidth, 500f);

            if (zoom < 0.4f)
            {
                float scale = zoom / 0.4f;
                int mainFontSize = Mathf.RoundToInt(12f * scale);
                int subFontSize = Mathf.RoundToInt(11f * scale);

                GUIStyle mainStyle = new GUIStyle(GUI.skin.label) { fontSize = mainFontSize, alignment = TextAnchor.UpperCenter, wordWrap = true, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
                mainStyle.normal.textColor = Color.white;

                GUIStyle subStyle = new GUIStyle(GUI.skin.label) { fontSize = subFontSize, alignment = TextAnchor.UpperCenter, wordWrap = true, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
                subStyle.normal.textColor = Color.white;

                float mainHeight = mainStyle.CalcHeight(new GUIContent(node.def.LabelCap), labelWidth);
                GUI.Label(labelRect, node.def.LabelCap, mainStyle);

                Rect subRect = new Rect(labelRect.x, labelRect.y + mainHeight - (1f * zoom), labelRect.width, 500f);
                GUI.Label(subRect, node.cachedSubLabel, subStyle);
            }
            else
            {
                Text.Anchor = TextAnchor.UpperCenter;
                Text.Font = currentFont;
                Widgets.Label(labelRect, node.def.LabelCap);

                float mainHeight = node.GetCachedTitleHeight(currentFont, labelWidth, zoom);
                Text.Font = GameFont.Tiny;
                Rect subRect = new Rect(labelRect.x, labelRect.y + mainHeight, labelRect.width, 500f);
                Widgets.Label(subRect, node.cachedSubLabel);
            }
        }
    }
}
