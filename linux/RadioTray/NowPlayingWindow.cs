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
    /// La finestra In riproduzione: la radio d'epoca, di solito senza la barra del desktop. Si sposta trascinando il legno, si
    /// ridimensiona dai bordi e ha un menu con il tasto destro.
    /// </summary>
    internal sealed class NowPlayingWindow : Window
    {
        public static readonly Size StartSize = new Size(600, 372);
        private const double Grip = 7;
        public readonly RadioView Radio = new RadioView { Version = Net.Version };
        private readonly Settings _settings;

        /// <summary>Cambiata un'opzione dal menu della finestra: va salvata.</summary>
        public event Action OptionsChanged;

        public NowPlayingWindow(WindowIcon icon, Settings settings)
        {
            _settings = settings;
            Title = "In riproduzione - RadioTray";
            Icon = icon;
            Width = StartSize.Width; Height = StartSize.Height;
            MinWidth = 360; MinHeight = 140;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Brushes.Black;
            Content = Radio;
            Radio.DragWindow += e => { if (Edge(e.GetPosition(this)) == null) BeginMoveDrag(e); };
            AddHandler(PointerPressedEvent, OnEdgePressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            AddHandler(PointerMovedEvent, (s, e) => ShowEdge(e.GetPosition(this)), Avalonia.Interactivity.RoutingStrategies.Tunnel);
            Opened += (s, e) => { Restore(); Radio.Focus(); };
            ActualThemeVariantChanged += (s, e) => ApplyOptions();
            Ui.LogClosing(this);
            ApplyOptions();
        }

        #region Opzioni

        private string Style_ => RadioDial.StyleFor(_settings.Skin) ?? "radio";

        private bool SystemDark()
        {
            var colors = PlatformSettings?.GetColorValues();
            return ActualThemeVariant == ThemeVariant.Dark || colors?.ThemeVariant == PlatformThemeVariant.Dark;
        }

        private void ApplyOptions()
        {
            Radio.Dark = Style_ == "radio-dark" || (Style_ == "radio" && SystemDark());
            SystemDecorations = _settings.NowPlayingHideTitle ? SystemDecorations.None : SystemDecorations.Full;
            Topmost = _settings.NowPlayingOnTop;
            Radio.Reload();
            BuildMenu();
        }

        private void BuildMenu()
        {
            var menu = new ContextMenu();
            void Add(string text, bool on, Action action)
            {
                var i = new MenuItem { Header = text, ToggleType = MenuItemToggleType.CheckBox, IsChecked = on };
                i.Click += (s, e) => { action(); ApplyOptions(); OptionsChanged?.Invoke(); };
                menu.Items.Add(i);
            }
            void Look(string text, string style) => Add(text, Style_ == style, () => _settings.Skin = style);
            Look("Chiara o scura come il desktop", "radio");
            Look("Sempre chiara", "radio-light");
            Look("Sempre scura", "radio-dark");
            menu.Items.Add(new Separator());
            Add("Sempre in primo piano", _settings.NowPlayingOnTop, () => _settings.NowPlayingOnTop = !_settings.NowPlayingOnTop);
            Add("Barra del titolo", !_settings.NowPlayingHideTitle, () => _settings.NowPlayingHideTitle = !_settings.NowPlayingHideTitle);
            menu.Items.Add(new Separator());
            var close = new MenuItem { Header = "Chiudi la finestra" };
            close.Click += (s, e) => Close();
            menu.Items.Add(close);
            Radio.ContextMenu = menu;
        }

        #endregion

        #region Posizione e dimensione

        /// <summary>Dov'era l'ultima volta, se lo schermo c'è ancora.</summary>
        private void Restore()
        {
            if (!(_settings.NowPlayingRadioBounds is System.Drawing.Rectangle b)) return;
            Width = Math.Max(MinWidth, b.Width);
            Height = Math.Max(MinHeight, b.Height);
            var middle = new PixelPoint(b.X + b.Width / 2, b.Y + b.Height / 2);
            foreach (var screen in Screens.All)
                if (screen.WorkingArea.Contains(middle)) { Position = new PixelPoint(b.X, b.Y); return; }
        }

        public void Remember()
        {
            if (WindowState != WindowState.Normal) return;
            _settings.NowPlayingRadioBounds = new System.Drawing.Rectangle(Position.X, Position.Y, (int)Math.Round(ClientSize.Width), (int)Math.Round(ClientSize.Height));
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
