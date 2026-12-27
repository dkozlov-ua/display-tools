using DisplayTools.Services;
using Xunit;

namespace DisplayTools.Tests
{
    /// <summary>
    /// Tests for the Run-key value and its repair decision. Registry access itself is not
    /// unit-testable, so <see cref="StartupManager.RunValue"/> and
    /// <see cref="StartupManager.NeedsRepair"/> are exercised as pure functions; the UI tests
    /// cover the registry round trip under their own profile.
    /// </summary>
    public class StartupManagerTests
    {
        private const string CurrentExe = @"C:\Users\Dev\AppData\Local\Programs\DisplayTools\DisplayTools.exe";

        [Fact]
        public void RunValue_QuotesThePathAndStartsInTheTray()
        {
            Assert.Equal($"\"{CurrentExe}\" --background", StartupManager.RunValue(CurrentExe));
        }

        [Theory]
        [InlineData("\"C:\\Users\\Dev\\AppData\\Local\\Programs\\DisplayTools\\DisplayTools.exe\" --background")]   // exact
        [InlineData("\"c:\\users\\dev\\appdata\\local\\programs\\displaytools\\displaytools.exe\" --BACKGROUND")]   // case differs
        [InlineData("  \"C:\\Users\\Dev\\AppData\\Local\\Programs\\DisplayTools\\DisplayTools.exe\" --background  ")] // padded
        public void NeedsRepair_TheCurrentCommand_IsLeftAlone(string registered)
        {
            Assert.False(StartupManager.NeedsRepair(registered, CurrentExe));
        }

        [Theory]
        // Before --background, logon opened the window: the old value is rewritten.
        [InlineData("\"C:\\Users\\Dev\\AppData\\Local\\Programs\\DisplayTools\\DisplayTools.exe\"")]
        [InlineData(@"C:\Users\Dev\AppData\Local\Programs\DisplayTools\DisplayTools.exe")]
        [InlineData("\"C:\\Program Files\\HDR-Gamma-Adjust\\DisplayTools.exe\"")]              // legacy install dir
        [InlineData("\"C:\\Deleted\\Nowhere\\DisplayTools.exe\" --background")]                // another location
        [InlineData("\"C:\\Users\\Dev\\AppData\\Local\\DisplayToolsApp\\current\\DisplayTools.exe\"")] // Velopack layout
        public void NeedsRepair_AnotherCommand_IsRewritten(string registered)
        {
            Assert.True(StartupManager.NeedsRepair(registered, CurrentExe));
        }

        [Fact]
        public void NeedsRepair_NoRunValue_HasNothingToRepair()
        {
            // No Run value (startup disabled) means there is nothing to repair.
            Assert.False(StartupManager.NeedsRepair(null, CurrentExe));
        }
    }
}
