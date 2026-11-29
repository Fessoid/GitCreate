using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace GitCreate
{
    internal sealed class FolderHistory
    {
        private const string Key = @"Software\GitCreate\Folders";
        public string Working = "", RepositoryAddress = "", RepositoryFolder = "";

        public static string LocalPath(string value)
        {
            try
            {
                Uri uri;
                if (value.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.IsFile)
                    value = uri.LocalPath;
                return Repository.Folder(value);
            }
            catch (ArgumentException) { return ""; }
            catch (InvalidOperationException) { return ""; }
            catch (NotSupportedException) { return ""; }
            catch (IOException) { return ""; }
        }

        public FolderHistory()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Key))
                {
                    if (key == null) return;
                    Working = key.GetValue("Working", "") as string ?? "";
                    RepositoryAddress = key.GetValue("Address", "") as string ?? "";
                    RepositoryFolder = key.GetValue("LocalRepository", "") as string ?? "";
                }
            }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        public void Save(string address, string working)
        {
            string local = LocalPath(address);
            string work = LocalPath(working);
            if (work.Length == 0) work = Working;
            string savedAddress = local;
            if (address.Length > 0 && savedAddress.Length == 0)
            {
                try
                {
                    string remote = Repository.Remote(address);
                    Uri uri;
                    if (remote.IndexOfAny(new[] { '?', '#' }) < 0 &&
                        !(Uri.TryCreate(remote, UriKind.Absolute, out uri) && uri.UserInfo.Contains(":")))
                        savedAddress = remote;
                }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
            }
            string lastLocal = local.Length > 0 ? local : RepositoryFolder;
            if (work == Working && savedAddress == RepositoryAddress && lastLocal == RepositoryFolder) return;
            Working = work; RepositoryAddress = savedAddress; RepositoryFolder = lastLocal;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Key))
                {
                    key.SetValue("Working", Working); key.SetValue("Address", RepositoryAddress);
                    key.SetValue("LocalRepository", RepositoryFolder);
                }
            }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
    }
}
