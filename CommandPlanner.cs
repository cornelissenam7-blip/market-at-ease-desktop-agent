using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MarketAtEase.Desktop
{
    internal enum ActionKind { Inspect, Click, Type, Scroll, Key, Navigate, Wait }

    internal sealed class DesktopAction
    {
        public ActionKind Kind;
        public string Text;
        public int Amount;
        public DesktopAction(ActionKind kind, string text = "", int amount = 0)
        { Kind = kind; Text = text; Amount = amount; }
        public override string ToString() { return Kind + (Text.Length == 0 ? "" : " " + Text) + (Amount == 0 ? "" : " " + Amount); }
    }

    internal static class CommandPlanner
    {
        public static List<DesktopAction> Parse(string request)
        {
            var result = new List<DesktopAction>();
            foreach (string raw in request.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                result.Add(ParseLine(line));
                if (result.Count > 10) throw new ArgumentException("Maximaal tien stappen per opdracht.");
            }
            if (result.Count == 0) throw new ArgumentException("Geef eerst een opdracht.");
            return result;
        }

        private static DesktopAction ParseLine(string line)
        {
            Match match;
            if (Regex.IsMatch(line, @"^(bekijk|lees|toon)( het scherm| de knoppen| de pagina)?$|^inspect$", RegexOptions.IgnoreCase))
                return new DesktopAction(ActionKind.Inspect);
            if ((match = Regex.Match(line, @"^(?:klik(?: op)?|click)\s+(.+)$", RegexOptions.IgnoreCase)).Success)
                return new DesktopAction(ActionKind.Click, Unquote(match.Groups[1].Value));
            if ((match = Regex.Match(line, @"^(?:typ|type|schrijf)\s+(.+)$", RegexOptions.IgnoreCase)).Success)
                return new DesktopAction(ActionKind.Type, Unquote(match.Groups[1].Value));
            if ((match = Regex.Match(line, @"^(?:open|ga naar|navigate)\s+(https?://\S+)$", RegexOptions.IgnoreCase)).Success)
            {
                Uri url;
                if (!Uri.TryCreate(match.Groups[1].Value, UriKind.Absolute, out url) || !string.IsNullOrEmpty(url.UserInfo))
                    throw new ArgumentException("Ongeldig webadres.");
                return new DesktopAction(ActionKind.Navigate, url.AbsoluteUri);
            }
            if ((match = Regex.Match(line, @"^(?:scroll|scrol)\s+(omlaag|omhoog|down|up)(?:\s+(\d+)(?:\s*(?:stappen|regels|keer))?)?$", RegexOptions.IgnoreCase)).Success)
            {
                int steps = 3;
                if (match.Groups[2].Success && !Int32.TryParse(match.Groups[2].Value, out steps)) throw new ArgumentException("Ongeldige scrollafstand.");
                steps = Math.Max(1, Math.Min(10, steps));
                bool down = Regex.IsMatch(match.Groups[1].Value, "omlaag|down", RegexOptions.IgnoreCase);
                return new DesktopAction(ActionKind.Scroll, down ? "omlaag" : "omhoog", steps);
            }
            if ((match = Regex.Match(line, @"^(?:druk(?: op)?|press)\s+(enter|return|tab|escape|esc|backspace|home|end|pageup|pagedown|up|down|left|right)$", RegexOptions.IgnoreCase)).Success)
                return new DesktopAction(ActionKind.Key, match.Groups[1].Value.ToLowerInvariant());
            if ((match = Regex.Match(line, @"^(?:wacht|wait)\s+(\d+)(?:\s*seconden?)?$", RegexOptions.IgnoreCase)).Success)
            {
                int seconds;
                if (!Int32.TryParse(match.Groups[1].Value, out seconds) || seconds > 10) throw new ArgumentException("Wacht maximaal tien seconden.");
                return new DesktopAction(ActionKind.Wait, amount: seconds);
            }
            throw new ArgumentException("Onbekende opdracht: " + line + "\nGebruik een voorbeeld of vraag een AI-voorstel.");
        }

        private static string Unquote(string value)
        {
            value = value.Trim();
            if (value.StartsWith("\"") && value.EndsWith("\"") && value.Length >= 2) value = value.Substring(1, value.Length - 2);
            if (value.Length == 0 || value.Length > 2000) throw new ArgumentException("Tekst moet 1 tot 2000 tekens bevatten.");
            return value;
        }
    }
}
