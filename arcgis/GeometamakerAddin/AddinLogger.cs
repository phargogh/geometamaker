using System;
using System.IO;

namespace GeometamakerAddin
{
    /// <summary>
    /// Minimal append-only file logger. Never throws - logging problems
    /// must never interrupt a user's geoprocessing workflow.
    /// </summary>
    internal static class AddinLogger
    {
        private static readonly string LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Esri", "ArcGISPro", "geometamaker-addin.log");

        private static readonly object Lock = new object();

        public static void Info(string message) => Write("INFO", message);

        public static void Warn(string message) => Write("WARN", message);

        public static void Error(string message, Exception ex = null)
        {
            Write("ERROR", ex == null ? message : $"{message}: {ex}");
        }

        private static void Write(string level, string message)
        {
            try
            {
                lock (Lock)
                {
                    var dir = Path.GetDirectoryName(LogPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);
                    var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";
                    File.AppendAllLines(LogPath, new[] { line });
                }
            }
            catch
            {
                // Logging must never throw or block the caller.
            }
        }
    }
}
