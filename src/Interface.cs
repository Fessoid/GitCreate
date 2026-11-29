using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GitCreate
{
    internal static class Ui
    {
        public static readonly Color Canvas = Color.FromArgb(244, 247, 246);
        public static readonly Color Ink = Color.FromArgb(30, 47, 43);
        public static readonly Color Muted = Color.FromArgb(82, 102, 94);
        public static readonly Color Line = Color.FromArgb(210, 221, 216);
        public static readonly Color Green = Color.FromArgb(16, 103, 78);
        public static Font Font(float size, bool bold = false)
        { return new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular); }

        public static Label Label(string value, float size, bool bold = false)
        {
            return new Label { Text = value, Font = Font(size, bold), ForeColor = Ink, AutoSize = true,
                Anchor = AnchorStyles.Left, Margin = Padding.Empty, UseMnemonic = false };
        }

        public static Button Button(string value, bool primary = false)
        {
            var b = new Button { Text = value, AutoSize = true, MinimumSize = new Size(0, 34),
                FlatStyle = FlatStyle.Flat, ForeColor = primary ? Color.White : Ink,
                BackColor = primary ? Green : Color.White, Font = Font(10, primary),
                Padding = new Padding(10, 2, 10, 2), Cursor = Cursors.Hand, Margin = Padding.Empty,
                UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderColor = primary ? Green : Line;
            b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(13, 88, 67) : Canvas;
            return b;
        }

        public static TableLayoutPanel Stack(int rows, Padding padding)
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows,
                Margin = Padding.Empty, Padding = padding, GrowStyle = TableLayoutPanelGrowStyle.FixedSize };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return panel;
        }

        public static void Rows(TableLayoutPanel panel, params int[] heights)
        {
            foreach (int h in heights)
                panel.RowStyles.Add(h == -1 ? new RowStyle(SizeType.Percent, 100) :
                    h == 0 ? new RowStyle(SizeType.AutoSize) : new RowStyle(SizeType.Absolute, h));
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr param, string value);

        public static TextBox Input(string hint, string accessible)
        {
            var box = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle,
                Font = Font(11), Margin = Padding.Empty, AccessibleName = accessible };
            box.HandleCreated += delegate { SendMessage(box.Handle, 0x1501, (IntPtr)1, hint); };
            return box;
        }

        public static string Browse(IWin32Window owner, string title, string current)
        {
            using (var d = new FolderBrowserDialog { Description = title, ShowNewFolderButton = true })
            {
                string path = FolderHistory.LocalPath(current);
                while (path.Length > 0 && !System.IO.Directory.Exists(path))
                    path = System.IO.Path.GetDirectoryName(path) ?? "";
                if (path.Length > 0) d.SelectedPath = path;
                return d.ShowDialog(owner) == DialogResult.OK ? d.SelectedPath : null;
            }
        }

        public static FlowLayoutPanel Actions()
        {
            return new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
                FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = true };
        }

        public static void Inset(Control c, int top, int bottom)
        { c.Margin = new Padding(0, top, 0, bottom); }
    }

    internal sealed class Card : TableLayoutPanel
    {
        public Card()
        {
            BackColor = Color.White; Margin = Padding.Empty; Dock = DockStyle.Fill;
            DoubleBuffered = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Ui.Line)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    internal sealed class ReviewDialog : Form
    {
        public ReviewDialog(UploadPreview info)
        {
            Text = "Проверка загрузки"; Font = Ui.Font(10); BackColor = Ui.Canvas;
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            MinimizeBox = false; MaximizeBox = false; ShowIcon = false;
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(620, screen.Width - 40), Math.Min(info.NeedsCommit ? 614 : 440, screen.Height - 90));
            MinimumSize = new Size(Math.Min(440, Width), Math.Min(400, Height));
            var layout = Ui.Stack(9, new Padding(22, 15, 22, 18));
            Ui.Rows(layout, 38, 0, 36, -1, 0, 0, 0, 0, 50);
            Controls.Add(layout);
            layout.Controls.Add(Ui.Label("Проверка загрузки", 18, true), 0, 0);
            var destination = Ui.Stack(3, Padding.Empty);
            destination.AutoSize = true; Ui.Rows(destination, 21, 21, 21);
            var lines = new[] { "Репозиторий: " + info.Remote, "Папка: " + info.Folder,
                "Ветка: " + (info.Branch == info.Target ? info.Target : info.Branch + " → " + info.Target) };
            for (int i = 0; i < lines.Length; i++)
            {
                var line = Ui.Label(lines[i], 9);
                line.AutoSize = false; line.AutoEllipsis = true; line.Dock = DockStyle.Fill;
                line.TextAlign = ContentAlignment.MiddleLeft; line.ForeColor = Ui.Muted;
                destination.Controls.Add(line, 0, i);
            }
            layout.Controls.Add(destination, 0, 1);
            layout.Controls.Add(Ui.Label(info.NeedsCommit ? "Изменения для коммита" : "Коммиты для отправки", 10, true), 0, 2);
            string summary = info.DescribeFiles();
            if (info.Commits.Length > 0)
                summary += (summary.Length > 0 ? Environment.NewLine + Environment.NewLine + "Коммиты для отправки" + Environment.NewLine : "") +
                    info.Commits.Replace("\r", "").Replace("\n", Environment.NewLine);
            var changes = new TextBox { Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both,
                BackColor = Color.White, Font = new Font("Consolas", 10), ForeColor = Ui.Ink, Dock = DockStyle.Fill,
                Margin = Padding.Empty, Text = summary, AccessibleName = "Список изменений" };
            layout.Controls.Add(changes, 0, 3);
            var message = Ui.Input("", "Сообщение коммита");
            var name = Ui.Input("Имя автора", "Имя автора");
            var email = Ui.Input("Электронная почта", "Почта автора");
            if (info.NeedsCommit)
            {
                var messageLabel = Ui.Label("Сообщение коммита", 10, true); Ui.Inset(messageLabel, 12, 4);
                layout.Controls.Add(messageLabel, 0, 4);
                message.Text = info.Message; layout.Controls.Add(message, 0, 5);
                var authorLabel = Ui.Label("Автор коммита", 10, true); Ui.Inset(authorLabel, 10, 4);
                layout.Controls.Add(authorLabel, 0, 6);
                if (info.AskForAuthor)
                {
                    var authorRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty };
                    authorRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45)); authorRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
                    name.Text = info.Author.Name; email.Text = info.Author.Email; name.Margin = new Padding(0, 0, 8, 0);
                    authorRow.Controls.Add(name, 0, 0); authorRow.Controls.Add(email, 1, 0); layout.Controls.Add(authorRow, 0, 7);
                }
                else
                {
                    var author = Ui.Input("", "Автор коммита");
                    author.ReadOnly = true; author.BackColor = Ui.Canvas;
                    author.Text = info.Author.Name + " <" + info.Author.Email + ">";
                    layout.Controls.Add(author, 0, 7);
                }
            }
            var buttons = Ui.Actions(); buttons.Padding = new Padding(0, 12, 0, 0);
            var ok = Ui.Button("Загрузить", true); var cancel = Ui.Button("Отмена");
            cancel.DialogResult = DialogResult.Cancel; cancel.Margin = new Padding(0, 0, 8, 0);
            buttons.Controls.Add(ok); buttons.Controls.Add(cancel); layout.Controls.Add(buttons, 0, 8);
            CancelButton = cancel;
            ok.Click += delegate {
                if (info.NeedsCommit)
                {
                    foreach (var input in info.AskForAuthor ? new[] { message, name, email } : new[] { message })
                    {
                        if (input.Text.Trim().Length != 0) continue;
                        MessageBox.Show(this, "Заполните поле «" + input.AccessibleName + "».", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        input.Focus(); return;
                    }
                    info.Message = message.Text.Trim();
                    if (info.AskForAuthor) info.Author = new CommitIdentity(name.Text, email.Text);
                }
                DialogResult = DialogResult.OK;
            };
        }
    }

    internal sealed class CreateDialog : Form
    {
        private readonly TextBox name = Ui.Input("my-project", "Название репозитория");
        private readonly TextBox path = Ui.Input(@"C:\Projects\project.git", "Папка нового репозитория");
        private readonly CheckBox visibility = new CheckBox { Text = "Приватный репозиторий", Checked = true, AutoSize = true, Anchor = AnchorStyles.Left };
        private readonly ComboBox location = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Размещение репозитория" };
        public bool OnGitHub { get { return location.SelectedIndex == 0; } }
        public string Value { get { return (OnGitHub ? name : path).Text.Trim(); } }
        public bool IsPrivate { get { return visibility.Checked; } }
        public CreateDialog(string lastFolder)
        {
            Text = "Создать репозиторий"; Font = Ui.Font(10); BackColor = Ui.Canvas;
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(440, 296); FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = ShowIcon = false;
            var layout = Ui.Stack(7, new Padding(22, 14, 22, 16)); Ui.Rows(layout, 36, 25, 35, 25, 35, 40, -1);
            Controls.Add(layout); layout.Controls.Add(Ui.Label("Новый репозиторий", 15, true), 0, 0);
            layout.Controls.Add(Ui.Label("Расположение", 10, true), 0, 1);
            location.Items.AddRange(new object[] { "GitHub", "На диске" }); layout.Controls.Add(location, 0, 2);
            var caption = Ui.Label("Название", 10, true); layout.Controls.Add(caption, 0, 3);
            var entry = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
            entry.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); entry.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var browse = Ui.Button("Обзор…"); browse.MinimumSize = Size.Empty; browse.Margin = new Padding(6, 0, 0, 0);
            browse.Click += delegate {
                string selected = Ui.Browse(this, "Выберите пустую папку для репозитория", path.Text.Length > 0 ? path.Text : lastFolder);
                if (selected != null) path.Text = selected;
            };
            var editArea = new Panel { Margin = Padding.Empty, Dock = DockStyle.Fill };
            editArea.Controls.Add(name); editArea.Controls.Add(path);
            entry.Controls.Add(editArea, 0, 0); entry.Controls.Add(browse, 1, 0);
            layout.Controls.Add(entry, 0, 4); layout.Controls.Add(visibility, 0, 5);
            location.SelectedIndexChanged += delegate {
                caption.Text = OnGitHub ? "Название" : "Новая или пустая папка";
                name.Visible = visibility.Visible = OnGitHub; path.Visible = browse.Visible = !OnGitHub;
            };
            location.SelectedIndex = 0;
            var buttons = Ui.Actions(); var ok = Ui.Button("Создать", true); var cancel = Ui.Button("Отмена");
            cancel.Margin = new Padding(0, 0, 8, 0); cancel.DialogResult = DialogResult.Cancel;
            ok.Click += delegate { if (Value.Length > 0) DialogResult = DialogResult.OK; else (OnGitHub ? name : path).Focus(); };
            buttons.Controls.Add(ok); buttons.Controls.Add(cancel); layout.Controls.Add(buttons, 0, 6);
            AcceptButton = ok; CancelButton = cancel; ActiveControl = name;
        }
    }
}
