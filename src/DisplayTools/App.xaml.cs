using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using DisplayTools.Core;
using DisplayTools.Interop;
using DisplayTools.Services;
using DisplayTools.ViewModels;
using Microsoft.Win32;

namespace DisplayTools
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design", "CA1001:Types that own disposable fields should be disposable",
        Justification = "WPF owns the Application's lifetime; OnExit disposes them.")]
    public partial class App : Application
    {
        private GammaApplyService? _applyService;
        private MainViewModel? _viewModel;
        private MainWindow? _window;
        private TrayIcon? _tray;
        private ProfileCommandServer? _profileCommandServer;
        private RegisteredWaitHandle? _showWait;
        private ScreenPowerNotification? _screenPower;

        /// <summary>
        /// Builds the services every mode shares: settings, the displays (real, or the
        /// <see cref="Simulator"/> the environment names), the apply pipeline, the HDR switch,
        /// how a saved file is shown and how a web page is opened (Explorer and the browser, or
        /// the simulator's record of them).
        /// </summary>
        internal static (SettingsManager Settings, IMonitorSource Monitors, GammaApplyService Apply, HdrModeSwitcher Hdr, Action<string> Reveal, Action<string> OpenUrl) CreateServices()
        {
            var settings = new SettingsManager();
            Simulator? simulator = Simulator.FromEnvironment();
            if (simulator != null) Log.Info($"App: simulated displays from {simulator.MonitorsFile}.");
            IMonitorSource monitors = simulator ?? (IMonitorSource)new MonitorManager();
            var apply = new GammaApplyService(new GammaRampWriter(simulator), settings);
            Action<string> reveal = simulator != null
                ? simulator.Reveal
                : path => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            Action<string> openUrl = simulator != null
                ? simulator.Reveal
                : url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
            var hdr = new HdrModeSwitcher(simulator ?? (IHdrSwitch)new NativeHdrSwitch());
            return (settings, monitors, apply, hdr, reveal, openUrl);
        }

        /// <summary>
        /// Set by Program.Main alone. WPF queues OnStartup from the Application's constructor, not
        /// from Run: a test that only wants the resources would start the real app too, and that
        /// one writes the real displays' gamma ramps and turns their HDR on or off.
        /// </summary>
        internal bool IsStartedByMain { get; init; }

        protected override void OnStartup(StartupEventArgs e)
        {
            if (!IsStartedByMain) return;

            // Display tools continues Gloam: on its first start it takes over Gloam's settings,
            // before they are read below.
            GloamImport.Result import = GloamImport.ImportSettings();

            // Enable the file sink first: a WinExe's console output is discarded, so
            // without this no diagnostics from the tray app survive anywhere.
            Log.Initialize();

            try
            {
                Log.Info($"App.OnStartup: Starting {AppProfile.Suffix}...");
                if (import.Message != null) Log.Info(import.Message);
                base.OnStartup(e);

                var (settings, monitors, apply, hdr, reveal, openUrl) = CreateServices();
                _applyService = apply;

                var updater = new UpdateService();
                StartupManager.EnableByDefaultForFreshInstall(settings, updater.IsInstallation);
                if (import.Imported) StartupManager.TakeOverFromGloam(updater.IsInstallation);
                // Self-heal a stale HKCU Run value (another path, or an old command line) so
                // logon never starts an old binary. Installations only: a dev run must not
                // steal the registration.
                StartupManager.RepairIfStale(updater.IsInstallation);
                UpdateService.DeleteDownloadedSetups();

                // A `--profile-set` launch that started the app persists its choice before the
                // displays are first applied, so they never show the previous profile first.
                if (Program.StartupProfileSelection is { } startupSelection &&
                    !settings.TrySetProfileSelection(startupSelection))
                    Log.Error($"App.OnStartup: could not save profile selection {startupSelection}.");

                _viewModel = new MainViewModel(
                    settings, monitors, apply, updater, StartupManager.Instance,
                    post: action => Dispatcher.BeginInvoke(action),
                    exit: Shutdown,
                    reveal: reveal,
                    hdr: hdr,
                    openUrl: openUrl);
                _window = new MainWindow(_viewModel);
                MainWindow = _window;

                _tray = new TrayIcon(
                    toggleWindow: _window.Toggle,
                    showWindow: _window.ShowFlyout,
                    selectProfile: selection => _viewModel.SelectProfile(selection),
                    exit: Shutdown);
                _viewModel.ProfileChanged += () => _tray.Update(_viewModel.Selection);

                _viewModel.Start();
                _tray.Update(_viewModel.Selection);

                // Windows may reset the gamma ramps and change the displays on a display
                // change or resume; re-apply once the burst settles.
                SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
                SystemEvents.PowerModeChanged += OnPowerModeChanged;
                _screenPower = ScreenPowerNotification.TryRegister(OnScreenPowerChanged);
                if (_screenPower == null)
                    Log.Error("App: no screen on/off notifications; the ramp guard alone restores the ramps.");

                // `DisplayTools.exe --profile-set ...` from a second launch arrives here. It is opened
                // only now, after every display has its profile, so a launch that started this
                // tray hears back once the profile is really on screen.
                _profileCommandServer = new ProfileCommandServer(selection => _viewModel.SelectProfile(selection));
                _profileCommandServer.Start();

                // A second plain launch (the Start menu shortcut, say) opens this window.
                if (Program.ShowSignal is { } signal)
                {
                    _showWait = ThreadPool.RegisterWaitForSingleObject(signal,
                        (_, _) => Dispatcher.BeginInvoke(() => _window.ShowFlyout()),
                        null, Timeout.Infinite, executeOnlyOnce: false);
                }

                if (!Program.StartsInBackground)
                    _window.ShowFlyout();

                Log.Info("App.OnStartup: started.");
            }
            catch (Exception ex)
            {
                // Log goes to LocalAppData — the old startup_log.txt in the working
                // directory was unwritable when installed under Program Files.
                Log.Error("CRITICAL STARTUP ERROR: " + ex);
                Shutdown(-1);
            }
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
            SafeAsync.FireAndForget(() => _viewModel!.HandleDisplayEventAsync(TimeSpan.FromMilliseconds(1500)),
                nameof(OnDisplaySettingsChanged));

        private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume) return;
            SafeAsync.FireAndForget(() => _viewModel!.HandleDisplayEventAsync(TimeSpan.FromMilliseconds(3000)),
                nameof(OnPowerModeChanged));
        }

        private void OnScreenPowerChanged(ScreenPower state)
        {
            if (state != ScreenPower.On) return;
            // Off the notification's thread, which Windows waits on.
            SafeAsync.FireAndForget(() => Task.Run(() => _applyService!.RestoreAfterScreenOnAsync()),
                nameof(OnScreenPowerChanged));
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _screenPower?.Dispose();
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _showWait?.Unregister(null);
            _profileCommandServer?.Dispose();
            _viewModel?.Dispose();
            _applyService?.Dispose();
            _tray?.Dispose();
            _window?.CloseForExit();
            Log.Info("App: exited.");
            base.OnExit(e);
        }

        // Once-per-session guard so a pathological handler that keeps throwing doesn't open a
        // fresh dialog each time the previous one closes (a dialog-spam loop).
        private bool _crashDialogShown;

        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            Log.Error("CRITICAL RUNTIME ERROR: " + e.Exception);
            e.Handled = true;
            if (_crashDialogShown) return;
            _crashDialogShown = true;

            try
            {
                MessageBox.Show(
                    $"{e.Exception.Message}\n\nDisplayTools keeps running. The details are in {AppPaths.DataDir}\\app.log.",
                    "Display tools: something went wrong", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception dialogEx)
            {
                Log.Error($"App: crash dialog failed to show: {dialogEx}");
            }
        }
    }
}
