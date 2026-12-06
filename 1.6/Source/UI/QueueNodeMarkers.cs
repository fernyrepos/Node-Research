using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace BetterResearchMenu
{
    public partial class MainTabWindow_BetterResearch
    {
        private const float QueueGlowScale = 1.20f;
        private const float QueueBadgeOffset = 0.74f;

        private static Color ColorQueueNodeGlow = new Color(1f, 0.80f, 0.36f, 0.16f);
        private static Color ColorQueueNodeGlowInner = new Color(1f, 0.84f, 0.42f, 0.10f);
        private static Color ColorQueueBadgeBack = new Color(0.07f, 0.07f, 0.09f, 0.92f);
        private static Color ColorQueueBadgeText = new Color(1f, 0.86f, 0.45f);

        private static GUIStyle queueNodeBadgeStyle;

        private static GUIStyle QueueNodeBadgeStyle => queueNodeBadgeStyle ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            wordWrap = false
        };

        private static GUIStyle SizedQueueBadgeStyle(float size)
        {
            var style = QueueNodeBadgeStyle;
            style.fontSize = Mathf.RoundToInt(Mathf.Clamp(size * 0.62f, 8f, 15f));
            return style;
        }

        private static float QueueBadgeWidth(string text, float size) =>
            Mathf.Max(size, SizedQueueBadgeStyle(size).CalcSize(new GUIContent(text)).x + size * 0.5f);

        private void DrawQueueBadge(Vector2 center, float size, string text, Color textColor)
        {
            var style = SizedQueueBadgeStyle(size);
            float width = QueueBadgeWidth(text, size);
            var rect = new Rect(center.x - width / 2f, center.y - size / 2f, width, size);

            GUI.color = new Color(textColor.r, textColor.g, textColor.b, 0.55f);
            GUI.DrawTexture(rect, TexBubble);
            GUI.color = ColorQueueBadgeBack;
            GUI.DrawTexture(rect.ContractedBy(Mathf.Max(1f, size * 0.09f)), TexBubble);
            GUI.color = Color.white;

            var prev = style.normal.textColor;
            style.normal.textColor = textColor;
            GUI.Label(rect, text, style);
            style.normal.textColor = prev;
        }

        private readonly Dictionary<string, int> queuePositions = new Dictionary<string, int>();

        private int RebuildQueuePositions()
        {
            queuePositions.Clear();
            var names = ResearchQueue.DefNames;
            for (int i = 0; i < names.Count; i++) queuePositions[names[i]] = i + 2;
            return queuePositions.Count;
        }

        private int QueuePositionOf(ResearchNode node)
        {
            if (node == null || node.def == null || node.isPhantom || node.isGroupNode) return 0;
            if (node.state == NodeState.Hidden || !node.matchesSearchCache) return 0;
            return queuePositions.TryGetValue(node.def.defName, out int pos) ? pos : 0;
        }

        private void DrawQueuedNodeGlows(Vector2 camOffset, float zoomLevel, Vector2 pivot, Rect viewPort)
        {
            if (RebuildQueuePositions() == 0) return;

            foreach (var node in nodes)
            {
                if (QueuePositionOf(node) == 0) continue;
                var screenPos = (node.drawPos + camOffset) * zoomLevel + pivot;
                if (!viewPort.Contains(screenPos)) continue;

                var tex = node.DrawAsSquare ? TexSquare : TexBubble;
                float outer = NodeHaloRadius(node) * QueueGlowScale;
                GUI.color = ColorQueueNodeGlow;
                GUI.DrawTexture(new Rect(screenPos.x - outer, screenPos.y - outer, outer * 2f, outer * 2f), tex);
                float inner = outer * 0.82f;
                GUI.color = ColorQueueNodeGlowInner;
                GUI.DrawTexture(new Rect(screenPos.x - inner, screenPos.y - inner, inner * 2f, inner * 2f), tex);
                GUI.color = Color.white;
            }
        }

        private void DrawQueuedNodeBadges(Vector2 camOffset, float zoomLevel, Vector2 pivot, Rect viewPort)
        {
            if (RebuildQueuePositions() == 0) return;

            float size = Mathf.Clamp(18f * zoomLevel, 12f, 24f);

            foreach (var node in nodes)
            {
                int pos = QueuePositionOf(node);
                if (pos == 0) continue;
                var screenPos = (node.drawPos + camOffset) * zoomLevel + pivot;
                if (!viewPort.Contains(screenPos)) continue;

                float radius = NodeHaloRadius(node);
                DrawQueueBadge(new Vector2(screenPos.x + radius * QueueBadgeOffset,
                    screenPos.y - radius * QueueBadgeOffset), size, pos.ToString(), ColorQueueBadgeText);
            }
        }
    }
}
