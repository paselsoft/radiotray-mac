using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadioTray
{
    /// <summary>
    /// Editor delle stazioni: gruppi e stazioni in un albero, nome, indirizzo e notifiche a destra. Le modifiche valgono dopo "Salva".
    /// I campi che l'editor non conosce (mirrors, image…) restano com'erano.
    /// </summary>
    internal sealed class StationEditor : Window
    {
        private const string NoGroup = "(senza gruppo)";
        private readonly Func<string, string, (string error, string saved)> _save;
        private readonly WindowIcon _icon;
        private string _opened;                 // il testo di quando si è aperto o salvato l'ultima volta
        private BookmarksDocument _doc;
        private bool _dirty, _filling, _closing;

        private readonly TextBox _filter = new TextBox { Watermark = "Cerca" };
        private readonly TreeView _tree = new TreeView();
        private readonly TextBlock _nameLabel = Ui.Text(""), _urlLabel = Ui.Text("Indirizzo (stream o playlist .pls, .m3u, .m3u8)");
        private readonly TextBox _name = new TextBox(), _url = new TextBox { TextWrapping = TextWrapping.Wrap };
        private readonly CheckBox _notify = new CheckBox { Content = "Notifiche dei brani per questa stazione" };
        private readonly Button _test, _delete, _up, _down, _move;
        private readonly TextBlock _status = Ui.Text("", true);

        /// <summary>save riceve il testo di quando si è aperto e quello modificato; restituisce un errore oppure il testo scritto.</summary>
        public StationEditor(WindowIcon icon, string json, Func<string, string, (string error, string saved)> save, Action<string, string> listen)
        {
            _icon = icon;
            _save = save;
            _opened = json;
            _doc = BookmarksDocument.Parse(json, out _) ?? BookmarksDocument.Empty();
            Title = "Stazioni - RadioTray";
            Icon = icon;
            Width = 900; Height = 600; MinWidth = 820; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _test = Ui.Button("▶ Prova", () => { if (Apply() && Selected is BookmarksDocument.DocStation s) listen(s.Name, s.Url); });
            _delete = Ui.Button("Elimina", Delete);
            _up = Ui.Button("▲ Su", () => MoveSelected(-1));
            _down = Ui.Button("▼ Giù", () => MoveSelected(+1));
            _move = Ui.Button("Sposta nel gruppo…", MoveToGroup);

            var left = new DockPanel { Width = 320 };
            DockPanel.SetDock(_filter, Dock.Top);
            left.Children.Add(_filter);
            left.Children.Add(_tree);
            var right = new StackPanel { Spacing = 6, Margin = new Thickness(20, 0, 0, 0) };
            _url.Margin = new Thickness(0, 0, 0, 8);
            _name.Margin = new Thickness(0, 0, 0, 8);
            right.Children.AddRange(new Control[] { _nameLabel, _name, _urlLabel, _url, _notify, _test });
            var middle = new DockPanel { Margin = new Thickness(12, 0) };
            DockPanel.SetDock(left, Dock.Left);
            middle.Children.Add(left);
            middle.Children.Add(right);
            var tools = Ui.Row(Ui.Button("Nuova stazione…", NewStation), Ui.Button("Nuovo gruppo…", NewGroup), _delete, _up, _down, _move);
            Content = Ui.Framed(tools, middle, _status, Ui.Row(Ui.Button("Chiudi", Close), Ui.Button("Salva", () => Save(), true)));

            _tree.SelectionChanged += (s, e) => { if (!_filling) ShowSelection(); };
            _filter.TextChanged += (s, e) => Fill(Selected);
            _name.LostFocus += (s, e) => Apply();
            _url.LostFocus += (s, e) => Apply();
            _name.KeyDown += (s, e) => { if (e.Key == Key.Enter) Apply(); };
            _url.KeyDown += (s, e) => { if (e.Key == Key.Enter) Apply(); };
            _notify.IsCheckedChanged += (s, e) =>
            {
                if (_filling || !(Selected is BookmarksDocument.DocStation st)) return;
                _doc.SetNotifications(st, _notify.IsChecked == true);
                Changed();
            };
            KeyDown += (s, e) =>
            {
                bool typing = FocusManager?.GetFocusedElement() is TextBox;
                if (e.Key == Key.S && e.KeyModifiers == KeyModifiers.Control) Save();
                else if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Delete && !typing) Delete();
                else return;
                e.Handled = true;
            };
            Closing += async (s, e) =>
            {
                if (_closing) return;
                Apply();
                if (!_dirty) return;
                e.Cancel = true;
                int answer = await Dialogs.Ask(this, _icon, "Stazioni", "Salvare le modifiche alle stazioni?", "Salva", "Non salvare", "Annulla");
                if (answer == 1 || (answer == 0 && Save())) { _closing = true; Close(); }
            };
            Ui.LogClosing(this);
            Fill(null);
            Info($"{Count()} stazioni. Le modifiche valgono dopo \"Salva\" (Ctrl+S).");
        }

        private int Count() => _doc.Groups.Sum(g => g.Stations.Count);
        private object Selected => (_tree.SelectedItem as TreeViewItem)?.Tag;

        private void Changed()
        {
            _dirty = true;
            Title = "● Stazioni - RadioTray";
        }

        private void Fill(object select)
        {
            string f = FavoriteTracks.Fold((_filter.Text ?? "").Trim());
            _filling = true;
            _tree.Items.Clear();
            TreeViewItem chosen = null;
            foreach (var g in _doc.Groups)
            {
                var stations = g.Stations.Where(s => f.Length == 0 || FavoriteTracks.Fold(s.Name + " " + s.Url).Contains(f)).ToList();
                if (f.Length > 0 && stations.Count == 0 && !FavoriteTracks.Fold(g.Name).Contains(f)) continue;
                var gi = new TreeViewItem { Header = new TextBlock { Text = g.DisplayName, FontWeight = FontWeight.SemiBold }, Tag = g, IsExpanded = true };
                foreach (var s in stations)
                {
                    var si = new TreeViewItem { Header = new TextBlock { Text = s.Name }, Tag = s };
                    gi.Items.Add(si);
                    if (select is BookmarksDocument.DocStation ss && ss.Equals(s)) chosen = si;
                }
                _tree.Items.Add(gi);
                if (select is BookmarksDocument.DocGroup sg && sg.Name == g.Name) chosen = gi;
            }
            _tree.SelectedItem = chosen ?? _tree.Items.FirstOrDefault();
            _filling = false;
            chosen?.BringIntoView();
            ShowSelection();
        }

        private void ShowSelection()
        {
            _filling = true;
            var sel = Selected;
            var station = sel as BookmarksDocument.DocStation;
            var group = sel as BookmarksDocument.DocGroup;
            _nameLabel.Text = station != null ? "Nome della stazione" : "Nome del gruppo";
            _name.IsEnabled = sel != null && group?.IsRoot != true;
            _name.Text = station?.Name ?? group?.DisplayName ?? "";
            _urlLabel.IsVisible = _url.IsVisible = _notify.IsVisible = _test.IsVisible = station != null;
            _url.Text = station?.Url ?? "";
            _notify.IsChecked = station?.Notifications == true;
            _delete.IsEnabled = _up.IsEnabled = _down.IsEnabled = sel != null;
            _move.IsEnabled = station != null;
            _filling = false;
        }

        private void Error(string message) { _status.Foreground = Brushes.IndianRed; _status.Opacity = 1; _status.Text = message; }
        private void Info(string message) { _status.ClearValue(TextBlock.ForegroundProperty); _status.Opacity = 0.7; _status.Text = message; }

        /// <summary>Porta nome e indirizzo scritti a destra nell'elenco; falso se non vanno bene (restano quelli di prima).</summary>
        private bool Apply()
        {
            if (_filling) return true;
            string name = (_name.Text ?? "").Trim(), url = (_url.Text ?? "").Trim(), error = null;
            bool changed = false;
            if (Selected is BookmarksDocument.DocStation s)
            {
                if (name != s.Name) { error = _doc.RenameStation(s, name); changed = error == null; }
                if (error == null && url != s.Url) { error = _doc.SetUrl(s, url); changed |= error == null; }
            }
            else if (Selected is BookmarksDocument.DocGroup g && !g.IsRoot && name != g.Name) { error = _doc.RenameGroup(g, name); changed = error == null; }
            if (changed)
            {
                Changed();
                ((TextBlock)((TreeViewItem)_tree.SelectedItem).Header).Text = name;
            }
            if (error == null) return true;
            Error(error);
            ShowSelection();
            return false;
        }

        private async void NewGroup()
        {
            BookmarksDocument.DocGroup created = null;
            if (!await Dialogs.Form(this, _icon, "Nuovo gruppo", "Crea", new[] { new Dialogs.Field { Label = "Nome del gruppo" } }, v => _doc.AddGroup(v[0], out created))) return;
            Changed();
            Fill(created);
            Info($"Creato il gruppo \"{created.Name}\".");
        }

        private string[] GroupNames() => _doc.Groups.Where(g => !g.IsRoot).Select(g => g.Name).Append(NoGroup).ToArray();

        /// <summary>Il gruppo con quel nome, creato se non c'è.</summary>
        public static string FindGroup(BookmarksDocument doc, string name, out BookmarksDocument.DocGroup group)
        {
            group = name.Length == 0 || name == NoGroup ? doc.RootGroup() : doc.GroupNamed(name);
            return group == null ? doc.AddGroup(name, out group) : null;
        }

        private async void NewStation()
        {
            string current = Selected is BookmarksDocument.DocStation s ? s.Group.DisplayName : (Selected as BookmarksDocument.DocGroup)?.DisplayName ?? NoGroup;
            BookmarksDocument.DocStation created = null;
            if (!await Dialogs.Form(this, _icon, "Nuova stazione", "Aggiungi", new[]
            {
                new Dialogs.Field { Label = "Nome della stazione" },
                new Dialogs.Field { Label = "Indirizzo (stream o playlist)" },
                new Dialogs.Field { Label = "Gruppo (scegli o scrivi un nome nuovo)", Value = current, Choices = GroupNames() },
            }, v =>
            {
                if (v[0].Length == 0) return "Serve un nome per la stazione";
                if (!BookmarksDocument.IsWebUrl(v[1])) return "L'indirizzo deve cominciare con http:// o https://";
                return FindGroup(_doc, v[2], out var g) ?? _doc.AddStation(g, v[0], v[1], out created);
            })) return;
            Changed();
            _filter.Text = "";
            Fill(created);
            Info($"Aggiunta \"{created.Name}\" in \"{created.Group.DisplayName}\".");
        }

        private async void Delete()
        {
            if (Selected is BookmarksDocument.DocStation s)
            {
                _doc.RemoveStation(s);
                Changed();
                Fill(s.Group);
                Info($"Eliminata \"{s.Name}\".");
            }
            else if (Selected is BookmarksDocument.DocGroup g)
            {
                int n = g.Stations.Count;
                if (n > 0 && await Dialogs.Ask(this, _icon, "Stazioni", $"Eliminare il gruppo \"{g.DisplayName}\" con le sue {n} stazioni?", "Elimina", "Annulla") != 0) return;
                _doc.RemoveGroup(g);
                Changed();
                Fill(null);
                Info($"Eliminato il gruppo \"{g.DisplayName}\".");
            }
        }

        private void MoveSelected(int delta)
        {
            var sel = Selected;
            if (sel is BookmarksDocument.DocStation s) _doc.MoveStation(s, delta);
            else if (sel is BookmarksDocument.DocGroup g) _doc.MoveGroup(g, delta);
            else return;
            Changed();
            Fill(sel);
        }

        private async void MoveToGroup()
        {
            if (!(Selected is BookmarksDocument.DocStation s)) return;
            var others = GroupNames().Where(n => n != s.Group.DisplayName).ToArray();
            BookmarksDocument.DocStation moved = null;
            if (!await Dialogs.Form(this, _icon, "Sposta nel gruppo", "Sposta",
                                    new[] { new Dialogs.Field { Label = $"Sposta \"{s.Name}\" nel gruppo (scegli o scrivi un nome nuovo)", Value = others.FirstOrDefault() ?? "", Choices = others } },
                                    v => FindGroup(_doc, v[0], out var target) ?? _doc.MoveStationToGroup(s, target, out moved))) return;
            Changed();
            Fill(moved);
        }

        private bool Save()
        {
            if (!Apply()) return false;
            var (error, saved) = _save(_opened, _doc.ToJson());
            if (error != null) { Error(error); return false; }
            _dirty = false;
            Title = "Stazioni - RadioTray";
            _opened = saved;
            var sel = Selected;
            string name = (sel as BookmarksDocument.DocStation)?.Name, group = (sel as BookmarksDocument.DocStation)?.Group.Name ?? (sel as BookmarksDocument.DocGroup)?.Name;
            _doc = BookmarksDocument.Parse(saved, out _) ?? _doc;   // con le novità arrivate intanto dagli altri computer
            var g = _doc.GroupNamed(group);
            Fill((object)g?.Stations.FirstOrDefault(s => s.Name == name) ?? g);
            Info($"Salvato: {Count()} stazioni.");
            return true;
        }
    }
}
