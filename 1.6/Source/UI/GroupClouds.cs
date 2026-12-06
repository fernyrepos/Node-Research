using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace BetterResearchMenu
{
    public class ResearchClusterDef : Def
    {
        public List<string> seeds;
        public List<string> seedMods;
        public Color color = new Color(0.45f, 0.62f, 0.78f);
        public int priority = 0;
        public int maxDepth = 3;
        public int minMembers = 3;
    }

    [StaticConstructorOnStartup]
    public static class CloudTex
    {
        public static readonly Texture2D Soft = Build(64);

        private static Texture2D Build(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float c = (size - 1) * 0.5f;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) / c;
                    float dy = (y - c) / c;
                    float r2 = dx * dx + dy * dy;
                    float a = r2 >= 1f ? 0f : Mathf.Pow(1f - r2, 1.7f);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }

    public static class ResearchClusterAssignment
    {
        private static Dictionary<string, ResearchClusterDef> byDef;

        public static void Reset() => byDef = null;

        public static ResearchClusterDef For(ResearchProjectDef def)
        {
            EnsureBuilt();
            return def != null && byDef.TryGetValue(def.defName, out var c) ? c : null;
        }

        private static void EnsureBuilt()
        {
            if (byDef != null) return;
            byDef = new Dictionary<string, ResearchClusterDef>();

            var clusters = DefDatabase<ResearchClusterDef>.AllDefsListForReading;
            if (clusters.Count == 0) return;

            var childMap = new Dictionary<ResearchProjectDef, List<ResearchProjectDef>>();
            foreach (var def in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (def.prerequisites == null) continue;
                foreach (var prereq in def.prerequisites)
                {
                    if (prereq == null) continue;
                    if (!childMap.TryGetValue(prereq, out var list))
                        childMap[prereq] = list = new List<ResearchProjectDef>();
                    list.Add(def);
                }
            }

            var frontier = new List<ResearchProjectDef>();
            var frontierCluster = new List<ResearchClusterDef>();

            foreach (var cluster in clusters.OrderByDescending(c => c.priority).ThenBy(c => c.defName))
            {
                if (cluster.seeds == null) continue;
                foreach (var seedName in cluster.seeds)
                {
                    if (seedName.NullOrEmpty() || byDef.ContainsKey(seedName)) continue;
                    var seed = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(seedName);
                    if (seed == null) continue;
                    byDef[seed.defName] = cluster;
                    frontier.Add(seed);
                    frontierCluster.Add(cluster);
                }
            }

            var ordered = clusters.OrderByDescending(c => c.priority).ThenBy(c => c.defName).ToList();

            int depth = 0;
            int maxDepthAny = clusters.Max(c => c.maxDepth);
            while (frontier.Count > 0 && depth < maxDepthAny)
            {
                var nextDefs = new List<ResearchProjectDef>();
                var nextClusters = new List<ResearchClusterDef>();
                for (int i = 0; i < frontier.Count; i++)
                {
                    var cluster = frontierCluster[i];
                    if (depth >= cluster.maxDepth) continue;
                    if (!childMap.TryGetValue(frontier[i], out var children)) continue;
                    foreach (var child in children)
                    {
                        if (byDef.ContainsKey(child.defName)) continue;
                        byDef[child.defName] = cluster;
                        nextDefs.Add(child);
                        nextClusters.Add(cluster);
                    }
                }
                frontier = nextDefs;
                frontierCluster = nextClusters;
                depth++;
            }

            ClaimByMod(ordered);
            FillByGraph(ordered, childMap);
        }

        private static void FillByGraph(List<ResearchClusterDef> ordered,
            Dictionary<ResearchProjectDef, List<ResearchProjectDef>> childMap)
        {
            var all = DefDatabase<ResearchProjectDef>.AllDefsListForReading;
            var frontier = new List<ResearchProjectDef>();
            foreach (var cluster in ordered)
            {
                foreach (var def in all)
                {
                    if (byDef.TryGetValue(def.defName, out var assigned) && assigned == cluster)
                        frontier.Add(def);
                }
            }

            while (frontier.Count > 0)
            {
                var next = new List<ResearchProjectDef>();
                foreach (var def in frontier)
                {
                    if (!byDef.TryGetValue(def.defName, out var cluster)) continue;

                    if (def.prerequisites != null)
                    {
                        foreach (var prereq in def.prerequisites)
                        {
                            if (prereq == null || byDef.ContainsKey(prereq.defName)) continue;
                            byDef[prereq.defName] = cluster;
                            next.Add(prereq);
                        }
                    }

                    if (childMap.TryGetValue(def, out var kids))
                    {
                        foreach (var child in kids)
                        {
                            if (byDef.ContainsKey(child.defName)) continue;
                            byDef[child.defName] = cluster;
                            next.Add(child);
                        }
                    }
                }
                frontier = next;
            }
        }

        private static void ClaimByMod(List<ResearchClusterDef> ordered)
        {
            Dictionary<string, ResearchClusterDef> byPackage = null;
            foreach (var cluster in ordered)
            {
                if (cluster.seedMods == null) continue;
                foreach (var packageId in cluster.seedMods)
                {
                    if (packageId.NullOrEmpty()) continue;
                    byPackage ??= new Dictionary<string, ResearchClusterDef>();
                    string key = packageId.ToLowerInvariant();
                    if (!byPackage.ContainsKey(key)) byPackage[key] = cluster;
                }
            }
            if (byPackage == null) return;

            foreach (var def in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (byDef.ContainsKey(def.defName)) continue;
                var pack = def.modContentPack;
                if (pack == null) continue;
                if (byPackage.TryGetValue(pack.PackageId.ToLowerInvariant(), out var cluster))
                    byDef[def.defName] = cluster;
            }
        }
    }

    public partial class MainTabWindow_BetterResearch
    {
        private const float BubbleNodeArea = 170f;
        private const float BubbleMinRadius = 620f;
        private const float BubbleDrawPad = 1.62f;
        private const float ContainStiffness = 3.0f;
        private const float SeparationStiffness = 1.0f;
        private const float SeparationGap = 500f;
        private const float ClusterPushMax = 1200f;
        private const float CrossClusterSlack = 0.18f;
        private const float CloudRebuildInterval = 0.05f;
        private const float CloudFillAlpha = 0.055f;
        private const float CloudRimAlpha = 0.85f;
        private const float CloudReach = 700f;
        private const float CloudFieldRadius = CloudReach * 1.2f;
        private const float CloudFieldLevel = 0.08f;
        private const float CloudSmoothTolerance = 0.30f;
        private const int CloudSmoothPasses = 2;
        private const float BlobLinkDistance = CloudReach * 2f;
        private const int BlobMinMembers = 5;
        private const float BlobSwitchRatio = 0.7f;
        private const float BlobLinkHysteresis = 1.35f;
        private const int CloudGridRes = 52;
        private const float CloudCellMin = 30f;
        private const int CloudGridMax = 64 * 64;
        private const float CloudLabelFadeIn = 0.20f;
        private const float CloudLabelFadeOut = 0.55f;
        private const float CloudLabelRimInset = 5f;
        private const float CloudLabelHeight = 0.42f;

        private struct CloudLabel
        {
            public int cluster;
            public Vector2 pos;
            public Vector2 half;
            public int fontSize;
            public float minY;
            public float maxY;
        }

        private readonly List<ResearchClusterDef> activeClusters = new List<ResearchClusterDef>();
        private int[] nodeClusterIdx = new int[0];

        private int[] nodeBlobIdx = new int[0];
        private int[] blobUnion = new int[0];
        private int[] blobRootMap = new int[0];
        private int[] blobBucketStart = new int[0];
        private int[] blobBucketFill = new int[0];
        private int[] blobMember = new int[0];

        private int[] blobNodes = new int[0];
        private bool[] nodeInBlob = new bool[0];

        private readonly List<int> blobCluster = new List<int>();
        private readonly List<Vector2> blobCentroid = new List<Vector2>();
        private readonly List<int> blobCount = new List<int>();
        private readonly List<int> blobStart = new List<int>();
        private readonly List<int> blobEnd = new List<int>();
        private readonly List<float> blobDrawRadius = new List<float>();
        private readonly List<Vector2> blobBoundsMin = new List<Vector2>();
        private readonly List<Vector2> blobBoundsMax = new List<Vector2>();
        private readonly List<float> blobCellSize = new List<float>();
        private readonly List<float> blobLabelTop = new List<float>();
        private readonly List<int> blobFillFrom = new List<int>();
        private readonly List<int> blobFillTo = new List<int>();
        private readonly List<int> blobRimFrom = new List<int>();
        private readonly List<int> blobRimTo = new List<int>();

        private readonly List<Vector2> cloudFillA = new List<Vector2>();
        private readonly List<Vector2> cloudFillB = new List<Vector2>();
        private readonly List<Vector2> cloudRimA = new List<Vector2>();
        private readonly List<Vector2> cloudRimB = new List<Vector2>();
        private float[] cloudField = new float[CloudGridMax];
        private Vector2[] edgePos = new Vector2[CloudGridMax * 2];
        private int[] edgeSegA = new int[CloudGridMax * 2];
        private int[] edgeSegB = new int[CloudGridMax * 2];
        private int[] segEndA = new int[CloudGridMax * 2];
        private int[] segEndB = new int[CloudGridMax * 2];
        private bool[] segUsed = new bool[CloudGridMax * 2];
        private int segCount;
        private readonly List<Vector2> chainBuf = new List<Vector2>();
        private readonly List<Vector2> workA = new List<Vector2>();
        private readonly List<Vector2> workB = new List<Vector2>();
        private readonly List<Vector2> loopPts = new List<Vector2>();
        private readonly List<int> loopStart = new List<int>();
        private readonly List<int> loopEnd = new List<int>();
        private readonly List<float> fillX = new List<float>();
        private readonly List<CloudLabel> cloudLabels = new List<CloudLabel>();
        private readonly Dictionary<ResearchClusterDef, ResearchProjectDef> cloudAnchor =
            new Dictionary<ResearchClusterDef, ResearchProjectDef>();
        private int lastClusterSignature = -1;
        private bool cloudGeometryDirty = true;
        private float cloudLastBuild = -99f;

        private float[] clusterCx = new float[0];
        private float[] clusterCy = new float[0];
        private float[] clusterRadius = new float[0];
        private float[] clusterPushX = new float[0];
        private float[] clusterPushY = new float[0];
        private int[] clusterCount = new int[0];
        private float tickClusterStrength;

        private bool GroupCloudsActive =>
            BetterResearchMenuMod.settings.enableGroupClouds
            && currentEra == TechLevel.Undefined
            && activeClusters.Count > 0;

        private void AssignClusters()
        {
            activeClusters.Clear();
            cloudGeometryDirty = true;
            if (nodeInBlob.Length > 0) System.Array.Clear(nodeInBlob, 0, nodeInBlob.Length);

            if (nodeClusterIdx.Length < nodes.Count)
                nodeClusterIdx = new int[nodes.Count + 200];

            if (!BetterResearchMenuMod.settings.enableGroupClouds)
            {
                for (int i = 0; i < nodes.Count; i++) nodeClusterIdx[i] = -1;
                return;
            }

            var indexOf = new Dictionary<ResearchClusterDef, int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                nodeClusterIdx[i] = -1;
                if (node.isPhantom || node.isGroupNode || node.def == null) continue;

                var cluster = ResearchClusterAssignment.For(node.def);
                if (cluster == null) continue;

                if (!indexOf.TryGetValue(cluster, out int idx))
                {
                    idx = activeClusters.Count;
                    indexOf[cluster] = idx;
                    activeClusters.Add(cluster);
                }
                nodeClusterIdx[i] = idx;
            }

            if (clusterCx.Length < activeClusters.Count)
            {
                int size = activeClusters.Count + 8;
                clusterCx = new float[size];
                clusterCy = new float[size];
                clusterRadius = new float[size];
                clusterPushX = new float[size];
                clusterPushY = new float[size];
                clusterCount = new int[size];
            }

            int signature = activeClusters.Count * 31;
            for (int i = 0; i < activeClusters.Count; i++)
                signature = signature * 31 + activeClusters[i].shortHash;

            if (signature != lastClusterSignature)
            {
                lastClusterSignature = signature;
                if (BetterResearchMenuMod.settings.groupCloudCohesion > 0.001f
                    && BetterResearchMenuMod.settings.physicsEnabled)
                    FastForwardPhysics(false);
            }
        }

        private void PrepareClusterForces(int nodeCount)
        {
            tickClusterStrength = 0f;
            if (!GroupCloudsActive) return;
            if (nodeClusterIdx.Length < nodeCount) return;

            float strength = BetterResearchMenuMod.settings.groupCloudCohesion;
            if (strength <= 0.001f) return;

            int clusters = activeClusters.Count;
            for (int c = 0; c < clusters; c++)
            {
                clusterCx[c] = 0f;
                clusterCy[c] = 0f;
                clusterPushX[c] = 0f;
                clusterPushY[c] = 0f;
                clusterCount[c] = 0;
            }

            for (int i = 0; i < nodeCount; i++)
            {
                int c = nodeClusterIdx[i];
                if (c < 0 || isHiddenCache[i]) continue;
                clusterCx[c] += pX[i];
                clusterCy[c] += pY[i];
                clusterCount[c]++;
            }

            for (int c = 0; c < clusters; c++)
            {
                if (clusterCount[c] < 3) { clusterRadius[c] = 0f; continue; }
                clusterCx[c] /= clusterCount[c];
                clusterCy[c] /= clusterCount[c];
                clusterRadius[c] = Mathf.Max(BubbleMinRadius, BubbleNodeArea * Mathf.Sqrt(clusterCount[c]));
            }

            for (int a = 0; a < clusters; a++)
            {
                if (clusterRadius[a] <= 0f) continue;
                for (int b = a + 1; b < clusters; b++)
                {
                    if (clusterRadius[b] <= 0f) continue;
                    float dx = clusterCx[a] - clusterCx[b];
                    float dy = clusterCy[a] - clusterCy[b];
                    float want = clusterRadius[a] + clusterRadius[b] + SeparationGap;
                    float distSq = dx * dx + dy * dy;
                    if (distSq >= want * want) continue;

                    float dist = Mathf.Sqrt(distSq);
                    if (dist < 1f)
                    {
                        float ang = (a * 2.39996323f) + b;
                        dx = Mathf.Cos(ang);
                        dy = Mathf.Sin(ang);
                        dist = 1f;
                    }

                    float push = (want - dist) * SeparationStiffness * strength;
                    float massA = Mathf.Sqrt(clusterCount[a]);
                    float massB = Mathf.Sqrt(clusterCount[b]);
                    float total = massA + massB;
                    float ux = dx / dist;
                    float uy = dy / dist;

                    clusterPushX[a] += ux * push * (massB / total);
                    clusterPushY[a] += uy * push * (massB / total);
                    clusterPushX[b] -= ux * push * (massA / total);
                    clusterPushY[b] -= uy * push * (massA / total);
                }
            }

            float pushCap = ClusterPushMax * strength;
            for (int c = 0; c < clusters; c++)
            {
                float mag = Mathf.Sqrt(clusterPushX[c] * clusterPushX[c] + clusterPushY[c] * clusterPushY[c]);
                if (mag <= pushCap || mag < 0.001f) continue;
                float shrink = pushCap / mag;
                clusterPushX[c] *= shrink;
                clusterPushY[c] *= shrink;
            }

            tickClusterStrength = strength;
        }

        private void ApplyClusterForce(int ni, float nx, float ny, ref float cx, ref float cy)
        {
            if (tickClusterStrength <= 0f) return;
            if (ni >= nodeClusterIdx.Length) return;
            int c = nodeClusterIdx[ni];
            if (c < 0 || clusterRadius[c] <= 0f) return;

            float dx = clusterCx[c] - nx;
            float dy = clusterCy[c] - ny;
            float distSq = dx * dx + dy * dy;
            float r = clusterRadius[c];

            if (distSq > r * r)
            {
                float dist = Mathf.Sqrt(distSq);
                float pull = (dist - r) * ContainStiffness * tickClusterStrength / dist;
                cx += dx * pull;
                cy += dy * pull;
            }

            cx += clusterPushX[c];
            cy += clusterPushY[c];
        }

        private float ClusterEdgeSlack(int ni, int oi)
        {
            if (tickClusterStrength <= 0f) return 1f;
            if (ni >= nodeClusterIdx.Length || oi >= nodeClusterIdx.Length) return 1f;
            return nodeClusterIdx[ni] == nodeClusterIdx[oi] ? 1f : CrossClusterSlack;
        }

        private int BlobFind(int a)
        {
            while (blobUnion[a] != a)
            {
                blobUnion[a] = blobUnion[blobUnion[a]];
                a = blobUnion[a];
            }
            return a;
        }

        private void BuildBlobs(int nodeCount)
        {
            blobCluster.Clear();
            blobCentroid.Clear();
            blobCount.Clear();
            blobStart.Clear();
            blobEnd.Clear();

            if (nodeBlobIdx.Length < nodeCount)
            {
                nodeBlobIdx = new int[nodeCount + 200];
                blobUnion = new int[nodeCount + 200];
                blobRootMap = new int[nodeCount + 200];
                blobMember = new int[nodeCount + 200];
                blobNodes = new int[nodeCount + 200];
                nodeInBlob = new bool[nodeCount + 200];
            }

            int clusters = activeClusters.Count;
            if (blobBucketStart.Length < clusters + 1)
            {
                blobBucketStart = new int[clusters + 8];
                blobBucketFill = new int[clusters + 8];
            }

            for (int c = 0; c <= clusters; c++) blobBucketStart[c] = 0;
            for (int i = 0; i < nodeCount; i++)
            {
                nodeBlobIdx[i] = -1;
                blobUnion[i] = i;
                blobRootMap[i] = 0;
                int c = nodeClusterIdx[i];
                if (c < 0) continue;
                var node = nodes[i];
                if (node.state == NodeState.Hidden || !node.matchesSearchCache) continue;
                blobBucketStart[c + 1]++;
            }
            for (int c = 0; c < clusters; c++)
            {
                blobBucketStart[c + 1] += blobBucketStart[c];
                blobBucketFill[c] = blobBucketStart[c];
            }
            for (int i = 0; i < nodeCount; i++)
            {
                int c = nodeClusterIdx[i];
                if (c < 0) continue;
                var node = nodes[i];
                if (node.state == NodeState.Hidden || !node.matchesSearchCache) continue;
                blobMember[blobBucketFill[c]++] = i;
            }

            float linkSq = BlobLinkDistance * BlobLinkDistance;
            float heldSq = linkSq * BlobLinkHysteresis * BlobLinkHysteresis;
            int written = 0;
            for (int c = 0; c < clusters; c++)
            {
                int from = blobBucketStart[c], to = blobBucketStart[c + 1];
                int floor = Mathf.Max(BlobMinMembers, activeClusters[c].minMembers);
                if (to - from < floor)
                {
                    for (int a = from; a < to; a++) nodeInBlob[blobMember[a]] = false;
                    continue;
                }

                for (int a = from; a < to; a++)
                {
                    int ia = blobMember[a];
                    Vector2 pa = nodes[ia].drawPos;
                    bool heldA = nodeInBlob[ia];
                    for (int b = a + 1; b < to; b++)
                    {
                        int ib = blobMember[b];
                        Vector2 d = nodes[ib].drawPos - pa;
                        if (d.sqrMagnitude > (heldA && nodeInBlob[ib] ? heldSq : linkSq)) continue;
                        int ra = BlobFind(ia), rb = BlobFind(ib);
                        if (ra != rb) blobUnion[ra] = rb;
                    }
                }

                int bestRoot = -1, bestSize = 0;
                for (int a = from; a < to; a++)
                {
                    int root = BlobFind(blobMember[a]);
                    int size = ++blobRootMap[root];
                    if (size > bestSize) { bestSize = size; bestRoot = root; }
                }
                if (bestRoot < 0 || bestSize < floor)
                {
                    for (int a = from; a < to; a++) nodeInBlob[blobMember[a]] = false;
                    continue;
                }

                var clusterDef = activeClusters[c];
                int chosen = bestRoot;
                bool anchorHeld = false;
                if (cloudAnchor.TryGetValue(clusterDef, out var anchorDef) && anchorDef != null)
                {
                    for (int a = from; a < to; a++)
                    {
                        int i = blobMember[a];
                        if (nodes[i].def != anchorDef) continue;
                        int root = BlobFind(i);
                        int size = blobRootMap[root];
                        if (size >= floor && size >= bestSize * BlobSwitchRatio)
                        {
                            chosen = root;
                            anchorHeld = true;
                        }
                        break;
                    }
                }

                int bi = blobCluster.Count;
                int start = written;
                var sum = Vector2.zero;
                int count = 0;
                ResearchProjectDef lowest = null;
                for (int a = from; a < to; a++)
                {
                    int i = blobMember[a];
                    if (BlobFind(i) != chosen) continue;
                    nodeBlobIdx[i] = bi;
                    blobNodes[written++] = i;
                    sum += nodes[i].drawPos;
                    count++;
                    var def = nodes[i].def;
                    if (def != null && (lowest == null || def.shortHash < lowest.shortHash)) lowest = def;
                }

                if (!anchorHeld && lowest != null) cloudAnchor[clusterDef] = lowest;
                for (int a = from; a < to; a++)
                {
                    int i = blobMember[a];
                    nodeInBlob[i] = BlobFind(i) == chosen;
                }

                blobCluster.Add(c);
                blobCentroid.Add(sum / count);
                blobCount.Add(count);
                blobStart.Add(start);
                blobEnd.Add(written);
            }
        }

        private void RasterizeBlob(int b)
        {
            int from = blobStart[b], to = blobEnd[b];
            Vector2 lo = nodes[blobNodes[from]].drawPos, hi = lo;
            for (int i = from + 1; i < to; i++)
            {
                Vector2 q = nodes[blobNodes[i]].drawPos;
                if (q.x < lo.x) lo.x = q.x;
                if (q.y < lo.y) lo.y = q.y;
                if (q.x > hi.x) hi.x = q.x;
                if (q.y > hi.y) hi.y = q.y;
            }
            float margin = CloudFieldRadius * 1.25f;
            lo -= new Vector2(margin, margin);
            hi += new Vector2(margin, margin);

            float raw = Mathf.Max(Mathf.Max(hi.x - lo.x, hi.y - lo.y) / CloudGridRes, CloudCellMin);
            float cell = CloudCellMin * Mathf.Ceil(raw / CloudCellMin);
            lo.x = Mathf.Floor(lo.x / cell) * cell;
            lo.y = Mathf.Floor(lo.y / cell) * cell;
            int nx = Mathf.Clamp(Mathf.FloorToInt((hi.x - lo.x) / cell) + 2, 3, CloudGridRes + 4);
            int ny = Mathf.Clamp(Mathf.FloorToInt((hi.y - lo.y) / cell) + 2, 3, CloudGridRes + 4);

            System.Array.Clear(cloudField, 0, nx * ny);

            float r = CloudFieldRadius / cell;
            float rr = r * r;
            for (int i = from; i < to; i++)
            {
                Vector2 q = nodes[blobNodes[i]].drawPos;
                float cx = (q.x - lo.x) / cell;
                float cy = (q.y - lo.y) / cell;
                int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r));
                int y1 = Mathf.Min(ny - 1, Mathf.CeilToInt(cy + r));
                for (int y = y0; y <= y1; y++)
                {
                    float dy = y - cy;
                    float t = rr - dy * dy;
                    if (t <= 0f) continue;
                    float dx = Mathf.Sqrt(t);
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - dx));
                    int x1 = Mathf.Min(nx - 1, Mathf.CeilToInt(cx + dx));
                    int row = y * nx;
                    for (int x = x0; x <= x1; x++)
                    {
                        float ddx = x - cx;
                        float w = 1f - (ddx * ddx + dy * dy) / rr;
                        if (w <= 0f) continue;
                        cloudField[row + x] += w * w;
                    }
                }
            }

            blobCellSize.Add(cell);
            BuildLoops(lo, cell, nx, ny);
            EmitRim();
            EmitFill(cell);
            MeasureBlob(b, lo, cell, nx, ny);
        }

        private static float EdgeCross(float a, float b)
        {
            float d = b - a;
            if (d > -1e-6f && d < 1e-6f) return 0.5f;
            return Mathf.Clamp01((CloudFieldLevel - a) / d);
        }

        private void AddSeg(int e0, int e1)
        {
            if (segCount >= segEndA.Length) return;
            int s = segCount++;
            segEndA[s] = e0;
            segEndB[s] = e1;
            if (edgeSegA[e0] < 0) edgeSegA[e0] = s; else edgeSegB[e0] = s;
            if (edgeSegA[e1] < 0) edgeSegA[e1] = s; else edgeSegB[e1] = s;
        }

        private void BuildLoops(Vector2 lo, float cell, int nx, int ny)
        {
            loopPts.Clear();
            loopStart.Clear();
            loopEnd.Clear();

            int edges = nx * ny * 2;
            for (int i = 0; i < edges; i++) { edgeSegA[i] = -1; edgeSegB[i] = -1; }
            segCount = 0;

            float level = CloudFieldLevel;
            for (int y = 0; y < ny - 1; y++)
            {
                int row = y * nx, next = row + nx;
                for (int x = 0; x < nx - 1; x++)
                {
                    float v00 = cloudField[row + x], v10 = cloudField[row + x + 1];
                    float v11 = cloudField[next + x + 1], v01 = cloudField[next + x];
                    int code = (v00 >= level ? 1 : 0) | (v10 >= level ? 2 : 0)
                             | (v11 >= level ? 4 : 0) | (v01 >= level ? 8 : 0);
                    if (code == 0 || code == 15) continue;

                    int top = (row + x) * 2;
                    int bottom = (next + x) * 2;
                    int left = (row + x) * 2 + 1;
                    int right = (row + x + 1) * 2 + 1;

                    float px = lo.x + x * cell, py = lo.y + y * cell;
                    edgePos[top] = new Vector2(px + EdgeCross(v00, v10) * cell, py);
                    edgePos[bottom] = new Vector2(px + EdgeCross(v01, v11) * cell, py + cell);
                    edgePos[left] = new Vector2(px, py + EdgeCross(v00, v01) * cell);
                    edgePos[right] = new Vector2(px + cell, py + EdgeCross(v10, v11) * cell);

                    switch (code)
                    {
                        case 1: case 14: AddSeg(left, top); break;
                        case 2: case 13: AddSeg(top, right); break;
                        case 3: case 12: AddSeg(left, right); break;
                        case 4: case 11: AddSeg(right, bottom); break;
                        case 6: case 9: AddSeg(top, bottom); break;
                        case 7: case 8: AddSeg(left, bottom); break;
                        case 5: AddSeg(left, bottom); AddSeg(top, right); break;
                        case 10: AddSeg(left, top); AddSeg(right, bottom); break;
                    }
                }
            }

            for (int s = 0; s < segCount; s++) segUsed[s] = false;
            for (int s = 0; s < segCount; s++)
            {
                if (segUsed[s]) continue;
                chainBuf.Clear();
                int cur = s, entry = segEndA[s];
                while (true)
                {
                    segUsed[cur] = true;
                    int exit = segEndA[cur] == entry ? segEndB[cur] : segEndA[cur];
                    chainBuf.Add(edgePos[exit]);
                    int step = edgeSegA[exit] == cur ? edgeSegB[exit] : edgeSegA[exit];
                    if (step < 0 || segUsed[step]) break;
                    cur = step;
                    entry = exit;
                }
                if (chainBuf.Count < 3) continue;

                SmoothChain(cell);
                loopStart.Add(loopPts.Count);
                loopPts.AddRange(workA);
                loopEnd.Add(loopPts.Count);
            }
        }

        private void SmoothChain(float cell)
        {
            float tol = cell * CloudSmoothTolerance;
            workA.Clear();
            workA.Add(chainBuf[0]);
            for (int i = 1; i < chainBuf.Count - 1; i++)
            {
                Vector2 a = workA[workA.Count - 1], p = chainBuf[i], c = chainBuf[i + 1];
                Vector2 d = c - a;
                float len = d.magnitude;
                float dev = len < 0.0001f
                    ? (p - a).magnitude
                    : Mathf.Abs(d.x * (a.y - p.y) - d.y * (a.x - p.x)) / len;
                if (dev > tol) workA.Add(p);
            }
            workA.Add(chainBuf[chainBuf.Count - 1]);

            for (int pass = 0; pass < CloudSmoothPasses && workA.Count >= 3; pass++)
            {
                workB.Clear();
                int n = workA.Count;
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = workA[i], q = workA[(i + 1) % n];
                    workB.Add(p * 0.75f + q * 0.25f);
                    workB.Add(p * 0.25f + q * 0.75f);
                }
                workA.Clear();
                workA.AddRange(workB);
            }
        }

        private void EmitRim()
        {
            blobRimFrom.Add(cloudRimA.Count);
            for (int l = 0; l < loopStart.Count; l++)
            {
                int a = loopStart[l], n = loopEnd[l] - a;
                for (int i = 0; i < n; i++)
                {
                    cloudRimA.Add(loopPts[a + i]);
                    cloudRimB.Add(loopPts[a + (i + 1) % n]);
                }
            }
            blobRimTo.Add(cloudRimA.Count);
        }

        private void EmitFill(float cell)
        {
            blobFillFrom.Add(cloudFillA.Count);
            if (loopStart.Count > 0)
            {
                float ymin = float.MaxValue, ymax = float.MinValue;
                for (int i = 0; i < loopPts.Count; i++)
                {
                    float y = loopPts[i].y;
                    if (y < ymin) ymin = y;
                    if (y > ymax) ymax = y;
                }

                for (float wy = Mathf.Floor(ymin / cell) * cell + cell * 0.5f; wy <= ymax; wy += cell)
                {
                    fillX.Clear();
                    for (int l = 0; l < loopStart.Count; l++)
                    {
                        int a = loopStart[l], n = loopEnd[l] - a;
                        for (int i = 0; i < n; i++)
                        {
                            Vector2 p = loopPts[a + i], q = loopPts[a + (i + 1) % n];
                            if ((p.y <= wy && q.y > wy) || (q.y <= wy && p.y > wy))
                                fillX.Add(p.x + (wy - p.y) / (q.y - p.y) * (q.x - p.x));
                        }
                    }
                    if (fillX.Count < 2) continue;
                    fillX.Sort();
                    for (int i = 0; i + 1 < fillX.Count; i += 2)
                    {
                        cloudFillA.Add(new Vector2(fillX[i], wy));
                        cloudFillB.Add(new Vector2(fillX[i + 1], wy));
                    }
                }
            }
            blobFillTo.Add(cloudFillA.Count);
        }

        private void MeasureBlob(int b, Vector2 lo, float cell, int nx, int ny)
        {
            Vector2 center = blobCentroid[b];

            if (loopPts.Count == 0)
            {
                blobBoundsMin.Add(center);
                blobBoundsMax.Add(center);
                blobDrawRadius.Add(0f);
                blobLabelTop.Add(0f);
                return;
            }

            var bmin = loopPts[0];
            var bmax = loopPts[0];
            for (int i = 1; i < loopPts.Count; i++)
            {
                Vector2 q = loopPts[i];
                if (q.x < bmin.x) bmin.x = q.x;
                if (q.y < bmin.y) bmin.y = q.y;
                if (q.x > bmax.x) bmax.x = q.x;
                if (q.y > bmax.y) bmax.y = q.y;
            }

            float top = center.y;
            for (int l = 0; l < loopStart.Count; l++)
            {
                int a = loopStart[l], n = loopEnd[l] - a;
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = loopPts[a + i], q = loopPts[a + (i + 1) % n];
                    if ((p.x <= center.x && q.x > center.x) || (q.x <= center.x && p.x > center.x))
                    {
                        float y = p.y + (center.x - p.x) / (q.x - p.x) * (q.y - p.y);
                        if (y < top) top = y;
                    }
                }
            }

            blobBoundsMin.Add(bmin);
            blobBoundsMax.Add(bmax);
            blobDrawRadius.Add(Mathf.Max((bmax - center).magnitude, (center - bmin).magnitude));
            blobLabelTop.Add(Mathf.Max(0f, center.y - top));
        }

        private void RebuildCloudGeometry()
        {
            int nodeCount = Mathf.Min(nodes.Count, nodeClusterIdx.Length);
            BuildBlobs(nodeCount);

            cloudFillA.Clear();
            cloudFillB.Clear();
            cloudRimA.Clear();
            cloudRimB.Clear();
            blobCellSize.Clear();
            blobFillFrom.Clear();
            blobFillTo.Clear();
            blobRimFrom.Clear();
            blobRimTo.Clear();
            blobBoundsMin.Clear();
            blobBoundsMax.Clear();
            blobDrawRadius.Clear();
            blobLabelTop.Clear();

            for (int b = 0; b < blobCluster.Count; b++) RasterizeBlob(b);

            cloudGeometryDirty = false;
            cloudLastBuild = Time.realtimeSinceStartup;
        }

        private void DrawGroupClouds(Vector2 camOffset, float zoomLevel, Vector2 graphPivot, Rect graphRect)
        {
            if (!GroupCloudsActive) return;

            float now = Time.realtimeSinceStartup;
            bool moving = physicsTemperature > 0.5f || (selectedNode != null && selectedNode.isDragging);
            if (cloudGeometryDirty
                || (moving && now - cloudLastBuild > CloudRebuildInterval)
                || now - cloudLastBuild > 0.5f)
                RebuildCloudGeometry();

            int blobs = blobCluster.Count;
            if (blobs == 0) return;

            var bounds = new Rect(-600f, -600f, graphRect.width + 1200f, graphRect.height + 1200f);
            float rimThickness = Mathf.Max(1.4f, 2.4f * Mathf.Sqrt(zoomLevel));

            for (int b = 0; b < blobs; b++)
            {
                if (blobDrawRadius[b] <= 0f) continue;

                Vector2 lo = (blobBoundsMin[b] + camOffset) * zoomLevel + graphPivot;
                Vector2 hi = (blobBoundsMax[b] + camOffset) * zoomLevel + graphPivot;
                if (!bounds.Overlaps(new Rect(lo.x, lo.y, hi.x - lo.x, hi.y - lo.y))) continue;

                var baseColor = activeClusters[blobCluster[b]].color;
                var fill = baseColor;
                fill.a *= CloudFillAlpha;
                float rowThickness = blobCellSize[b] * zoomLevel + 1f;

                int fa = blobFillFrom[b], fb = blobFillTo[b];
                for (int i = fa; i < fb; i++)
                    Widgets.DrawLine(
                        (cloudFillA[i] + camOffset) * zoomLevel + graphPivot,
                        (cloudFillB[i] + camOffset) * zoomLevel + graphPivot,
                        fill, rowThickness);

                var rim = Color.Lerp(baseColor, Color.white, 0.3f);
                rim.a *= CloudRimAlpha;

                int ra = blobRimFrom[b], rb = blobRimTo[b];
                for (int i = ra; i < rb; i++)
                    Widgets.DrawLine(
                        (cloudRimA[i] + camOffset) * zoomLevel + graphPivot,
                        (cloudRimB[i] + camOffset) * zoomLevel + graphPivot,
                        rim, rimThickness);
            }
            GUI.color = Color.white;

            float labelAlpha = Mathf.InverseLerp(CloudLabelFadeOut, CloudLabelFadeIn, zoomLevel);
            if (labelAlpha <= 0.01f) return;

            DrawCloudLabels(camOffset, zoomLevel, graphPivot, graphRect, labelAlpha);
        }

        private void DrawCloudLabels(Vector2 camOffset, float zoomLevel, Vector2 graphPivot, Rect graphRect, float labelAlpha)
        {
            var prevFont = Text.Font;
            var prevAnchor = Text.Anchor;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;

            var style = Text.CurFontStyle;
            int baseFontSize = style.fontSize;

            try
            {
                cloudLabels.Clear();
                int blobs = blobCluster.Count;
                for (int b = 0; b < blobs; b++)
                {
                    if (blobDrawRadius[b] * zoomLevel < 42f) continue;

                    int c = blobCluster[b];
                    int fontSize = Mathf.Clamp(Mathf.RoundToInt(6f + Mathf.Sqrt(blobDrawRadius[b]) * 0.22f), 11, 22);
                    style.fontSize = fontSize;

                    var text = activeClusters[c].LabelCap.ToString();
                    var size = Text.CalcSize(text);
                    float halfY = size.y * 0.5f + 3f;

                    float up = blobLabelTop[b] * zoomLevel;
                    Vector2 center = (blobCentroid[b] + camOffset) * zoomLevel + graphPivot;
                    float anchorY = center.y - up * CloudLabelHeight;
                    float minY = center.y - up + halfY + CloudLabelRimInset;
                    float maxY = center.y;
                    if (minY > maxY) minY = maxY;

                    cloudLabels.Add(new CloudLabel
                    {
                        cluster = c,
                        pos = new Vector2(center.x, Mathf.Clamp(anchorY, minY, maxY)),
                        half = new Vector2(size.x * 0.5f + 6f, halfY),
                        fontSize = fontSize,
                        minY = minY,
                        maxY = maxY
                    });
                }

                for (int iter = 0; iter < 16 && cloudLabels.Count > 1; iter++)
                {
                    bool moved = false;
                    for (int i = 0; i < cloudLabels.Count; i++)
                    {
                        for (int j = i + 1; j < cloudLabels.Count; j++)
                        {
                            var a = cloudLabels[i];
                            var b = cloudLabels[j];
                            float dy = b.pos.y - a.pos.y;
                            float ox = (a.half.x + b.half.x) - Mathf.Abs(b.pos.x - a.pos.x);
                            float oy = (a.half.y + b.half.y) - Mathf.Abs(dy);
                            if (ox <= 0f || oy <= 0f) continue;

                            float shift = (oy + 1f) * 0.5f;
                            float dir = dy >= 0f ? 1f : -1f;
                            a.pos.y -= dir * shift;
                            b.pos.y += dir * shift;
                            cloudLabels[i] = a;
                            cloudLabels[j] = b;
                            moved = true;
                        }
                    }
                    for (int i = 0; i < cloudLabels.Count; i++)
                    {
                        var e = cloudLabels[i];
                        e.pos.y = Mathf.Clamp(e.pos.y, e.minY, e.maxY);
                        cloudLabels[i] = e;
                    }
                    if (!moved) break;
                }

                var clip = new Rect(-200f, -200f, graphRect.width + 400f, graphRect.height + 400f);
                for (int i = 0; i < cloudLabels.Count; i++)
                {
                    var entry = cloudLabels[i];
                    if (!clip.Contains(entry.pos)) continue;

                    style.fontSize = entry.fontSize;
                    var cluster = activeClusters[entry.cluster];
                    var label = cluster.LabelCap.ToString();
                    var rect = new Rect(entry.pos.x - entry.half.x, entry.pos.y - entry.half.y,
                        entry.half.x * 2f, entry.half.y * 2f);

                    GUI.color = new Color(0f, 0f, 0f, labelAlpha * 0.75f);
                    Widgets.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), label);

                    var labelColor = Color.Lerp(cluster.color, Color.white, 0.5f);
                    labelColor.a = labelAlpha;
                    GUI.color = labelColor;
                    Widgets.Label(rect, label);
                }
            }
            finally
            {
                style.fontSize = baseFontSize;
                GUI.color = Color.white;
                Text.Font = prevFont;
                Text.Anchor = prevAnchor;
            }
        }
    }
}
