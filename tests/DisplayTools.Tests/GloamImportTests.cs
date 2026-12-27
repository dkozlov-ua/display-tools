using System;
using System.IO;
using DisplayTools.Core;
using DisplayTools.Services;
using Microsoft.Win32;
using Xunit;

namespace DisplayTools.Tests
{
    /// <summary>What the first start takes over from an installed Gloam.</summary>
    public sealed class GloamImportTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "DisplayToolsGloamImport", Guid.NewGuid().ToString("N"));
        private string GloamDir => Path.Combine(_root, "Gloam");
        private string DataDir => Path.Combine(_root, "DisplayTools");
        private string GloamSettings => Path.Combine(GloamDir, "settings.json");
        private string Settings => Path.Combine(DataDir, "settings.json");

        public GloamImportTests() => Directory.CreateDirectory(GloamDir);

        public void Dispose() => Directory.Delete(_root, recursive: true);

        [Fact]
        public void FirstStart_CopiesGloamsSettingsAndLeavesGloamsOwn()
        {
            File.WriteAllText(GloamSettings, """
                { "SchemaVersion": 6, "ProfileSelection": "Media", "LegacyInstallWarningShown": true,
                  "MonitorProfiles": { "display-1": { "GammaMode": "Gamma24", "Brightness": 75 } } }
                """);

            GloamImport.Result result = GloamImport.ImportSettings(GloamDir, DataDir);

            Assert.True(result.Imported);
            Assert.True(File.Exists(GloamSettings));
            Assert.Equal(new[] { Settings }, Directory.GetFiles(DataDir));

            string previousData = AppPaths.DataDir, previousRoaming = AppPaths.RoamingDataDir;
            try
            {
                AppPaths.UseDataDirectoriesForCurrentProcess(DataDir, previousRoaming);
                var settings = new SettingsManager();
                Assert.Equal(DisplayProfileSelection.Media, settings.ProfileSelection);
                Assert.Equal(GammaMode.Gamma24, settings.GetProfileForMonitor("display-1"));
                Assert.Equal(75, settings.GetMonitorProfile("display-1")!.Brightness);
            }
            finally
            {
                AppPaths.UseDataDirectoriesForCurrentProcess(previousData, previousRoaming);
            }
        }

        [Fact]
        public void OwnSettings_AreNeverReplaced()
        {
            File.WriteAllText(GloamSettings, "gloam");
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(Settings, "own");

            Assert.Equal(default, GloamImport.ImportSettings(GloamDir, DataDir));
            Assert.Equal("own", File.ReadAllText(Settings));
        }

        [Fact]
        public void NoGloam_LeavesNothingBehind()
        {
            Assert.Equal(default, GloamImport.ImportSettings(GloamDir, DataDir));
            Assert.False(Directory.Exists(DataDir));
        }

        [Fact]
        public void UnreadableSettings_AreReportedAndNotImported()
        {
            File.WriteAllText(GloamSettings, "{}");
            using var held = new FileStream(GloamSettings, FileMode.Open, FileAccess.Read, FileShare.None);

            GloamImport.Result result = GloamImport.ImportSettings(GloamDir, DataDir);

            Assert.False(result.Imported);
            Assert.Contains(GloamSettings, result.Message);
            Assert.False(File.Exists(Settings));
        }

        [Fact]
        public void StartWithWindows_MovesOverOnlyIfGloamHadIt()
        {
            string path = @"Software\DisplayToolsTests-" + Guid.NewGuid().ToString("N");
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(path);
            try
            {
                Assert.False(StartupManager.TakeOverFromGloam(key, @"C:\Apps\DisplayTools.exe"));
                Assert.Empty(key.GetValueNames());

                key.SetValue("Gloam", "\"C:\\Apps\\Gloam.exe\" --background");
                Assert.True(StartupManager.TakeOverFromGloam(key, @"C:\Apps\DisplayTools.exe"));
                Assert.Equal(new[] { StartupManager.AppName }, key.GetValueNames());
                Assert.Equal("\"C:\\Apps\\DisplayTools.exe\" --background", key.GetValue(StartupManager.AppName));
            }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree(path);
            }
        }
    }
}
