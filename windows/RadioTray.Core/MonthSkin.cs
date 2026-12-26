using System;
using System.Globalization;

namespace RadioTray
{
    /// <summary>
    /// Le skin mensili della finestra In riproduzione (gli stessi colori della versione per Mac, src/RTSkin.m).
    /// Ogni colore di testo è stato scelto per un contrasto di almeno 4,5:1 con il suo sfondo (i test lo controllano).
    /// </summary>
    public sealed class MonthSkin
    {
        public int Month;           // 1…12
        public string Name;         // "Gennaio"
        public string Theme;        // "ghiaccio"
        public bool Dark;           // dicembre: fondo scuro
        public string Background, Text, Muted, Bar, Accent, AccentText, Button, ButtonText, ButtonBorder, Cover, Star;

        private static MonthSkin S(int m, string name, string theme, string bg, string text, string muted, string bar,
                                   string accent, string accentText, string button, string buttonText, string border,
                                   string cover, string star = "#B06A00", bool dark = false) =>
            new MonthSkin
            {
                Month = m, Name = name, Theme = theme, Background = bg, Text = text, Muted = muted, Bar = bar,
                Accent = accent, AccentText = accentText, Button = button, ButtonText = buttonText, ButtonBorder = border,
                Cover = cover, Star = star, Dark = dark,
            };

        public static readonly MonthSkin[] All =
        {
            S(1, "Gennaio", "ghiaccio", "#EAF2F8", "#0F2A44", "#3E5C76", "#1F4E79", "#2B6CB0", "#FFFFFF", "#FFFFFF", "#0F2A44", "#9DBBD6", "#D2E3F1"),
            S(2, "Febbraio", "rosa", "#FBEDEF", "#3A1020", "#7A3E50", "#8E2442", "#B83A5E", "#FFFFFF", "#FFFFFF", "#3A1020", "#E3AEBB", "#F4D5DC"),
            S(3, "Marzo", "germogli", "#EEF6E8", "#1C3A1C", "#48663C", "#2F6B2F", "#2E7D32", "#FFFFFF", "#FFFFFF", "#1C3A1C", "#A9CC9A", "#D6EBCB"),
            S(4, "Aprile", "glicine", "#F2EEF9", "#2A1E45", "#5E4E7A", "#5B3F8C", "#6E4FA8", "#FFFFFF", "#FFFFFF", "#2A1E45", "#C3B3E0", "#E0D6F1"),
            S(5, "Maggio", "ginestra", "#FFF8DC", "#3D3000", "#665314", "#7A5F00", "#F2C230", "#3D3000", "#FFFFFF", "#3D3000", "#E6CF7A", "#FBEBA6"),
            S(6, "Giugno", "cielo", "#E6F6FB", "#08303C", "#2F5D6B", "#0B6E8A", "#0E7A96", "#FFFFFF", "#FFFFFF", "#08303C", "#9FD3E3", "#C7EAF4"),
            S(7, "Luglio", "corallo", "#FFF1EA", "#3B160C", "#7A4232", "#A63D24", "#C24A28", "#FFFFFF", "#FFFFFF", "#3B160C", "#EDB9A3", "#FBD8C8"),
            S(8, "Agosto", "sabbia", "#FFF6E5", "#3A2400", "#6E4E1E", "#8A5200", "#E89B1A", "#3A2400", "#FFFFFF", "#3A2400", "#E8CB94", "#F7E0B5"),
            S(9, "Settembre", "uva", "#F5EEF3", "#2E1028", "#6A4562", "#6B2D5C", "#8E3B7A", "#FFFFFF", "#FFFFFF", "#2E1028", "#D3B2CA", "#E8D3E2"),
            S(10, "Ottobre", "zucca", "#FBF0E6", "#3A1A08", "#74462A", "#8C3B12", "#B4531A", "#FFFFFF", "#FFFFFF", "#3A1A08", "#E5BC9C", "#F5D9C2"),
            S(11, "Novembre", "nebbia", "#EFEDEA", "#26211C", "#5C544C", "#4A4038", "#7A5F3E", "#FFFFFF", "#FFFFFF", "#26211C", "#C9C1B6", "#DDD8D1"),
            S(12, "Dicembre", "abete", "#12261C", "#F3F1E7", "#B9C7B4", "#0B1A13", "#C8102E", "#FFFFFF", "#1C3A2B", "#F3F1E7", "#3E6650", "#1C3A2B", "#E3B23C", dark: true),
        };

        /// <summary>
        /// La skin da usare: "auto" (o vuoto) = quella del mese di <paramref name="today"/>, "classic" e "radio…" = nessuna (null),
        /// "1"…"12" = un mese fisso.
        /// </summary>
        public static MonthSkin For(string setting, DateTime today)
        {
            string s = (setting ?? "").Trim().ToLowerInvariant();
            if (s == "classic" || s.StartsWith("radio")) return null;   // radio d'epoca: vedi RadioDial
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) && m >= 1 && m <= 12) return All[m - 1];
            return All[today.Month - 1];
        }

        public static (int r, int g, int b) Rgb(string hex)
        {
            string h = hex.TrimStart('#');
            return (int.Parse(h.Substring(0, 2), NumberStyles.HexNumber), int.Parse(h.Substring(2, 2), NumberStyles.HexNumber),
                    int.Parse(h.Substring(4, 2), NumberStyles.HexNumber));
        }

        private static double Luminance(string hex)
        {
            var (r, g, b) = Rgb(hex);
            double F(int c) { double v = c / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
            return 0.2126 * F(r) + 0.7152 * F(g) + 0.0722 * F(b);
        }

        /// <summary>Rapporto di contrasto WCAG tra due colori (1…21).</summary>
        public static double Contrast(string a, string b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }
    }
}
