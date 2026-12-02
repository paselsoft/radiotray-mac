using System;
using System.Drawing;
using System.Windows.Forms;

namespace RadioTray
{
    /// <summary>Finestra "In riproduzione": copertina (o logo), brano, stazione, ★, comandi e volume.</summary>
    internal sealed class NowPlayingWindow : Form
    {
        private readonly PictureBox _picture = new PictureBox { Size = new Size(180, 180), SizeMode = PictureBoxSizeMode.Zoom, BackColor = SystemColors.ControlLight };
        private readonly Label _title = new Label { AutoSize = false, Height = 44, AutoEllipsis = true };
        private readonly Label _artist = new Label { AutoSize = false, Height = 24, AutoEllipsis = true };
        private readonly Label _station = new Label { AutoSize = false, Height = 22, AutoEllipsis = true, ForeColor = SystemColors.GrayText };
        private readonly Label _quality = new Label { AutoSize = false, Height = 20, AutoEllipsis = true, ForeColor = SystemColors.GrayText };
        private readonly Label _volumeText = new Label { AutoSize = false, Width = 44, TextAlign = ContentAlignment.MiddleLeft };
        private readonly Button _star = new Button { Width = 44, Height = 32 };
        private readonly Button _toggle = new Button { Width = 44, Height = 32 };
        private readonly Button _prev = new Button { Width = 44, Height = 32 };
        private readonly Button _next = new Button { Width = 44, Height = 32 };
        private readonly TrackBar _volume = new TrackBar { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, AutoSize = false, Height = 28, Width = 140 };

        // icone di Windows 10 (Segoe MDL2 Assets); se il font manca, simboli di Segoe UI Symbol
        private static readonly bool Mdl2 = Array.Exists(FontFamily.Families, f => f.Name == "Segoe MDL2 Assets");
        private static string Glyph(string mdl2, string symbol) => Mdl2 ? mdl2 : symbol;
        private static readonly string StarEmpty = Glyph("\uE734", "☆"), StarFull = Glyph("\uE735", "★");
        private static readonly string PlayGlyph = Glyph("\uE768", "▶"), StopGlyph = Glyph("\uE71A", "■");
        private static readonly string PrevGlyph = Glyph("\uE892", "⏮"), NextGlyph = Glyph("\uE893", "⏭");
        private readonly CheckBox _onTop = new CheckBox { Text = "Sempre in primo piano", AutoSize = true };
        private readonly ToolTip _tips = new ToolTip();
        private bool _updating;

        public event Action Favorite, Toggle, Previous, Next;
        public event Action<int> VolumeChanged;
        public event Action<bool> OnTopChanged;

        private readonly Label _volumeLabel = new Label { Text = "Volume", AutoSize = true };
        private readonly Panel _band = new Panel { Height = 5 };   // striscia del colore del mese, in alto
        private MonthSkin _skin;   // null = classica (colori di Windows)
        private Image _original;   // immagine ricevuta (la PictureBox mostra una copia ingrandita se è piccola)

        public static readonly Size DefaultClientSize = new Size(480, 256);
        /// <summary>La più piccola: titolo, i quattro pulsanti e il volume.</summary>
        public static readonly Size MinimumClientSize = new Size(260, 112);
        private Font _titleBig, _titleSmall;

        /// <summary>Dimensione e posizione cambiate dall'utente (fine del trascinamento): da salvare.</summary>
        public event Action<Rectangle> BoundsSaved;

        /// <param name="bounds">dimensione e posizione salvate l'ultima volta, oppure null</param>
        public NowPlayingWindow(bool onTop, Rectangle? bounds)
        {
            Text = "In riproduzione - RadioTray";
            Icon = Icons.App;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            ClientSize = MinimumClientSize;
            MinimumSize = Size;   // molto piccola: restano titolo, comandi e volume
            ClientSize = DefaultClientSize;
            TopMost = onTop;
            _onTop.Checked = onTop;
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
            if (bounds.HasValue && IsVisibleOnSomeScreen(bounds.Value))
            {
                Bounds = new Rectangle(bounds.Value.Location,
                                       new Size(Math.Max(MinimumSize.Width, bounds.Value.Width), Math.Max(MinimumSize.Height, bounds.Value.Height)));
            }

            _titleBig = new Font(Font.FontFamily, Font.Size + 3, FontStyle.Bold);
            _titleSmall = new Font(Font.FontFamily, Font.Size + 1, FontStyle.Bold);
            _title.Font = _titleBig;
            _artist.Font = new Font(Font.FontFamily, Font.Size + 1);
            _star.Text = StarEmpty;
            _prev.Text = PrevGlyph;
            _toggle.Text = PlayGlyph;
            _next.Text = NextGlyph;
            foreach (var b in new[] { _star, _prev, _toggle, _next })
            {
                b.Font = Mdl2 ? new Font("Segoe MDL2 Assets", 12f) : new Font("Segoe UI Symbol", 12f);
                Controls.Add(b);
            }
            _tips.SetToolTip(_star, "Aggiungi ai brani preferiti (Ctrl+Alt+F)");
            _tips.SetToolTip(_toggle, "Accendi / spegni (Ctrl+Alt+P)");
            _tips.SetToolTip(_prev, "Stazione precedente (Ctrl+Alt+←)");
            _tips.SetToolTip(_next, "Stazione successiva (Ctrl+Alt+→)");

            Controls.AddRange(new Control[] { _band, _picture, _title, _artist, _station, _quality, _volumeLabel, _volume, _volumeText, _onTop });
            _band.Visible = false;
            _star.Click += (s, e) => Favorite?.Invoke();
            _toggle.Click += (s, e) => Toggle?.Invoke();
            _prev.Click += (s, e) => Previous?.Invoke();
            _next.Click += (s, e) => Next?.Invoke();
            _volume.ValueChanged += (s, e) =>
            {
                _volumeText.Text = _volume.Value + "%";   // anche mentre si trascina
                if (!_updating) VolumeChanged?.Invoke(_volume.Value);
            };
            _onTop.CheckedChanged += (s, e) => { TopMost = _onTop.Checked; OnTopChanged?.Invoke(_onTop.Checked); };
            Resize += (s, e) => { LayoutControls(); RefreshPicture(); };
            // tasto destro sulla finestra: le opzioni che da piccola non trovano posto
            var menu = new ContextMenuStrip();
            var onTopItem = new ToolStripMenuItem("Sempre in primo piano");
            onTopItem.Click += (s, e) => _onTop.Checked = !_onTop.Checked;
            var reset = new ToolStripMenuItem("Dimensione predefinita");
            reset.Click += (s, e) =>
            {
                WindowState = FormWindowState.Normal;
                ClientSize = DefaultClientSize;
                BoundsSaved?.Invoke(Bounds);
            };
            menu.Items.Add(onTopItem);
            menu.Items.Add(reset);
            menu.Opening += (s, e) => onTopItem.Checked = _onTop.Checked;
            ContextMenuStrip = menu;
            foreach (Control control in Controls) if (control is Label || control is PictureBox) control.ContextMenuStrip = menu;
            ResizeEnd += (s, e) => { if (WindowState == FormWindowState.Normal) BoundsSaved?.Invoke(Bounds); };
            LayoutControls();
        }

        /// <summary>Almeno un pezzo della finestra (100×50) su uno degli schermi collegati adesso.</summary>
        private static bool IsVisibleOnSomeScreen(Rectangle r)
        {
            foreach (var screen in Screen.AllScreens)
            {
                var visible = Rectangle.Intersect(screen.WorkingArea, r);
                if (visible.Width >= 100 && visible.Height >= 50) return true;
            }
            return false;
        }

        /// <summary>
        /// Copertina quadrata a sinistra, alta quanto la finestra (al massimo metà della larghezza), a destra i testi
        /// in alto e i comandi in basso. Rimpicciolendo la finestra si stringono i margini e spariscono, nell'ordine,
        /// "Sempre in primo piano" (resta nel menu del tasto destro), qualità, stazione, artista e copertina.
        /// </summary>
        private void LayoutControls()
        {
            var c = ClientSize;
            if (c.Width <= 0 || c.Height <= 0) return;   // finestra ridotta a icona
            bool small = c.Height < 200;
            int m = small ? 8 : 16;
            _title.Font = small ? _titleSmall : _titleBig;

            // copertina: solo se a destra restano almeno 200 pixel per testi e comandi
            int side = Math.Min(c.Height - 2 * m, (c.Width - 3 * m) / 2);
            bool picture = side >= 64 && c.Width - side - 3 * m >= 200;
            _picture.Visible = picture;
            _band.SetBounds(0, 0, c.Width, small ? 4 : 5);
            if (picture) _picture.SetBounds(m, m, side, side);
            int x = picture ? m + side + m : m;
            int w = Math.Max(100, c.Width - x - m);

            // comandi, dal basso
            int y = c.Height - m;
            bool onTop = c.Height >= 200;
            _onTop.Visible = onTop;
            if (onTop)
            {
                y -= 22;
                _onTop.Location = new Point(x, y);
                y -= 8;
            }
            y -= 28;
            bool volumeLabel = w >= 200;
            _volumeLabel.Visible = volumeLabel;
            _volumeLabel.Location = new Point(x, y + 6);
            int vx = volumeLabel ? x + 56 : x - 4;
            _volumeText.SetBounds(x + w - 40, y + 2, 40, 22);
            _volume.SetBounds(vx, y, Math.Max(60, x + w - 44 - vx), 28);
            int buttonH = small ? 28 : 32;
            y -= buttonH + (small ? 6 : 10);
            int buttonW = Math.Max(40, Math.Min(72, (w - 3 * 6) / 4));
            int bx = x;
            foreach (var b in new[] { _star, _prev, _toggle, _next })
            {
                b.SetBounds(bx, y, buttonW, buttonH);
                bx += buttonW + 6;
            }

            // testi, dall'alto: titolo (una riga almeno, di più se c'è spazio), poi artista, stazione e qualità finché c'è posto
            int bottom = y - (small ? 4 : 8);
            int titleLine = _title.Font.Height + 2;
            int space = bottom - m - titleLine;
            bool artist = space >= 22, station = space >= 22 + 20, quality = space >= 22 + 20 + 20;
            _artist.Visible = artist;
            _station.Visible = station;
            _quality.Visible = quality;
            int ty = bottom;
            if (quality) { ty -= 20; _quality.SetBounds(x, ty, w, 20); }
            if (station) { ty -= 20; _station.SetBounds(x, ty, w, 20); }
            if (artist) { ty -= 22; _artist.SetBounds(x, ty, w, 22); }
            _title.SetBounds(x, m, w, Math.Max(titleLine, ty - m));
        }

        /// <param name="active">accesa (anche mentre si collega)</param>
        /// <param name="format">qualità dello stream, per esempio "AAC (HLS) 129 kbps"</param>
        public void Show(string title, string artist, string station, string format, string state, bool playing, bool active, bool favorite, int volume)
        {
            _updating = true;
            _title.Text = string.IsNullOrEmpty(title) ? (playing ? "In riproduzione" : state) : title;
            _artist.Text = artist ?? "";
            _station.Text = station ?? "";   // lo stato (Spenta, Connessione…) è già nel titolo
            _quality.Text = playing && !string.IsNullOrEmpty(format) ? format : "";
            _star.Enabled = playing && !string.IsNullOrEmpty(title);
            _star.Text = favorite ? StarFull : StarEmpty;
            _star.ForeColor = favorite ? (_skin != null ? Hex(_skin.Star) : Color.DarkOrange) : (_skin != null ? Hex(_skin.ButtonText) : SystemColors.ControlText);
            _toggle.Text = active ? StopGlyph : PlayGlyph;
            _toggle.ForeColor = _skin != null ? Hex(_skin.AccentText) : (active ? Color.Firebrick : Color.ForestGreen);
            _tips.SetToolTip(_toggle, (active ? "Spegni" : "Accendi") + " (Ctrl+Alt+P)");
            _tips.SetToolTip(_star, favorite ? "Già nei brani preferiti" : "Aggiungi ai brani preferiti (Ctrl+Alt+F)");
            int v = Math.Max(0, Math.Min(100, volume));
            if (_volume.Value != v) _volume.Value = v;
            _volumeText.Text = v + "%";
            _updating = false;
        }

        private static Color Hex(string hex)
        {
            var (r, g, b) = MonthSkin.Rgb(hex);
            return Color.FromArgb(r, g, b);
        }

        /// <summary>Colori del mese (null = classica, i colori di Windows). Il testo resta sempre leggibile.</summary>
        public void ApplySkin(MonthSkin skin)
        {
            _skin = skin;
            bool on = skin != null;
            Color bg = on ? Hex(skin.Background) : SystemColors.Control;
            Color text = on ? Hex(skin.Text) : SystemColors.ControlText;
            Color muted = on ? Hex(skin.Muted) : SystemColors.GrayText;
            BackColor = bg;
            _band.Visible = on;
            if (on) _band.BackColor = Hex(skin.Bar);
            _picture.BackColor = on ? Hex(skin.Cover) : SystemColors.ControlLight;
            foreach (var l in new[] { _title, _artist, _volumeLabel, _volumeText }) { l.ForeColor = text; l.BackColor = bg; }
            foreach (var l in new[] { _station, _quality }) { l.ForeColor = muted; l.BackColor = bg; }
            _onTop.ForeColor = text;
            _onTop.BackColor = bg;
            _volume.BackColor = bg;
            foreach (var b in new[] { _star, _prev, _toggle, _next })
            {
                if (!on)
                {
                    b.FlatStyle = FlatStyle.Standard;
                    b.UseVisualStyleBackColor = true;
                    b.ForeColor = SystemColors.ControlText;
                    continue;
                }
                bool main = b == _toggle;
                b.FlatStyle = FlatStyle.Flat;
                b.BackColor = Hex(main ? skin.Accent : skin.Button);
                b.ForeColor = Hex(main ? skin.AccentText : skin.ButtonText);
                b.FlatAppearance.BorderColor = Hex(main ? skin.Accent : skin.ButtonBorder);
                b.FlatAppearance.BorderSize = 1;
            }
            Text = on ? $"In riproduzione - RadioTray · {skin.Name}" : "In riproduzione - RadioTray";
            Invalidate(true);
        }

        public void SetImage(Image image)
        {
            if (_original != null && !ReferenceEquals(_original, image)) _original.Dispose();
            _original = image;
            RefreshPicture();
        }

        /// <summary>
        /// I loghi piccoli (spesso 48–96 pixel) ingranditi dalla PictureBox escono a blocchi: si prepara una copia
        /// della misura del riquadro con un ingrandimento morbido (bicubico).
        /// </summary>
        private void RefreshPicture()
        {
            var old = _picture.Image;
            Image shown = _original;
            int side = Math.Min(_picture.Width, _picture.Height);
            if (_original != null && side > 0 && Math.Max(_original.Width, _original.Height) < side)
            {
                double f = (double)side / Math.Max(_original.Width, _original.Height);
                var big = new Bitmap(Math.Max(1, (int)(_original.Width * f)), Math.Max(1, (int)(_original.Height * f)));
                using (var g = Graphics.FromImage(big))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                    g.DrawImage(_original, new Rectangle(0, 0, big.Width, big.Height));
                }
                shown = big;
            }
            _picture.Image = shown;
            if (old != null && !ReferenceEquals(old, shown) && !ReferenceEquals(old, _original)) old.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                var shown = _picture.Image;
                _picture.Image = null;
                if (shown != null && !ReferenceEquals(shown, _original)) shown.Dispose();
                _original?.Dispose();
                _original = null;
            }
            base.Dispose(disposing);
        }
    }
}
