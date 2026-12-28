using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadioTray
{
    /// <summary>
    /// L'altro aspetto della finestra In riproduzione: copertina, testi, pulsanti e volume, con i colori del mese o quelli del desktop.
    /// Come nella versione per Windows, rimpicciolendo spariscono nell'ordine
    /// le caselle (restano nel menu del tasto destro), qualità, stazione, artista e copertina.
    /// Lo stato è quello tenuto dalla RadioView, che resta la fonte unica anche quando non si vede.
    /// </summary>
    internal sealed class ClassicView : Canvas
    {
        public static readonly Size StartSize = new Size(480, 280), SmallestSize = new Size(260, 112);

        private static readonly Dictionary<string, Geometry> Shapes = new Dictionary<string, Geometry>
        {
            ["prev"] = Geometry.Parse("M0,0 H2.6 V13 H0 Z M12,0 V13 L3,6.5 Z"),
            ["next"] = Geometry.Parse("M9.4,0 H12 V13 H9.4 Z M0,0 L9,6.5 L0,13 Z"),
            ["play"] = Geometry.Parse("M0,0 L13,8 L0,16 Z"),
            ["pause"] = Geometry.Parse("M0,0 H4.2 V14 H0 Z M8,0 H12.2 V14 H8 Z"),
            ["follow"] = Geometry.Parse("M7,0 C4,0 2.5,2.5 2.5,5 V9 L0.5,11.5 H13.5 L11.5,9 V5 C11.5,2.5 10,0 7,0 Z M5,12.6 H9 C9,15 5,15 5,12.6 Z"),
            ["fav"] = Geometry.Parse("M" + string.Join(" L", Enumerable.Range(0, 10).Select(i =>
            {
                double a = -Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? 8.6 : 3.6;
                return FormattableString.Invariant($"{9 + Math.Cos(a) * r:0.##},{9 + Math.Sin(a) * r:0.##}");
            })) + " Z"),
        };

        private readonly RadioView _state;
        private readonly Border _band = new Border(), _cover = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true };
        private readonly Image _picture = new Image { Stretch = Stretch.Uniform };
        private readonly TextBlock _title = Line(17, FontWeight.Bold), _artist = Line(14), _station = Line(13), _quality = Line(13), _volumeLabel = Line(13), _volumeText = Line(13), _version = Line(11);
        private readonly Slider _volume = new Slider { Minimum = 0, Maximum = 100, SmallChange = 5, LargeChange = 10 };
        private readonly Dictionary<string, Button> _buttons = new Dictionary<string, Button>();
        private readonly TextBlock _position = Line(13), _duration = Line(13);
        private readonly SeekBar _bar = new SeekBar();
        public readonly CheckBox OnTop = Box("Sempre in primo piano", "La finestra resta sopra le altre"), AtLaunch = Box("Apri all'avvio", "Apre questa finestra ogni volta che parte RadioTray");
        private bool _updating;
        private MonthSkin _skin;

        private static TextBlock Line(double size, FontWeight weight = FontWeight.Normal) => new TextBlock
        {
            FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false,
        };

        private static CheckBox Box(string text, string tip)
        {
            var b = new CheckBox { Content = text, FontSize = 12.5, MinHeight = 0, MinWidth = 0, Padding = new Thickness(6, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(b, tip);
            return b;
        }

        public ClassicView(RadioView state)
        {
            _state = state;
            _volumeLabel.Text = "Volume";
            _volumeText.TextAlignment = TextAlignment.Right;
            _version.TextAlignment = TextAlignment.Right;
            _duration.TextAlignment = TextAlignment.Right;
            _bar.Picked += part => _state.Seek(part * _state.ScaleSeconds);
            ToolTip.SetTip(_bar, "Clic o trascina per saltare a un punto della puntata");
            _title.TextWrapping = TextWrapping.Wrap;
            _cover.Child = _picture;
            _cover.IsHitTestVisible = false;
            Children.AddRange(new Control[] { _band, _cover, _title, _artist, _station, _quality, _volumeLabel, _volume, _volumeText, _version, _position, _bar, _duration, OnTop, AtLaunch });
            foreach (string key in new[] { "fav", "prev", "play", "next", "follow" })
            {
                var b = new Button { Padding = default, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1) };
                string k = key;
                b.Click += (s, e) => _state.Press(k);
                _buttons[key] = b;
                Children.Add(b);
            }
            _volume.ValueChanged += (s, e) =>
            {
                _volumeText.Text = $"{e.NewValue:0}%";
                if (!_updating) _state.PickVolume((int)Math.Round(e.NewValue));
            };
            _version.PointerPressed += (s, e) => { _state.Press("update"); e.Handled = true; };
            _state.Reloaded += Refresh;
        }

        /// <summary>La skin del mese, null = i colori del desktop.</summary>
        public void Apply(MonthSkin skin)
        {
            _skin = skin;
            Background = skin == null ? null : B(skin.Background);
            if (skin == null) Background = Brushes.Transparent;   // così si può trascinare anche dallo sfondo
            _band.IsVisible = skin != null;
            _band.Background = skin == null ? null : B(skin.Bar);
            _cover.Background = skin == null ? new SolidColorBrush(Color.FromArgb(28, 128, 128, 128)) : B(skin.Cover);
            foreach (var t in new[] { _title, _artist, _volumeText, _position, _duration }) Paint(t, skin?.Text);
            foreach (var t in new[] { _station, _quality, _volumeLabel, _version }) { Paint(t, skin?.Muted); t.Opacity = skin == null ? 0.7 : 1; }
            foreach (string part in new[] { "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed", "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed" })
                if (skin == null) _volume.Resources.Remove(part); else _volume.Resources[part] = B(skin.Accent);
            foreach (string part in new[] { "SliderTrackFill", "SliderTrackFillPointerOver", "SliderTrackFillPressed" })
                if (skin == null) _volume.Resources.Remove(part); else _volume.Resources[part] = B(skin.ButtonBorder);
            foreach (var box in new[] { OnTop, AtLaunch })
                foreach (string state in new[] { "", "PointerOver", "Pressed" })
                    foreach (var (part, color) in new[] { ("CheckBoxForegroundUnchecked", skin?.Text), ("CheckBoxForegroundChecked", skin?.Text), ("CheckBoxCheckBackgroundStrokeUnchecked", skin?.Muted),
                                                          ("CheckBoxCheckBackgroundFillChecked", skin?.Accent), ("CheckBoxCheckBackgroundStrokeChecked", skin?.Accent), ("CheckBoxCheckGlyphForegroundChecked", skin?.AccentText) })
                        if (color == null) box.Resources.Remove(part + state); else box.Resources[part + state] = B(color);
            _bar.Fill = skin == null ? Brushes.SteelBlue : B(skin.Accent);
            _bar.Track = skin == null ? new SolidColorBrush(Color.FromArgb(90, 128, 128, 128)) : B(skin.ButtonBorder);
            Refresh();
        }

        private static SolidColorBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
        private static void Paint(TextBlock t, string hex) { if (hex == null) t.ClearValue(TextBlock.ForegroundProperty); else t.Foreground = B(hex); }

        private void Refresh()
        {
            _updating = true;
            _title.Text = _state.Title;
            _artist.Text = _state.Artist;
            // "Radio 105 · A seguire… · MP3 128 kbps": la qualità, che qui ha la sua riga
            string station = RadioDial.FitStation(_state.Station, s => false);
            _station.Text = station;
            _quality.Text = _state.Station.Length > station.Length ? _state.Station.Substring(station.Length).TrimStart(' ', '·') : "";
            bool update = _state.UpdateTitle.Length > 0;
            _version.Text = update ? "⬆ " + _state.UpdateTitle : "RadioTray " + _state.Version;
            _version.FontWeight = update ? FontWeight.SemiBold : FontWeight.Normal;
            _version.IsHitTestVisible = update;
            _position.Text = _state.ScaleStart;
            _duration.Text = _state.ScaleEnd;
            _bar.At = _state.ScaleAt;
            _picture.Source = _state.Artwork;
            _volume.Value = _state.Volume;
            _volumeText.Text = _state.Volume + "%";
            foreach (var (key, b) in _buttons)
            {
                bool on = _state.Enabled_(key), pressed = _state.Down(key), accent = key == "play";
                string tip = _state.Describe(key);
                ToolTip.SetTip(b, tip);
                AutomationProperties.SetName(b, tip);
                b.IsEnabled = on || pressed;
                b.IsHitTestVisible = on;
                string fill = _skin == null ? null : accent ? _skin.AccentText : _skin.ButtonText;
                bool outline = (key == "fav" || key == "follow") && !pressed;
                IBrush brush = fill != null ? B(fill) : null;
                if (pressed && (key == "fav" || key == "follow")) brush = _skin != null ? B(_skin.Star) : (IBrush)Brushes.DarkOrange;
                var icon = new Path { Data = Shapes[key == "play" && _state.Active ? "pause" : key], Opacity = b.IsEnabled ? 1 : 0.4 };
                // senza skin l'icona prende il colore del testo del desktop
                IBrush color = brush ?? (b.Foreground ?? Brushes.Gray);
                if (outline) { icon.Stroke = color; icon.StrokeThickness = 1.4; icon.StrokeJoin = PenLineJoin.Round; } else icon.Fill = color;
                b.Content = _state.SeekMode && (key == "prev" || key == "next") ? new TextBlock { Text = key == "prev" ? "−30" : "+30", Foreground = color } : (object)icon;
                if (_skin == null) { b.ClearValue(TemplatedControl.BackgroundProperty); b.ClearValue(TemplatedControl.BorderBrushProperty); }
                else { b.Background = B(accent ? _skin.Accent : _skin.Button); b.BorderBrush = B(accent ? _skin.Accent : _skin.ButtonBorder); }
            }
            _updating = false;
            InvalidateMeasure();
            InvalidateArrange();
        }

        /// <summary>La barra della puntata: clic o trascinamento.</summary>
        private sealed class SeekBar : Control
        {
            public event Action<double> Picked;
            public IBrush Fill = Brushes.SteelBlue, Track = Brushes.Gray;
            private double _at, _drag = -1;
            public double At { set { _at = value; InvalidateVisual(); } }

            public override void Render(DrawingContext g)
            {
                double w = Bounds.Width, y = Bounds.Height / 2, x = w * Math.Clamp(_drag >= 0 ? _drag : _at, 0, 1);
                if (w < 20) return;   // non ha ancora un posto
                g.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));   // tutta l'altezza si può cliccare
                g.FillRectangle(Track, new Rect(0, y - 2, w, 4), 2);
                g.FillRectangle(Fill, new Rect(0, y - 2, x, 4), 2);
                g.DrawEllipse(Fill, null, new Point(Math.Clamp(x, 5, w - 5), y), 5, 5);
            }

            private void Drag(PointerEventArgs e) { _drag = Math.Clamp(e.GetPosition(this).X / Bounds.Width, 0, 1); InvalidateVisual(); }
            protected override void OnPointerPressed(PointerPressedEventArgs e) { if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return; e.Pointer.Capture(this); Drag(e); e.Handled = true; }
            protected override void OnPointerMoved(PointerEventArgs e) { if (_drag >= 0) Drag(e); }
            protected override void OnPointerReleased(PointerReleasedEventArgs e)
            {
                if (_drag < 0) return;
                double part = _drag;
                _at = part;
                _drag = -1;
                e.Pointer.Capture(null);
                Picked?.Invoke(part);
            }
        }

        /// <summary>Il centro di un comando (per le prove).</summary>
        public Point? PointFor(string key)
        {
            var c = key == "volume" ? _volume : key == "ontop" ? (OnTop.IsVisible ? OnTop : null) : key == "atlaunch" ? (AtLaunch.IsVisible ? AtLaunch : null) : key == "bar" ? (_bar.IsVisible ? _bar : null) : _buttons.TryGetValue(key, out var b) && b.IsVisible ? (Control)b : null;
            return c?.Bounds.Center;
        }

        protected override Size ArrangeOverride(Size c)
        {
            void Put(Control x, double left, double top, double w, double h) { x.Measure(new Size(Math.Max(0, w), Math.Max(0, h))); x.Arrange(new Rect(left, top, Math.Max(0, w), Math.Max(0, h))); }
            void Show(Control x, bool on) { if (x.IsVisible != on) x.IsVisible = on; }
            bool small = c.Height < 200;
            double m = small ? 8 : 16;
            double size = small ? 14.5 : 17;
            if (_title.FontSize != size) _title.FontSize = size;

            // copertina: solo se a destra restano almeno 200 punti per testi e comandi
            double side = Math.Min(c.Height - 2 * m, (c.Width - 3 * m) / 2);
            bool picture = side >= 64 && c.Width - side - 3 * m >= 200;
            Show(_cover, picture);
            if (picture) Put(_cover, m, m, side, side);
            Put(_band, 0, 0, c.Width, small ? 4 : 5);
            double x0 = picture ? m + side + m : m, width = Math.Max(100, c.Width - x0 - m);

            // comandi, dal basso
            double y = c.Height - m;
            Show(_version, !small);
            if (!small)
            {
                double Wide(Control x) { x.Measure(Size.Infinity); return Math.Ceiling(x.DesiredSize.Width); }
                const double step = 24, box = 32;   // il quadratino di Avalonia sta in 32 punti: le righe si sovrappongono un po'
                foreach (var b in new[] { OnTop, AtLaunch }) if (!b.IsVisible) b.IsVisible = true;
                double top = Wide(OnTop), launch = Wide(AtLaunch), version = Wide(_version);
                // tutto su una riga, o le caselle una sotto l'altra; se non c'è posto neanche così, della versione resta il numero
                bool oneRow = top + 14 + launch + 14 + version <= width, boxes = oneRow || c.Height >= 240;
                Show(OnTop, boxes);
                Show(AtLaunch, boxes);
                if (!oneRow && boxes && launch + 14 + version > width && _state.UpdateTitle.Length == 0) _version.Text = _state.Version;
                y -= boxes ? step : 16;
                double after = !boxes ? 0 : oneRow ? top + 14 + launch : launch;
                Put(_version, x0 + after, y + (boxes ? 4 : 0), width - after, 16);
                if (boxes)
                {
                    Put(AtLaunch, oneRow ? x0 + top + 14 : x0, y - (box - step) / 2, launch, box);
                    if (!oneRow) y -= step;
                    Put(OnTop, x0, y - (box - step) / 2, top, box);
                }
                y -= 6;
            }
            else { Show(OnTop, false); Show(AtLaunch, false); }
            y -= 28;
            bool label = width >= 200;
            Show(_volumeLabel, label);
            if (label) Put(_volumeLabel, x0, y + 6, 54, 20);
            double vx = label ? x0 + 58 : x0;
            Put(_volumeText, x0 + width - 42, y + 6, 42, 20);
            Put(_volume, vx, y - 9, Math.Max(60, x0 + width - 48 - vx), 48);   // il cursore ha un margine sopra e sotto la linea
            double bh = small ? 28 : 32;
            y -= bh + (small ? 6 : 8);
            bool follow = _state.Follow.HasValue;
            Show(_buttons["follow"], follow);
            var row = _buttons.Where(b => b.Key != "follow" || follow).Select(b => b.Value).ToList();
            double bw = Math.Clamp((width - (row.Count - 1) * 6) / row.Count, 36, 72), bx = x0;
            foreach (var b in row) { Put(b, bx, y, bw, bh); bx += bw + 6; }

            // testi, dall'alto: titolo (più righe se c'è spazio), poi artista, stazione e qualità finché c'è posto
            double bottom = y - (small ? 4 : 8), line = Math.Ceiling(size * 1.4), space = bottom - m - line;
            bool artist = space >= 22, station = space >= 42, quality = space >= 62 && !string.IsNullOrEmpty(_quality.Text);
            Show(_artist, artist);
            Show(_quality, quality);
            double ty = bottom;
            if (quality) { ty -= 20; Put(_quality, x0, ty, width, 20); }
            // durante una puntata, al posto della stazione: tempo trascorso, barra, durata
            bool progress = station && _state.SeekMode && _state.ScaleSeconds > 0;
            Show(_station, station && !progress);
            foreach (var x in new Control[] { _position, _bar, _duration }) Show(x, progress);
            if (station) ty -= 20;
            if (progress)
            {
                Put(_position, x0, ty, 56, 20);
                Put(_duration, x0 + width - 56, ty, 56, 20);
                Put(_bar, x0 + 58, ty + 1, Math.Max(40, width - 116), 18);
            }
            else if (station) Put(_station, x0, ty, width, 20);
            if (artist) { ty -= 22; Put(_artist, x0, ty, width, 22); }
            double room = Math.Max(line, ty - m);
            _title.MaxLines = Math.Max(1, (int)(room / line));
            Put(_title, x0, m, width, room);
            return c;
        }
    }
}
