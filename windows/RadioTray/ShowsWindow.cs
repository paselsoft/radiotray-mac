using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace RadioTray
{
    /// <summary>
    /// Palinsesto personale: i programmi che segui, con stazione, giorni, orari e (se vuoi) una foto.
    /// Quando vanno in onda si vedono al posto di "In riproduzione". Stesso formato della versione per Mac.
    /// </summary>
    internal sealed class ShowsWindow : Form
    {
        private readonly List<Show> _shows;
        private readonly Func<List<(string group, string station)>> _stations;
        private readonly Action<List<Show>> _save;
        private readonly ListView _list = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill, MultiSelect = false };

        public ShowsWindow(List<Show> shows, Func<List<(string group, string station)>> stations, Action<List<Show>> save, string builtInNote)
        {
            _shows = shows.Select(s => s.Clone()).ToList();
            _stations = stations;
            _save = save;
            Text = "Palinsesto personale - RadioTray";
            Icon = Icons.App;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            Size = new Size(820, 460);
            MinimumSize = new Size(560, 300);

            var intro = new Label
            {
                Dock = DockStyle.Top, Height = 52, Padding = new Padding(10, 8, 10, 0),
                Text = "I programmi che segui: quando vanno in onda, nome, conduttore e foto si vedono al posto di \"In riproduzione\".\n" + builtInNote,
            };
            _list.Columns.Add("Programma", 220);
            _list.Columns.Add("Conduttore", 160);
            _list.Columns.Add("Stazione", 160);
            _list.Columns.Add("Giorni e orari", 220);
            _list.DoubleClick += (s, e) => EditSelected();

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8, 6, 8, 6), FlowDirection = FlowDirection.RightToLeft };
            Button B(string text, Action a) { var b = new Button { Text = text, AutoSize = true }; b.Click += (s, e) => a(); return b; }
            var close = B("Chiudi", Close);
            bottom.Controls.AddRange(new Control[] { close, B("Elimina", Delete), B("Modifica…", EditSelected), B("Nuovo programma…", Add) });
            CancelButton = close;
            Controls.Add(_list);
            Controls.Add(intro);
            Controls.Add(bottom);
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete && _list.Focused) { Delete(); e.Handled = true; } };
            Fill();
        }

        private void Fill()
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var s in _shows)
                _list.Items.Add(new ListViewItem(new[] { s.Name, s.Host, s.Station, Shows.Describe(s) }) { Tag = s });
            _list.EndUpdate();
        }

        private Show Selected => _list.SelectedItems.Count > 0 ? (Show)_list.SelectedItems[0].Tag : null;

        private void Commit()
        {
            _save(_shows.Select(s => s.Clone()).ToList());
            Fill();
        }

        private void Add()
        {
            var s = Edit(new Show(), "Nuovo programma");
            if (s == null) return;
            _shows.Add(s);
            Commit();
        }

        private void EditSelected()
        {
            var current = Selected;
            if (current == null) return;
            var s = Edit(current.Clone(), "Modifica programma");
            if (s == null) return;
            _shows[_shows.IndexOf(current)] = s;
            Commit();
        }

        private void Delete()
        {
            var current = Selected;
            if (current == null) return;
            if (MessageBox.Show(this, $"Eliminare «{current.Name}» dal palinsesto?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _shows.Remove(current);
            Commit();
        }

        /// <summary>La finestra di un programma; null se annullata.</summary>
        private Show Edit(Show show, string title)
        {
            var stations = _stations();
            using (var form = Ui.NewDialog(title, 470, 340))
            {
                int y = 12;
                Label L(string text) { var l = new Label { Text = text, Left = 12, Top = y + 3, Width = 110 }; form.Controls.Add(l); return l; }
                L("Programma:");
                var name = new TextBox { Left = 124, Top = y, Width = 334, Text = show.Name };
                y += 32; L("Conduttore:");
                var host = new TextBox { Left = 124, Top = y, Width = 334, Text = show.Host };
                y += 32; L("Stazione:");
                var station = new ComboBox { Left = 124, Top = y, Width = 334, DropDownStyle = ComboBoxStyle.DropDownList };
                foreach (var (g, st) in stations) station.Items.Add(g == Bookmarks.RootGroupName ? st : $"{st}  ({g})");
                int index = stations.FindIndex(x => x.group == show.Group && x.station == show.Station);
                station.SelectedIndex = index >= 0 ? index : (stations.Count > 0 ? 0 : -1);
                y += 34; L("Giorni:");
                var names = new[] { "Lu", "Ma", "Me", "Gi", "Ve", "Sa", "Do" };
                var boxes = new List<CheckBox>();
                for (int i = 0; i < 7; i++)
                {
                    var b = new CheckBox { Text = names[i], Left = 124 + i * 48, Top = y, Width = 46, Checked = (show.Days & (1 << i)) != 0 };
                    boxes.Add(b);
                    form.Controls.Add(b);
                }
                y += 32; L("Orari:");
                var slots = new TextBox { Left = 124, Top = y, Width = 334, Text = show.Slots };
                var hint = new Label { Left = 124, Top = y + 24, Width = 334, Height = 18, ForeColor = SystemColors.GrayText, Text = "Per esempio 18:30-21:00, oppure 12:15-13:00, 23:10-24:00" };
                form.Controls.Add(hint);
                y += 50; L("Foto:");
                string image = show.Image;
                var imageLabel = new Label { Left = 124, Top = y + 3, Width = 160, AutoEllipsis = true, Text = string.IsNullOrEmpty(image) ? "(nessuna)" : Path.GetFileName(image) };
                var choose = new Button { Text = "Scegli…", Left = 290, Top = y - 2, Width = 80 };
                var remove = new Button { Text = "Togli", Left = 378, Top = y - 2, Width = 80 };
                choose.Click += (s, e) =>
                {
                    using (var dialog = new OpenFileDialog { Title = "Foto del conduttore", Filter = "Immagini|*.jpg;*.jpeg;*.png;*.bmp;*.gif" })
                    {
                        if (dialog.ShowDialog(form) != DialogResult.OK) return;
                        image = dialog.FileName;
                        imageLabel.Text = Path.GetFileName(image);
                    }
                };
                remove.Click += (s, e) => { image = null; imageLabel.Text = "(nessuna)"; };
                var error = new Label { Left = 12, Top = 272, Width = 446, Height = 20, ForeColor = Color.Firebrick };
                var ok = new Button { Text = "Salva", Left = 290, Top = 300, Width = 80 };
                var cancel = new Button { Text = "Annulla", DialogResult = DialogResult.Cancel, Left = 378, Top = 300, Width = 80 };
                form.Controls.AddRange(new Control[] { name, host, station, slots, imageLabel, choose, remove, error, ok, cancel });
                form.CancelButton = cancel;
                form.AcceptButton = ok;
                ok.Click += (s, e) =>
                {
                    int days = 0;
                    for (int i = 0; i < 7; i++) if (boxes[i].Checked) days |= 1 << i;
                    if (name.Text.Trim().Length == 0) error.Text = "Scrivi il nome del programma.";
                    else if (station.SelectedIndex < 0) error.Text = "Scegli la stazione.";
                    else if (days == 0) error.Text = "Scegli almeno un giorno.";
                    else if (Shows.SlotsFromString(slots.Text) == null) error.Text = "Orari non validi: per esempio 18:30-21:00.";
                    else { form.DialogResult = DialogResult.OK; return; }
                };
                if (form.ShowDialog(this) != DialogResult.OK) return null;
                var chosen = stations[station.SelectedIndex];
                show.Name = name.Text.Trim();
                show.Host = host.Text.Trim();
                show.Group = chosen.group;
                show.Station = chosen.station;
                int chosenDays = 0;
                for (int i = 0; i < 7; i++) if (boxes[i].Checked) chosenDays |= 1 << i;
                show.Days = chosenDays;
                show.Slots = slots.Text.Trim();
                show.Image = image;
                return show;
            }
        }
    }
}
