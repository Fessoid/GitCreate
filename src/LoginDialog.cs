using System;
using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GitCreate
{
    internal sealed class LoginDialog : Form
    {
        private const string Verification = "https://github.com/login/device";
        private readonly CancellationTokenSource cancel = new CancellationTokenSource();
        private readonly TextBox code = Ui.Input("", "Одноразовый код GitHub");
        private readonly Button copy = Ui.Button("Копировать"), open = Ui.Button("Открыть GitHub");
        private readonly Label hint = Ui.Label("Получаем код входа…", 10);
        private bool finished;
        public Exception Error { get; private set; }

        public LoginDialog(Git git)
        {
            Text = "Вход в GitHub"; Font = Ui.Font(10); BackColor = Ui.Canvas;
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false; ClientSize = new Size(430, 237);
            var layout = Ui.Stack(5, new Padding(20, 12, 20, 16)); Ui.Rows(layout, 36, 45, 34, 42, -1);
            Controls.Add(layout); layout.Controls.Add(Ui.Label("Вход в GitHub", 17, true), 0, 0);
            layout.Controls.Add(hint, 0, 1);
            code.ReadOnly = true; code.Font = new Font("Consolas", 15, FontStyle.Bold);
            code.BackColor = Color.White; layout.Controls.Add(code, 0, 2);
            var row = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
            copy.Enabled = open.Enabled = false; copy.Margin = new Padding(0, 0, 8, 0);
            copy.Click += delegate { try { Clipboard.SetText(code.Text); } catch (System.Runtime.InteropServices.ExternalException) { code.SelectAll(); code.Focus(); } };
            open.Click += delegate { OpenBrowser(); };
            row.Controls.Add(copy); row.Controls.Add(open); layout.Controls.Add(row, 0, 3);
            var buttons = Ui.Actions(); var stop = Ui.Button("Отмена");
            stop.Click += delegate { Close(); }; buttons.Controls.Add(stop); layout.Controls.Add(buttons, 0, 4);
            CancelButton = stop;
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (!finished) { e.Cancel = true; cancel.Cancel(); stop.Enabled = false; hint.Text = "Отмена входа…"; }
            };
            Shown += async delegate {
                try
                {
                    await Task.Run(() => git.Login(line => BeginInvoke((Action)(() => ShowProgress(line))), cancel.Token));
                    finished = true; DialogResult = DialogResult.OK;
                }
                catch (OperationCanceledException) { finished = true; DialogResult = DialogResult.Cancel; }
                catch (Exception ex) { Error = ex; finished = true; DialogResult = DialogResult.Abort; }
            };
            FormClosed += delegate { cancel.Dispose(); };
        }

        private void ShowProgress(string line)
        {
            if (finished || cancel.IsCancellationRequested) return;
            var match = Regex.Match(line, @"one-time code(?:\s*:\s*|\s*\()([A-Z0-9]{4}-[A-Z0-9]{4})", RegexOptions.IgnoreCase);
            if (match.Success) { code.Text = match.Groups[1].Value; copy.Enabled = true; }
            if (!open.Enabled && line.TrimEnd().EndsWith(Verification, StringComparison.OrdinalIgnoreCase))
            {
                open.Enabled = true; hint.Text = "Введите одноразовый код на странице GitHub."; OpenBrowser();
            }
        }

        private void OpenBrowser()
        {
            try { Process.Start(new ProcessStartInfo(Verification) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { hint.Text = "Откройте github.com/login/device и введите код."; }
        }
    }
}
