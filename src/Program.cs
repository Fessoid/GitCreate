using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("GitCreate")]
[assembly: AssemblyProduct("GitCreate")]
[assembly: AssemblyDescription("Клонирование и загрузка Git-репозиториев")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace GitCreate
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
