using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GitCreate
{
    internal sealed class MainForm : Form
    {
        private readonly TextBox address = Ui.Input("https://github.com/owner/project.git", "Репозиторий");
        private readonly TextBox folder = Ui.Input(@"C:\Projects\project", "Папка на компьютере");
        private readonly TabControl tabs = new TabControl();
        private readonly RichTextBox[] journals = new RichTextBox[3];
        private readonly FolderHistory history = new FolderHistory();
        private int operationTab;
        private const int InitTab = 0, CloneTab = 1, CreateTab = 2;
        private readonly Label state = Ui.Label("Готово к работе", 9, true);
        private readonly ProgressBar progress = new ProgressBar();
        private readonly Button menu = Ui.Button("Репозиторий  ▾");
        private Control fields;
        private readonly Button download = Ui.Button("Скачать/Клонировать");
        private readonly Button upload = Ui.Button("Загрузить в репозиторий", true);
        private readonly ContextMenuStrip repoMenu = new ContextMenuStrip();
        private Git git;
        private bool busy;

        public MainForm()
        {
            Text = "GitCreate"; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            Font = Ui.Font(10); BackColor = Ui.Canvas; StartPosition = FormStartPosition.CenterScreen;
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(780, screen.Width - 40), Math.Min(628, screen.Height - 90));
            MinimumSize = new Size(Math.Min(518, Width), Math.Min(545, Height));
            var root = Ui.Stack(2, Padding.Empty); Ui.Rows(root, 66, -1);
            Controls.Add(root); root.Controls.Add(Header(), 0, 0);
            var body = Ui.Stack(4, new Padding(22, 18, 22, 20)); Ui.Rows(body, 0, 50, -1, 3);
            root.Controls.Add(body, 0, 1);
            address.Text = history.RepositoryAddress; folder.Text = history.Working;
            fields = Inputs(); body.Controls.Add(fields, 0, 0);
            var logTitle = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            logTitle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); logTitle.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            logTitle.Controls.Add(Ui.Label("Журнал операций", 13, true), 0, 0);
            state.Anchor = AnchorStyles.Right; state.ForeColor = Ui.Green; logTitle.Controls.Add(state, 1, 0);
            body.Controls.Add(logTitle, 0, 1);
            tabs.Dock = DockStyle.Fill; tabs.Margin = Padding.Empty;
            tabs.AccessibleName = "Раздел журнала"; tabs.ShowToolTips = true;
            string[] titles = { "Инициализация", "Клонирование", "Создание" };
            string[] hints = { "Инициализация рабочей папки и загрузка файлов", "Клонирование и обновление рабочей копии", "Создание репозитория" };
            for (int i = 0; i < titles.Length; i++)
            {
                var page = new TabPage(titles[i]) { BackColor = Color.White, Padding = new Padding(10), ToolTipText = hints[i] };
                var journal = new RichTextBox { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.White,
                    BorderStyle = BorderStyle.None, Font = new Font("Consolas", 10), ForeColor = Ui.Ink,
                    ReadOnly = true, DetectUrls = false, AccessibleName = "Журнал — " + titles[i] };
                journals[i] = journal; page.Controls.Add(journal); tabs.TabPages.Add(page);
            }
            body.Controls.Add(tabs, 0, 2);
            progress.Dock = DockStyle.Fill; progress.Margin = Padding.Empty; progress.Visible = false;
            progress.Style = ProgressBarStyle.Marquee; body.Controls.Add(progress, 0, 3);
            download.Click += delegate { Synchronize(false); };
            upload.Click += delegate { Synchronize(true); };
            Shown += delegate {
                Run(InitTab, "Подготовка встроенного Git…", () => git.Read(null, "--version"));
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (busy && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    MessageBox.Show(this, "Дождитесь завершения операции. Если Git открыл окно входа, завершите или отмените вход в нём.",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            FormClosed += delegate { SaveFolders(); };
        }

        private Control Header()
        {
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Ui.Ink, ColumnCount = 4, RowCount = 1,
                Padding = new Padding(21, 0, 16, 0), Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 46));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var mark = new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(36, 36), Anchor = AnchorStyles.Left, Margin = Padding.Empty };
            header.Controls.Add(mark, 0, 0);
            var brand = Ui.Label("GitCreate", 18, true); brand.ForeColor = Color.White;
            header.Controls.Add(brand, 1, 0);
            var about = Ui.Button("О программе");
            foreach (var b in new[] { menu, about })
            {
                b.BackColor = Ui.Ink; b.ForeColor = Color.White; b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(49, 71, 62); b.Anchor = AnchorStyles.Right;
                b.Font = Ui.Font(9); b.Padding = new Padding(6, 0, 6, 0);
            }
            header.Controls.Add(menu, 2, 0); header.Controls.Add(about, 3, 0);
            repoMenu.Font = Ui.Font(10);
            repoMenu.Items.Add("Создать репозиторий…", null, delegate { CreateRepository(); });
            repoMenu.Items.Add("Инициализировать папку", null, delegate { InitializeFolder(); });
            repoMenu.Items.Add(new ToolStripSeparator());
            repoMenu.Items.Add("Войти в GitHub…", null, delegate {
                Run(tabs.SelectedIndex, "Вход в GitHub…", delegate { RequestLogin(); return "Вход в GitHub выполнен."; });
            });
            menu.Click += delegate { repoMenu.Show(menu, new Point(0, menu.Height)); };
            about.Click += delegate {
                MessageBox.Show(this, "GitCreate " + Application.ProductVersion + "\n\nВстроенные клиенты MinGit и GitHub CLI выполняют операции с репозиториями и вход через браузер." +
                    "\n\nДля первой загрузки укажите пустой репозиторий и папку с файлами. Проверьте список изменений и подтвердите отправку." +
                    "\n\nАдрес репозитория может быть HTTPS- или SSH-адресом либо путём на диске.",
                    "О программе", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            return header;
        }

        private Control Inputs()
        {
            var card = new Card { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, RowCount = 5, Padding = new Padding(17, 13, 17, 16) };
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Ui.Rows(card, 0, 0, 0, 0, 0);
            var urlLabel = Ui.Label("Репозиторий", 10, true); Ui.Inset(urlLabel, 0, 6);
            card.Controls.Add(urlLabel, 0, 0); card.Controls.Add(FolderRow(address, true), 0, 1);
            var folderLabel = Ui.Label("Папка на компьютере", 10, true); Ui.Inset(folderLabel, 13, 6);
            card.Controls.Add(folderLabel, 0, 2);
            card.Controls.Add(FolderRow(folder, false), 0, 3);
            var actions = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = Padding.Empty,
                Padding = new Padding(0, 16, 0, 0) };
            download.Margin = new Padding(0, 0, 8, 2); upload.Margin = new Padding(0, 0, 0, 2);
            actions.Controls.Add(download); actions.Controls.Add(upload); card.Controls.Add(actions, 0, 4);
            return card;
        }

        private void SaveFolders() { history.Save(address.Text.Trim(), folder.Text.Trim()); }

        private Control FolderRow(TextBox input, bool repository)
        {
            var row = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            input.Dock = DockStyle.None; input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            var browse = Ui.Button("Обзор…"); var open = Ui.Button("Открыть");
            string what = repository ? "папку репозитория" : "рабочую папку";
            browse.AccessibleName = "Выбрать " + what; open.AccessibleName = "Открыть " + what;
            foreach (var b in new[] { browse, open })
            {
                b.MinimumSize = new Size(0, 26); b.Font = Ui.Font(9);
                b.Padding = new Padding(5, 0, 5, 0); b.Margin = new Padding(6, 0, 0, 0);
            }
            browse.Click += delegate {
                var current = FolderHistory.LocalPath(input.Text);
                if (current.Length == 0) current = repository ? history.RepositoryFolder : history.Working;
                var selected = Ui.Browse(this, "Выберите " + what, current);
                if (selected != null) { input.Text = selected; SaveFolders(); }
            };
            open.Click += delegate {
                var path = FolderHistory.LocalPath(input.Text);
                try
                {
                    if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Папка не найдена.\n" + path);
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" });
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Открыть папку", MessageBoxButtons.OK, MessageBoxIcon.Information); }
            };
            open.Enabled = FolderHistory.LocalPath(input.Text).Length > 0;
            input.TextChanged += delegate { open.Enabled = FolderHistory.LocalPath(input.Text).Length > 0; };
            input.Leave += delegate { SaveFolders(); };
            row.Controls.Add(input, 0, 0); row.Controls.Add(browse, 1, 0); row.Controls.Add(open, 2, 0);
            return row;
        }

        private void Log(string message)
        {
            if (InvokeRequired) { Invoke((Action<string>)Log, message); return; }
            var journal = journals[operationTab];
            journal.SelectionStart = journal.TextLength;
            journal.SelectionColor = Ui.Muted; journal.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  ");
            journal.SelectionColor = Ui.Ink; journal.AppendText(message.TrimEnd() + Environment.NewLine);
            journal.ScrollToCaret();
        }

        private async void Run(int tab, string title, Func<string> operation, Action<string> success = null)
        {
            if (busy) return;
            busy = true; progress.Visible = true; state.Text = "Выполняется…"; state.ForeColor = Ui.Muted;
            operationTab = tabs.SelectedIndex = tab;
            fields.Enabled = menu.Enabled = false; SaveFolders();
            Log(title);
            try
            {
                string result = await Task.Run(delegate {
                    if (git == null) { git = ClientBundle.Open(); git.SignIn = RequestLogin; }
                    return operation();
                });
                if (success != null) success(result); else Log(result);
                SaveFolders();
                state.Text = "Готово"; state.ForeColor = Ui.Green;
            }
            catch (OperationCanceledException)
            {
                Log("Вход отменён."); state.Text = "Отменено"; state.ForeColor = Ui.Muted;
            }
            catch (Exception ex)
            {
                Log(ex.Message); state.Text = "Ошибка"; state.ForeColor = Color.FromArgb(157, 58, 39);
            }
            finally
            {
                busy = false; progress.Visible = false;
                fields.Enabled = menu.Enabled = true;
            }
        }

        private void Synchronize(bool sending)
        {
            string url = address.Text, path = folder.Text;
            Run(sending ? InitTab : CloneTab, sending ? "Загрузка в репозиторий" : "Скачивание репозитория", delegate {
                var repo = new Repository(git, Log);
                if (!sending) return repo.Download(url, path);
                return repo.Upload(url, path, info => (bool)Invoke((Func<bool>)delegate {
                    using (var dialog = new ReviewDialog(info)) return dialog.ShowDialog(this) == DialogResult.OK;
                }));
            });
        }

        private void InitializeFolder()
        {
            string path = folder.Text.Trim();
            if (path.Length == 0) path = Ui.Browse(this, "Выберите рабочую папку", history.Working);
            if (path == null) return;
            folder.Text = path;
            Run(InitTab, "Инициализация рабочей папки…", delegate {
                new Repository(git, Log).CreateWorking(path);
                return "Рабочая папка готова: " + path;
            });
        }

        private void CreateRepository()
        {
            string input; bool isPrivate, online;
            using (var dialog = new CreateDialog(history.RepositoryFolder))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                input = dialog.Value; isPrivate = dialog.IsPrivate; online = dialog.OnGitHub;
            }
            Run(CreateTab, online ? "Создание репозитория на GitHub…" : "Создание репозитория на диске…", delegate {
                if (online) return git.CreateOnGitHub(input, isPrivate);
                new Repository(git, Log).CreateBare(input); return Repository.Folder(input);
            }, value => { address.Text = value; Log("Репозиторий создан: " + value); });
        }

        private void RequestLogin()
        {
            Exception error = null;
            var result = (DialogResult)Invoke((Func<DialogResult>)delegate {
                using (var dialog = new LoginDialog(git)) {
                    var answer = dialog.ShowDialog(this); error = dialog.Error; return answer;
                }
            });
            if (error != null) throw new InvalidOperationException("Вход в GitHub не завершён.\n" + error.Message, error);
            if (result != DialogResult.OK) throw new OperationCanceledException();
        }
    }
}
