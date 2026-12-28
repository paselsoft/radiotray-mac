using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace RadioTray
{
    /// <summary>
    /// La finestra In riproduzione: la radio d'epoca oppure l'aspetto classico, di solito senza la barra del desktop. Si sposta
    /// trascinando lo sfondo, si ridimensiona dai bordi e ha un menu con il tasto destro.
    /// </summary>
    internal sealed class NowPlayingWindow : Window
    {
        public static readonly Size StartSize = new Size(600, 372);
        private const double Grip = 7;
        public readonly RadioView Radio = new RadioView { Version = Net.Version };
        public readonly ClassicView Classic;
        private readonly Settings _settings;
        private bool? _isRadio;   // null finché non si è scelto l'aspetto
        private bool _opened;
        public bool IsRadio => _isRadio == true;

        /// <summary>"Skin del mese" si scrive "month": "auto", il valore iniziale, su Linux è la radio d'epoca.</summary>
        public const string MonthLook = "month";

        /// <summary>Cambiata un'opzione dal menu della finestra: va salvata.</summary>
        public event Action OptionsChanged;

        public NowPlayingWindow(WindowIcon icon, Settings settings)
        {
            _settings = settings;
            Title = "In riproduzione - RadioTray";
            Icon = icon;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Classic = new ClassicView(Radio);
            Classic.OnTop.Click += (s, e) => { _settings.NowPlayingOnTop = Classic.OnTop.IsChecked == true; ApplyOptions(); OptionsChanged?.Invoke(); };
            Classic.AtLaunch.Click += (s, e) => { _settings.NowPlayingAtLaunch = Classic.AtLaunch.IsChecked == true; ApplyOptions(); OptionsChanged?.Invoke(); };
            Classic.PointerPressed += (s, e) => { if (e.Source == Classic && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
            Radio.DragWindow += e => { if (Edge(e.GetPosition(this)) == null) BeginMoveDrag(e); };
            AddHandler(PointerPressedEvent, OnEdgePressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            AddHandler(PointerMovedEvent, (s, e) => ShowEdge(e.GetPosition(this)), Avalonia.Interactivity.RoutingStrategies.Tunnel);
            Opened += (s, e) => { _opened = true; Restore(); if (IsRadio) Radio.Focus(); };
            ActualThemeVariantChanged += (s, e) => ApplyOptions();
            Ui.LogClosing(this);
            ApplyOptions();
        }

        #region Opzioni

        private string Look => string.IsNullOrEmpty(_settings.Skin) || _settings.Skin == "auto" ? "radio" : _settings.Skin;

        private bool SystemDark()
        {
            var colors = PlatformSettings?.GetColorValues();
            return ActualThemeVariant == ThemeVariant.Dark || colors?.ThemeVariant == PlatformThemeVariant.Dark;
        }

        /// <summary>Applica le impostazioni: aspetto, barra del titolo, primo piano. La radio e l'aspetto classico hanno dimensioni proprie.</summary>
        public void ApplyOptions()
        {
            string radio = RadioDial.StyleFor(Look);
            bool isRadio = radio != null;
            if (_isRadio != isRadio)
            {
                if (_isRadio != null) Remember();
                _isRadio = isRadio;
                var size = isRadio ? StartSize : ClassicView.StartSize;
                MinWidth = isRadio ? 360 : ClassicView.SmallestSize.Width;
                MinHeight = isRadio ? 140 : ClassicView.SmallestSize.Height;
                Width = size.Width;
                Height = size.Height;
                Content = isRadio ? Radio : Classic;
                if (_opened) Restore();
            }
            Radio.Dark = radio == "radio-dark" || (radio == "radio" && SystemDark());
            if (isRadio) Background = Brushes.Black;
            else
            {
                var skin = MonthSkin.For(Look, DateTime.Now);
                Classic.Apply(skin);
                if (skin == null) ClearValue(BackgroundProperty); else Background = Classic.Background;
                // i comandi (volume, menu) seguono il fondo della skin
                RequestedThemeVariant = skin == null ? null : skin.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
            }
            if (isRadio) RequestedThemeVariant = null;
            SystemDecorations = _settings.NowPlayingHideTitle ? SystemDecorations.None : SystemDecorations.Full;
            Topmost = _settings.NowPlayingOnTop;
            Classic.OnTop.IsChecked = _settings.NowPlayingOnTop;
            Classic.AtLaunch.IsChecked = _settings.NowPlayingAtLaunch;
            Radio.Reload();
            BuildMenu();
        }

        /// <summary>Gli aspetti possibili: testo e valore dell'impostazione (null = riga di separazione).</summary>
        public static System.Collections.Generic.IEnumerable<(string text, string value)> Looks()
        {
            yield return ("Radio d'epoca, chiara o scura come il desktop", "radio");
            yield return ("Radio d'epoca chiara", "radio-light");
            yield return ("Radio d'epoca scura", "radio-dark");
            yield return (null, null);
            yield return ($"Skin del mese (ora {MonthSkin.All[DateTime.Now.Month - 1].Name})", MonthLook);
            yield return ("Classica (colori del desktop)", "classic");
        }

        /// <summary>L'aspetto scelto, come valore di <see cref="Looks"/> o "1"…"12".</summary>
        public static string LookOf(Settings s) => string.IsNullOrEmpty(s.Skin) || s.Skin == "auto" ? "radio" : s.Skin;

        private void BuildMenu()
        {
            var menu = new ContextMenu();
            MenuItem Item(string text, bool on, Action action)
            {
                var i = new MenuItem { Header = text, ToggleType = MenuItemToggleType.CheckBox, IsChecked = on };
                i.Click += (s, e) => { action(); ApplyOptions(); OptionsChanged?.Invoke(); };
                return i;
            }
            foreach (var (text, value) in Looks())
                menu.Items.Add(text == null ? new Separator() : Item(text, Look == value, () => _settings.Skin = value));
            var months = new MenuItem { Header = "Skin di un mese fisso" };
            foreach (var k in MonthSkin.All) months.Items.Add(Item($"{k.Name} ({k.Theme})", Look == k.Month.ToString(), () => _settings.Skin = k.Month.ToString()));
            menu.Items.Add(months);
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Sempre in primo piano", _settings.NowPlayingOnTop, () => _settings.NowPlayingOnTop = !_settings.NowPlayingOnTop));
            menu.Items.Add(Item("Apri all'avvio", _settings.NowPlayingAtLaunch, () => _settings.NowPlayingAtLaunch = !_settings.NowPlayingAtLaunch));
            menu.Items.Add(Item("Barra del titolo", !_settings.NowPlayingHideTitle, () => _settings.NowPlayingHideTitle = !_settings.NowPlayingHideTitle));
            menu.Items.Add(new Separator());
            var close = new MenuItem { Header = "Chiudi la finestra" };
            close.Click += (s, e) => Close();
            menu.Items.Add(close);
            ContextMenu = menu;
        }

        #endregion

        #region Posizione e dimensione

        /// <summary>Dov'era l'ultima volta, se lo schermo c'è ancora.</summary>
        private void Restore()
        {
            if (!((IsRadio ? _settings.NowPlayingRadioBounds : _settings.NowPlayingBounds) is System.Drawing.Rectangle b)) return;
            Width = Math.Max(MinWidth, b.Width);
            Height = Math.Max(MinHeight, b.Height);
            var middle = new PixelPoint(b.X + b.Width / 2, b.Y + b.Height / 2);
            foreach (var screen in Screens.All)
                if (screen.WorkingArea.Contains(middle)) { Position = new PixelPoint(b.X, b.Y); return; }
        }

        public void Remember()
        {
            if (WindowState != WindowState.Normal || !_opened) return;
            var bounds = new System.Drawing.Rectangle(Position.X, Position.Y, (int)Math.Round(ClientSize.Width), (int)Math.Round(ClientSize.Height));
            if (IsRadio) _settings.NowPlayingRadioBounds = bounds; else _settings.NowPlayingBounds = bounds;
        }

        // senza la barra del desktop i bordi per ridimensionare sono i nostri
        private WindowEdge? Edge(Point p)
        {
            if (SystemDecorations != SystemDecorations.None) return null;
            bool l = p.X < Grip, r = p.X >= ClientSize.Width - Grip, t = p.Y < Grip, b = p.Y >= ClientSize.Height - Grip;
            if (t && l) return WindowEdge.NorthWest;
            if (t && r) return WindowEdge.NorthEast;
            if (b && l) return WindowEdge.SouthWest;
            if (b && r) return WindowEdge.SouthEast;
            return l ? WindowEdge.West : r ? WindowEdge.East : t ? WindowEdge.North : b ? WindowEdge.South : (WindowEdge?)null;
        }

        private void ShowEdge(Point p)
        {
            StandardCursorType kind;
            switch (Edge(p))
            {
                case WindowEdge.NorthWest: kind = StandardCursorType.TopLeftCorner; break;
                case WindowEdge.NorthEast: kind = StandardCursorType.TopRightCorner; break;
                case WindowEdge.SouthWest: kind = StandardCursorType.BottomLeftCorner; break;
                case WindowEdge.SouthEast: kind = StandardCursorType.BottomRightCorner; break;
                case WindowEdge.West: case WindowEdge.East: kind = StandardCursorType.SizeWestEast; break;
                case WindowEdge.North: case WindowEdge.South: kind = StandardCursorType.SizeNorthSouth; break;
                default: kind = StandardCursorType.Arrow; break;
            }
            if (kind == _cursor) return;
            _cursor = kind;
            Cursor = new Cursor(kind);
        }

        private StandardCursorType _cursor = StandardCursorType.Arrow;

        private void OnEdgePressed(object sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !(Edge(e.GetPosition(this)) is WindowEdge edge)) return;
            BeginResizeDrag(edge, e);
            e.Handled = true;
        }

        #endregion
    }
}
