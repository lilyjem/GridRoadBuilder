using UnityEngine;

namespace GridRoadBuilder.UI
{
    /// <summary>
    /// Generates a crisp 40x40 procedural grid icon for the UnifiedUI toolbar button.
    /// </summary>
    public static class IconGenerator
    {
        public static Texture2D CreateGridIcon()
        {
            const int size = 40;
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.name = "GridRoadBuilderIcon";

            Color32 transparent = new Color32(0, 0, 0, 0);
            Color32 gridLine = new Color32(235, 245, 255, 255);
            Color32 accentDot = new Color32(72, 220, 255, 255);

            Color32[] pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = transparent;
            }

            int[] lines = { 7, 15, 24, 32 };
            for (int y = 7; y <= 32; y++)
            {
                for (int x = 7; x <= 32; x++)
                {
                    bool onHoriz = IsNearLine(y, lines, 1);
                    bool onVert = IsNearLine(x, lines, 1);
                    if (onHoriz || onVert)
                    {
                        pixels[y * size + x] = gridLine;
                    }
                }
            }

            // Accent intersection dots at the 3 drawing corners (A, B, C)
            DrawDot(pixels, size, 7, 7, 2, accentDot);
            DrawDot(pixels, size, 32, 7, 2, accentDot);
            DrawDot(pixels, size, 32, 32, 2, accentDot);

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        private static bool IsNearLine(int coord, int[] lines, int halfThickness)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                int diff = coord - lines[i];
                if (diff >= -halfThickness && diff <= halfThickness)
                {
                    return true;
                }
            }

            return false;
        }

        private static void DrawDot(Color32[] pixels, int texSize, int cx, int cy, int radius, Color32 color)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (dx * dx + dy * dy > radius * radius)
                    {
                        continue;
                    }

                    int x = cx + dx;
                    int y = cy + dy;
                    if (x >= 0 && x < texSize && y >= 0 && y < texSize)
                    {
                        pixels[y * texSize + x] = color;
                    }
                }
            }
        }
    }
}
