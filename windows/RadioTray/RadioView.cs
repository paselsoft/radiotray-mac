using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace RadioTray
{
    /// <summary>
    /// La finestra In riproduzione come una radio d'epoca: legno, tela, vetro con la scala delle stazioni e la lancetta, due
    /// manopole (volume e stazioni) e i tasti. Tutto disegnato in codice, come nella versione per Mac (src/RTRadioView.m);
    /// sotto i 480 × 298 pixel (al 100%) passa alla forma compatta. Si impostano le proprietà e si chiama Reload.
    /// </summary>
    internal sealed class RadioView : Control
    {
        /// <summary>"prev", "play", "next", "fav", "follow", "update"</summary>
        public event Action<string> Pressed;
        public event Action<int> VolumeChanged;
        public event Action<string> StationChosen;
        public event Action<double> SeekTo;
        /// <summary>Premuto fuori dai comandi: si sposta la finestra.</summary>
        public event MouseEventHandler DragWindow;

        public bool Dark, Active, Favorite, CanFavorite, HasStations = true, SeekMode, UpdateEnabled;
        public string Title = "", Artist = "", Station = "", Version = "", UpdateTitle = "", ScaleStart = "", ScaleEnd = "";
        public Image Artwork;                       // non è di questa vista: la elimina chi l'ha impostata
        public bool? Follow;                        // null nessun programma, false da seguire, true seguito
        public int Volume;
        public IReadOnlyList<string> Stations = new string[0];
        public int Current = -1;
        /// <summary>Seconda scala: il programma in onda (ScaleSeconds 0) o la puntata (durata: ci si può spostare). Negativo = niente scala.</summary>
        public double ScaleAt = -1, ScaleSeconds;
        /// <summary>Bordo della finestra lasciato libero per ridimensionare (finestra senza la barra di Windows).</summary>
        public int Grip;

        private static readonly string[] BigKeys = { "prev", "play", "next", "fav", "follow" }, SmallKeys = { "prev", "play", "next", "fav" };

        // geometria in coordinate "di progetto", poi moltiplicate per _scale
        private bool _big;
        private float _scale = 1, _w, _h, _x0, _x1, _dialY, _knobR;
        private RectangleF _inset, _cover, _plate, _glass, _scaleRect, _updateRect;
        private PointF _volumeKnob, _stationKnob;
        private string[] _keys = BigKeys;
        private RectangleF[] _keyRects = new RectangleF[0];
        private Bitmap _backdrop;
        private bool _backdropDark;

        private double _needle = -1;                // 0…1 lungo la scala, negativo = nascosta
        private readonly Timer _animation = new Timer { Interval = 25 };
        private readonly Timer _settle = new Timer { Interval = 500 };   // con la rotella la radio cambia quando ci si ferma
        private string _drag, _tip;
        private bool _dragInside, _pendingFromKnob;
        private PointF _dragLast;
        private double _dragValue;
        private int _pending = -1, _wheel;
        private readonly Dictionary<string, float> _widths = new Dictionary<string, float>();
        private readonly ToolTip _tips = new ToolTip();

        public RadioView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque |
                     ControlStyles.Selectable, true);
            _animation.Tick += (s, e) => Animate();
            _settle.Tick += (s, e) => { _settle.Stop(); CommitStation(); };
            ComputeLayout();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animation.Dispose();
                _settle.Dispose();
                _tips.Dispose();
                _backdrop?.Dispose();
                _backdrop = null;
            }
            base.Dispose(disposing);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            ComputeLayout();
            _backdrop?.Dispose();
            _backdrop = null;
            Invalidate();
            base.OnSizeChanged(e);
        }

        #region Geometria

        private static RectangleF Rect(float x, float y, float w, float h) => new RectangleF(x, y, w, h);
        private static RectangleF Grow(RectangleF r, float d) => Rect(r.X - d, r.Y - d, r.Width + 2 * d, r.Height + 2 * d);
        private static float MidX(RectangleF r) => r.X + r.Width / 2;
        private static float MidY(RectangleF r) => r.Y + r.Height / 2;

        private void ComputeLayout()
        {
            float W = Math.Max(50, Width), H = Math.Max(30, Height);
            float zoom = DeviceDpi / 96f;
            _big = W >= 480 * zoom && H >= 298 * zoom;
            _scale = _big ? Math.Min(W / 600, H / 372) : Math.Min(W / 440, H / 170);
            _w = W / _scale;
            _h = H / _scale;
            if (_big)
            {
                _inset = Rect(18, 16, _w - 36, _h - 54);
                float cloth = _inset.Height - 156, side = Math.Min(cloth - 32, (_w - 36) * 0.42f), top = 16 + cloth;
                _cover = Rect(38, 16 + (cloth - side) / 2, side, side);
                _plate = Rect(_cover.Right + 20, _cover.Y, _w - 36 - _cover.Right - 20, side);
                _glass = Rect(18, top, _w - 36, 112);
                _x0 = 142;
                _x1 = _w - 142;
                _dialY = top + 15;
                _knobR = 24;
                _volumeKnob = new PointF(61, top + 46);
                _stationKnob = new PointF(_w - 61, top + 46);
                _scaleRect = Rect(_x0 + 16, top + 82, _x1 - _x0 - 32, 16);
                _updateRect = Rect(_w - 218, _h - 32, 200, 24);
                _keys = BigKeys;
                PlaceKeys(Rect((_w - 330) / 2, top + 119, 330, 28));
            }
            else
            {
                _inset = Rect(10, 10, _w - 20, _h - 20);
                float side = Math.Min(_h - 44, _w * 0.4f), x = 22 + side + 14;
                _cover = Rect(22, (_h - side) / 2, side, side);
                _plate = Rect(x, 20, _w - 20 - x, _h - 74);
                _glass = RectangleF.Empty;
                _x0 = x + 20;
                _x1 = _w - 40;
                _dialY = _plate.Bottom - 22;
                _knobR = 13;
                _volumeKnob = new PointF(_w - 44, _h - 32);
                _scaleRect = Rect(x + 46, _plate.Bottom - 26, _plate.Width - 92, 16);
                _updateRect = RectangleF.Empty;
                _keys = SmallKeys;
                PlaceKeys(Rect(x + 6, _h - 44, _w - 76 - x, 24));
            }
        }

        private void PlaceKeys(RectangleF r)
        {
            const float gap = 3;
            float w = (r.Width - gap * (_keys.Length - 1)) / _keys.Length;
            _keyRects = _keys.Select((k, i) => Rect(r.X + i * (w + gap), r.Y, w, r.Height)).ToArray();
        }

        private RectangleF KnobRect(PointF c) { float d = _knobR + (_big ? 13 : 5); return Rect(c.X - d, c.Y - d, 2 * d, 2 * d); }
        private RectangleF DialRect => Rect(_x0 - 24, _dialY - 10, _x1 - _x0 + 48, _big ? 76 : 24);

        /// <summary>Le stazioni che stanno sulla scala adesso: quante ne entrano con il nome intero.</summary>
        private (int start, int length) Shown()
        {
            int center = _pending >= 0 && _pendingFromKnob ? _pending : Current;
            if (!_big) return RadioDial.Range(Stations.Count, center, 13);
            var r = (start: 0, length: 0);
            for (int visible = Math.Max(5, (int)((_x1 - _x0) / 26) + 1); visible >= 5; visible--)
            {
                r = RadioDial.Range(Stations.Count, center, visible);
                bool fits = true;
                for (int i = 0; i < r.length && fits; i++) fits = NameWidth(Stations[r.start + i]) <= NameRect(i, r.length).Width;
                if (fits) break;
            }
            return r;
        }

        private float SlotX(int slot, int count) => count < 2 ? (_x0 + _x1) / 2 : _x0 + (_x1 - _x0) * slot / (count - 1);

        private RectangleF NameRect(int slot, int count)
        {
            float step = count < 2 ? 200 : (_x1 - _x0) / (count - 1), w = Math.Min(118, 3 * step - 4);
            return Rect(SlotX(slot, count) - w / 2, _dialY + 10 + 18 * (slot % 3), w, 18);
        }

        /// <summary>Il posto del nome, scostato dalla lancetta (dove si fermerà) se la tocca appena.</summary>
        private RectangleF PlacedName(int slot, (int start, int length) r)
        {
            var n = NameRect(slot, r.length);
            int at = (_pending >= 0 ? _pending : Current) - r.start;
            if (at < 0 || at >= r.length || at == slot) return n;
            float Half(int i) => Math.Min(n.Width, NameWidth(Stations[r.start + i])) / 2;
            int beside = slot + (slot < at ? -3 : 3);   // il nome accanto sulla stessa riga, dalla parte opposta alla lancetta
            float room = beside < 0 || beside >= r.length ? 12 : Math.Abs(SlotX(beside, r.length) - MidX(n)) - Half(slot) - Half(beside) - 6;
            n.X += (float)RadioDial.Nudge(MidX(n), Half(slot), SlotX(at, r.length), room);
            return n;
        }

        private float NameWidth(string station)
        {
            if (!_widths.TryGetValue(station, out float w))
                using (var f = Narrow(13)) _widths[station] = w = Measure(RadioDial.ShortName(station), f, true);
            return w;
        }

        /// <summary>La stazione più vicina al punto: prima il nome sotto il mouse, poi la tacca.</summary>
        private int StationAt(PointF p)
        {
            var r = Shown();
            if (r.length == 0) return -1;
            if (_big)
                for (int i = 0; i < r.length; i++)
                {
                    var n = PlacedName(i, r);
                    float w = Math.Min(n.Width, NameWidth(Stations[r.start + i])) + 6;
                    if (Rect(MidX(n) - w / 2, n.Y, w, n.Height).Contains(p)) return r.start + i;
                }
            if (r.length == 1) return r.start;
            double f = Math.Max(0, Math.Min(1, (p.X - _x0) / (_x1 - _x0)));
            return r.start + (int)Math.Round(f * (r.length - 1));
        }

        // nella forma compatta c'è posto per una scala sola: con una puntata, quella del tempo
        private bool ScaleVisible => ScaleAt >= 0 && (_big || ScaleSeconds > 0);
        private bool DialVisible => _big || !ScaleVisible;

        /// <summary>Il centro di un comando, in pixel (per le prove): i nomi dei tasti, "volume", "stations", "station:nome", "scale:0.5".</summary>
        public Point? PointFor(string control)
        {
            Point P(float x, float y) => new Point((int)Math.Round(x * _scale), (int)Math.Round(y * _scale));
            int key = Array.IndexOf(_keys, control);
            if (key >= 0) return P(MidX(_keyRects[key]), MidY(_keyRects[key]));
            if (control == "volume") return P(_volumeKnob.X, _volumeKnob.Y);
            if (control == "stations" && _big) return P(_stationKnob.X, _stationKnob.Y);
            if (control.StartsWith("scale:"))
                return P(_scaleRect.X + _scaleRect.Width * float.Parse(control.Substring(6), System.Globalization.CultureInfo.InvariantCulture), MidY(_scaleRect));
            if (control.StartsWith("station:"))
            {
                var r = Shown();
                int i = Stations.ToList().IndexOf(control.Substring(8)) - r.start;
                if (i < 0 || i >= r.length) return null;
                var n = PlacedName(i, r);
                return _big ? P(MidX(n), MidY(n)) : P(SlotX(i, r.length), _dialY);
            }
            return null;
        }

        #endregion

        #region Stato

        public void Reload()
        {
            if (_pending >= Stations.Count) _pending = -1;
            if (Current >= Stations.Count) Current = -1;
            MoveNeedle();
            AccessibleName = string.Join(", ", new[] { "Radio", Title, Artist, Station }.Where(s => !string.IsNullOrEmpty(s)));
            Invalidate();
        }

        private double NeedleTarget()
        {
            int i = _pending >= 0 ? _pending : Current;
            var r = Shown();
            if (i < r.start || i >= r.start + r.length) return -1;
            return r.length < 2 ? 0.5 : (double)(i - r.start) / (r.length - 1);
        }

        /// <summary>La lancetta scorre fino alla stazione scelta (subito, se in Windows le animazioni sono spente).</summary>
        private void MoveNeedle()
        {
            double target = NeedleTarget();
            if (_needle < 0 || target < 0 || !Visible || !SystemInformation.UIEffectsEnabled) { _animation.Stop(); _needle = target; return; }
            if (Math.Abs(_needle - target) >= 0.001) _animation.Start();
        }

        private void Animate()
        {
            double goal = NeedleTarget();
            _needle += (goal - _needle) * 0.25;
            if (goal < 0 || Math.Abs(goal - _needle) < 0.002) { _needle = goal; _animation.Stop(); }
            Invalidate();
        }

        private bool Enabled_(string key)
        {
            switch (key)
            {
                case "prev": case "next": return HasStations || SeekMode;
                case "fav": return CanFavorite && !Favorite;
                case "follow": return Follow.HasValue;
                case "update": return UpdateTitle.Length > 0 && UpdateEnabled;
                default: return true;
            }
        }

        /// <summary>I tasti che restano abbassati, come nelle radio vere.</summary>
        private bool Down(string key) => (_dragInside && _drag == key) || (key == "play" && Active) || (key == "fav" && Favorite) || (key == "follow" && Follow == true);

        private string Describe(string key)
        {
            switch (key)
            {
                case "prev": return SeekMode ? "Indietro di 30 secondi" : "Stazione precedente (Ctrl+Alt+←)";
                case "next": return SeekMode ? "Avanti di 30 secondi" : "Stazione successiva (Ctrl+Alt+→)";
                case "play": return (Active ? "Spegni" : "Accendi") + " (Ctrl+Alt+P)";
                case "fav": return Favorite ? "Già nei brani preferiti" : "Aggiungi ai brani preferiti (Ctrl+Alt+F)";
                case "follow": return Follow == true ? "Programma seguito: ti avviso prima che inizi (clic: non seguire più)" : "Segui questo programma: ti avviso prima che inizi";
                default: return UpdateTitle;
            }
        }

        private string TipAt(PointF p)
        {
            for (int i = 0; i < _keys.Length; i++) if (_keyRects[i].Contains(p)) return Describe(_keys[i]);
            if (KnobRect(_volumeKnob).Contains(p)) return $"Volume {Volume}%: trascina o usa la rotella";
            if (_big && KnobRect(_stationKnob).Contains(p)) return "Stazioni: trascina o usa la rotella";
            if (ScaleVisible && ScaleSeconds > 0 && _scaleRect.Contains(p)) return "Clic o trascina per saltare a un punto della puntata";
            if (_plate.Contains(p) && !(DialVisible && !_big && DialRect.Contains(p)))
                return string.Join("\n", new[] { Title, Artist, Station }.Where(s => !string.IsNullOrEmpty(s)));
            return "";
        }

        #endregion

        #region Mouse e tastiera

        private PointF At(MouseEventArgs e) => new PointF(e.X / _scale, e.Y / _scale);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            var p = At(e);
            _drag = null;
            _dragLast = p;
            _dragInside = false;
            _settle.Stop();
            _pending = -1;
            _wheel = 0;
            for (int i = 0; i < _keys.Length; i++)
            {
                if (!_keyRects[i].Contains(p)) continue;
                if (Enabled_(_keys[i])) { _drag = _keys[i]; _dragInside = true; Invalidate(); }
                return;
            }
            if (KnobRect(_volumeKnob).Contains(p)) { _drag = "volume"; _dragValue = Volume; }
            else if (_big && Stations.Count > 0 && KnobRect(_stationKnob).Contains(p)) { _drag = "stations"; _dragValue = 0; }
            else if (ScaleVisible && ScaleSeconds > 0 && Rect(_scaleRect.X - 6, _scaleRect.Y - 4, _scaleRect.Width + 12, _scaleRect.Height + 8).Contains(p)) { _drag = "scale"; DragTo(p); }
            else if (DialVisible && Stations.Count > 0 && DialRect.Contains(p)) { _drag = "dial"; DragTo(p); }
            else if (Enabled_("update") && _updateRect.Contains(p)) { _drag = "update"; _dragInside = true; }
            else DragWindow?.Invoke(this, e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = At(e);
            if (_drag != null) { DragTo(p); return; }
            string tip = TipAt(p);
            if (tip == _tip) return;
            _tip = tip;
            _tips.SetToolTip(this, tip);
        }

        private void DragTo(PointF p)
        {
            double moved = (p.X - _dragLast.X) - (p.Y - _dragLast.Y);   // a destra o in su = di più
            switch (_drag)
            {
                case "volume":
                    _dragLast = p;
                    ChangeVolume(_dragValue + moved * 0.6);
                    break;
                case "stations":
                    _dragLast = p;
                    _dragValue += moved / 14;
                    int steps = (int)_dragValue;
                    _dragValue -= steps;
                    StepStation(steps);
                    break;
                case "dial":
                    _pendingFromKnob = false;
                    _pending = StationAt(p);
                    Reload();
                    break;
                case "scale":
                    _dragValue = Math.Max(0, Math.Min(1, (p.X - _scaleRect.X) / _scaleRect.Width));
                    Invalidate();
                    break;
                default:
                    int i = Array.IndexOf(_keys, _drag);
                    bool inside = (i < 0 ? _updateRect : _keyRects[i]).Contains(p);
                    if (inside != _dragInside) { _dragInside = inside; Invalidate(); }
                    break;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            string drag = _drag;
            bool inside = _dragInside;
            _drag = null;
            _dragInside = false;
            Invalidate();
            if (drag == "dial" || drag == "stations") CommitStation();
            else if (drag == "scale") { ScaleAt = _dragValue; SeekTo?.Invoke(_dragValue * ScaleSeconds); }
            else if (inside) Pressed?.Invoke(drag);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var p = At(e);
            bool volume = KnobRect(_volumeKnob).Contains(p);
            if (!volume && !(_big && Stations.Count > 0 && (KnobRect(_stationKnob).Contains(p) || DialRect.Contains(p)))) return;
            _wheel += e.Delta;
            int unit = volume ? 24 : 120, whole = _wheel / unit;   // uno scatto: volume 5, una stazione
            _wheel -= whole * unit;
            if (whole == 0) return;
            if (volume) { ChangeVolume(Volume + whole); return; }
            StepStation(whole);
            _settle.Stop();
            _settle.Start();
        }

        /// <summary>Spazio accende e spegne, ← → stazione (o ±30 secondi), ↑ ↓ volume.</summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            switch (keys)
            {
                case Keys.Space: Pressed?.Invoke("play"); return true;
                case Keys.Left: if (Enabled_("prev")) Pressed?.Invoke("prev"); return true;
                case Keys.Right: if (Enabled_("next")) Pressed?.Invoke("next"); return true;
                case Keys.Up: ChangeVolume(Volume + 5); return true;
                case Keys.Down: ChangeVolume(Volume - 5); return true;
                default: return base.ProcessCmdKey(ref msg, keys);
            }
        }

        private void ChangeVolume(double value)
        {
            _dragValue = Math.Max(0, Math.Min(100, value));
            int v = (int)Math.Round(_dragValue);
            if (v == Volume) return;
            Volume = v;
            Invalidate();
            VolumeChanged?.Invoke(v);
        }

        private void StepStation(int steps)
        {
            if (steps == 0 || Stations.Count == 0) return;
            int from = _pending >= 0 ? _pending : Current;
            int to = from < 0 ? (steps > 0 ? 0 : Stations.Count - 1) : from + steps;
            _pendingFromKnob = true;
            _pending = Math.Max(0, Math.Min(Stations.Count - 1, to));
            Reload();
        }

        private void CommitStation()
        {
            int i = _pending;
            _pending = -1;
            if (i < 0 || i >= Stations.Count) return;
            bool same = i == Current && Active && !SeekMode;
            Current = i;
            Reload();
            if (!same) StationChosen?.Invoke(Stations[i]);
        }

        /// <summary>I bordi restano alla finestra, che li usa per ridimensionarsi.</summary>
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x84 || Grip <= 0) return;   // WM_NCHITTEST
            var p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
            if (p.X < Grip || p.Y < Grip || p.X >= Width - Grip || p.Y >= Height - Grip) m.Result = (IntPtr)(-1);   // HTTRANSPARENT
        }

        #endregion

        #region Disegno

        private Color C(string name)
        {
            var (r, g, b) = MonthSkin.Rgb(RadioDial.Colors(Dark)[name]);
            return Color.FromArgb(r, g, b);
        }

        private static Color Blend(Color a, Color b, double f) =>
            Color.FromArgb((int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));

        // Bahnschrift (Windows 10) stretto, altrimenti Arial Narrow; se mancano, Segoe UI stretto a mano
        private static readonly string NarrowName = new[] { "Bahnschrift SemiBold Condensed", "Bahnschrift Condensed", "Arial Narrow" }
            .FirstOrDefault(n => FontFamily.Families.Any(f => f.Name == n));
        private static readonly float Squeeze = NarrowName == null ? 0.84f : 1;
        private static readonly float Larger = NarrowName != null && NarrowName.StartsWith("Bahnschrift") ? 1.13f : 1;   // a parità di misura è più minuto
        public static string NarrowFont => NarrowName ?? "Segoe UI (stretto)";

        // Bahnschrift è già semigrassetto: mai chiedergli anche FontStyle.Bold, perché su Windows 10 le lettere si allargano
        // ma lo spazio tra loro no, e si accavallano. I titoli si distinguono per la misura e il colore
        private static readonly FontStyle NarrowStyle = NarrowName != null && NarrowName.StartsWith("Bahnschrift") ? FontStyle.Regular : FontStyle.Bold;
        public static FontStyle NarrowFontStyle => NarrowStyle;
        private static Font Narrow(float size) => new Font(NarrowName ?? "Segoe UI", size * Larger, NarrowStyle, GraphicsUnit.Pixel);

        /// <summary>Per le prove: la lettera più larga rispetto al suo spazio (oltre 1 le lettere si toccano; la T no, tocca i bordi di natura). bold = con il grassetto aggiunto da Windows.</summary>
        public static double WidestLetter(bool bold)
        {
            double worst = 0;
            using (var normal = Narrow(60))
            using (var font = new Font(normal, bold ? FontStyle.Bold : normal.Style))
                foreach (char c in "HSRmnoe")
                    using (var b = new Bitmap(200, 160))
                    {
                        using (var g = Graphics.FromImage(b)) Text_(g, c.ToString(), 50, 140, 80, font, true, Color.Black, -1);
                        int first = -1, last = -1;
                        for (int x = 0; x < b.Width; x++)
                            for (int y = 0; y < b.Height; y++)
                                if (b.GetPixel(x, y).A > 127) { if (first < 0) first = x; last = x; break; }
                        worst = Math.Max(worst, (last - first + 1) / (double)Measure(c.ToString(), font, true));
                    }
            return worst;
        }
        private static Font Plain(float size, bool semibold = false) => new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", size, GraphicsUnit.Pixel);

        private static readonly Bitmap MeasureBitmap = new Bitmap(1, 1);
        private static readonly StringFormat Tight = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip };

        private static float Measure(string s, Font font, bool narrow)
        {
            using (var g = Graphics.FromImage(MeasureBitmap))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                return g.MeasureString(s, font, PointF.Empty, Tight).Width * (narrow ? Squeeze : 1);
            }
        }

        /// <summary>Una riga di testo, troncata se non ci sta; middle è il centro delle maiuscole. align: -1 sinistra, 0 centro, 1 destra.</summary>
        private static void Text_(Graphics g, string s, float x, float width, float middle, Font font, bool narrow, Color color, int align)
        {
            if (string.IsNullOrEmpty(s) || width < 4) return;
            float w = Measure(s, font, narrow);
            if (w > width)
            {
                int lo = 0, hi = s.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (Measure(s.Substring(0, mid).TrimEnd() + "…", font, narrow) <= width) lo = mid; else hi = mid - 1;
                }
                if (lo > 0 && char.IsHighSurrogate(s[lo - 1])) lo--;
                s = s.Substring(0, lo).TrimEnd() + "…";
                w = Measure(s, font, narrow);
            }
            float left = align < 0 ? x : align > 0 ? x + width - w : x + (width - w) / 2;
            var family = font.FontFamily;
            float ascent = font.Size * family.GetCellAscent(font.Style) / family.GetEmHeight(font.Style);
            var state = g.Save();
            g.TranslateTransform(left, middle + font.Size * 0.35f - ascent);
            if (narrow && Squeeze != 1) g.ScaleTransform(Squeeze, 1);
            using (var brush = new SolidBrush(color)) g.DrawString(s, font, brush, 0, 0, Tight);
            g.Restore(state);
        }

        private static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static void Fill(Graphics g, RectangleF r, Color c) { using (var b = new SolidBrush(c)) g.FillRectangle(b, r); }
        private static void Fill(Graphics g, GraphicsPath p, Color c) { using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        private static void Line(Graphics g, float x1, float y1, float x2, float y2, float w, Color c) { using (var pen = new Pen(c, w)) g.DrawLine(pen, x1, y1, x2, y2); }
        private static void Frame(Graphics g, RectangleF r, float radius, float w, Color c) { using (var p = Round(r, radius)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p); }

        /// <summary>Sfumatura dall'alto in basso (il rettangolo del pennello è un po' più grande: ai bordi GDI+ ripeterebbe il colore opposto).</summary>
        private static LinearGradientBrush Down(RectangleF r, params (float at, Color color)[] stops)
        {
            var brush = new LinearGradientBrush(Rect(r.X, r.Y - 0.5f, Math.Max(1, r.Width), r.Height + 1), stops[0].color, stops[stops.Length - 1].color, LinearGradientMode.Vertical);
            brush.WrapMode = WrapMode.TileFlipXY;
            brush.InterpolationColors = new ColorBlend { Positions = stops.Select(s => s.at).ToArray(), Colors = stops.Select(s => s.color).ToArray() };
            return brush;
        }

        private static void Gradient(Graphics g, RectangleF r, Color a, Color b) { using (var brush = Down(r, (0, a), (1, b))) g.FillRectangle(brush, r); }
        private static void Gradient(Graphics g, GraphicsPath p, Color a, Color b) { using (var brush = Down(p.GetBounds(), (0, a), (1, b))) g.FillPath(brush, p); }

        /// <summary>Ombra morbida: più sagome trasparenti una sull'altra.</summary>
        private static void Shadow(Graphics g, Func<float, GraphicsPath> shape, float blur)
        {
            var state = g.Save();
            g.TranslateTransform(0, 2);
            for (float d = blur; d >= 0; d -= 1)
                using (var p = shape(d)) Fill(g, p, Color.FromArgb(20, 0, 0, 0));
            g.Restore(state);
        }

        private static GraphicsPath Circle(PointF c, float r) { var p = new GraphicsPath(); p.AddEllipse(c.X - r, c.Y - r, 2 * r, 2 * r); return p; }

        /// <summary>Mobile, tela, vetro e profili: si ridisegnano solo quando cambiano dimensione o tema.</summary>
        private void DrawBackdrop(Graphics g)
        {
            Color gold = C("gold"), edge = C("edge"), clear = Color.FromArgb(0, 0, 0, 0);
            Gradient(g, Rect(-1, -1, _w + 2, _h + 2), C("wood1"), C("wood2"));
            float[] wave = { 3, -2, 4, -4, 2 };
            int n = 0;
            for (float y = 5; y < _h; y += 9, n++)
            {
                float q = wave[n % 5];
                using (var pen = new Pen(Color.FromArgb(30 + 15 * (n % 3), C("grain")), 1 + n % 2))
                    g.DrawBezier(pen, 0, y, _w * 0.3f, y + q, _w * 0.6f, y - q * 1.6f, _w, y + q * 0.6f);
            }
            Gradient(g, Rect(0, 0, _w, _h * 0.3f), Color.FromArgb(18, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));

            float radius = _big ? 20 : 10;
            if (_big)
            {
                // cornice a gradini: filo d'oro, poi un bordo più chiaro in basso che fa sembrare il pannello incassato
                var rim = Grow(_inset, 7);
                using (var lip = Round(rim, 26)) Gradient(g, lip, C("lip1"), C("lip2"));
                Frame(g, Grow(rim, 1.5f), 27.5f, 1.5f, Color.FromArgb(178, edge));
                Frame(g, rim, 26, 2.5f, gold);
            }
            var state = g.Save();
            using (var inner = Round(_inset, radius)) g.SetClip(inner, CombineMode.Intersect);
            // tela intrecciata
            var cloth = _big ? Rect(_inset.X, _inset.Y, _inset.Width, _glass.Y - _inset.Y) : _inset;
            Fill(g, cloth, C("cloth2"));
            using (var thread = new SolidBrush(C("cloth1")))
                for (float y = cloth.Y; y < cloth.Bottom; y += 8)
                {
                    g.FillRectangle(thread, cloth.X, y + 1, cloth.Width, 2);
                    for (float x = cloth.X - 3; x < cloth.Right; x += 8)
                    {
                        g.FillRectangle(thread, x, y + 5, 6, 2);
                        g.FillRectangle(thread, x + 6, y + 4, 2, 4);
                    }
                }
            if (_big)
            {
                Fill(g, _glass, C("glass"));
                // righe dorate ai lati della scala, dietro le manopole
                var gilt = Color.FromArgb(140, Dark ? gold : C("line"));
                for (float y = _glass.Y + 10; y <= _glass.Y + 78; y += 8.5f)
                {
                    Line(g, _glass.X, y, _glass.X + 78, y, 1, gilt);
                    Line(g, _glass.Right - 78, y, _glass.Right, y, 1, gilt);
                }
                foreach (var c in new[] { _volumeKnob, _stationKnob })
                    using (var disc = Circle(c, _knobR + 16)) Fill(g, disc, C("glass"));
                // barra dorata a più fili tra la tela e il vetro
                var bar = Rect(_inset.X, _glass.Y - 9, _inset.Width, 11);
                using (var brush = Down(bar, (0, Blend(gold, edge, 0.45)), (0.33f, Blend(gold, Color.White, 0.35)), (0.67f, gold), (1, Blend(gold, edge, 0.5)))) g.FillRectangle(brush, bar);
                foreach (float y in new[] { 0f, 3.5f, 7f, 10.2f }) Fill(g, Rect(bar.X, bar.Y + y, bar.Width, 0.8f), Color.FromArgb(140, edge));
                // la mensola dei tasti
                var shelf = Rect(_inset.X, _glass.Bottom, _inset.Width, 44);
                Gradient(g, shelf, C("lip1"), C("lip2"));
                Fill(g, Rect(shelf.X, shelf.Y - 1.5f, shelf.Width, 2), gold);
                Gradient(g, Rect(shelf.X, shelf.Y + 0.5f, shelf.Width, 8), Color.FromArgb(90, 0, 0, 0), clear);
            }
            // l'ombra della cornice sulla tela
            Gradient(g, Rect(_inset.X, _inset.Y, _inset.Width, _big ? 13 : 7), Color.FromArgb(102, 0, 0, 0), clear);
            g.Restore(state);
            Frame(g, _inset, radius, _big ? 1.5f : 2.5f, _big ? edge : gold);

            // copertina e targhetta poggiano sulla tela
            Shadow(g, d => Round(Grow(_plate, 1 + d), 6 + d), 5);
            Shadow(g, d => Round(Grow(_cover, 2 + d), 1 + d), 5);
            using (var plate = Round(_plate, 5)) Fill(g, plate, C("glass"));
            Frame(g, _plate, 5, 2.5f, gold);

            if (!_big) return;
            // il blocco d'avorio dei tasti, con le due alette
            RectangleF first = _keyRects[0], last = _keyRects[_keyRects.Length - 1];
            float l = first.X - 46, r = last.Right + 46, t = first.Y - 5, b = first.Bottom + 7;
            using (var block = new GraphicsPath())
            {
                block.AddLine(l, t, r, t);
                block.AddBezier(r, t, r - 1, t + 20, r - 8, b, r - 22, b);
                block.AddLine(r - 22, b, l + 22, b);
                block.AddBezier(l + 22, b, l + 8, b, l + 1, t + 20, l, t);
                block.CloseFigure();
                Gradient(g, block, C("knob1"), C("knob2"));
                using (var pen = new Pen(Color.FromArgb(204, edge), 1)) g.DrawPath(pen, block);
            }
            using (var f = Narrow(17)) Text_(g, "RadioTray", _w / 2 - 80, 160, _h - 19, f, true, C("badge"), 0);
        }

        /// <param name="ring">quante tacche della ghiera sono accese (0…1); negativo = ghiera senza valore</param>
        private void DrawKnob(Graphics g, PointF c, double degrees, double ring, string label)
        {
            Color gold = C("gold"), edge = C("edge");
            PointF On(double angle, double radius) => new PointF((float)(c.X + Math.Cos(angle) * radius), (float)(c.Y + Math.Sin(angle) * radius));
            if (_big)
                for (int i = 0; i <= 30; i++)
                {
                    double a = (135 + 9 * i) * Math.PI / 180;
                    bool lit = ring >= 0 && i <= ring * 30 + 0.001;
                    PointF from = On(a, _knobR + 6.5), to = On(a, _knobR + (i % 5 == 0 ? 13 : 10.5));
                    Line(g, from.X, from.Y, to.X, to.Y, lit ? 1.8f : 1.2f, C(lit ? "ink" : ring < 0 ? "soft" : "line"));
                }
            Shadow(g, d => Circle(c, _knobR + 3 + d), 4);
            using (var p = Circle(c, _knobR + 4)) Fill(g, p, edge);
            // anello di metallo, corpo d'avorio e cappuccio appena incavato
            using (var p = Circle(c, _knobR + 3)) Gradient(g, p, Blend(gold, Color.White, 0.5), Blend(gold, edge, 0.45));
            using (var p = Circle(c, _knobR))
            using (var brush = new PathGradientBrush(p) { CenterPoint = new PointF(c.X - _knobR * 0.25f, c.Y - _knobR * 0.4f), CenterColor = C("knob1"), SurroundColors = new[] { C("knob2") } })
                g.FillPath(brush, p);
            using (var p = Circle(c, _knobR * 0.64f))
            {
                Gradient(g, p, C("knob2"), C("knob1"));
                using (var pen = new Pen(Color.FromArgb(64, C("key")), 0.8f)) g.DrawPath(pen, p);
            }
            double m = degrees * Math.PI / 180;
            using (var pen = new Pen(Color.FromArgb(199, 46, 28), _big ? 3 : 2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(pen, On(m, _knobR * 0.72), On(m, _knobR * 0.92));
            if (_big) using (var f = Narrow(13)) Text_(g, label, c.X - 45, 90, c.Y + _knobR + 22, f, true, C("ink"), 0);
        }

        private void DrawKeyIcon(Graphics g, string key, float x, float y, Color color)
        {
            using (var p = new GraphicsPath(FillMode.Winding))
            {
                if (key == "play")
                {
                    if (Active) { p.AddRectangle(Rect(x - 6, y - 7, 4, 14)); p.AddRectangle(Rect(x + 2, y - 7, 4, 14)); }
                    else p.AddPolygon(new[] { new PointF(x - 5, y - 8), new PointF(x + 8, y), new PointF(x - 5, y + 8) });
                }
                else if (key == "fav")
                {
                    p.AddPolygon(Enumerable.Range(0, 10).Select(i =>
                    {
                        double a = -Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? 8.6 : 3.6;
                        return new PointF((float)(x + Math.Cos(a) * r), (float)(y + 0.5 + Math.Sin(a) * r));
                    }).ToArray());
                    if (!Favorite) { using (var pen = new Pen(color, 1.4f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p); return; }
                    color = Color.FromArgb(201, 120, 12);
                }
                else
                {
                    float s = key == "next" ? 1 : -1;
                    p.AddPolygon(new[] { new PointF(x - 5 * s, y - 6.5f), new PointF(x + 4 * s, y), new PointF(x - 5 * s, y + 6.5f) });
                    p.AddRectangle(Rect(s > 0 ? x + 4 : x - 6.4f, y - 6.5f, 2.4f, 13));
                }
                Fill(g, p, color);
            }
        }

        private void DrawKeys(Graphics g)
        {
            RectangleF first = _keyRects[0], last = _keyRects[_keyRects.Length - 1];
            float o = _big ? 2 : 4;
            using (var bed = Round(Rect(first.X - o, first.Y - o + 1, last.Right - first.X + 2 * o, first.Height + 2 * o - 1), 4)) Fill(g, bed, C("edge"));
            using (var font = Narrow(14))
                for (int i = 0; i < _keys.Length; i++)
                {
                    string key = _keys[i];
                    bool down = Down(key), on = Enabled_(key) || down;
                    var r = _keyRects[i];
                    if (down) r = Rect(r.X, r.Y + 3, r.Width, r.Height - 3);
                    using (var shape = Round(r, 3))
                    {
                        using (var ivory = Down(r, (0, C("knob1")), (0.85f, C("knob2")), (1, C("edge")))) g.FillPath(ivory, shape);
                        if (down) Fill(g, shape, Color.FromArgb(30, 0, 0, 0));
                    }
                    var color = Color.FromArgb(on ? 255 : 97, C("key"));
                    float y = MidY(r) - 1;
                    string text = key == "follow" ? "Segui" : SeekMode && key == "prev" ? "−30" : SeekMode && key == "next" ? "+30" : null;
                    if (text != null) Text_(g, text, r.X, r.Width, y, font, true, color, 0);
                    else DrawKeyIcon(g, key, MidX(r), y, color);
                }
        }

        private void DrawDial(Graphics g)
        {
            Color line = C("line"), ink = C("ink"), soft = C("soft");
            Line(g, _x0 - 14, _dialY, _x1 + 14, _dialY, 1, line);
            var r = Shown();
            int ticks = Math.Max(2, r.length);
            for (int i = 0; i <= (ticks - 1) * 4; i++)
            {
                float x = _x0 + (_x1 - _x0) * i / ((ticks - 1) * 4);
                bool main = i % 4 == 0;
                Line(g, x, _dialY, x, _dialY + (main ? 8 : 4), main ? 1.5f : 1, main ? ink : line);
            }
            float needle = (float)(_x0 + (_x1 - _x0) * _needle);
            if (_needle >= 0) Fill(g, Rect(needle - 1.5f, _dialY - 9, 3, _big ? 73 : 24), C("needle"));
            if (!_big) return;
            using (Font normal = Narrow(13), strong = Narrow(14.5f), arrow = Narrow(16))
            {
                // ci sono altre stazioni oltre i bordi della scala
                if (r.start > 0) Text_(g, "‹", _x0 - 28, 12, _dialY - 1, arrow, true, soft, 0);
                if (r.start + r.length < Stations.Count) Text_(g, "›", _x1 + 16, 12, _dialY - 1, arrow, true, soft, 0);
                int chosen = _pending >= 0 ? _pending : Current;
                for (int pass = 0; pass < 2; pass++)   // prima gli sfondi (la lancetta passa dietro ai nomi), poi i nomi
                    for (int i = 0; i < r.length; i++)
                    {
                        bool on = r.start + i == chosen;
                        string name = RadioDial.ShortName(Stations[r.start + i]);
                        var font = on ? strong : normal;
                        var n = PlacedName(i, r);
                        if (on) n = Rect(n.X - 10, n.Y, n.Width + 20, n.Height);
                        if (pass == 1) { Text_(g, name, n.X, n.Width, MidY(n), font, true, on ? ink : soft, 0); continue; }
                        float half = Math.Min(n.Width, Measure(name, font, true)) / 2 + 3;
                        if (_needle < 0 || Math.Abs(needle - MidX(n)) >= half + 1.5f) continue;
                        // copre la lancetta per intero, anche quando il nome ne tocca solo il bordo
                        float left = Math.Min(MidX(n) - half, needle - 2), right = Math.Max(MidX(n) + half, needle + 2);
                        Fill(g, Rect(left, n.Y, right - left, n.Height), C("glass"));
                    }
            }
        }

        private void DrawScale(Graphics g)
        {
            Color line = C("line"), soft = C("soft");
            float y = _scaleRect.Bottom - 4, x = _scaleRect.X, w = _scaleRect.Width;
            Line(g, x, y, x + w, y, 1, line);
            for (int i = 0; i <= 4; i++) Line(g, x + w * i / 4, y - 5, x + w * i / 4, y, 1, line);
            float mx = (float)(x + w * Math.Max(0, Math.Min(1, _drag == "scale" ? _dragValue : ScaleAt)));
            using (var p = new GraphicsPath())
            {
                p.AddPolygon(new[] { new PointF(mx, y), new PointF(mx - 5, y - 10), new PointF(mx + 5, y - 10) });
                Fill(g, p, C("needle"));
            }
            using (var f = Narrow(12.5f))
            {
                Text_(g, ScaleStart, x - 48, 42, y - 3, f, true, soft, 1);
                Text_(g, ScaleEnd, x + w + 6, 42, y - 3, f, true, soft, -1);
            }
        }

        private void DrawPlate(Graphics g)
        {
            Color ink = C("ink"), soft = C("soft");
            float x = _plate.X + (_big ? 16 : 10), w = _plate.Width - (_big ? 32 : 20);
            if (_big)
            {
                // "Radio 105 · FM 96.1 · Tutto Esaurito": il nome in evidenza, il resto sulla riga sotto
                int dot = Station.IndexOf(" · ", StringComparison.Ordinal);
                string name = dot < 0 ? Station : Station.Substring(0, dot), rest = dot < 0 ? "" : Station.Substring(dot + 3);
                float y = MidY(_plate) - 65;
                using (Font title = Narrow(25), artist = Plain(16), station = Plain(13.5f, true), small = Plain(13))
                {
                    Text_(g, Title, x, w, y + 27, title, true, ink, -1);
                    Text_(g, RadioDial.FitLine(Artist, s => Measure(s, artist, false) <= w), x, w, y + 54, artist, false, ink, -1);
                    Text_(g, name, x, w, y + 86, station, false, ink, -1);
                    Text_(g, RadioDial.FitStation(rest, s => Measure(s, small, false) <= w), x, w, y + 106, small, false, soft, -1);
                }
            }
            else
                using (Font title = Narrow(19), artist = Plain(12.5f), station = Plain(11.5f))
                {
                    Text_(g, Title, x, w, _plate.Y + 17, title, true, ink, -1);
                    Text_(g, RadioDial.FitLine(Artist, s => Measure(s, artist, false) <= w), x, w, _plate.Y + 37, artist, false, ink, -1);
                    Text_(g, RadioDial.FitStation(Station, s => Measure(s, station, false) <= w), x, w, _plate.Y + 54, station, false, soft, -1);
                }
        }

        private void DrawCover(Graphics g)
        {
            Fill(g, _cover, C("knob1"));
            if (Artwork != null)
            {
                float k = Math.Min(_cover.Width / Artwork.Width, _cover.Height / Artwork.Height), w = Artwork.Width * k, h = Artwork.Height * k;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(Artwork, Rect(MidX(_cover) - w / 2, MidY(_cover) - h / 2, w, h));
                g.PixelOffsetMode = PixelOffsetMode.Half;
            }
            using (var pen = new Pen(C("gold"), 2.5f)) g.DrawRectangle(pen, _cover.X - 1.25f, _cover.Y - 1.25f, _cover.Width + 2.5f, _cover.Height + 2.5f);
        }

        private static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Width < 10 || Height < 10) { g.Clear(C("wood1")); return; }
            if (_backdrop == null || _backdropDark != Dark)
            {
                _backdrop?.Dispose();
                _backdrop = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                _backdropDark = Dark;
                using (var b = Graphics.FromImage(_backdrop))
                {
                    b.Clear(C("wood1"));
                    Prepare(b);
                    b.ScaleTransform(_scale, _scale);
                    DrawBackdrop(b);
                }
            }
            g.DrawImageUnscaled(_backdrop, 0, 0);
            Prepare(g);
            g.ScaleTransform(_scale, _scale);
            DrawCover(g);
            DrawPlate(g);
            if (DialVisible) DrawDial(g);
            if (ScaleVisible) DrawScale(g);
            DrawKnob(g, _volumeKnob, 135 + 2.7 * Volume, Volume / 100.0, $"Volume {Volume}%");
            if (_big)
            {
                DrawKnob(g, _stationKnob, _needle >= 0 ? 135 + 270 * _needle : 135, -1, "Stazioni");
                bool update = UpdateTitle.Length > 0;
                using (var f = update ? Narrow(14) : Plain(10.5f))
                    Text_(g, update ? UpdateTitle : Version, _updateRect.X, _updateRect.Width, MidY(_updateRect), f, update, C("badge"), 1);
            }
            DrawKeys(g);
        }

        #endregion

        #region Lettori di schermo

        protected override AccessibleObject CreateAccessibilityInstance() => new Reader(this);

        private sealed class Reader : ControlAccessibleObject
        {
            private readonly RadioView _v;
            public Reader(RadioView v) : base(v) { _v = v; }
            public override AccessibleRole Role => AccessibleRole.Grouping;
            public override int GetChildCount() => _v._keys.Length;
            public override AccessibleObject GetChild(int i) => i >= 0 && i < _v._keys.Length ? new Key(_v, this, i) : null;
        }

        private sealed class Key : AccessibleObject
        {
            private readonly RadioView _v;
            private readonly AccessibleObject _parent;
            private readonly int _i;
            public Key(RadioView v, AccessibleObject parent, int i) { _v = v; _parent = parent; _i = i; }
            private string Name_ => _v._keys[Math.Min(_i, _v._keys.Length - 1)];
            public override string Name { get => _v.Describe(Name_); set { } }
            public override AccessibleRole Role => AccessibleRole.PushButton;
            public override AccessibleObject Parent => _parent;
            public override string DefaultAction => "Premi";
            public override AccessibleStates State => _v.Enabled_(Name_) ? (_v.Down(Name_) ? AccessibleStates.Pressed : AccessibleStates.Default) : AccessibleStates.Unavailable;
            public override void DoDefaultAction() { if (_v.Enabled_(Name_)) _v.Pressed?.Invoke(Name_); }
            public override Rectangle Bounds
            {
                get
                {
                    var r = _v._keyRects[Math.Min(_i, _v._keyRects.Length - 1)];
                    return _v.RectangleToScreen(Rectangle.Round(Rect(r.X * _v._scale, r.Y * _v._scale, r.Width * _v._scale, r.Height * _v._scale)));
                }
            }
        }

        #endregion
    }
}
