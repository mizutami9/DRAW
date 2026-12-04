using System;
using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    internal static class DoodleMonitorGlyphs
    {
        private const int Columns = 8;
        private const int PixelsPerDot = 6;
        private const int GlyphWidth = 5;
        private const int GlyphHeight = 7;
        private const int GlyphAdvance = 6;
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789:./-+!?%()[]_=,&'<>#*";
        // Each row is a five-bit mask. The seven masks start at the top of the glyph.
        private static readonly string[] Patterns =
        {
            "0E11111F111111", "1E11111E11111E", "0E11101010110E", "1E11111111111E",
            "1F10101E10101F", "1F10101E101010", "0E11101711110F", "1111111F111111",
            "0E04040404040E", "0702020212120C", "11121418141211", "1010101010101F",
            "111B1515111111", "11191513111111", "0E11111111110E", "1E11111E101010",
            "0E11111115120D", "1E11111E141211", "0F10100E01011E", "1F040404040404",
            "1111111111110E", "11111111110A04", "11111115151B11", "11110A040A1111",
            "11110A04040404", "1F01020408101F",
            "0E11131519110E", "040C040404040E", "0E11010204081F", "1E01010601011E",
            "02060A121F0202", "1F10101E01011E", "0E10101E11110E", "1F010204080808",
            "0E11110E11110E", "0E11110F01010E",
            "000C0C000C0C00", "00000000000C0C", "01010204081010", "0000001F000000",
            "0004041F040400", "04040404040004", "0E110102040004", "19190204081313",
            "02040808080402", "08040202020408", "0E08080808080E", "0E02020202020E",
            "0000000000001F", "00001F001F0000", "00000000000C08", "0C12140815120D",
            "04040800000000", "02040810080402", "08040201020408", "0A0A1F0A1F0A0A",
            "0015041F041500"
        };

        // Unity copies these buffers into the mesh before the next label is updated.
        private static readonly List<Vector3> vertices = new List<Vector3>();
        private static readonly List<Vector2> uv = new List<Vector2>();
        private static readonly List<int> triangles = new List<int>();
        private static readonly List<Color32> colors = new List<Color32>();
        private static Material material;
        private static readonly int MaterialColor = Shader.PropertyToID("_Color");

        internal static Material Material
        {
            get
            {
                if (material != null) return material;

                int glyphPixelWidth = GlyphWidth * PixelsPerDot;
                int glyphPixelHeight = GlyphHeight * PixelsPerDot;
                int width = Columns * glyphPixelWidth;
                int height = Mathf.CeilToInt((float)Alphabet.Length / Columns) * glyphPixelHeight;
                var pixels = new Color32[width * height];

                for (int glyph = 0; glyph < Alphabet.Length; glyph++)
                {
                    int glyphX = glyph % Columns * glyphPixelWidth;
                    int glyphY = glyph / Columns * glyphPixelHeight;
                    for (int row = 0; row < GlyphHeight; row++)
                    {
                        int mask = Convert.ToInt32(Patterns[glyph].Substring(row * 2, 2), 16);
                        for (int column = 0; column < GlyphWidth; column++)
                        {
                            if ((mask & (1 << (GlyphWidth - 1 - column))) == 0) continue;
                            int left = glyphX + column * PixelsPerDot;
                            int bottom = glyphY + (GlyphHeight - 1 - row) * PixelsPerDot;
                            for (int y = 0; y < PixelsPerDot; y++)
                            {
                                for (int x = 0; x < PixelsPerDot; x++)
                                {
                                    float distance = new Vector2(x - 2.5f, y - 2.5f).magnitude;
                                    byte alpha = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01((2.9f - distance) * 1.15f));
                                    pixels[(bottom + y) * width + left + x] = new Color32(255, 255, 255, alpha);
                                }
                            }
                        }
                    }
                }

                var atlas = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    name = "Monitor LED Glyph Atlas",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                atlas.SetPixels32(pixels);
                atlas.Apply(false, true);
                material = new Material(DoodleRuntimeAssets.LineMaterial)
                {
                    name = "Monitor LED Text",
                    mainTexture = atlas,
                    hideFlags = HideFlags.HideAndDontSave
                };
                return material;
            }
        }

        internal static bool Supports(char character)
        {
            return character == ' ' || character == '\n' || character == '\r'
                || character <= '\x7f' && Alphabet.IndexOf(char.ToUpperInvariant(character)) >= 0;
        }

        internal static void SetColor(MeshRenderer renderer, MaterialPropertyBlock properties, Color tint)
        {
            properties.SetColor(MaterialColor, tint);
            renderer.SetPropertyBlock(properties);
        }

        internal static void SetText(Mesh mesh, string text, TextAnchor anchor, TextAlignment alignment)
        {
            var texture = Material.mainTexture;
            float uvWidth = (float)(GlyphWidth * PixelsPerDot) / texture.width;
            float uvHeight = (float)(GlyphHeight * PixelsPerDot) / texture.height;
            float insetX = 0.5f / texture.width;
            float insetY = 0.5f / texture.height;
            string[] lines = text.Split('\n');
            int longest = 0;
            foreach (string line in lines) longest = Mathf.Max(longest, LineWidth(line));

            int horizontal = (int)anchor % 3;
            int vertical = (int)anchor / 3;
            const int lineAdvance = GlyphHeight + 3;
            float height = (lines.Length - 1) * lineAdvance + GlyphHeight;
            float top = height * vertical * 0.5f;
            float left = -longest * horizontal * 0.5f;
            vertices.Clear();
            uv.Clear();
            triangles.Clear();
            colors.Clear();

            foreach (string line in lines)
            {
                float x = left + (longest - LineWidth(line)) * (int)alignment * 0.5f;
                float bottom = top - GlyphHeight;
                foreach (char character in line)
                {
                    if (character == '\r') continue;
                    int index = Alphabet.IndexOf(char.ToUpperInvariant(character));
                    if (index >= 0)
                    {
                        int first = vertices.Count;
                        vertices.Add(new Vector3(x, bottom, 0f));
                        vertices.Add(new Vector3(x, top, 0f));
                        vertices.Add(new Vector3(x + GlyphWidth, top, 0f));
                        vertices.Add(new Vector3(x + GlyphWidth, bottom, 0f));
                        float u = index % Columns * uvWidth;
                        float v = index / Columns * uvHeight;
                        uv.Add(new Vector2(u + insetX, v + insetY));
                        uv.Add(new Vector2(u + insetX, v + uvHeight - insetY));
                        uv.Add(new Vector2(u + uvWidth - insetX, v + uvHeight - insetY));
                        uv.Add(new Vector2(u + uvWidth - insetX, v + insetY));
                        triangles.Add(first);
                        triangles.Add(first + 1);
                        triangles.Add(first + 2);
                        triangles.Add(first);
                        triangles.Add(first + 2);
                        triangles.Add(first + 3);
                        for (int corner = 0; corner < 4; corner++) colors.Add(new Color32(255, 255, 255, 255));
                    }
                    x += GlyphAdvance;
                }
                top -= lineAdvance;
            }

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
        }

        private static int LineWidth(string line)
        {
            int length = line.Length;
            if (length > 0 && line[length - 1] == '\r') length--;
            return Mathf.Max(0, length * GlyphAdvance - 1);
        }
    }
}
