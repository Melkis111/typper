using System;
using System.IO;

namespace Typper
{
    internal static class Diag
    {
        private static readonly object Sync = new object();

        public static string FilePath => Path.Combine(AppContext.BaseDirectory, "typper.log");

        public static void Log(string message)
        {
            try
            {
                lock (Sync)
                {
                    string path = FilePath;
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > 256 * 1024) File.Delete(path);
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
                }
            }
            catch
            {
            }
        }
    }
}
