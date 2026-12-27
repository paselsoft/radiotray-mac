using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace RadioTray
{
    /// <summary>
    /// Aspetto "Radio d'epoca" della finestra In riproduzione: colori, nomi e stazioni sulla scala (come src/RTRadioDial.m
    /// della versione per Mac). Il disegno è in RadioTray/RadioView.cs.
    /// </summary>
    public static class RadioDial
    {
        /// <summary>"radio" (chiara o scura come Windows), "radio-light", "radio-dark"; null se l'impostazione è un'altra.</summary>
        public static string StyleFor(string setting)
        {
            string s = (setting ?? "").Trim().ToLowerInvariant();
            return s == "radio" || s == "radio-light" || s == "radio-dark" ? s : null;
        }

        private static readonly Dictionary<string, string> Light = new Dictionary<string, string>
        {
            ["wood1"] = "#B9824C", ["wood2"] = "#8A5829", ["grain"] = "#7A4A20", ["edge"] = "#5F3917", ["lip1"] = "#A06A36", ["lip2"] = "#E6BC86",
            ["gold"] = "#E7CF8E", ["cloth1"] = "#E6D3A3", ["cloth2"] = "#CDB47C", ["glass"] = "#F3E7A6", ["line"] = "#B9A95C", ["ink"] = "#17352B",
            ["soft"] = "#6A6130", ["needle"] = "#C62F1D", ["knob1"] = "#FFFAF0", ["knob2"] = "#D9CBB0", ["key"] = "#3A2A18", ["badge"] = "#FFF4D6",
        };

        private static readonly Dictionary<string, string> Dark = new Dictionary<string, string>
        {
            ["wood1"] = "#8C3A1B", ["wood2"] = "#3B1308", ["grain"] = "#260B04", ["edge"] = "#1A0903", ["lip1"] = "#6E3A16", ["lip2"] = "#C98443",
            ["gold"] = "#DDBB6E", ["cloth1"] = "#A98757", ["cloth2"] = "#6B4926", ["glass"] = "#17120D", ["line"] = "#7D6A3D", ["ink"] = "#F4E6B4",
            ["soft"] = "#C0AA72", ["needle"] = "#FF5A44", ["knob1"] = "#F6ECD8", ["knob2"] = "#B9A682", ["key"] = "#3A2A18", ["badge"] = "#E2C483",
        };

        public static IReadOnlyDictionary<string, string> Colors(bool dark) => dark ? Dark : Light;

        /// <summary>Il nome come sta sulla scala: "Radio Monte Carlo" → "Monte Carlo", "RDS 100% Grandi Successi" → "RDS 100%".</summary>
        public static string ShortName(string name)
        {
            const int max = 14;
            string s = (name ?? "").Trim();
            if (s.Length <= max) return s;
            if (s.StartsWith("radio ", StringComparison.OrdinalIgnoreCase) && s.Length > 8) s = s.Substring(6);
            if (s.Length <= max) return s;
            string result = "";
            foreach (string word in s.Split(' '))
            {
                string longer = result.Length > 0 ? result + " " + word : word;
                if (longer.Length > max) break;
                result = longer;
            }
            if (result.Length > 0) return result;
            // una parola sola troppo lunga: si tronca senza spezzare un'emoji o un accento
            int cut = 0;
            foreach (int i in StringInfo.ParseCombiningCharacters(s)) if (i <= max - 1) cut = i;
            return s.Substring(0, cut) + "…";
        }

        private static readonly Regex ShowTimes = new Regex(@"^(.*) · \d{1,2}:\d{2}–\d{1,2}:\d{2}( · mancano \d+ min)$", RegexOptions.Singleline);

        /// <summary>
        /// La riga sotto il titolo, accorciata perché si legga sempre quanto manca: "con X · 14:00–15:00 · mancano 6 min" perde prima
        /// l'orario (è già sulla seconda scala), poi la fine dei nomi. fits dice se un testo sta nella finestra.
        /// </summary>
        public static string FitLine(string text, Func<string, bool> fits)
        {
            if (string.IsNullOrEmpty(text) || fits(text)) return text ?? "";
            var m = ShowTimes.Match(text);
            if (!m.Success) return text;   // un artista: lo tronca il disegno
            string who = m.Groups[1].Value, left = m.Groups[2].Value;
            if (fits(who + left)) return who + left;
            string Cut(int length) => who.Substring(0, length).TrimEnd(' ', ',') + "…" + left;
            int lo = 0, hi = who.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (fits(Cut(mid))) lo = mid; else hi = mid - 1;
            }
            if (lo > 0 && char.IsHighSurrogate(who[lo - 1])) lo--;
            return lo > 0 ? Cut(lo) : left.Substring(3);
        }

        private static readonly Regex Quality = new Regex(@"(?: · [A-Z][A-Z0-9+\-]{1,6})?(?: ·)? \d+ kbps$");

        /// <summary>La riga della stazione: se non ci sta perde la qualità audio in fondo ("· AAC 48 kbps"), il dato meno importante.</summary>
        public static string FitStation(string text, Func<string, bool> fits) =>
            string.IsNullOrEmpty(text) || fits(text) ? text ?? "" : Quality.Replace(text, "");

        /// <summary>
        /// Di quanto scostare un nome che tocca appena la lancetta: center e half sono il centro e metà della larghezza del nome, room il
        /// posto libero dall'altra parte. 0 se non la tocca, se è proprio il suo nome o se non c'è posto (allora la lancetta passa dietro).
        /// </summary>
        public static double Nudge(double center, double half, double needle, double room)
        {
            const double gap = 5, most = 12;
            double away = center - needle, need = half + gap - Math.Abs(away);
            return need <= 0 || need > Math.Min(most, room) ? 0 : away < 0 ? -need : need;
        }

        /// <summary>Le stazioni da mostrare (al massimo visible), con quella scelta il più possibile al centro; current &lt; 0 = le prime.</summary>
        public static (int start, int length) Range(int count, int current, int visible)
        {
            if (count <= visible) return (0, count);
            if (current < 0 || current >= count) return (0, visible);
            int start = Math.Max(0, current - visible / 2);
            return (Math.Min(start, count - visible), visible);
        }
    }
}
