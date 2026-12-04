using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    internal static class LocalizedDisplayText
    {
        private static readonly Regex NumericRuns = new Regex(@"\d+(?:\s*[/.:\-]\s*\d+)+");
        private static readonly Regex RichTextParts = new Regex(@"(<[^>]+>)");
        private static TextGenerator layout;

        internal static string PrepareUi(Text label, string logicalText)
        {
            if (string.IsNullOrEmpty(logicalText) || !ContainsArabic(logicalText)) return logicalText;
            string value = logicalText;
            // Wrap logical text with Unity's own layout before reversing each
            // line. Reversing a whole paragraph first reverses its line order.
            if (label.horizontalOverflow == HorizontalWrapMode.Wrap && label.font != null
                && label.rectTransform.rect.width > 0f && (!label.supportRichText || value.IndexOf('<') < 0))
            {
                layout ??= new TextGenerator();
                if (layout.Populate(value, label.GetGenerationSettings(label.rectTransform.rect.size)))
                {
                    var result = new StringBuilder(value);
                    for (int i = layout.lines.Count - 1; i > 0; i--)
                    {
                        int start = layout.lines[i].startCharIdx;
                        if (start > 0 && start < value.Length && value[start - 1] != '\n') result.Insert(start, '\n');
                    }
                    value = result.ToString();
                }
            }
            return Prepare(value, label.supportRichText);
        }

        internal static string Prepare(string logicalText, bool richText = false)
        {
            if (string.IsNullOrEmpty(logicalText) || !ContainsArabic(logicalText)) return logicalText;
            if (!richText || logicalText.IndexOf('<') < 0) return Shape(logicalText);
            // Preserve Unity's formatting tags. Whole-label color/bold wrappers
            // must never be reversed into visible or malformed markup.
            var result = new StringBuilder();
            foreach (string part in RichTextParts.Split(logicalText))
                result.Append(part.StartsWith("<") && part.EndsWith(">") ? part : Shape(part));
            return result.ToString();
        }

        private static string Shape(string value)
        {
            if (!ContainsArabic(value)) return value;
            var numbers = new List<string>();
            value = NumericRuns.Replace(value, match =>
            {
                string token = "ZzMonitorNumber" + numbers.Count + "zZ";
                numbers.Add(match.Value);
                return token;
            });
            value = ArabicSupport.ArabicFixer.Fix(value, true, false);
            for (int i = 0; i < numbers.Count; i++)
                value = value.Replace("ZzMonitorNumber" + i + "zZ", numbers[i]);
            return value;
        }

        internal static bool ContainsArabic(string text)
        {
            foreach (char c in text)
                if (c >= '\u0600' && c <= '\u06ff' || c >= '\u0750' && c <= '\u077f') return true;
            return false;
        }
    }
}
