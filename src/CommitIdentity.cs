using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace GitCreate
{
    internal sealed class CommitIdentity
    {
        private const string Settings = @"Software\GitCreate\CommitIdentity";
        public readonly string Name, Email;
        public bool IsComplete { get { return Name.Length > 0 && Email.Length > 0; } }

        public CommitIdentity(string name, string email)
        {
            Name = (name ?? "").Trim();
            Email = (email ?? "").Trim();
        }

        public CommitIdentity WithSavedDefaults()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Settings))
                {
                    if (key != null)
                        return new CommitIdentity(Name.Length > 0 ? Name : key.GetValue("Name", "") as string,
                            Email.Length > 0 ? Email : key.GetValue("Email", "") as string);
                }
            }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            return this;
        }

        public void Remember()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Settings))
                {
                    key.SetValue("Name", Name);
                    key.SetValue("Email", Email);
                }
            }
            catch (SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
    }
}
