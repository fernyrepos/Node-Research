using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace BetterResearchMenu
{
    public partial class MainTabWindow_BetterResearch
    {
        private const float QueueTossTime = 0.54f;
        private const float QueueTossWindUp = 0.16f;
        private const float QueueTossArc = 0.34f;
        private const float QueueTossArcMin = 70f;
        private const int QueueTossTrail = 5;
        private const float QueueTossTrailStep = 0.055f;
        private const float QueueLandRingTime = 0.40f;
        private const float QueueLandPopTime = 0.34f;
        private const float QueuedFloatTime = 1.05f;
        private const float QueuedFloatRise = 26f;

        private static readonly Color ColorTossTrail = new Color(0.78f, 0.93f, 1f);
        private static readonly Color ColorTossRing = new Color(0.85f, 0.95f, 1f);
        private static Color ColorQueuedBadge = new Color(1f, 0.86f, 0.45f);
        private static Color ColorQueuedBadgeBack = new Color(0.06f, 0.07f, 0.09f, 0.82f);

        private struct QueueToss
        {
            public ResearchProjectDef def;
            public Vector2 from;
            public Vector2 landedAt;
            public float size;
            public float start;
            public bool square;
            public bool landed;
        }

        private struct QueuedFloat
        {
            public ResearchNode node;
            public float start;
        }

        private readonly List<QueueToss> queueTosses = new List<QueueToss>();
        private readonly List<QueuedFloat> queuedFloats = new List<QueuedFloat>();
        private readonly Dictionary<ResearchProjectDef, Rect> queueSlotRects =
            new Dictionary<ResearchProjectDef, Rect>();
        private readonly Dictionary<string, float> queueLandPop = new Dictionary<string, float>();
        private Vector2 graphPivot;

        private static GUIStyle queuedBadgeStyle;

        private static GUIStyle QueuedBadgeStyle => queuedBadgeStyle ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            wordWrap = false
        };

        private float NodeDrawSize(ResearchNode node)
        {
            if (node.state == NodeState.Expanded) return GetExpandedNodeSize(node);
            float size = node.GetNodeSize(NodeSizeMinimized, NodeState.Minimized) * zoom * node.customScale;
            return node.isEmergence ? size * 1.5f : size;
        }

        private void QueueAddedEffect(ResearchProjectDef def)
        {
            if (!Juice || def == null) return;

            var node = nodes.FirstOrDefault(n => !n.isPhantom && !n.isGroupNode && n.def == def);
            if (node == null || node.state == NodeState.Hidden || !node.matchesSearchCache) return;

            float now = Time.realtimeSinceStartup;

            queuedFloats.RemoveAll(f => f.node == node);
            queuedFloats.Add(new QueuedFloat { node = node, start = now });
            if (queuedFloats.Count > 8) queuedFloats.RemoveAt(0);

            queueTosses.RemoveAll(t => t.def == def);
            queueTosses.Add(new QueueToss
            {
                def = def,
                from = (node.drawPos + cameraOffset) * zoom + graphPivot + new Vector2(graphRect.x, graphRect.y),
                size = NodeDrawSize(node),
                square = node.DrawAsSquare,
                start = now
            });
            if (queueTosses.Count > 6) queueTosses.RemoveAt(0);
        }

        private bool TossInFlight(ResearchProjectDef def)
        {
            if (queueTosses.Count == 0) return false;
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < queueTosses.Count; i++)
                if (queueTosses[i].def == def && now - queueTosses[i].start < QueueTossTime)
                    return true;
            return false;
        }

        private float QueueLandPopScale(ResearchProjectDef def)
        {
            if (queueLandPop.Count == 0 || def == null || !Juice) return 1f;
            if (!queueLandPop.TryGetValue(def.defName, out float start)) return 1f;
            float t = (Time.realtimeSinceStartup - start) / QueueLandPopTime;
            if (t < 0f) return 1f;
            if (t >= 1f)
            {
                queueLandPop.Remove(def.defName);
                return 1f;
            }
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            return Mathf.Lerp(0.30f, 1f, ease) + Mathf.Sin(t * Mathf.PI) * 0.30f * (1f - t);
        }

        private static Rect ScaledAbout(Rect rect, float scale)
        {
            if (Mathf.Abs(scale - 1f) < 0.001f) return rect;
            float w = rect.width * scale, h = rect.height * scale;
            return new Rect(rect.center.x - w / 2f, rect.center.y - h / 2f, w, h);
        }

        private bool ResolveQueueTarget(ResearchProjectDef def, out Vector2 pos)
        {
            if (queueSlotRects.TryGetValue(def, out var slot))
            {
                pos = slot.center;
                return true;
            }
            if (queueCompactRect.width > 0f)
            {
                pos = new Vector2(queueCompactRect.center.x,
                    queueCompactRect.yMax - QueuePad - QueueEntrySize * 0.5f);
                return true;
            }
            pos = Vector2.zero;
            return false;
        }

        private static Vector2 TossPoint(Vector2 from, Vector2 ctrl, Vector2 to, float t)
        {
            float inv = 1f - t;
            return inv * inv * from + 2f * inv * t * ctrl + t * t * to;
        }

        private void DrawQueueTosses()
        {
            if (queueTosses.Count == 0) return;

            float now = Time.realtimeSinceStartup;
            var activeProjects = GetActiveProjectsCached(CurTab);

            for (int i = queueTosses.Count - 1; i >= 0; i--)
            {
                var toss = queueTosses[i];
                float age = now - toss.start;
                if (age > QueueTossTime + QueueLandRingTime)
                {
                    queueTosses.RemoveAt(i);
                    continue;
                }
                if (!ResolveQueueTarget(toss.def, out Vector2 target))
                {
                    queueTosses.RemoveAt(i);
                    continue;
                }

                if (age >= QueueTossTime)
                {
                    if (!toss.landed)
                    {
                        toss.landed = true;
                        toss.landedAt = target;
                        queueTosses[i] = toss;
                        queueLandPop[toss.def.defName] = now;
                    }

                    float rt = (age - QueueTossTime) / QueueLandRingTime;
                    float radius = Mathf.Lerp(QueueEntrySize * 0.30f, QueueEntrySize * 0.95f,
                        1f - Mathf.Pow(1f - rt, 2f));
                    var ring = ColorTossRing;
                    ring.a = 0.34f * (1f - rt) * (1f - rt);
                    GUI.color = ring;
                    GUI.DrawTexture(new Rect(toss.landedAt.x - radius, toss.landedAt.y - radius,
                        radius * 2f, radius * 2f), TexBubble);
                    GUI.color = Color.white;
                    continue;
                }

                var ctrl = (toss.from + target) * 0.5f;
                ctrl.y -= Mathf.Max(QueueTossArcMin, (target - toss.from).magnitude * QueueTossArc);

                float t = age / QueueTossTime;
                var tex = toss.square ? TexSquare : TexBubble;

                if (t < QueueTossWindUp)
                {
                    float w = t / QueueTossWindUp;
                    float punch = 1f + 0.26f * Mathf.Sin(w * Mathf.PI);
                    var dir = (toss.from - target).normalized;
                    var pos = toss.from + dir * (9f * Mathf.Sin(w * Mathf.PI));
                    float size = toss.size * punch;
                    DrawBubble(new Rect(pos.x - size / 2f, pos.y - size / 2f, size, size),
                        toss.def, size * 0.18f, activeProjects, square: toss.square);
                    continue;
                }

                float u = (t - QueueTossWindUp) / (1f - QueueTossWindUp);
                float ue = 1f - Mathf.Pow(1f - u, 2f);

                for (int k = QueueTossTrail; k >= 1; k--)
                {
                    float tu = ue - k * QueueTossTrailStep;
                    if (tu <= 0f) continue;
                    var tp = TossPoint(toss.from, ctrl, target, tu);
                    float ts = Mathf.Lerp(toss.size, QueueEntrySize, tu) * (1f - k * 0.07f);
                    var trail = ColorTossTrail;
                    trail.a = 0.34f * (1f - (float)k / (QueueTossTrail + 1)) * (1f - ue * 0.55f);
                    GUI.color = trail;
                    GUI.DrawTexture(new Rect(tp.x - ts / 2f, tp.y - ts / 2f, ts, ts), tex);
                    GUI.color = Color.white;
                }

                var head = TossPoint(toss.from, ctrl, target, ue);
                float hs = Mathf.Lerp(toss.size * 1.26f, QueueEntrySize, ue);
                DrawBubble(new Rect(head.x - hs / 2f, head.y - hs / 2f, hs, hs),
                    toss.def, hs * 0.18f, activeProjects, square: toss.square);
            }
        }

        private void DrawQueuedFloaters(Vector2 camOffset, float zoomLevel, Vector2 pivot)
        {
            if (queuedFloats.Count == 0) return;

            float now = Time.realtimeSinceStartup;
            string text = "BRM_QueuedFloat".Translate();
            var style = QueuedBadgeStyle;
            style.fontSize = Mathf.RoundToInt(Mathf.Clamp(11f * zoomLevel, 8f, 15f));

            for (int i = queuedFloats.Count - 1; i >= 0; i--)
            {
                var floater = queuedFloats[i];
                float age = now - floater.start;
                if (floater.node == null || age > QueuedFloatTime)
                {
                    queuedFloats.RemoveAt(i);
                    continue;
                }
                if (floater.node.state == NodeState.Hidden || !floater.node.matchesSearchCache) continue;

                float t = age / QueuedFloatTime;
                float alpha = Mathf.Clamp01(age / 0.07f) * (1f - Mathf.Clamp01((t - 0.55f) / 0.45f));
                if (alpha <= 0.01f) continue;

                var anchor = (floater.node.drawPos + camOffset) * zoomLevel + pivot;
                float rise = QueuedFloatRise * (1f - Mathf.Pow(1f - t, 2f));
                float cy = anchor.y - NodeHaloRadius(floater.node) - 7f - rise;

                var size = style.CalcSize(new GUIContent(text));
                var pill = new Rect(anchor.x - size.x / 2f - 5f, cy - size.y / 2f - 1f,
                    size.x + 10f, size.y + 2f);

                var back = ColorQueuedBadgeBack;
                back.a *= alpha;
                Widgets.DrawBoxSolid(pill, back);

                var line = ColorQueuedBadge;
                line.a = 0.35f * alpha;
                Widgets.DrawBoxSolid(new Rect(pill.x, pill.yMax - 1f, pill.width, 1f), line);

                var prev = style.normal.textColor;
                style.normal.textColor = new Color(ColorQueuedBadge.r, ColorQueuedBadge.g, ColorQueuedBadge.b, alpha);
                GUI.Label(pill, text, style);
                style.normal.textColor = prev;
            }
        }
    }
}
