using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace GitCreate
{
    internal sealed class UploadPreview
    {
        public string Folder, Remote, Branch, Target, Status, Commits, Message;
        public CommitIdentity Author;
        public bool AskForAuthor;
        public bool NeedsCommit { get { return Status.Length != 0; } }

        public string DescribeFiles()
        {
            var rows = new System.Text.StringBuilder();
            var items = Status.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < items.Length; i++)
            {
                string code = items[i].Substring(0, 2);
                string file = items[i].Substring(3);
                string action;
                if ((code.Contains("R") || code.Contains("C")) && i + 1 < items.Length)
                {
                    action = code.Contains("R") ? "Переименовать" : "Скопировать";
                    file = items[++i] + " → " + file;
                }
                else if (code.Contains("D")) action = "Удалить";
                else if (code == "??" || code.Contains("A")) action = "Добавить";
                else action = "Изменить";
                rows.AppendLine(action + "   " + file);
            }
            return rows.ToString().TrimEnd('\r', '\n');
        }
    }

    internal sealed class Repository
    {
        private readonly Git git;
        private readonly Action<string> log;
        public Repository(Git git, Action<string> log) { this.git = git; this.log = log; }

        private static bool AbsolutePath(string s)
        {
            return Regex.IsMatch(s, @"^[A-Za-z]:[\\/]") || s.StartsWith(@"\\");
        }

        public static string Folder(string value)
        {
            string s = value.Trim().Trim('"');
            if (!AbsolutePath(s)) throw new InvalidOperationException("Укажите полный путь к папке на компьютере.");
            string path = Path.GetFullPath(s);
            return path.Length == Path.GetPathRoot(path).Length ? path : path.TrimEnd('\\', '/');
        }

        public static string Remote(string value)
        {
            string s = value.Trim().Trim('"');
            if (AbsolutePath(s)) return Folder(s);
            if (s.StartsWith("github.com/", StringComparison.OrdinalIgnoreCase)) s = "https://" + s;
            Uri uri;
            if (!s.Any(Char.IsControl) && Uri.TryCreate(s, UriKind.Absolute, out uri))
            {
                if (uri.IsFile) return Folder(uri.LocalPath);
                if (uri.Host.Length > 0 && new[] { "https", "http", "ssh", "git" }.Contains(uri.Scheme))
                {
                    if ((uri.Scheme == "https" || uri.Scheme == "http") && uri.UserInfo.Length != 0)
                        throw new InvalidOperationException("Введите URL без данных входа. Git запросит их при подключении.");
                    return s;
                }
            }
            if (Regex.IsMatch(s, @"\A(?:[\w.-]+@)?[A-Za-z0-9][\w.-]*:(?!:)[^\s\\]+\z")) return s;
            throw new InvalidOperationException("Введите HTTPS- или SSH-адрес репозитория либо полный путь к нему на диске.");
        }

        private static void CheckLocations(string dir, string remote)
        {
            if (!AbsolutePath(remote)) return;
            string a = dir.TrimEnd('\\') + "\\", b = remote.TrimEnd('\\') + "\\";
            if (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Выберите отдельные папки для репозитория и рабочей копии. Одна папка не может содержать другую.");
        }

        private static bool HasGit(string dir)
        {
            var marker = Path.Combine(dir, ".git");
            return Directory.Exists(marker) || File.Exists(marker);
        }

        private void CheckWorking(string dir)
        {
            if (!String.Equals(Folder(git.Read(dir, "rev-parse", "--show-toplevel")), dir, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Выберите корневую папку рабочей копии.");
            string metadata = git.Read(dir, "rev-parse", "--absolute-git-dir");
            foreach (string marker in new[] { "MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD", "rebase-merge", "rebase-apply", "sequencer", "BISECT_START" })
            {
                var path = Path.Combine(metadata, marker);
                if (File.Exists(path) || Directory.Exists(path))
                    throw new InvalidOperationException("Сначала завершите текущую операцию Git в рабочей папке.");
            }
        }

        private bool HasOrigin(string dir) { return git.Read(dir, "remote").Split('\n').Any(n => n.TrimEnd('\r') == "origin"); }

        private bool SameRemote(string a, string b)
        {
            if (AbsolutePath(a) && AbsolutePath(b))
                return String.Equals(Folder(a), Folder(b), StringComparison.OrdinalIgnoreCase);
            const string github = @"\Ahttps://github\.com/([\w.-]+)/([\w.-]+?)(?:\.git)?/?\z";
            var left = Regex.Match(a, github, RegexOptions.IgnoreCase);
            var right = Regex.Match(b, github, RegexOptions.IgnoreCase);
            if (left.Success && right.Success)
                return String.Equals(left.Groups[1].Value + "/" + left.Groups[2].Value,
                    right.Groups[1].Value + "/" + right.Groups[2].Value, StringComparison.OrdinalIgnoreCase);
            return a.TrimEnd('/') == b.TrimEnd('/');
        }

        private void CheckOrigin(string dir, string remote, bool push)
        {
            string expected = git.Read(dir, "ls-remote", "--get-url", "--", remote);
            string actual = git.Read(dir, "remote", "get-url", "origin");
            if (!SameRemote(actual, expected))
                throw new InvalidOperationException("У рабочей копии другой адрес origin. Проверьте адрес и выбранную папку.");
            if (push)
            {
                var urls = git.Read(dir, "remote", "get-url", "--push", "--all", "origin").Split('\n');
                if (urls.Length != 1 || !SameRemote(urls[0], expected))
                    throw new InvalidOperationException("Адрес отправки origin отличается от выбранного репозитория. Проверьте настройки Git.");
            }
        }

        private string Branch(string dir)
        {
            var b = git.Run(dir, "symbolic-ref", "--quiet", "--short", "HEAD");
            if (b.Code != 0) throw new InvalidOperationException("Выберите локальную ветку в рабочей папке. Сейчас HEAD не указывает на ветку.");
            return b.Output.Trim();
        }

        private string Target(string dir, string branch)
        {
            if (git.Run(dir, "config", "--get", "branch." + branch + ".remote").Output.Trim() == "origin")
            {
                var merge = git.Run(dir, "config", "--get", "branch." + branch + ".merge").Output.Trim();
                if (merge.StartsWith("refs/heads/", StringComparison.Ordinal)) return merge.Substring(11);
            }
            return branch;
        }

        private string Status(string dir, params string[] prefix)
        {
            return git.Read(dir, prefix.Concat(new[] { "--no-optional-locks", "status", "--porcelain=v1", "-z", "--untracked-files=all" }).ToArray());
        }

        private CommitIdentity ResolveAuthor(string dir, string remote)
        {
            Uri url;
            var absolute = Uri.TryCreate(remote, UriKind.Absolute, out url) && !url.IsFile;
            bool https = absolute && url.Scheme == "https" && url.IsDefaultPort &&
                url.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase);
            bool ssh = (absolute && url.Scheme == "ssh" &&
                (url.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                 url.Host.Equals("ssh.github.com", StringComparison.OrdinalIgnoreCase))) ||
                Regex.IsMatch(remote, @"\A(?:[\w.-]+@)?github\.com:(?![\\/])", RegexOptions.IgnoreCase);
            if (https || ssh)
            {
                var profile = git.GitHubAuthor(https);
                if (profile != null) return profile;
            }

            var effectiveAuthor = git.Run(dir, "-c", "user.useConfigOnly=true", "var", "GIT_AUTHOR_IDENT");
            if (effectiveAuthor.Code == 0)
            {
                var ident = Regex.Match(effectiveAuthor.Output, @"\A(.+?) <([^<>]+)> ");
                if (ident.Success) return new CommitIdentity(ident.Groups[1].Value, ident.Groups[2].Value);
            }
            return new CommitIdentity(git.Run(dir, "config", "--get", "user.name").Output,
                git.Run(dir, "config", "--get", "user.email").Output).WithSavedDefaults();
        }

        private static string RefHash(string refs, string branch)
        {
            string suffix = "\trefs/heads/" + branch;
            var line = refs.Split('\n').Select(s => s.TrimEnd('\r')).FirstOrDefault(s => s.EndsWith(suffix, StringComparison.Ordinal));
            return line == null ? null : line.Substring(0, line.IndexOf('\t'));
        }

        public void CreateBare(string path)
        {
            var dir = Folder(path);
            if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
                throw new InvalidOperationException("Для нового репозитория выберите пустую папку.");
            git.Read(null, "init", "--bare", "--initial-branch=main", "--", dir);
        }

        public void CreateWorking(string path)
        {
            var dir = Folder(path);
            if (HasGit(dir) || (File.Exists(Path.Combine(dir, "HEAD")) && Directory.Exists(Path.Combine(dir, "objects"))))
                throw new InvalidOperationException("В этой папке уже есть репозиторий Git.");
            git.Read(null, "init", "--initial-branch=main", "--", dir);
        }

        public string Download(string address, string path)
        {
            string dir = Folder(path), remote = Remote(address);
            CheckLocations(dir, remote);
            if (!HasGit(dir))
            {
                if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
                    throw new InvalidOperationException("В выбранной папке уже есть файлы. Для клонирования укажите пустую или новую папку.");
                log("Клонирование репозитория…");
                git.RemoteRead(null, remote, "clone", "--", remote, dir);
                return "Репозиторий клонирован в " + dir;
            }
            CheckWorking(dir);
            if (!HasOrigin(dir)) throw new InvalidOperationException("У папки нет origin. Для клонирования выберите пустую или новую папку.");
            CheckOrigin(dir, remote, false);
            var branch = Branch(dir);
            var target = Target(dir, branch);
            log("Проверка ветки " + target + "…");
            var refs = git.RemoteRead(dir, remote, "ls-remote", "--refs", "--", "origin");
            if (refs.Length == 0) return "Репозиторий пока пуст.";
            if (RefHash(refs, target) == null) throw new InvalidOperationException("В репозитории нет ветки «" + target + "».");
            var before = git.Run(dir, "rev-parse", "--verify", "HEAD").Output.Trim();
            git.RemoteRead(dir, remote, "fetch", "--no-tags", "origin", "refs/heads/" + target);
            git.Read(dir, "merge", "--ff-only", "--no-autostash", "--no-overwrite-ignore", "FETCH_HEAD");
            return before == git.Read(dir, "rev-parse", "HEAD") ? "Рабочая копия уже актуальна." : "Рабочая копия обновлена.";
        }

        // An empty clone supplies the server's initial branch and lets us preview
        // ignored/untracked files without modifying the user's directory on cancel.
        private string InspectEmpty(string remote, string previewFolder, out string status)
        {
            string temp = Path.Combine(Path.GetTempPath(), "GitCreate-" + Guid.NewGuid().ToString("N"));
            try
            {
                git.RemoteRead(null, remote, "clone", "--no-checkout", "--", remote, temp);
                var refs = git.Run(temp, "show-ref", "--quiet");
                if (refs.Code == 0) throw new InvalidOperationException("В репозитории появились изменения. Повторите проверку.");
                if (refs.Code != 1) refs.Check();
                status = previewFolder == null ? "" :
                    Status(previewFolder, "--git-dir=" + Path.Combine(temp, ".git"), "--work-tree=" + previewFolder);
                return Branch(temp);
            }
            finally
            {
                if (Directory.Exists(temp))
                {
                    foreach (var file in Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories))
                        File.SetAttributes(file, FileAttributes.Normal);
                    Directory.Delete(temp, true);
                }
            }
        }

        public string Upload(string address, string path, Func<UploadPreview, bool> confirm)
        {
            string dir = Folder(path), remote = Remote(address);
            CheckLocations(dir, remote);
            if (!Directory.Exists(dir)) throw new InvalidOperationException("Выберите существующую папку с файлами для загрузки.");
            bool existing = HasGit(dir);
            bool origin = false;
            if (existing)
            {
                CheckWorking(dir);
                origin = HasOrigin(dir);
                if (origin) CheckOrigin(dir, remote, true);
            }
            else if (File.Exists(Path.Combine(dir, "HEAD")) && Directory.Exists(Path.Combine(dir, "objects")))
                throw new InvalidOperationException("Выбрана папка служебных данных Git. Укажите рабочую папку с файлами.");

            log("Проверка репозитория и локальных изменений…");
            string refs = git.RemoteRead(dir, remote, "ls-remote", "--refs", "--", remote);
            if (!origin && refs.Length > 0)
                throw new InvalidOperationException("В репозитории уже есть история. Склонируйте его в отдельную папку, затем добавьте в неё свои файлы.");
            string status;
            string branch;
            if (existing) { status = Status(dir); branch = Branch(dir); }
            else branch = InspectEmpty(remote, dir, out status);
            string target = origin ? Target(dir, branch) : branch;
            bool hasHead = existing && git.Run(dir, "rev-parse", "--verify", "HEAD").Code == 0;
            string remoteHash = RefHash(refs, target);
            string localHash = hasHead ? git.Read(dir, "rev-parse", "HEAD") : null;
            if (remoteHash != null && remoteHash != localHash)
            {
                git.RemoteRead(dir, remote, "fetch", "--no-tags", "origin", "refs/heads/" + target);
                remoteHash = git.Read(dir, "rev-parse", "FETCH_HEAD");
                if (!hasHead || git.Run(dir, "merge-base", "--is-ancestor", remoteHash, localHash).Code != 0)
                    throw new InvalidOperationException("В удалённой ветке есть изменения. Сначала обновите рабочую копию.");
            }
            if (status.Length == 0 && localHash == remoteHash)
                return hasHead ? "Все изменения уже загружены." : "Нет файлов для первого коммита. Проверьте папку и правила .gitignore.";
            if (existing && refs.Length == 0)
            {
                string unused;
                target = InspectEmpty(remote, null, out unused);
            }
            string commits = hasHead && localHash != remoteHash
                ? git.Read(dir, "log", "-12", "--oneline", remoteHash == null ? "HEAD" : remoteHash + "..HEAD") : "";
            var preview = new UploadPreview {
                Folder = dir, Remote = remote, Branch = branch, Target = target, Status = status, Commits = commits,
                Message = hasHead ? "Обновление файлов" : "Первый коммит"
            };
            if (preview.NeedsCommit)
            {
                preview.Author = ResolveAuthor(dir, remote);
                preview.AskForAuthor = !preview.Author.IsComplete;
            }
            if (!confirm(preview)) return "Загрузка отменена.";

            if (!existing) CreateWorkingBranch(dir, branch);
            if (!origin)
            {
                if (git.RemoteRead(dir, remote, "ls-remote", "--refs", "--", remote).Length > 0)
                    throw new InvalidOperationException("Репозиторий изменился после проверки. Повторите загрузку.");
                git.Read(dir, "remote", "add", "origin", remote);
            }
            CheckWorking(dir);
            CheckOrigin(dir, remote, true);
            if (Branch(dir) != branch || Status(dir) != status ||
                (git.Run(dir, "rev-parse", "--verify", "HEAD").Code == 0 ? git.Read(dir, "rev-parse", "HEAD") : null) != localHash)
                throw new InvalidOperationException("Содержимое или ветка рабочей папки изменились. Повторите загрузку для проверки.");
            if (preview.NeedsCommit)
            {
                log("Создание коммита…");
                git.Read(dir, "add", "--all", "--", ".");
                var staged = git.Run(dir, "diff", "--cached", "--quiet", "--exit-code");
                if (staged.Code == 0 && !hasHead) return "Нет файлов для первого коммита.";
                if (staged.Code == 1)
                {
                    git.Commit(dir, preview.Author, preview.Message);
                    if (preview.AskForAuthor) preview.Author.Remember();
                }
                else staged.Check();
            }
            log("Отправка в ветку " + target + "…");
            git.RemoteRead(dir, remote, "-c", "push.followTags=false", "-c", "remote.origin.mirror=false",
                "push", "--set-upstream", "origin", "refs/heads/" + branch + ":refs/heads/" + target);
            return "Ветка " + target + " загружена. Коммит " + git.Read(dir, "rev-parse", "--short", "HEAD") + ".";
        }

        private void CreateWorkingBranch(string dir, string branch)
        {
            if (HasGit(dir)) throw new InvalidOperationException("В папке появился другой репозиторий. Повторите проверку.");
            git.Read(dir, "init", "--initial-branch=" + branch);
        }
    }
}
