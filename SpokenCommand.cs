using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MarketAtEase.Desktop
{
    internal static class SpokenCommand
    {
        private static readonly Dictionary<string, string> Numbers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            {"een","1"},{"één","1"},{"one","1"},{"twee","2"},{"two","2"},{"drie","3"},{"three","3"},{"vier","4"},{"four","4"},{"vijf","5"},{"five","5"},{"zes","6"},{"six","6"},{"zeven","7"},{"seven","7"},{"acht","8"},{"eight","8"},{"negen","9"},{"nine","9"},{"tien","10"},{"ten","10"}
        };
        public static bool IsDuplicateRequest(string text)
        {
            return Regex.IsMatch(text.Trim().TrimEnd('.','!','?'), @"^(?:(?:ruim|rijm) (?:dubbele bestanden|duplicaten) op|zoek (?:dubbele bestanden|duplicaten)|dubbele bestanden(?: op(?:ruimen)?| opruimen| zoeken)?|find duplicate files|clean up duplicate files|remove duplicate files)$", RegexOptions.IgnoreCase);
        }
        public static string RemoveRepeatedSentence(string transcript)
        {
            if (!System.Linq.Enumerable.Any(transcript, Char.IsLetterOrDigit)) return String.Empty;
            return Regex.Replace(transcript, @"^(.+?[.!?])(?:\s+\1)+$", "$1", RegexOptions.IgnoreCase | RegexOptions.Singleline).Trim();
        }
        public static string Normalize(string transcript)
        {
            string text = Regex.Replace(transcript.Trim(), @"\s+", " ");
            text = Regex.Replace(text, @"^(?:wil je|kun je|can you|could you|please)\s+", "", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\s+(?:alsjeblieft|please)[.!?]*$", "", RegexOptions.IgnoreCase);
            if (Regex.IsMatch(text, @"^(?:typ|type|schrijf)\s+", RegexOptions.IgnoreCase)) return text;
            text=text.TrimEnd('.','!','?').Trim();
            text=Regex.Replace(text,@"^click\s+(?:on\s+)?(?:the\s+)?", "click ",RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"^klik\s+op\s+(?:de|het)\s+", "klik op ",RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"^druk\s+op\s+de\s+", "druk op ",RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"^press\s+the\s+", "press ",RegexOptions.IgnoreCase);
            if (Regex.IsMatch(text,@"^(?:scroll|scrol)\b",RegexOptions.IgnoreCase)) {
                text=Regex.Replace(text,@"\b\p{L}+\b",m=>Numbers.ContainsKey(m.Value)?Numbers[m.Value]:m.Value,RegexOptions.IgnoreCase);
                text=Regex.Replace(text,@"^(scroll|scrol)\s+(\d+)\s*(?:stappen|regels|keer|steps|lines|times)?\s+(omlaag|omhoog|down|up)$","$1 $3 $2",RegexOptions.IgnoreCase);
                text=Regex.Replace(text,@"\s+(?:steps|lines|times)$","",RegexOptions.IgnoreCase);
            }
            return text;
        }
    }
}

