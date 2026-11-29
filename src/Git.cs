using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace GitCreate
{
    internal sealed class GitResult
    {
        public int Code;
        public string Output, Error;
        public void Check()
        {
            if (Code == 0) return;
            string detail = (Error.Length == 0 ? Output : Error).Trim();
            throw new InvalidOperationException(detail.Length > 0 ? detail : "Команда завершилась с кодом " + Code + ".");
        }
    }

    internal sealed class Git
    {
        private readonly string exe, gh, helper;
        public Action SignIn;

        public Git(string exe, string gh)
        {
            this.exe = exe; this.gh = gh;
            string quotedGh = "'" + gh.Replace('\\', '/').Replace("'", "'\"'\"'") + "'";
            helper = "credential.https://github.com.helper=!" + quotedGh + " auth git-credential";
        }

        private static string Quote(string value)
        {
            var result = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { backslashes++; continue; }
                result.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
                result.Append(c);
                backslashes = 0;
            }
            result.Append('\\', backslashes * 2);
            return result.Append('"').ToString();
        }

        private GitResult Execute(string tool, string dir, string[] args, Action<string> stderr, CancellationToken cancel,
            CommitIdentity author = null)
        {
            cancel.ThrowIfCancellationRequested();
            var start = new ProcessStartInfo(tool, String.Join(" ", args.Select(Quote))) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = dir ?? Path.GetTempPath()
            };
            var env = start.EnvironmentVariables;
            env["PATH"] = Path.GetDirectoryName(exe) + ";" + Path.GetDirectoryName(gh) + ";" + env["PATH"];
            env["GIT_TERMINAL_PROMPT"] = "0";
            env["GH_PROMPT_DISABLED"] = "1"; env["GH_NO_UPDATE_NOTIFIER"] = "1";
            env["GH_HOST"] = "github.com"; env["NO_COLOR"] = "1"; env["GH_PAGER"] = "cat";
            foreach (var key in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR",
                "GIT_EXEC_PATH", "GH_TOKEN", "GITHUB_TOKEN", "GH_DEBUG", "GH_FORCE_TTY" }) env.Remove(key);
            if (author != null)
            {
                env["GIT_AUTHOR_NAME"] = env["GIT_COMMITTER_NAME"] = author.Name;
                env["GIT_AUTHOR_EMAIL"] = env["GIT_COMMITTER_EMAIL"] = author.Email;
            }
            using (var proc = Process.Start(start))
            using (cancel.Register(delegate {
                try { if (!proc.HasExited) proc.Kill(); } catch (InvalidOperationException) { } catch (Win32Exception) { }
            }))
            {
                proc.StandardInput.Close();
                var stdout = proc.StandardOutput.ReadToEndAsync();
                var errors = new StringBuilder();
                string line;
                while ((line = proc.StandardError.ReadLine()) != null)
                {
                    if (stderr == null) errors.AppendLine(line);
                    else stderr(line);
                }
                proc.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                return new GitResult { Code = proc.ExitCode, Output = stdout.GetAwaiter().GetResult(), Error = errors.ToString() };
            }
        }

        public GitResult Run(string dir, params string[] args)
        {
            return Execute(exe, dir, new[] { "-c", "credential.https://github.com.helper=", "-c", helper }.Concat(args).ToArray(), null, CancellationToken.None);
        }

        public string Read(string dir, params string[] args)
        {
            var result = Run(dir, args); result.Check(); return result.Output.TrimEnd('\r', '\n');
        }

        public void Commit(string dir, CommitIdentity author, string message)
        {
            Execute(exe, dir, new[] { "commit", "-m", message }, null, CancellationToken.None, author).Check();
        }

        public string RemoteRead(string dir, string address, params string[] args)
        {
            var result = Run(dir, args);
            Uri uri;
            if (result.Code != 0 && Uri.TryCreate(address, UriKind.Absolute, out uri) &&
                uri.Scheme == "https" && uri.IsDefaultPort && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
                AccessDenied(result.Error))
            {
                if (SignIn != null && !HasGitHubLogin())
                {
                    SignIn();
                    result = Run(dir, args);
                }
                if (result.Code != 0 && AccessDenied(result.Error))
                    throw new InvalidOperationException("Проверьте адрес репозитория и права аккаунта GitHub. Для смены аккаунта выберите «Репозиторий → Войти в GitHub».\n" + result.Error.Trim());
            }
            result.Check(); return result.Output.TrimEnd('\r', '\n');
        }

        private static bool AccessDenied(string message)
        {
            return Regex.IsMatch(message, "authentication failed|could not read (username|password)|terminal prompts disabled|repository not found|error: 40[13]", RegexOptions.IgnoreCase);
        }

        public bool HasGitHubLogin()
        {
            var result = Execute(gh, null, new[] { "auth", "status", "--active", "--hostname", "github.com" }, null, CancellationToken.None);
            if (result.Code == 0) return true;
            string detail = result.Output + result.Error;
            if (Regex.IsMatch(detail, "not logged (in|into)|token .*invalid|authentication (has expired|failed)|HTTP 401", RegexOptions.IgnoreCase))
                return false;
            result.Check();
            return false;
        }

        public void Login(Action<string> progress, CancellationToken cancel)
        {
            var errors = new StringBuilder();
            var result = Execute(gh, null, new[] { "auth", "login", "--hostname", "github.com", "--git-protocol", "https", "--web" }, line => {
                progress(line);
                if (line.IndexOf("one-time code", StringComparison.OrdinalIgnoreCase) < 0 &&
                    line.IndexOf("https://github.com/login/device", StringComparison.OrdinalIgnoreCase) < 0)
                    errors.AppendLine(line);
            }, cancel);
            result.Error = errors.ToString(); result.Check();
        }

        public CommitIdentity GitHubAuthor(bool requireLogin)
        {
            var args = new[] { "api", "--hostname", "github.com", "user", "--jq", "{login, id, name, email}" };
            var result = Execute(gh, null, args, null, CancellationToken.None);
            if (result.Code != 0 && !requireLogin) return null;
            if (result.Code != 0 && SignIn != null &&
                Regex.IsMatch(result.Error, @"\bgh auth login\b|HTTP 401\b", RegexOptions.IgnoreCase))
            {
                SignIn();
                result = Execute(gh, null, args, null, CancellationToken.None);
            }
            if (result.Code != 0)
                throw new InvalidOperationException("Не удалось получить автора из аккаунта GitHub.\n" + result.Error.Trim());

            var profile = new JavaScriptSerializer().Deserialize<GitHubProfile>(result.Output);
            if (profile == null || String.IsNullOrWhiteSpace(profile.login) || profile.id <= 0)
                throw new InvalidOperationException("GitHub не вернул имя аккаунта или его идентификатор.");
            string name = String.IsNullOrWhiteSpace(profile.name) ? profile.login : profile.name;
            string email = String.IsNullOrWhiteSpace(profile.email)
                ? profile.id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "+" + profile.login + "@users.noreply.github.com"
                : profile.email;
            return new CommitIdentity(name, email);
        }

        private sealed class GitHubProfile
        {
            public string login { get; set; }
            public long id { get; set; }
            public string name { get; set; }
            public string email { get; set; }
        }

        public string CreateOnGitHub(string name, bool isPrivate)
        {
            if (!Regex.IsMatch(name, @"\A[A-Za-z0-9._-]{1,100}\z") || name == "." || name == "..")
                throw new InvalidOperationException("Введите название из латинских букв, цифр, точек, дефисов или подчёркиваний (до 100 знаков).");
            if (!HasGitHubLogin()) SignIn();
            var result = Execute(gh, null, new[] { "repo", "create", isPrivate ? "--private" : "--public", "--", name }, null, CancellationToken.None);
            result.Check();
            Uri url;
            if (!Uri.TryCreate(result.Output.Trim(), UriKind.Absolute, out url) || url.Scheme != "https" || url.Host != "github.com")
                throw new InvalidOperationException("GitHub CLI сообщил о создании репозитория. Проверьте его адрес в своём профиле.\n" + result.Output.Trim());
            return url.AbsoluteUri.TrimEnd('/') + ".git";
        }
    }
}
