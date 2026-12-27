using System;
using System.IO;

namespace DisplayTools.Core
{
    /// <summary>
    /// Display tools continues Gloam, which kept the same settings.json in its own folder. The
    /// first start takes a copy of it, so the displays look as they did under Gloam. It is a
    /// copy, not a move: a Gloam that is still installed keeps working.
    /// </summary>
    public static class GloamImport
    {
        /// <summary>Gloam's data folder under %LocalAppData%. On-disk identity: never rename it.</summary>
        internal const string GloamDataFolderName = "Gloam";

        private const string SettingsFileName = "settings.json";

        /// <summary>
        /// Whether settings were taken over, and what to log about it (null: nothing to say).
        /// </summary>
        public readonly record struct Result(bool Imported, string? Message);

        /// <summary>
        /// Copies Gloam's settings unless Display tools has its own already. A named
        /// <see cref="AppProfile"/> never imports: UI tests start from the settings they write.
        /// Must run before settings are loaded.
        /// </summary>
        public static Result ImportSettings() => AppProfile.Suffix.Length > 0
            ? default
            : ImportSettings(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), GloamDataFolderName),
                AppPaths.DataDir);

        internal static Result ImportSettings(string gloamDir, string dataDir)
        {
            string source = Path.Combine(gloamDir, SettingsFileName);
            string target = Path.Combine(dataDir, SettingsFileName);
            try
            {
                if (File.Exists(target) || !File.Exists(source)) return default;

                Directory.CreateDirectory(dataDir);
                // Copied beside the target and then renamed, so that a copy cut short can't be
                // mistaken for settings at the next start.
                string partial = target + ".import";
                File.Copy(source, partial, overwrite: true);
                File.Move(partial, target);
                return new Result(true, $"GloamImport: took over the settings in {source}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new Result(false, $"GloamImport: could not take over the settings in {source}: {ex.Message}");
            }
        }
    }
}
