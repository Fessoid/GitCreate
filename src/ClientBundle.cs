using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

namespace GitCreate
{
    internal static class ClientBundle
    {
        public static Git Open()
        {
            var assembly = typeof(ClientBundle).Assembly;
            var names = assembly.GetManifestResourceNames();
            var gitArchive = names.Single(n => n.StartsWith("MinGit-"));
            var ghArchive = names.Single(n => n.StartsWith("gh-"));
            string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitCreate", "clients");
            string version = Path.GetFileNameWithoutExtension(gitArchive) + "_" + Path.GetFileNameWithoutExtension(ghArchive);
            string root = Path.Combine(cache, version);
            if (!Directory.Exists(root))
            {
                Directory.CreateDirectory(cache);
                string stage = Path.Combine(cache, Guid.NewGuid().ToString("N"));
                try
                {
                    Extract(assembly, gitArchive, Path.Combine(stage, "git"));
                    Extract(assembly, ghArchive, Path.Combine(stage, "gh"));
                    try { Directory.Move(stage, root); }
                    catch (IOException) { if (!Directory.Exists(root)) throw; }
                }
                finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
            }
            return new Git(Path.Combine(root, @"git\cmd\git.exe"), Path.Combine(root, @"gh\bin\gh.exe"));
        }

        private static void Extract(Assembly assembly, string name, string destination)
        {
            using (var stream = assembly.GetManifestResourceStream(name))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                zip.ExtractToDirectory(destination);
        }
    }
}
