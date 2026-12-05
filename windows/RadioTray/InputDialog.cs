using System.Drawing;
using System.Windows.Forms;

namespace RadioTray
{
    /// <summary>Una piccola finestra con un campo di testo (per "Apri indirizzo…").</summary>
    internal static class InputDialog
    {
        public static string Ask(string title, string prompt, string initial, string okText = "Ascolta", int promptHeight = 34)
        {
            using (var form = new Form())
            {
                form.Text = title;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = form.MaximizeBox = false;
                form.ShowInTaskbar = true;
                form.TopMost = true;
                form.AutoScaleMode = AutoScaleMode.Font;
                form.Font = SystemFonts.MessageBoxFont;
                form.ClientSize = new Size(480, 86 + promptHeight);
                form.Icon = Icons.App;

                var label = new Label { Text = prompt, AutoSize = false, Left = 12, Top = 12, Width = 456, Height = promptHeight };
                var box = new TextBox { Left = 12, Top = 14 + promptHeight, Width = 456, Text = initial ?? "" };
                var ok = new Button { Text = okText, DialogResult = DialogResult.OK, Left = 300, Top = 48 + promptHeight, Width = 80 };
                var cancel = new Button { Text = "Annulla", DialogResult = DialogResult.Cancel, Left = 388, Top = 48 + promptHeight, Width = 80 };
                form.Controls.AddRange(new Control[] { label, box, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                form.Shown += (s, e) => { form.Activate(); box.Focus(); box.SelectAll(); };
                return form.ShowDialog() == DialogResult.OK ? box.Text.Trim() : null;
            }
        }
    }
}
