using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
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
        private readonly Button _follow = new Button { Width = 44, Height = 32, Visible = false };   // 🔔 segui il programma in onda
        private readonly TrackBar _volume = new TrackBar { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, AutoSize = false, Height = 28, Width = 140 };

        // icone di Windows 10 (Segoe MDL2 Assets); se il font manca, simboli di Segoe UI Symbol
        private static readonly bool Mdl2 = Array.Exists(FontFamily.Families, f => f.Name == "Segoe MDL2 Assets");
        private static string Glyph(string mdl2, string symbol) => Mdl2 ? mdl2 : symbol;
        private static readonly string StarEmpty = Glyph("\uE734", "☆"), StarFull = Glyph("\uE735", "★");
        private static readonly string PlayGlyph = Glyph("\uE768", "▶"), StopGlyph = Glyph("\uE71A", "■");
        private static readonly string BellEmpty = Glyph("\uE7ED", "🔔"), BellFull = Glyph("\uEA8F", "🔔");
        private static readonly string PrevGlyph = Glyph("\uE892", "⏮"), NextGlyph = Glyph("\uE893", "⏭");
        private readonly CheckBox _onTop = new CheckBox { Text = "Sempre in primo piano", AutoSize = true };
        private readonly ToolTip _tips = new ToolTip();
        // barra della puntata (al posto della riga della stazione): tempo trascorso, barra trascinabile, durata
        private readonly Label _progressPos = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = SystemColors.GrayText };
        private readonly Label _progressDur = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, ForeColor = SystemColors.GrayText };
        private readonly SeekBar _seekBar = new SeekBar();
        private bool _progressShown;
        // in basso a destra: "RadioTray 0.25.0", oppure il pulsante "Aggiorna a X.Y.Z" quando c'è una versione nuova
        private readonly Label _version = new Label { AutoSize = true, TextAlign = ContentAlignment.MiddleRight };
        private readonly Button _update = new Button { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Visible = false };
        private bool _updating;

        public event Action Favorite, Toggle, Previous, Next, Follow, OpenSite;
        public event Action<int> VolumeChanged;
        public event Action<bool> OnTopChanged;
        /// <summary>Pulsante "Aggiorna a X.Y.Z".</summary>
        public event Action UpdateClicked;
        /// <summary>Barra della puntata: salta a quel punto (secondi).</summary>
        public event Action<double> SeekTo;

        private readonly Label _volumeLabel = new Label { Text = "Volume", AutoSize = true };
        private readonly Panel _band = new Panel { Height = 5 };   // striscia del colore del mese, in alto
        private MonthSkin _skin;   // null = classica (colori di Windows)
        private Image _original;   // immagine ricevuta (la PictureBox mostra una copia ingrandita se è piccola)

        // radio d'epoca: copre tutta la finestra al posto dei comandi normali
        private readonly RadioView _radio;
        private string _radioStyle;
        /// <summary>Vero se la finestra è una radio d'epoca (si decide all'apertura: ha dimensioni sue).</summary>
        public bool IsRadio => _radio != null;
        /// <summary>Una stazione scelta sulla scala della radio d'epoca.</summary>
        public event Action<string> StationChosen;
        public static readonly Size RadioClientSize = new Size(600, 372), RadioMinimumSize = new Size(360, 140);

        public static readonly Size DefaultClientSize = new Size(480, 256);
        /// <summary>La più piccola: titolo, i quattro pulsanti e il volume.</summary>
        public static readonly Size MinimumClientSize = new Size(260, 112);
        private Font _titleBig, _titleSmall;

        /// <summary>Dimensione e posizione cambiate dall'utente (fine del trascinamento): da salvare.</summary>
        public event Action<Rectangle> BoundsSaved;
        /// <summary>Scelta "Barra del titolo solo al passaggio del mouse" dal menu del tasto destro.</summary>
        public event Action<bool> HideTitleChanged;

        // barra del titolo disegnata da RadioTray (senza la barra di Windows): appare con il mouse in alto
        private readonly bool _hideTitle;
        private readonly Panel _titleBar = new Panel { Height = 30, Visible = false };
        private readonly Label _titleText = new Label { AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly Label _minimize = new Label { AutoSize = false, Width = 40, TextAlign = ContentAlignment.MiddleCenter, Text = "–" };
        private readonly Label _close = new Label { AutoSize = false, Width = 40, TextAlign = ContentAlignment.MiddleCenter, Text = "✕" };
        private readonly Timer _hover = new Timer { Interval = 120 };
        private Color _barBack = SystemColors.ActiveCaption, _barText = SystemColors.ActiveCaptionText, _border = SystemColors.ActiveBorder;
        private const int Grip = 6;   // bordo da cui si ridimensiona

        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        private const int WM_NCLBUTTONDOWN = 0xA1, WM_NCHITTEST = 0x84, HTCAPTION = 2;

        /// <param name="bounds">dimensione e posizione salvate l'ultima volta, oppure null</param>
        /// <param name="hideTitle">senza la barra di Windows: una barra sottile appare solo con il mouse in alto</param>
        public NowPlayingWindow(bool onTop, Rectangle? bounds, bool hideTitle = false, string radioStyle = null)
        {
            float zoom = DeviceDpi / 96f;   // la radio è un disegno: segue l'ingrandimento dello schermo
            Size normal = radioStyle != null ? new Size((int)(RadioClientSize.Width * zoom), (int)(RadioClientSize.Height * zoom)) : DefaultClientSize;
            _hideTitle = hideTitle;
            Text = "In riproduzione - RadioTray";
            Icon = Icons.App;
            FormBorderStyle = hideTitle ? FormBorderStyle.None : FormBorderStyle.Sizable;
            if (hideTitle) Padding = new Padding(1);   // spazio per il bordo sottile
            MaximizeBox = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            ClientSize = radioStyle != null ? RadioMinimumSize : MinimumClientSize;
            MinimumSize = Size;   // molto piccola: restano titolo, comandi e volume
            ClientSize = normal;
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
            _follow.Text = BellEmpty;
            _prev.Text = PrevGlyph;
            _toggle.Text = PlayGlyph;
            _next.Text = NextGlyph;
            foreach (var b in new[] { _star, _prev, _toggle, _next, _follow })
            {
                b.Font = Mdl2 ? new Font("Segoe MDL2 Assets", 12f) : new Font("Segoe UI Symbol", 12f);
                Controls.Add(b);
            }
            _tips.SetToolTip(_star, "Aggiungi ai brani preferiti (Ctrl+Alt+F)");
            _tips.SetToolTip(_toggle, "Accendi / spegni (Ctrl+Alt+P)");
            _tips.SetToolTip(_prev, "Stazione precedente (Ctrl+Alt+←)");
            _tips.SetToolTip(_next, "Stazione successiva (Ctrl+Alt+→)");

            Controls.AddRange(new Control[] { _band, _picture, _title, _artist, _station, _quality, _volumeLabel, _volume, _volumeText, _onTop, _version, _update, _progressPos, _progressDur, _seekBar });
            _progressPos.Visible = _progressDur.Visible = _seekBar.Visible = false;
            _seekBar.Seek += s => SeekTo?.Invoke(s);
            _tips.SetToolTip(_seekBar, "Trascina o fai clic per saltare a un punto della puntata");
            _version.Font = new Font(Font.FontFamily, Font.Size - 1);
            _version.ForeColor = SystemColors.GrayText;
            _update.Font = new Font(Font.FontFamily, Font.Size - 1, FontStyle.Bold);
            _update.Click += (s, e) => UpdateClicked?.Invoke();
            _tips.SetToolTip(_update, "Installa la nuova versione di RadioTray (si chiude e si riapre da sola)");
            _band.Visible = false;
            _star.Click += (s, e) => Favorite?.Invoke();
            _toggle.Click += (s, e) => Toggle?.Invoke();
            _prev.Click += (s, e) => Previous?.Invoke();
            _next.Click += (s, e) => Next?.Invoke();
            _follow.Click += (s, e) => Follow?.Invoke();
            _volume.ValueChanged += (s, e) =>
            {
                _volumeText.Text = _volume.Value + "%";   // anche mentre si trascina
                if (!_updating) VolumeChanged?.Invoke(_volume.Value);
            };
            _onTop.CheckedChanged += (s, e) => { TopMost = _onTop.Checked; OnTopChanged?.Invoke(_onTop.Checked); };
            Resize += (s, e) => { LayoutControls(); if (_radio == null) RefreshPicture(); };
            // tasto destro sulla finestra: le opzioni che da piccola non trovano posto
            var menu = new ContextMenuStrip();
            var onTopItem = new ToolStripMenuItem("Sempre in primo piano");
            onTopItem.Click += (s, e) => _onTop.Checked = !_onTop.Checked;
            var reset = new ToolStripMenuItem("Dimensione predefinita");
            reset.Click += (s, e) =>
            {
                WindowState = FormWindowState.Normal;
                ClientSize = normal;
                BoundsSaved?.Invoke(Bounds);
            };
            var hideItem = new ToolStripMenuItem("Barra del titolo solo al passaggio del mouse") { Checked = hideTitle };
            hideItem.Click += (s, e) => HideTitleChanged?.Invoke(!_hideTitle);
            var siteItem = new ToolStripMenuItem("Apri il sito della stazione");
            siteItem.Click += (s, e) => OpenSite?.Invoke();
            menu.Items.Add(siteItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(onTopItem);
            menu.Items.Add(reset);
            menu.Items.Add(hideItem);
            if (hideTitle)
            {
                var close = new ToolStripMenuItem("Chiudi");
                close.Click += (s, e) => Close();
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(close);
            }
            menu.Opening += (s, e) => onTopItem.Checked = _onTop.Checked;
            ContextMenuStrip = menu;
            foreach (Control control in Controls) if (control is Label || control is PictureBox) control.ContextMenuStrip = menu;
            ResizeEnd += (s, e) => { if (WindowState == FormWindowState.Normal) BoundsSaved?.Invoke(Bounds); };
            if (radioStyle != null)
            {
                _radio = new RadioView { ContextMenuStrip = menu, Grip = hideTitle ? Grip : 0 };
                _radio.Pressed += PressRadio;
                _radio.VolumeChanged += v => VolumeChanged?.Invoke(v);
                _radio.StationChosen += s => StationChosen?.Invoke(s);
                _radio.SeekTo += s => SeekTo?.Invoke(s);
                _radio.DragWindow += DragWindow;
                foreach (Control c in Controls) c.Visible = false;
                Controls.Add(_radio);
                _radioStyle = radioStyle;
                Microsoft.Win32.SystemEvents.UserPreferenceChanged += ThemeChanged;
            }
            if (hideTitle) SetUpTitleBar();
            LayoutControls();
            EnableDrop(this);
        }

        private void PressRadio(string key)
        {
            switch (key)
            {
                case "prev": Previous?.Invoke(); break;
                case "play": Toggle?.Invoke(); break;
                case "next": Next?.Invoke(); break;
                case "fav": Favorite?.Invoke(); break;
                case "follow": Follow?.Invoke(); break;
                case "update": UpdateClicked?.Invoke(); break;
            }
        }

        private void ThemeChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => SetRadioStyle(_radioStyle)));
        }

        /// <summary>Il tema scuro delle app di Windows 10.</summary>
        private static bool WindowsIsDark()
        {
            try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int light && light == 0; }
            catch (Exception) { return false; }
        }

        /// <summary>"radio" (chiara o scura come Windows), "radio-light" o "radio-dark".</summary>
        public void SetRadioStyle(string style)
        {
            if (_radio == null) return;
            _radioStyle = style;
            _radio.Dark = style == "radio-dark" || (style == "radio" && WindowsIsDark());
            var wood = Hex(RadioDial.Colors(_radio.Dark)["wood1"]);
            BackColor = wood;
            Text = "In riproduzione - RadioTray";
            _barBack = wood;
            _barText = Hex(RadioDial.Colors(_radio.Dark)["badge"]);
            _border = Hex(RadioDial.Colors(_radio.Dark)["edge"]);
            _titleBar.BackColor = _barBack;
            foreach (var l in new[] { _titleText, _minimize, _close }) { l.ForeColor = _barText; l.BackColor = _barBack; }
            _titleText.Text = Text;
            _radio.Reload();
            Invalidate(true);
        }

        /// <summary>Le stazioni sulla scala della radio d'epoca (current &lt; 0 = nessuna) e, se si conosce, l'orario del programma in onda.</summary>
        public void SetDial(IReadOnlyList<string> stations, int current, bool hasStations, string start, string end, double at)
        {
            if (_radio == null) return;
            _radio.Stations = stations;
            _radio.Current = current;
            _radio.HasStations = hasStations;
            if (_progressShown) return;   // con una puntata la scala è quella del tempo
            _radio.ScaleStart = start;
            _radio.ScaleEnd = end;
            _radio.ScaleAt = at;
            _radio.ScaleSeconds = 0;
        }

        /// <summary>Un link o un file .pls / .m3u trascinato sulla finestra: i file e il testo (uno dei due può essere null).</summary>
        public event Action<string[], string> Dropped;

        /// <summary>Trascina e ascolta: la finestra e tutti i suoi controlli accettano file e link.</summary>
        private void EnableDrop(Control control)
        {
            control.AllowDrop = true;
            control.DragEnter += (s, e) =>
            {
                bool ok = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText) ||
                          e.Data.GetDataPresent(DataFormats.Text) || e.Data.GetDataPresent("UniformResourceLocatorW");
                e.Effect = !ok ? DragDropEffects.None : (e.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.Link;
            };
            control.DragDrop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                string text = e.Data.GetData(DataFormats.UnicodeText) as string ?? e.Data.GetData(DataFormats.Text) as string;
                if (text == null && e.Data.GetData("UniformResourceLocatorW") is System.IO.MemoryStream ms)
                    text = System.Text.Encoding.Unicode.GetString(ms.ToArray()).TrimEnd('\0');
                if (files != null || text != null) BeginInvoke(new Action(() => Dropped?.Invoke(files, text)));
            };
            control.ControlAdded += (s, e) => EnableDrop(e.Control);
            foreach (Control child in control.Controls) EnableDrop(child);
        }

        /// <summary>
        /// Senza la barra di Windows: si sposta trascinando lo sfondo, la copertina o i testi; si ridimensiona dai bordi;
        /// la barra con titolo, riduci a icona e chiudi appare sopra il contenuto quando il mouse è in alto.
        /// </summary>
        private void SetUpTitleBar()
        {
            _titleBar.Controls.Add(_titleText);
            _titleBar.Controls.Add(_minimize);
            _titleBar.Controls.Add(_close);
            _titleText.Dock = DockStyle.Fill;
            _titleText.Padding = new Padding(8, 0, 0, 0);
            _minimize.Dock = DockStyle.Right;
            _close.Dock = DockStyle.Right;
            _close.BringToFront();
            _titleText.SendToBack();
            _minimize.Font = new Font(Font.FontFamily, Font.Size + 2);
            Controls.Add(_titleBar);
            _titleBar.BringToFront();
            _tips.SetToolTip(_minimize, "Riduci a icona");
            _tips.SetToolTip(_close, "Chiudi");
            _minimize.Click += (s, e) => WindowState = FormWindowState.Minimized;
            _close.Click += (s, e) => Close();
            foreach (var l in new[] { _minimize, _close })
            {
                var button = l;
                button.MouseEnter += (s, e) => button.BackColor = button == _close ? Color.FromArgb(232, 17, 35) : ControlPaint.Light(_barBack, 0.4f);
                button.MouseLeave += (s, e) => button.BackColor = _barBack;
            }
            _titleText.DoubleClick += (s, e) => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            // trascinare per spostare: barra, sfondo, copertina e testi
            foreach (var c in new Control[] { _titleText, _picture, _title, _artist, _station, _quality, _volumeLabel })
                c.MouseDown += DragWindow;
            MouseDown += DragWindow;
            _hover.Tick += (s, e) => UpdateTitleBar();
            _hover.Start();
            Deactivate += (s, e) => UpdateTitleBar();
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.Clicks > 1 || WindowState == FormWindowState.Maximized) return;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            if (WindowState == FormWindowState.Normal) BoundsSaved?.Invoke(Bounds);
        }

        /// <summary>La barra si vede con il mouse nella parte alta della finestra (o sulla barra stessa).</summary>
        private void UpdateTitleBar()
        {
            if (!_hideTitle || IsDisposed || !Visible) return;
            var p = PointToClient(Cursor.Position);
            bool inside = ClientRectangle.Contains(p) && WindowState != FormWindowState.Minimized;
            bool show = inside && p.Y < (_titleBar.Visible ? _titleBar.Bottom : 40);
            if (show == _titleBar.Visible) return;
            _titleBar.Visible = show;
            if (show) _titleBar.BringToFront();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                if (_hideTitle)
                {
                    cp.ClassStyle |= 0x20000;            // CS_DROPSHADOW: ombra come le altre finestre
                    cp.Style |= 0x20000;                 // WS_MINIMIZEBOX: si riduce anche con un clic sulla barra delle applicazioni
                    // niente WS_SYSMENU: senza bordo di Windows il suo menu ha "Ridimensiona" disattivato, e Windows
                    // rifiuta allora il ridimensionamento dai bordi (WM_NCHITTEST) — era il difetto della 0.9.0
                    cp.Style &= ~0x80000;
                }
                return cp;
            }
        }

        /// <summary>Senza la barra di Windows: i bordi ridimensionano, come prima.</summary>
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (!_hideTitle || m.Msg != WM_NCHITTEST || WindowState != FormWindowState.Normal) return;
            var p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
            bool left = p.X < Grip, right = p.X >= ClientSize.Width - Grip, top = p.Y < Grip, bottom = p.Y >= ClientSize.Height - Grip;
            int hit = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17
                    : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 0;
            if (hit != 0) m.Result = (IntPtr)hit;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!_hideTitle) return;
            using (var pen = new Pen(_border))
                e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _hover.Stop();
            if (_radio != null) Microsoft.Win32.SystemEvents.UserPreferenceChanged -= ThemeChanged;
            base.OnFormClosed(e);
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
            if (_radio != null)
            {
                int b = _hideTitle ? 1 : 0;   // il bordo sottile della finestra
                _radio.SetBounds(b, b, c.Width - 2 * b, c.Height - 2 * b);
                _titleBar.SetBounds(1, 1, c.Width - 2, 30);
                return;
            }
            bool small = c.Height < 200;
            int m = small ? 8 : 16;
            _title.Font = small ? _titleSmall : _titleBig;

            // copertina: solo se a destra restano almeno 200 pixel per testi e comandi
            int side = Math.Min(c.Height - 2 * m, (c.Width - 3 * m) / 2);
            bool picture = side >= 64 && c.Width - side - 3 * m >= 200;
            _picture.Visible = picture;
            _band.SetBounds(0, 0, c.Width, small ? 4 : 5);
            if (_hideTitle)
            {
                _band.SetBounds(1, 1, c.Width - 2, small ? 4 : 5);
                _titleBar.SetBounds(1, 1, c.Width - 2, small ? 26 : 30);
            }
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
                // a destra la versione, o il pulsante per aggiornare, se c'è posto
                bool wantsUpdate = _update.Text.Length > 0;
                Control right = wantsUpdate ? (Control)_update : _version;
                Size rs = right.GetPreferredSize(Size.Empty);
                bool fits = x + w - rs.Width >= x + _onTop.PreferredSize.Width + 12;
                _version.Visible = !wantsUpdate && fits && _version.Text.Length > 0;
                _update.Visible = wantsUpdate && fits;
                if (fits) right.SetBounds(x + w - rs.Width, wantsUpdate ? y - 3 : y + 2, rs.Width, wantsUpdate ? rs.Height : rs.Height);
                y -= 8;
            }
            else
            {
                _version.Visible = _update.Visible = false;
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
            var buttons = _follow.Visible ? new[] { _star, _prev, _toggle, _next, _follow } : new[] { _star, _prev, _toggle, _next };
            int buttonW = Math.Max(36, Math.Min(72, (w - (buttons.Length - 1) * 6) / buttons.Length));
            int bx = x;
            foreach (var b in buttons)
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
            // durante una puntata, al posto della riga della stazione: tempo trascorso, barra, durata
            bool progress = station && _progressShown, bar = progress && _progressDur.Text.Length > 0;
            _station.Visible = station && !progress;
            _progressPos.Visible = progress;
            _progressDur.Visible = _seekBar.Visible = bar;
            if (station)
            {
                ty -= 20;
                _station.SetBounds(x, ty, w, 20);
                _progressPos.SetBounds(x, ty, 60, 20);
                if (bar)
                {
                    _progressDur.SetBounds(x + w - 66, ty, 66, 20);
                    _seekBar.SetBounds(x + 62, ty + 2, Math.Max(40, w - 62 - 70), 16);
                }
            }
            if (artist) { ty -= 22; _artist.SetBounds(x, ty, w, 22); }
            _title.SetBounds(x, m, w, Math.Max(titleLine, ty - m));
        }

        /// <param name="active">accesa (anche mentre si collega)</param>
        /// <param name="format">qualità dello stream, per esempio "AAC (HLS) 129 kbps"</param>
        public void Show(string title, string artist, string station, string format, string state, bool playing, bool active, bool favorite, int volume, bool? follow = null, bool canFavorite = true)
        {
            _updating = true;
            _title.Text = string.IsNullOrEmpty(title) ? (playing ? "In riproduzione" : state) : title;
            _artist.Text = artist ?? "";
            _station.Text = station ?? "";   // lo stato (Spenta, Connessione…) è già nel titolo
            _quality.Text = playing && !string.IsNullOrEmpty(format) ? format : "";
            _star.Enabled = canFavorite && playing && !string.IsNullOrEmpty(title);   // ★ solo per i brani, non per i programmi
            _star.Text = favorite ? StarFull : StarEmpty;
            _star.ForeColor = favorite ? (_skin != null ? Hex(_skin.Star) : Color.DarkOrange) : (_skin != null ? Hex(_skin.ButtonText) : SystemColors.ControlText);
            _toggle.Text = active ? StopGlyph : PlayGlyph;
            _toggle.ForeColor = _skin != null ? Hex(_skin.AccentText) : (active ? Color.Firebrick : Color.ForestGreen);
            _tips.SetToolTip(_toggle, (active ? "Spegni" : "Accendi") + " (Ctrl+Alt+P)");
            _tips.SetToolTip(_star, favorite ? "Già nei brani preferiti" : "Aggiungi ai brani preferiti (Ctrl+Alt+F)");
            ShowFollow(follow);
            int v = Math.Max(0, Math.Min(100, volume));
            if (_volume.Value != v) _volume.Value = v;
            _volumeText.Text = v + "%";
            _updating = false;

            if (_radio == null) return;
            _radio.Title = _title.Text;
            _radio.Artist = _artist.Text;
            _radio.Station = _station.Text + (_quality.Text.Length > 0 ? " · " + _quality.Text : "");
            _radio.Active = active;
            _radio.Favorite = favorite;
            _radio.CanFavorite = _star.Enabled;
            _radio.Follow = follow;
            _radio.Volume = v;
            _radio.Reload();
        }

        private bool _seekMode;

        /// <summary>Puntata: i pulsanti ⏮ ⏭ diventano −30 e +30 secondi.</summary>
        public void SetSeekButtons(bool seek)
        {
            if (seek == _seekMode) return;
            _seekMode = seek;
            if (_radio != null) _radio.SeekMode = seek;
            var glyphFont = Mdl2 ? new Font("Segoe MDL2 Assets", 12f) : new Font("Segoe UI Symbol", 12f);
            foreach (var (b, glyph, label, tip) in new[] { (_prev, PrevGlyph, "−30", "Indietro di 30 secondi"), (_next, NextGlyph, "+30", "Avanti di 30 secondi") })
            {
                b.Text = seek ? label : glyph;
                b.Font = seek ? new Font(Font.FontFamily, 9f, FontStyle.Bold) : glyphFont;
                _tips.SetToolTip(b, seek ? tip : (b == _prev ? "Stazione precedente (Ctrl+Alt+←)" : "Stazione successiva (Ctrl+Alt+→)"));
            }
        }

        /// <summary>Pulsante 🔔 del programma in onda: null = nascosto, false = da seguire, true = seguito.</summary>
        private void ShowFollow(bool? follow)
        {
            bool visible = follow.HasValue;
            if (_radio != null) return;
            if (_follow.Visible != visible) { _follow.Visible = visible; LayoutControls(); }
            if (!visible) return;
            bool on = follow.Value;
            _follow.Text = on ? BellFull : BellEmpty;
            _follow.ForeColor = on ? (_skin != null ? Hex(_skin.Star) : Color.DarkOrange) : (_skin != null ? Hex(_skin.ButtonText) : SystemColors.ControlText);
            _tips.SetToolTip(_follow, on ? "Programma seguito: ti avviso prima che inizi (clic: non seguire più)"
                                         : "Segui questo programma: ti avviso prima che inizi");
        }

        /// <summary>Bianco o quasi nero, quello che si legge meglio su quel colore.</summary>
        private static Color ReadableOn(Color c) =>
            0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 150 ? Color.FromArgb(32, 32, 32) : Color.White;

        private static Color Hex(string hex)
        {
            var (r, g, b) = MonthSkin.Rgb(hex);
            return Color.FromArgb(r, g, b);
        }

        /// <summary>Colori del mese (null = classica, i colori di Windows). Il testo resta sempre leggibile.</summary>
        public void ApplySkin(MonthSkin skin)
        {
            if (_radio != null) return;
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
            foreach (var l in new[] { _station, _quality, _progressPos, _progressDur }) { l.ForeColor = muted; l.BackColor = bg; }
            _seekBar.BackColor = bg;
            _seekBar.TrackColor = on ? Hex(skin.ButtonBorder) : SystemColors.ControlDark;
            _seekBar.FillColor = on ? Hex(skin.Accent) : SystemColors.Highlight;
            _seekBar.Invalidate();
            _onTop.ForeColor = text;
            _onTop.BackColor = bg;
            _version.ForeColor = muted;
            _version.BackColor = bg;
            _volume.BackColor = bg;
            foreach (var b in new[] { _star, _prev, _toggle, _next, _follow })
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
            _barBack = on ? Hex(skin.Bar) : SystemColors.ActiveCaption;
            _barText = on ? ReadableOn(_barBack) : SystemColors.ActiveCaptionText;
            _border = on ? Hex(skin.Bar) : SystemColors.ActiveBorder;
            _titleBar.BackColor = _barBack;
            foreach (var l in new[] { _titleText, _minimize, _close }) { l.ForeColor = _barText; l.BackColor = _barBack; }
            _titleText.Text = Text;
            Invalidate(true);
        }

        /// <summary>Barra della puntata: position &lt; 0 = nessuna puntata; duration 0 = durata non ancora nota (solo il tempo).</summary>
        public void SetProgress(double position, double duration)
        {
            bool shown = position >= 0;
            string pos = shown ? Podcasts.Clock(position) : "", dur = shown && duration > 0 ? Podcasts.Clock(duration) : "";
            bool relayout = shown != _progressShown || (dur.Length > 0) != (_progressDur.Text.Length > 0);
            _progressShown = shown;
            _progressPos.Text = pos;
            _progressDur.Text = dur;
            if (duration > 0) _seekBar.SetValue(Math.Max(0, position), duration);
            if (relayout) LayoutControls();
            if (_radio == null || !shown) return;
            _radio.ScaleStart = pos;
            _radio.ScaleEnd = dur;
            _radio.ScaleAt = duration > 0 ? Math.Max(0, Math.Min(1, position / duration)) : -1;
            _radio.ScaleSeconds = duration;
        }

        /// <param name="newVersion">versione nuova disponibile, oppure null</param>
        public void SetVersion(string version, string newVersion, bool installing)
        {
            string label = string.IsNullOrEmpty(version) ? "" : "RadioTray " + version;
            string title = string.IsNullOrEmpty(newVersion) ? "" : installing ? "Aggiornamento in corso…" : "⬆ Aggiorna a " + newVersion;
            if (_radio != null)
            {
                _radio.Version = version ?? "";
                _radio.UpdateTitle = title;
                _radio.UpdateEnabled = !installing;
                _radio.Reload();
                return;
            }
            if (_version.Text == label && _update.Text == title && _update.Enabled == !installing) return;
            _version.Text = label;
            _update.Text = title;
            _update.Enabled = !installing;
            LayoutControls();
        }

        public void SetImage(Image image)
        {
            if (_original != null && !ReferenceEquals(_original, image)) _original.Dispose();
            _original = image;
            if (_radio != null) { _radio.Artwork = image; _radio.Invalidate(); return; }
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

    /// <summary>Barra della puntata: si riempie mentre si ascolta; clic o trascinamento per saltare (al rilascio).</summary>
    internal sealed class SeekBar : Control
    {
        private double _value, _max;
        private double? _dragging;
        public Color TrackColor = SystemColors.ControlDark, FillColor = SystemColors.Highlight;
        public event Action<double> Seek;

        public SeekBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public void SetValue(double value, double max)
        {
            _value = value;
            _max = max;
            if (_dragging == null) Invalidate();
        }

        private double At(int x) => _max <= 0 ? 0 : Math.Max(0, Math.Min(1, (x - 6) / (double)Math.Max(1, Width - 12))) * _max;

        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && _max > 0) { _dragging = At(e.X); Capture = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (_dragging != null) { _dragging = At(e.X); Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging != null)
            {
                double target = At(e.X);
                _dragging = null;
                Capture = false;
                _value = target;
                Invalidate();
                Seek?.Invoke(target);
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int cy = Height / 2, left = 6, width = Math.Max(1, Width - 12);
            double v = _dragging ?? _value;
            int fill = _max > 0 ? (int)Math.Round(width * Math.Max(0, Math.Min(1, v / _max))) : 0;
            using (var track = new SolidBrush(TrackColor)) g.FillRectangle(track, left, cy - 2, width, 4);
            using (var brush = new SolidBrush(FillColor))
            {
                g.FillRectangle(brush, left, cy - 2, fill, 4);
                g.FillEllipse(brush, left + fill - 6, cy - 6, 12, 12);
            }
        }
    }
}
