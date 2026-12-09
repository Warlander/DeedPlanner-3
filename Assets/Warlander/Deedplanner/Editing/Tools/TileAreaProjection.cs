using System.Collections.Generic;
using UnityEngine;
using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Editing
{
    internal static class TileAreaProjection
    {
        public static void WriteSegments(Map map, Camera camera, Rect viewport, int level, Vector2Int min,
            Vector2Int max, List<Vector2> segments)
        {
            segments.Clear();
            for (int x = min.x; x < max.x; x++) AddEdge(x, min.y, x + 1, min.y);
            for (int y = min.y; y < max.y; y++) AddEdge(max.x, y, max.x, y + 1);
            for (int x = max.x; x > min.x; x--) AddEdge(x, max.y, x - 1, max.y);
            for (int y = max.y; y > min.y; y--) AddEdge(min.x, y, min.x, y - 1);

            void AddEdge(int x1, int y1, int x2, int y2)
            {
                Vector3 start = new Vector3(x1 * 4f, map.GetInterpolatedHeightForLevel(x1 * 4f, y1 * 4f, level), y1 * 4f);
                Vector3 end = new Vector3(x2 * 4f, map.GetInterpolatedHeightForLevel(x2 * 4f, y2 * 4f, level), y2 * 4f);
                Vector3 a = camera.WorldToViewportPoint(start);
                Vector3 b = camera.WorldToViewportPoint(end);
                float near = camera.nearClipPlane;
                if (a.z < near && b.z < near) return;
                if (a.z < near) a = camera.WorldToViewportPoint(Vector3.Lerp(start, end, (near - a.z) / (b.z - a.z)));
                if (b.z < near) b = camera.WorldToViewportPoint(Vector3.Lerp(start, end, (near - a.z) / (b.z - a.z)));
                segments.Add(viewport.min + Vector2.Scale(new Vector2(a.x, a.y), viewport.size));
                segments.Add(viewport.min + Vector2.Scale(new Vector2(b.x, b.y), viewport.size));
            }
        }
    }
}
