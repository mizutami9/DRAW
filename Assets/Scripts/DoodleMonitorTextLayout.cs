using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace DrawBody.Prototype
{
    internal static class DoodleMonitorTextLayout
    {
        internal static string Prepare(TextMesh label, string logicalText, float width, float preferredSize)
        {
            string value = logicalText ?? string.Empty;
            // Descriptions have their own tall slot. Wrap words rather than
            // reducing a whole instruction to an unreadable single line.
            if (label.name == "Game Description" && !value.Contains("\n"))
            {
                float length = Measure(label, value, preferredSize).x;
                if (length > width * 1.1f)
                {
                    int lines = Mathf.Clamp(Mathf.CeilToInt(length / width), 2, 3);
                    value = Wrap(label, value, Mathf.Max(width, length / lines * 1.05f), preferredSize);
                }
            }
            value = LocalizedDisplayText.Prepare(value, label.richText);
            return value;
        }

        internal static Vector2 Measure(TextMesh label, string value, float size)
        {
            if (label.font == null || string.IsNullOrEmpty(value)) return Vector2.zero;
            int fontSize = Mathf.Max(1, label.fontSize);
            label.font.RequestCharactersInTexture(value, fontSize, label.fontStyle);
            float lineAdvance = label.font.lineHeight * (fontSize / (float)Mathf.Max(1, label.font.fontSize)) * label.lineSpacing;
            float x = 0f, y = 0f, minX = 0f, maxX = 0f, minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            foreach (char c in value)
            {
                if (c == '\r') continue;
                if (c == '\n') { x = 0f; y -= lineAdvance; continue; }
                if (!label.font.GetCharacterInfo(c, out CharacterInfo glyph, fontSize, label.fontStyle)) continue;
                if (!char.IsWhiteSpace(c))
                {
                    minX = Mathf.Min(minX, x + glyph.minX); maxX = Mathf.Max(maxX, x + glyph.maxX);
                    minY = Mathf.Min(minY, y + glyph.minY); maxY = Mathf.Max(maxY, y + glyph.maxY);
                }
                x += glyph.advance;
            }
            float reservedHeight = lineAdvance * 1.05f * Mathf.Max(1, value.Split('\n').Length);
            return float.IsPositiveInfinity(minY) ? Vector2.zero
                : new Vector2(maxX - minX, Mathf.Max(maxY - minY, reservedHeight)) * (size * .1f);
        }

        private static string Wrap(TextMesh label, string text, float width, float size)
        {
            var result = new StringBuilder();
            var line = new StringBuilder();
            TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                string element = elements.GetTextElement();
                line.Append(element);
                if (Measure(label, line.ToString(), size).x <= width || line.Length <= element.Length) continue;
                string pending = line.ToString();
                int split = pending.LastIndexOf(' ', pending.Length - element.Length - 1);
                if (split <= 0) split = pending.Length - element.Length;
                result.Append(pending.Substring(0, split).TrimEnd()).Append('\n');
                line.Clear().Append(pending.Substring(split).TrimStart());
            }
            return result.Append(line).ToString();
        }

    }
}
