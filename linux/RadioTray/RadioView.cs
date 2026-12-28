using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace RadioTray
{
    /// <summary>
    /// La finestra In riproduzione come una radio d'epoca: legno, tela, vetro con la scala delle stazioni e la lancetta, due
    /// manopole (volume e stazioni) e i tasti. È lo stesso disegno di windows/RadioTray/RadioView.cs e src/RTRadioView.m, con le
    /// stesse misure: le modifiche vanno fatte in tutti e tre. Si impostano le proprietà e si chiama Reload.
    /// </summary>
    internal sealed class RadioView : Control
    {
        /// <summary>"prev", "play", "next", "fav", "follow", "update"</summary>
        public event Action<string> Pressed;
        public event Action<int> VolumeChanged;
        public event Action<string> StationChosen;
        public event Action<double> SeekTo;
        /// <summary>Premuto fuori dai comandi: si sposta la finestra.</summary>
        public event Action<PointerPressedEventArgs> DragWindow;

        /// <summary>Lo stato è cambiato: lo mostra anche l'aspetto classico.</summary>
        public event Action Reloaded;

        /// <summary>Un comando o il volume scelti dall'aspetto classico, come se venissero da qui.</summary>
        public void Press(string key) { if (Enabled_(key)) Pressed?.Invoke(key); }
        public void Seek(double seconds) => SeekTo?.Invoke(seconds);
        public void PickVolume(int volume) => ChangeVolume(volume);

        public bool Dark, Active, Favorite, CanFavorite, HasStations = true, SeekMode;
        public string Title = "", Artist = "", Station = "", Version = "", UpdateTitle = "", ScaleStart = "", ScaleEnd = "";
        public Bitmap Artwork;
        public bool? Follow;                        // null nessun programma, false da seguire, true seguito
        public int Volume;
        public IReadOnlyList<string> Stations = new string[0];
        public int Current = -1;
        /// <summary>Seconda scala: il programma in onda (ScaleSeconds 0) o la puntata (durata: ci si può spostare). Negativo = niente scala.</summary>
        public double ScaleAt = -1, ScaleSeconds;

        private static readonly string[] BigKeys = { "prev", "play", "next", "fav", "follow" }, SmallKeys = { "prev", "play", "next", "fav" };

        // geometria in coordinate "di progetto", poi moltiplicate per _scale
        private bool _big;
        private double _scale = 1, _w, _h, _x0, _x1, _dialY, _knobR;
        private Rect _inset, _cover, _plate, _glass, _scaleRect, _versionRect;
        private Point _volumeKnob, _stationKnob;
        private string[] _keys = BigKeys;
        private Rect[] _keyRects = new Rect[0];
        private RenderTargetBitmap _backdrop;
        private (bool dark, Size size, double scaling) _backdropFor;

        private double _needle = -1;                // 0…1 lungo la scala, negativo = nascosta
        private readonly DispatcherTimer _animation = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        private readonly DispatcherTimer _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };   // con la rotella la radio cambia quando ci si ferma
        private string _drag, _tip;
        private bool _dragInside, _pendingFromKnob;
        private Point _dragLast;
        private double _dragValue, _wheel;
        private int _pending = -1;
        private readonly Dictionary<string, double> _widths = new Dictionary<string, double>();

        public RadioView()
        {
            Focusable = true;
            _animation.Tick += (s, e) => Animate();
            _settle.Tick += (s, e) => { _settle.Stop(); CommitStation(); };
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            _animation.Stop();
            _settle.Stop();
            _backdrop?.Dispose();
            _backdrop = null;
            base.OnDetachedFromVisualTree(e);
        }

        protected override Size ArrangeOverride(Size size)
        {
            ComputeLayout(size);
            InvalidateVisual();
            return size;
        }

        #region Geometria

        private void ComputeLayout(Size size)
        {
            double W = Math.Max(50, size.Width), H = Math.Max(30, size.Height);
            _big = W >= 480 && H >= 298;
            _scale = _big ? Math.Min(W / 600, H / 372) : Math.Min(W / 440, H / 170);
            _w = W / _scale;
            _h = H / _scale;
            if (_big)
            {
                _inset = new Rect(18, 16, _w - 36, _h - 54);
                double cloth = _inset.Height - 156, side = Math.Min(cloth - 32, (_w - 36) * 0.42), top = 16 + cloth;
                _cover = new Rect(38, 16 + (cloth - side) / 2, side, side);
                _plate = new Rect(_cover.Right + 20, _cover.Y, _w - 36 - _cover.Right - 20, side);
                _glass = new Rect(18, top, _w - 36, 112);
                _x0 = 142;
                _x1 = _w - 142;
                _dialY = top + 15;
                _knobR = 24;
                _volumeKnob = new Point(61, top + 46);
                _stationKnob = new Point(_w - 61, top + 46);
                _scaleRect = new Rect(_x0 + 16, top + 82, _x1 - _x0 - 32, 16);
                _versionRect = new Rect(_w - 218, _h - 32, 200, 24);
                _keys = BigKeys;
                PlaceKeys(new Rect((_w - 330) / 2, top + 119, 330, 28));
            }
            else
            {
                _inset = new Rect(10, 10, _w - 20, _h - 20);
                double side = Math.Min(_h - 44, _w * 0.4), x = 22 + side + 14;
                _cover = new Rect(22, (_h - side) / 2, side, side);
                _plate = new Rect(x, 20, _w - 20 - x, _h - 74);
                _glass = default;
                _x0 = x + 20;
                _x1 = _w - 40;
                _dialY = _plate.Bottom - 22;
                _knobR = 13;
                _volumeKnob = new Point(_w - 44, _h - 32);
                _scaleRect = new Rect(x + 46, _plate.Bottom - 26, _plate.Width - 92, 16);
                _versionRect = default;
                _keys = SmallKeys;
                PlaceKeys(new Rect(x + 6, _h - 44, _w - 76 - x, 24));
            }
        }

        private void PlaceKeys(Rect r)
        {
            const double gap = 3;
            double w = (r.Width - gap * (_keys.Length - 1)) / _keys.Length;
            _keyRects = _keys.Select((k, i) => new Rect(r.X + i * (w + gap), r.Y, w, r.Height)).ToArray();
        }

        private Rect KnobRect(Point c) { double d = _knobR + (_big ? 13 : 5); return new Rect(c.X - d, c.Y - d, 2 * d, 2 * d); }
        private Rect DialRect => new Rect(_x0 - 24, _dialY - 10, _x1 - _x0 + 48, _big ? 76 : 24);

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

        private double SlotX(int slot, int count) => count < 2 ? (_x0 + _x1) / 2 : _x0 + (_x1 - _x0) * slot / (count - 1);

        private Rect NameRect(int slot, int count)
        {
            double step = count < 2 ? 200 : (_x1 - _x0) / (count - 1), w = Math.Min(118, 3 * step - 4);
            return new Rect(SlotX(slot, count) - w / 2, _dialY + 10 + 18 * (slot % 3), w, 18);
        }

        /// <summary>Il posto del nome, scostato dalla lancetta (dove si fermerà) se la tocca appena.</summary>
        private Rect PlacedName(int slot, (int start, int length) r)
        {
            var n = NameRect(slot, r.length);
            int at = (_pending >= 0 ? _pending : Current) - r.start;
            if (at < 0 || at >= r.length || at == slot) return n;
            double Half(int i) => Math.Min(n.Width, NameWidth(Stations[r.start + i])) / 2;
            int beside = slot + (slot < at ? -3 : 3);   // il nome accanto sulla stessa riga, dalla parte opposta alla lancetta
            double room = beside < 0 || beside >= r.length ? 12 : Math.Abs(SlotX(beside, r.length) - n.Center.X) - Half(slot) - Half(beside) - 6;
            return n.Translate(new Vector(RadioDial.Nudge(n.Center.X, Half(slot), SlotX(at, r.length), room), 0));
        }

        private double NameWidth(string station)
        {
            if (!_widths.TryGetValue(station, out double w)) _widths[station] = w = Measure(RadioDial.ShortName(station), Narrow, 13);
            return w;
        }

        /// <summary>La stazione più vicina al punto: prima il nome sotto il mouse, poi la tacca.</summary>
        private int StationAt(Point p)
        {
            var r = Shown();
            if (r.length == 0) return -1;
            if (_big)
                for (int i = 0; i < r.length; i++)
                {
                    var n = PlacedName(i, r);
                    double w = Math.Min(n.Width, NameWidth(Stations[r.start + i])) + 6;
                    if (new Rect(n.Center.X - w / 2, n.Y, w, n.Height).Contains(p)) return r.start + i;
                }
            if (r.length == 1) return r.start;
            double f = Math.Clamp((p.X - _x0) / (_x1 - _x0), 0, 1);
            return r.start + (int)Math.Round(f * (r.length - 1));
        }

        // nella forma compatta c'è posto per una scala sola: con una puntata, quella del tempo
        private bool ScaleVisible => ScaleAt >= 0 && (_big || ScaleSeconds > 0);
        private bool DialVisible => _big || !ScaleVisible;

        /// <summary>Il centro di un comando nella vista (per le prove): i nomi dei tasti, "volume", "stations", "station:nome", "scale:0.5".</summary>
        public Point? PointFor(string control)
        {
            int key = Array.IndexOf(_keys, control);
            if (key >= 0) return _keyRects[key].Center * _scale;
            if (control == "volume") return _volumeKnob * _scale;
            if (control == "update" && _big) return new Point(_versionRect.Right - 30, _versionRect.Center.Y) * _scale;
            if (control == "stations" && _big) return _stationKnob * _scale;
            if (control.StartsWith("scale:"))
                return new Point(_scaleRect.X + _scaleRect.Width * double.Parse(control.Substring(6), CultureInfo.InvariantCulture), _scaleRect.Center.Y) * _scale;
            if (control.StartsWith("station:"))
            {
                var r = Shown();
                int i = Stations.ToList().IndexOf(control.Substring(8)) - r.start;
                if (i < 0 || i >= r.length) return null;
                return (_big ? PlacedName(i, r).Center : new Point(SlotX(i, r.length), _dialY)) * _scale;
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
            AutomationProperties.SetName(this, string.Join(", ", new[] { "Radio", Title, Artist, Station }.Where(s => !string.IsNullOrEmpty(s))));
            InvalidateVisual();
            Reloaded?.Invoke();
        }

        private double NeedleTarget()
        {
            int i = _pending >= 0 ? _pending : Current;
            var r = Shown();
            if (i < r.start || i >= r.start + r.length) return -1;
            return r.length < 2 ? 0.5 : (double)(i - r.start) / (r.length - 1);
        }

        /// <summary>La lancetta scorre fino alla stazione scelta.</summary>
        private void MoveNeedle()
        {
            double target = NeedleTarget();
            if (_needle < 0 || target < 0 || !IsEffectivelyVisible) { _animation.Stop(); _needle = target; return; }
            if (Math.Abs(_needle - target) >= 0.001) _animation.Start();
        }

        private void Animate()
        {
            double goal = NeedleTarget();
            _needle += (goal - _needle) * 0.3;
            if (goal < 0 || Math.Abs(goal - _needle) < 0.002) { _needle = goal; _animation.Stop(); }
            InvalidateVisual();
        }

        public bool Enabled_(string key)
        {
            switch (key)
            {
                case "prev": case "next": return HasStations || SeekMode;
                case "fav": return CanFavorite && !Favorite;
                case "follow": return Follow.HasValue;
                case "update": return UpdateTitle.Length > 0;
                default: return true;
            }
        }

        /// <summary>I tasti che restano abbassati, come nelle radio vere.</summary>
        public bool Down(string key) => (_dragInside && _drag == key) || (key == "play" && Active) || (key == "fav" && Favorite) || (key == "follow" && Follow == true);

        public string Describe(string key)
        {
            switch (key)
            {
                case "prev": return SeekMode ? "Indietro di 30 secondi" : "Stazione precedente (Ctrl+Alt+Pag↑)";
                case "next": return SeekMode ? "Avanti di 30 secondi" : "Stazione successiva (Ctrl+Alt+Pag↓)";
                case "play": return (Active ? "Spegni" : "Accendi") + " (Ctrl+Alt+P)";
                case "fav": return Favorite ? "Già nei brani preferiti" : "Aggiungi ai brani preferiti (Ctrl+Alt+B)";
                case "update": return "Scarica la nuova versione";
                default: return Follow == true ? "Programma seguito: ti avviso prima che inizi (clic: non seguire più)" : "Segui questo programma: ti avviso prima che inizi";
            }
        }

        private string TipAt(Point p)
        {
            for (int i = 0; i < _keys.Length; i++) if (_keyRects[i].Contains(p)) return Enabled_(_keys[i]) || Down(_keys[i]) ? Describe(_keys[i]) : "";
            if (Enabled_("update") && _versionRect.Contains(p)) return Describe("update");
            if (KnobRect(_volumeKnob).Contains(p)) return $"Volume {Volume}%: trascina o usa la rotella";
            if (_big && KnobRect(_stationKnob).Contains(p)) return "Stazioni: trascina o usa la rotella";
            if (ScaleVisible && ScaleSeconds > 0 && _scaleRect.Contains(p)) return "Clic o trascina per saltare a un punto della puntata";
            if (_plate.Contains(p) && !(DialVisible && !_big && DialRect.Contains(p)))
                return string.Join("\n", new[] { Title, Artist, Station }.Where(s => !string.IsNullOrEmpty(s)));
            return "";
        }

        #endregion

        #region Mouse e tastiera

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            Focus();
            var p = e.GetPosition(this) / _scale;
            _drag = null;
            _dragLast = p;
            _dragInside = false;
            _settle.Stop();
            _pending = -1;
            _wheel = 0;
            ToolTip.SetIsOpen(this, false);
            for (int i = 0; i < _keys.Length; i++)
            {
                if (!_keyRects[i].Contains(p)) continue;
                if (Enabled_(_keys[i])) { _drag = _keys[i]; _dragInside = true; e.Pointer.Capture(this); InvalidateVisual(); }
                e.Handled = true;
                return;
            }
            if (KnobRect(_volumeKnob).Contains(p)) { _drag = "volume"; _dragValue = Volume; }
            else if (_big && Stations.Count > 0 && KnobRect(_stationKnob).Contains(p)) { _drag = "stations"; _dragValue = 0; }
            else if (ScaleVisible && ScaleSeconds > 0 && _scaleRect.Inflate(new Thickness(6, 4)).Contains(p)) { _drag = "scale"; DragTo(p); }
            else if (DialVisible && Stations.Count > 0 && DialRect.Contains(p)) { _drag = "dial"; DragTo(p); }
            else if (Enabled_("update") && _versionRect.Contains(p)) { _drag = "update"; _dragInside = true; }
            else { DragWindow?.Invoke(e); return; }
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var p = e.GetPosition(this) / _scale;
            if (_drag != null) { DragTo(p); return; }
            string tip = TipAt(p);
            if (tip == _tip) return;
            _tip = tip;
            ToolTip.SetIsOpen(this, false);
            ToolTip.SetTip(this, tip.Length > 0 ? tip : null);
        }

        private void DragTo(Point p)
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
                    _dragValue = Math.Clamp((p.X - _scaleRect.X) / _scaleRect.Width, 0, 1);
                    InvalidateVisual();
                    break;
                default:
                    int key = Array.IndexOf(_keys, _drag);
                    bool inside = (key < 0 ? _versionRect : _keyRects[key]).Contains(p);
                    if (inside != _dragInside) { _dragInside = inside; InvalidateVisual(); }
                    break;
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (e.InitialPressMouseButton != MouseButton.Left) return;
            string drag = _drag;
            bool inside = _dragInside;
            _drag = null;
            _dragInside = false;
            e.Pointer.Capture(null);
            InvalidateVisual();
            if (drag == "dial" || drag == "stations") CommitStation();
            else if (drag == "scale") { ScaleAt = _dragValue; SeekTo?.Invoke(_dragValue * ScaleSeconds); }
            else if (inside) Pressed?.Invoke(drag);
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            var p = e.GetPosition(this) / _scale;
            bool volume = KnobRect(_volumeKnob).Contains(p);
            if (!volume && !(_big && Stations.Count > 0 && (KnobRect(_stationKnob).Contains(p) || DialRect.Contains(p)))) return;
            e.Handled = true;
            _wheel += e.Delta.Y * (volume ? 5 : 1);   // uno scatto: volume 5, una stazione
            int whole = (int)_wheel;
            _wheel -= whole;
            if (whole == 0) return;
            if (volume) { ChangeVolume(Volume + whole); return; }
            StepStation(whole);
            _settle.Stop();
            _settle.Start();
        }

        /// <summary>Spazio accende e spegne, ← → stazione (o ±30 secondi), ↑ ↓ volume.</summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyModifiers != KeyModifiers.None) return;
            switch (e.Key)
            {
                case Key.Space: Pressed?.Invoke("play"); break;
                case Key.Left: if (Enabled_("prev")) Pressed?.Invoke("prev"); break;
                case Key.Right: if (Enabled_("next")) Pressed?.Invoke("next"); break;
                case Key.Up: ChangeVolume(Volume + 5); break;
                case Key.Down: ChangeVolume(Volume - 5); break;
                default: return;
            }
            e.Handled = true;
        }

        private void ChangeVolume(double value)
        {
            _dragValue = Math.Clamp(value, 0, 100);
            int v = (int)Math.Round(_dragValue);
            if (v == Volume) return;
            Volume = v;
            InvalidateVisual();
            VolumeChanged?.Invoke(v);
        }

        private void StepStation(int steps)
        {
            if (steps == 0 || Stations.Count == 0) return;
            int from = _pending >= 0 ? _pending : Current;
            int to = from < 0 ? (steps > 0 ? 0 : Stations.Count - 1) : from + steps;
            _pendingFromKnob = true;
            _pending = Math.Clamp(to, 0, Stations.Count - 1);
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

        #endregion

        #region Disegno

        private Color C(string name)
        {
            var (r, g, b) = MonthSkin.Rgb(RadioDial.Colors(Dark)[name]);
            return Color.FromRgb((byte)r, (byte)g, (byte)b);
        }

        private static Color A(int alpha, Color c) => Color.FromArgb((byte)alpha, c.R, c.G, c.B);
        private static Color A(int alpha, int r, int g, int b) => Color.FromArgb((byte)alpha, (byte)r, (byte)g, (byte)b);
        private static Color Blend(Color a, Color b, double f) =>
            Color.FromRgb((byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));

        // Barlow Condensed sta nel pacchetto (licenza OFL): le distribuzioni non hanno tutte un carattere stretto
        private static readonly Typeface Narrow = new Typeface(new FontFamily("avares://radiotray/Caratteri#Barlow Condensed"), FontStyle.Normal, FontWeight.SemiBold);
        private static readonly Typeface Plain = new Typeface(FontFamily.Default), Semibold = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        private const double Larger = 1.12;   // a parità di misura Barlow è più minuto

        private static FormattedText Format(string s, Typeface face, double size, IBrush brush) =>
            new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, face == Narrow ? size * Larger : size, brush);

        private static double Measure(string s, Typeface face, double size) => string.IsNullOrEmpty(s) ? 0 : Format(s, face, size, Brushes.Black).WidthIncludingTrailingWhitespace;

        /// <summary>Una riga di testo, troncata se non ci sta; middle è il centro delle maiuscole. align: -1 sinistra, 0 centro, 1 destra.</summary>
        private static void Text(DrawingContext g, string s, double x, double width, double middle, Typeface face, double size, Color color, int align)
        {
            if (string.IsNullOrEmpty(s) || width < 4) return;
            s = s.Replace('\n', ' ');
            if (Measure(s, face, size) > width)
            {
                int lo = 0, hi = s.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (Measure(s.Substring(0, mid).TrimEnd() + "…", face, size) <= width) lo = mid; else hi = mid - 1;
                }
                if (lo > 0 && char.IsHighSurrogate(s[lo - 1])) lo--;
                s = s.Substring(0, lo).TrimEnd() + "…";
            }
            var t = Format(s, face, size, new SolidColorBrush(color));
            double w = t.WidthIncludingTrailingWhitespace, left = align < 0 ? x : align > 0 ? x + width - w : x + (width - w) / 2;
            g.DrawText(t, new Point(left, middle + (face == Narrow ? size * Larger : size) * 0.355 - t.Baseline));
        }

        private static void Fill(DrawingContext g, Rect r, Color c) => g.FillRectangle(new SolidColorBrush(c), r);
        private static void Round(DrawingContext g, Rect r, double radius, IBrush fill) => g.DrawRectangle(fill, null, new RoundedRect(r, Math.Max(0, radius)));
        private static void Frame(DrawingContext g, Rect r, double radius, double w, Color c) => g.DrawRectangle(null, new Pen(new SolidColorBrush(c), w), new RoundedRect(r, radius));
        private static void Line(DrawingContext g, double x1, double y1, double x2, double y2, double w, Color c) => g.DrawLine(new Pen(new SolidColorBrush(c), w), new Point(x1, y1), new Point(x2, y2));
        private static void Circle(DrawingContext g, Point c, double r, IBrush fill, IPen pen = null) => g.DrawEllipse(fill, pen, c, r, r);

        /// <summary>Sfumatura dall'alto in basso.</summary>
        private static LinearGradientBrush Down(params (double at, Color color)[] stops)
        {
            var b = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative) };
            foreach (var (at, color) in stops) b.GradientStops.Add(new GradientStop(color, at));
            return b;
        }

        private static void Gradient(DrawingContext g, Rect r, Color a, Color b) => g.FillRectangle(Down((0, a), (1, b)), r);

        private static StreamGeometry Shape(Action<StreamGeometryContext> draw)
        {
            var s = new StreamGeometry();
            using (var c = s.Open()) draw(c);
            return s;
        }

        private static StreamGeometry Polygon(IReadOnlyList<Point> points) => Shape(c =>
        {
            c.BeginFigure(points[0], true);
            for (int i = 1; i < points.Count; i++) c.LineTo(points[i]);
            c.EndFigure(true);
        });

        /// <summary>Ombra morbida: più sagome trasparenti una sull'altra.</summary>
        private static void Shadow(DrawingContext g, Action<double, IBrush> shape, double blur)
        {
            using (g.PushTransform(Matrix.CreateTranslation(0, 2)))
                for (double d = blur; d >= 0; d -= 1) shape(d, new SolidColorBrush(A(20, 0, 0, 0)));
        }

        /// <summary>Mobile, tela, vetro e profili: si ridisegnano solo quando cambiano dimensione o tema.</summary>
        private void DrawBackdrop(DrawingContext g)
        {
            Color gold = C("gold"), edge = C("edge"), clear = A(0, 0, 0, 0);
            Gradient(g, new Rect(-1, -1, _w + 2, _h + 2), C("wood1"), C("wood2"));
            double[] wave = { 3, -2, 4, -4, 2 };
            int n = 0;
            for (double y = 5; y < _h; y += 9, n++)
            {
                double q = wave[n % 5], at = y;
                g.DrawGeometry(null, new Pen(new SolidColorBrush(A(30 + 15 * (n % 3), C("grain"))), 1 + n % 2), Shape(c =>
                {
                    c.BeginFigure(new Point(0, at), false);
                    c.CubicBezierTo(new Point(_w * 0.3, at + q), new Point(_w * 0.6, at - q * 1.6), new Point(_w, at + q * 0.6));
                    c.EndFigure(false);
                }));
            }
            Gradient(g, new Rect(0, 0, _w, _h * 0.3), A(18, 255, 255, 255), A(0, 255, 255, 255));

            double radius = _big ? 20 : 10;
            if (_big)
            {
                // cornice a gradini: filo d'oro, poi un bordo più chiaro in basso che fa sembrare il pannello incassato
                var rim = _inset.Inflate(7);
                Round(g, rim, 26, Down((0, C("lip1")), (1, C("lip2"))));
                Frame(g, rim.Inflate(1.5), 27.5, 1.5, A(178, edge));
                Frame(g, rim, 26, 2.5, gold);
            }
            using (g.PushClip(new RoundedRect(_inset, radius)))
            {
                // tela intrecciata
                var cloth = _big ? new Rect(_inset.X, _inset.Y, _inset.Width, _glass.Y - _inset.Y) : _inset;
                Fill(g, cloth, C("cloth2"));
                Color thread = C("cloth1");
                for (double y = cloth.Y; y < cloth.Bottom; y += 8)
                {
                    Fill(g, new Rect(cloth.X, y + 1, cloth.Width, 2), thread);
                    for (double x = cloth.X - 3; x < cloth.Right; x += 8)
                    {
                        Fill(g, new Rect(x, y + 5, 6, 2), thread);
                        Fill(g, new Rect(x + 6, y + 4, 2, 4), thread);
                    }
                }
                if (_big)
                {
                    Fill(g, _glass, C("glass"));
                    // righe dorate ai lati della scala, dietro le manopole
                    var gilt = A(140, Dark ? gold : C("line"));
                    for (double y = _glass.Y + 10; y <= _glass.Y + 78; y += 8.5)
                    {
                        Line(g, _glass.X, y, _glass.X + 78, y, 1, gilt);
                        Line(g, _glass.Right - 78, y, _glass.Right, y, 1, gilt);
                    }
                    foreach (var c in new[] { _volumeKnob, _stationKnob }) Circle(g, c, _knobR + 16, new SolidColorBrush(C("glass")));
                    // barra dorata a più fili tra la tela e il vetro
                    var bar = new Rect(_inset.X, _glass.Y - 9, _inset.Width, 11);
                    g.FillRectangle(Down((0, Blend(gold, edge, 0.45)), (0.33, Blend(gold, Colors.White, 0.35)), (0.67, gold), (1, Blend(gold, edge, 0.5))), bar);
                    foreach (double y in new[] { 0, 3.5, 7, 10.2 }) Fill(g, new Rect(bar.X, bar.Y + y, bar.Width, 0.8), A(140, edge));
                    // la mensola dei tasti
                    var shelf = new Rect(_inset.X, _glass.Bottom, _inset.Width, 44);
                    Gradient(g, shelf, C("lip1"), C("lip2"));
                    Fill(g, new Rect(shelf.X, shelf.Y - 1.5, shelf.Width, 2), gold);
                    Gradient(g, new Rect(shelf.X, shelf.Y + 0.5, shelf.Width, 8), A(90, 0, 0, 0), clear);
                }
                // l'ombra della cornice sulla tela
                Gradient(g, new Rect(_inset.X, _inset.Y, _inset.Width, _big ? 13 : 7), A(102, 0, 0, 0), clear);
            }
            Frame(g, _inset, radius, _big ? 1.5 : 2.5, _big ? edge : gold);

            // copertina e targhetta poggiano sulla tela
            Shadow(g, (d, b) => Round(g, _plate.Inflate(1 + d), 6 + d, b), 5);
            Shadow(g, (d, b) => Round(g, _cover.Inflate(2 + d), 1 + d, b), 5);
            Round(g, _plate, 5, new SolidColorBrush(C("glass")));
            Frame(g, _plate, 5, 2.5, gold);

            if (!_big) return;
            // il blocco d'avorio dei tasti, con le due alette
            Rect first = _keyRects[0], last = _keyRects[_keyRects.Length - 1];
            double l = first.X - 46, r = last.Right + 46, t = first.Y - 5, bottom = first.Bottom + 7;
            g.DrawGeometry(Down((0, C("knob1")), (1, C("knob2"))), new Pen(new SolidColorBrush(A(204, edge)), 1), Shape(c =>
            {
                c.BeginFigure(new Point(l, t), true);
                c.LineTo(new Point(r, t));
                c.CubicBezierTo(new Point(r - 1, t + 20), new Point(r - 8, bottom), new Point(r - 22, bottom));
                c.LineTo(new Point(l + 22, bottom));
                c.CubicBezierTo(new Point(l + 8, bottom), new Point(l + 1, t + 20), new Point(l, t));
                c.EndFigure(true);
            }));
            Text(g, "RadioTray", _w / 2 - 80, 160, _h - 19, Narrow, 17, C("badge"), 0);
        }

        /// <param name="ring">quante tacche della ghiera sono accese (0…1); negativo = ghiera senza valore</param>
        private void DrawKnob(DrawingContext g, Point c, double degrees, double ring, string label)
        {
            Color gold = C("gold"), edge = C("edge");
            Point On(double angle, double radius) => new Point(c.X + Math.Cos(angle) * radius, c.Y + Math.Sin(angle) * radius);
            if (_big)
                for (int i = 0; i <= 30; i++)
                {
                    double a = (135 + 9 * i) * Math.PI / 180;
                    bool lit = ring >= 0 && i <= ring * 30 + 0.001;
                    Point from = On(a, _knobR + 6.5), to = On(a, _knobR + (i % 5 == 0 ? 13 : 10.5));
                    Line(g, from.X, from.Y, to.X, to.Y, lit ? 1.8 : 1.2, C(lit ? "ink" : ring < 0 ? "soft" : "line"));
                }
            Shadow(g, (d, b) => Circle(g, c, _knobR + 3 + d, b), 4);
            Circle(g, c, _knobR + 4, new SolidColorBrush(edge));
            // anello di metallo, corpo d'avorio e cappuccio appena incavato
            Circle(g, c, _knobR + 3, Down((0, Blend(gold, Colors.White, 0.5)), (1, Blend(gold, edge, 0.45))));
            var body = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.375, 0.3, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
            };
            body.GradientStops.Add(new GradientStop(C("knob1"), 0));
            body.GradientStops.Add(new GradientStop(C("knob2"), 1));
            Circle(g, c, _knobR, body);
            Circle(g, c, _knobR * 0.64, Down((0, C("knob2")), (1, C("knob1"))), new Pen(new SolidColorBrush(A(64, C("key"))), 0.8));
            double m = degrees * Math.PI / 180;
            g.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(199, 46, 28)), _big ? 3 : 2, lineCap: PenLineCap.Round), On(m, _knobR * 0.72), On(m, _knobR * 0.92));
            if (_big) Text(g, label, c.X - 45, 90, c.Y + _knobR + 22, Narrow, 13, C("ink"), 0);
        }

        private void DrawKeyIcon(DrawingContext g, string key, double x, double y, Color color)
        {
            var brush = new SolidColorBrush(color);
            if (key == "play")
            {
                if (Active) { g.FillRectangle(brush, new Rect(x - 6, y - 7, 4, 14)); g.FillRectangle(brush, new Rect(x + 2, y - 7, 4, 14)); }
                else g.DrawGeometry(brush, null, Polygon(new[] { new Point(x - 5, y - 8), new Point(x + 8, y), new Point(x - 5, y + 8) }));
            }
            else if (key == "fav")
            {
                var star = Polygon(Enumerable.Range(0, 10).Select(i =>
                {
                    double a = -Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? 8.6 : 3.6;
                    return new Point(x + Math.Cos(a) * r, y + 0.5 + Math.Sin(a) * r);
                }).ToArray());
                if (Favorite) g.DrawGeometry(new SolidColorBrush(Color.FromRgb(201, 120, 12)), null, star);
                else g.DrawGeometry(null, new Pen(brush, 1.4, lineJoin: PenLineJoin.Round), star);
            }
            else
            {
                double s = key == "next" ? 1 : -1;
                g.DrawGeometry(brush, null, Polygon(new[] { new Point(x - 5 * s, y - 6.5), new Point(x + 4 * s, y), new Point(x - 5 * s, y + 6.5) }));
                g.FillRectangle(brush, new Rect(s > 0 ? x + 4 : x - 6.4, y - 6.5, 2.4, 13));
            }
        }

        private void DrawKeys(DrawingContext g)
        {
            Rect first = _keyRects[0], last = _keyRects[_keyRects.Length - 1];
            double o = _big ? 2 : 4;
            Round(g, new Rect(first.X - o, first.Y - o + 1, last.Right - first.X + 2 * o, first.Height + 2 * o - 1), 4, new SolidColorBrush(C("edge")));
            for (int i = 0; i < _keys.Length; i++)
            {
                string key = _keys[i];
                bool down = Down(key), on = Enabled_(key) || down;
                var r = _keyRects[i];
                if (down) r = new Rect(r.X, r.Y + 3, r.Width, r.Height - 3);
                Round(g, r, 3, Down((0, C("knob1")), (0.85, C("knob2")), (1, C("edge"))));
                if (down) Round(g, r, 3, new SolidColorBrush(A(30, 0, 0, 0)));
                var color = A(on ? 255 : 97, C("key"));
                double y = r.Center.Y - 1;
                string text = key == "follow" ? "Segui" : SeekMode && key == "prev" ? "−30" : SeekMode && key == "next" ? "+30" : null;
                if (text != null) Text(g, text, r.X, r.Width, y, Narrow, 14, color, 0);
                else DrawKeyIcon(g, key, r.Center.X, y, color);
            }
        }

        private void DrawDial(DrawingContext g)
        {
            Color line = C("line"), ink = C("ink"), soft = C("soft");
            Line(g, _x0 - 14, _dialY, _x1 + 14, _dialY, 1, line);
            var r = Shown();
            int ticks = Math.Max(2, r.length);
            for (int i = 0; i <= (ticks - 1) * 4; i++)
            {
                double x = _x0 + (_x1 - _x0) * i / ((ticks - 1) * 4);
                bool main = i % 4 == 0;
                Line(g, x, _dialY, x, _dialY + (main ? 8 : 4), main ? 1.5 : 1, main ? ink : line);
            }
            double needle = _x0 + (_x1 - _x0) * _needle;
            if (_needle >= 0) Fill(g, new Rect(needle - 1.5, _dialY - 9, 3, _big ? 73 : 24), C("needle"));
            if (!_big) return;
            // ci sono altre stazioni oltre i bordi della scala
            if (r.start > 0) Text(g, "‹", _x0 - 28, 12, _dialY - 1, Narrow, 16, soft, 0);
            if (r.start + r.length < Stations.Count) Text(g, "›", _x1 + 16, 12, _dialY - 1, Narrow, 16, soft, 0);
            int chosen = _pending >= 0 ? _pending : Current;
            for (int pass = 0; pass < 2; pass++)   // prima gli sfondi (la lancetta passa dietro ai nomi), poi i nomi
                for (int i = 0; i < r.length; i++)
                {
                    bool on = r.start + i == chosen;
                    string name = RadioDial.ShortName(Stations[r.start + i]);
                    double size = on ? 14.5 : 13;
                    var n = PlacedName(i, r);
                    if (on) n = n.Inflate(new Thickness(10, 0));
                    if (pass == 1) { Text(g, name, n.X, n.Width, n.Center.Y, Narrow, size, on ? ink : soft, 0); continue; }
                    double half = Math.Min(n.Width, Measure(name, Narrow, size)) / 2 + 3;
                    if (_needle < 0 || Math.Abs(needle - n.Center.X) >= half + 1.5) continue;
                    // copre la lancetta per intero, anche quando il nome ne tocca solo il bordo
                    double left = Math.Min(n.Center.X - half, needle - 2), right = Math.Max(n.Center.X + half, needle + 2);
                    Fill(g, new Rect(left, n.Y, right - left, n.Height), C("glass"));
                }
        }

        private void DrawScale(DrawingContext g)
        {
            Color line = C("line"), soft = C("soft");
            double y = _scaleRect.Bottom - 4, x = _scaleRect.X, w = _scaleRect.Width;
            Line(g, x, y, x + w, y, 1, line);
            for (int i = 0; i <= 4; i++) Line(g, x + w * i / 4, y - 5, x + w * i / 4, y, 1, line);
            double mx = x + w * Math.Clamp(_drag == "scale" ? _dragValue : ScaleAt, 0, 1);
            g.DrawGeometry(new SolidColorBrush(C("needle")), null, Polygon(new[] { new Point(mx, y), new Point(mx - 5, y - 10), new Point(mx + 5, y - 10) }));
            Text(g, ScaleStart, x - 48, 42, y - 3, Narrow, 12.5, soft, 1);
            Text(g, ScaleEnd, x + w + 6, 42, y - 3, Narrow, 12.5, soft, -1);
        }

        private void DrawPlate(DrawingContext g)
        {
            Color ink = C("ink"), soft = C("soft");
            double x = _plate.X + (_big ? 16 : 10), w = _plate.Width - (_big ? 32 : 20);
            Func<string, bool> Fits(double size) => s => Measure(s, Plain, size) <= w;
            if (_big)
            {
                // "Radio 105 · FM 96.1 · Tutto Esaurito": il nome in evidenza, il resto sulla riga sotto
                int dot = Station.IndexOf(" · ", StringComparison.Ordinal);
                string name = dot < 0 ? Station : Station.Substring(0, dot), rest = dot < 0 ? "" : Station.Substring(dot + 3);
                double y = _plate.Center.Y - 65;
                Text(g, Title, x, w, y + 27, Narrow, 25, ink, -1);
                Text(g, RadioDial.FitLine(Artist, Fits(16)), x, w, y + 54, Plain, 16, ink, -1);
                Text(g, name, x, w, y + 86, Semibold, 13.5, ink, -1);
                Text(g, RadioDial.FitStation(rest, Fits(13)), x, w, y + 106, Plain, 13, soft, -1);
            }
            else
            {
                Text(g, Title, x, w, _plate.Y + 17, Narrow, 19, ink, -1);
                Text(g, RadioDial.FitLine(Artist, Fits(12.5)), x, w, _plate.Y + 37, Plain, 12.5, ink, -1);
                Text(g, RadioDial.FitStation(Station, Fits(11.5)), x, w, _plate.Y + 54, Plain, 11.5, soft, -1);
            }
        }

        private void DrawCover(DrawingContext g)
        {
            Fill(g, _cover, C("knob1"));
            if (Artwork != null)
            {
                double k = Math.Min(_cover.Width / Artwork.Size.Width, _cover.Height / Artwork.Size.Height), w = Artwork.Size.Width * k, h = Artwork.Size.Height * k;
                using (g.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                    g.DrawImage(Artwork, new Rect(_cover.Center.X - w / 2, _cover.Center.Y - h / 2, w, h));
            }
            Frame(g, _cover.Inflate(1.25), 0, 2.5, C("gold"));
        }

        public override void Render(DrawingContext g)
        {
            if (Bounds.Width < 10 || Bounds.Height < 10) return;
            double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            var wanted = (Dark, Bounds.Size, scaling);
            if (_backdrop == null || _backdropFor != wanted)
            {
                _backdrop?.Dispose();
                _backdrop = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(Bounds.Width * scaling), (int)Math.Ceiling(Bounds.Height * scaling)), new Vector(96 * scaling, 96 * scaling));
                _backdropFor = wanted;
                using (var b = _backdrop.CreateDrawingContext())
                using (b.PushTransform(Matrix.CreateScale(_scale, _scale))) DrawBackdrop(b);
            }
            g.DrawImage(_backdrop, new Rect(_backdrop.Size));
            using (g.PushTransform(Matrix.CreateScale(_scale, _scale)))
            {
                DrawCover(g);
                DrawPlate(g);
                if (DialVisible) DrawDial(g);
                if (ScaleVisible) DrawScale(g);
                DrawKnob(g, _volumeKnob, 135 + 2.7 * Volume, Volume / 100.0, $"Volume {Volume}%");
                if (_big)
                {
                    DrawKnob(g, _stationKnob, _needle >= 0 ? 135 + 270 * _needle : 135, -1, "Stazioni");
                    bool update = UpdateTitle.Length > 0;
                    Text(g, update ? "⬆ " + UpdateTitle : Version, _versionRect.X, _versionRect.Width, _versionRect.Center.Y, update ? Narrow : Plain, update ? 14 : 10.5, C("badge"), 1);
                }
                DrawKeys(g);
            }
        }

        #endregion
    }
}
