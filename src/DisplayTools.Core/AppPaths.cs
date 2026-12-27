using System;
using System.IO;

namespace DisplayTools.Core
{
    /// <summary>
    /// Central authority for the app's data directories.
    /// Every on-disk path the app owns must route through this class so the folder
    /// name lives in exactly one place.
    /// </summary>
    public static class AppPaths
    {
        private static string? _dataDirOverride;
        private static string? _roamingDataDirOverride;

        /// <summary>Data folder name: the app's name without its space, as its files have it.</summary>
        public const string DataFolderName = "DisplayTools";

        /// <summary>
        /// %LocalAppData%\DisplayTools - settings.json, app.log, downloaded updates. A named
        /// <see cref="AppProfile"/> gets its own folder beside it.
        /// </summary>
        public static string DataDir => _dataDirOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            DataFolderName + AppProfile.Suffix);

        /// <summary>%AppData%\DisplayTools - roaming data. Nothing current writes here.</summary>
        public static string RoamingDataDir => _roamingDataDirOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            DataFolderName + AppProfile.Suffix);

        /// <summary>
        /// Overrides the app-owned data directories for this process only. Used by launch
        /// smoke tests and isolated test processes so validation never touches a user's real
        /// Display tools settings or logs.
        /// </summary>
        public static void UseDataDirectoriesForCurrentProcess(string? dataDir, string? roamingDataDir = null)
        {
            _dataDirOverride = NormalizeOverride(dataDir);
            _roamingDataDirOverride = NormalizeOverride(roamingDataDir);
        }

        private static string? NormalizeOverride(string? path)
            => string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
    }
}
