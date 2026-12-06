using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SuiviDeClasse.Core.Documents
{
    public static class TemplateRenderer
    {
        private static readonly Regex PlaceholderPattern = new Regex(@"\{\{\s*(\?)?\s*([^{}]+?)\s*\}\}");
        private static readonly Regex ManualPattern = new Regex(@"\{\{\s*\?\s*([^{}]+?)\s*\}\}");

        public static string EscapeHtml(string text)
        {
            return (text ?? string.Empty)
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&#39;");
        }

        public static IReadOnlyList<string> ManualLabels(string html)
        {
            return ManualPattern.Matches(html ?? string.Empty)
                .Cast<Match>()
                .Select(match => match.Groups[1].Value.Trim())
                .Distinct()
                .ToList();
        }

        public static string Fill(string template, IDictionary<string, string> context, IDictionary<string, string> manualValues)
        {
            return PlaceholderPattern.Replace(template ?? string.Empty, match =>
            {
                string key = match.Groups[2].Value.Trim();
                if (match.Groups[1].Success)
                {
                    return EscapeHtml(ValueOrEmpty(manualValues, key));
                }
                return EscapeHtml(ContextValue(context, key));
            });
        }

        public static string NormalizeKey(string key)
        {
            var builder = new StringBuilder();
            foreach (char character in (key ?? string.Empty).ToLowerInvariant())
            {
                if (char.IsWhiteSpace(character) || character == '_' || character == '-' || character == '\'' || character == '’')
                {
                    continue;
                }
                builder.Append(character);
            }
            string decomposed = builder.ToString().Normalize(NormalizationForm.FormD);
            return new string(decomposed
                .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                .ToArray());
        }

        private static string ContextValue(IDictionary<string, string> context, string key)
        {
            if (context == null)
            {
                return string.Empty;
            }
            string wanted = NormalizeKey(key);
            foreach (KeyValuePair<string, string> entry in context)
            {
                if (NormalizeKey(entry.Key) == wanted)
                {
                    return entry.Value ?? string.Empty;
                }
            }
            return string.Empty;
        }

        private static string ValueOrEmpty(IDictionary<string, string> values, string key)
        {
            string value;
            if (values != null && values.TryGetValue(key, out value))
            {
                return value ?? string.Empty;
            }
            return string.Empty;
        }
    }
}
