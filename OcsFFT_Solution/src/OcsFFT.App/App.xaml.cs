// =====================================================================
// ENF OcsFFT — App / App.xaml.cs
// ---------------------------------------------------------------------------
// Composition root: paths, logging, config, licensing, then MainWindow.
// =====================================================================

using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Licensing;

namespace Enf.OcsFFT.App
{
    public partial class App : Application
    {
        /// <summary>Loaded configuration (mutated by the UI, autosaved).</summary>
        public AppConfig Config { get; private set; }

        /// <summary>The config store used for load/save/backup/quarantine.</summary>
        public ConfigStore Store { get; private set; }

        // R94 (stage 8.5): the UI-freeze watchdog. The UI thread heartbeats
        // via a dispatcher timer; a thread-pool timer checks from OUTSIDE —
        // a frozen UI cannot detect its own freeze.
        private readonly UiFreezeWatchdog _freezeWatchdog = new UiFreezeWatchdog(200.0); // R-8G-6: 200ms threshold per report
        private System.Windows.Threading.DispatcherTimer _uiHeartbeatTimer;
        private System.Threading.Timer _freezeMonitorTimer;

        public App()
        {
            // R-8G-6: disable WPF Stylus/Touch stack that causes 1.9-2.8s PenIMC freeze on startup (report #6)
            // Must be set before any WPF input devices are created; verified switch name per Microsoft docs.
            try { System.AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport", true); } catch { }
            try { System.AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupportForLegacyPen", true); } catch { }
            // Catch UI-thread failures (XAML binding explosions, etc.).
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            // R93 (stage 8.4): non-UI threads and unobserved tasks must not
            // die silently either — the log is the record either way.
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            // R-8G-6: ensure stylus disabled even if App() switch missed (double-apply is safe)
            try { System.AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport", true); } catch { }
            base.OnStartup(e);

            // R282i (his security verdict — «فایروال ویندوز من چند روز
            // خاموشه این اصلاً قابل قبول نیست»): the elevated helper mode.
            // The scope relaunches THIS exe with --add-enf-firewall-rule
            // <port>; the child adds the inbound UDP allow-rule through the
            // firewall's own COM API and exits — the firewall STAYS ON.
            // R109 (S17d-04): the helper is a HEADLESS CHILD, not a
            // windowed app — the old branch spun up the whole WPF
            // Application for one COM call and showed modal boxes a
            // headless child has no right to show. The child is UI-less
            // on BOTH targets, writes its honest line to the log, and
            // exits with a code the caller can read: 0 added / 2 bad
            // port / 3 the board's address missing (an any-host rule is
            // refused — the R86 law) / 4 the COM call failed. Handled
            // before any window or config exists.
            if (e.Args != null && e.Args.Length >= 2
                && e.Args[0] == "--add-enf-firewall-rule")
            {
                int helperExit = Services.FirewallHelper.Run(e.Args);
                Shutdown(helperExit);
                return;
            }

            AppPaths.EnsureDirs();
            Log.Init(AppPaths.LogDir());
            // R153: the first-chance ring — an intermittent crash (his
            // Single-button report) must leave a report to send, not a
            // vanishing act. No-op until the first exception.
            Enf.OcsFFT.Core.Diagnostics.CrashWatch.Install(AppPaths.LogDir());

            // R682 (F8/X1): the FLIGHT RECORDER, installed beside the
            // crash ring and for the gap the crash ring cannot cover.
            //
            // CrashWatch catches MANAGED first-chance exceptions. The
            // restart crash in the package's own report dies in NATIVE
            // code during a live restart: there is no managed exception,
            // the process is simply gone, and the log's last line is
            // whatever happened to be flushed. This recorder is an
            // mmap-backed ring on disk -- every Mark is in the file the
            // instant it is written, with no flush to lose -- so the
            // breadcrumb trail survives a death that takes the process
            // down mid-instruction. After such a death the next run's
            // flight.rec still holds the last marks, which is exactly the
            // evidence that report lacks.
            //
            // It is installed UNCONDITIONALLY: a black box armed only when
            // a crash is expected is a black box that is off when the
            // crash arrives.
            Enf.OcsFFT.Core.Diagnostics.FlightRecorder.Install(AppPaths.LogDir());
            Enf.OcsFFT.Core.Diagnostics.FlightRecorder.Mark("app.start", 0, 0);

            // R94 (stage 8.5): wire the UI-freeze watchdog — heartbeat on the
            // UI thread (40 ms, 5x faster than the 200 ms threshold so healthy
            // ticks never cross the threshold), monitor on a thread-pool timer
            // (100 ms, strictly faster than the 200 ms threshold so recovery is
            // observed promptly without phase-locking against the heartbeat).
            _freezeWatchdog.FrozenStarted += OnUiFreezeStarted;
            _freezeWatchdog.FrozenEnded += OnUiFreezeEnded;
            // R282at-B5 (agent 3 F-14): the heartbeat rode the DEFAULT
            // priority (Background — the same class the starved data tick
            // documented), so a busy-but-healthy 57 fps UI starved the
            // HEARTBEAT itself and the watchdog declared 2-4 s "freezes"
            // with knob handlers and censuses running inside the window.
            // Normal priority: above the render queue, trivial cost, and
            // the freeze family reports REAL unresponsiveness only.
            _uiHeartbeatTimer = new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(40)
            };
            _uiHeartbeatTimer.Tick += OnUiHeartbeatTick;
            _uiHeartbeatTimer.Start();
            _freezeMonitorTimer = new System.Threading.Timer(
                delegate(object state) { _freezeWatchdog.Check(); }, null, 100, 100);

            var store = new ConfigStore();
            Store = store;
            // R-8G-6: heavy init off UI thread — ConfigStore load already fast, but defer any future heavy I/O from blocking startup <200ms
            // Scheduler: keep watchdog heartbeat at Normal priority (already fixed in R282at-B5)

            ConfigLoadResult loaded = store.Load();
            Config = loaded.Config;
            Services.BoardSession.InitializeFromSettings(Config.EnfBoard);

            string notice = loaded.Describe();
            if (notice != null)
            {
                Log.Warn("Config: " + notice);
            }

            // Licensing: development provider while the activation model is
            // undecided. The dev master-switch comes from config so a release
            // build cannot accidentally ship unlocked.
            LicenseManager.Initialize(new DevLicenseProvider(), Config.License.DevUnlockAll);
            // R113 (E2.2): the Licensing policy suite joins the core
            // self-test (the App composes; Core never references Licensing).
            Enf.OcsFFT.Core.SelfTestHost.RegisterExternal(
                "Licensing/acquisition policy (E2.2)", "Platform & system",
                LicensingSelfTest.Run);
            // R114 (E2.3): the wire stack suite (same composition rule —
            // Core never references Transport).
            Enf.OcsFFT.Core.SelfTestHost.RegisterExternal(
                "Transport/wire device (E2.3)", "Platform & system",
                Enf.OcsFFT.Transport.WireSelfTest.Run);
            // R248 (P1 UI): the ENF acquisition wire protocol (the STM32H7
            // board's own protocol, golden-twinned against the Python mirror).
            Enf.OcsFFT.Core.SelfTestHost.RegisterExternal(
                "Transport/ENF protocol (R248)", "Platform & system",
                Enf.OcsFFT.Transport.EnfProtocolSelfTest.Run);
            // R248 phase 2: the ENF device backend (IAcquisitionDevice over
            // serial commands + the UDP stream plane) against the fake board.
            Enf.OcsFFT.Core.SelfTestHost.RegisterExternal(
                "Transport/ENF device (R248)", "Platform & system",
                Enf.OcsFFT.Transport.EnfDeviceSelfTest.Run);
            // R595 (C38): the in-house charting engine's own battery. Core
            // (net10.0) cannot reference Charting.Native (net10.0-windows),
            // so the App composes this one too. R594 claimed a public
            // registration hook was MISSING; it has existed since R213 —
            // this line is the proof.
            Enf.OcsFFT.Core.SelfTestHost.RegisterExternal(
                NativeChartingTests.CaseName, NativeChartingTests.Section,
                NativeChartingTests.Run);
            Log.Info("OcsFFT starting. build " + Enf.OcsFFT.Core.BuildInfo.Id
                + ". " + LicenseManager.Describe());   // R251i: the traceable build
            // R24 M1: self-benchmark at startup (2-3s synthetic, memory-rate). CAPACITY line.
            try
            {
                var capTask = System.Threading.Tasks.Task.Run(delegate {
                    try
                    {
                        var cap = Enf.OcsFFT.Core.Acquisition.V2.RawCapacityBenchmarkV2.Run(2*1024*1024, 1200, 1);
                        long linkBaseline = 6L * 1024 * 1024;
                        string line = cap.Describe(linkBaseline);
                        Log.Info(line);
                        Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "R24 CAPACITY host runtime={0} cpus={1} avx2={2} ingest_GBps={3:F3} reducer_GBps={4:F3} alloc_ingest={5} alloc_reduce={6}",
                            cap.Runtime, cap.ProcessorCount, cap.Avx2 ? "on" : "off", cap.IngestAndStoreGbps, cap.ReducerGbps, cap.IngestAllocatedBytes, cap.ReducerAllocatedBytes));
                        if (cap.ReducerGbps < 8.0)
                            Log.Warn(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "R24 CAPACITY WARNING: reducer {0:F3} GB/s < 8 GB/s/core target (AVX2 ceiling i7-6820HQ). Display may drop resolution, but ingest/record must not silently drop.", cap.ReducerGbps));
                        if (cap.IngestAllocatedBytes != 0 || cap.ReducerAllocatedBytes != 0)
                            Log.Warn("R24 CAPACITY WARNING: benchmark allocated; steady-state must be 0 alloc/s (R24 M3).");
                    }
                    catch (Exception ex) { Log.Warn("R24 CAPACITY benchmark skipped: " + ex.Message); }
                });
                _ = capTask;
            }
            catch (Exception ex) { Log.Warn("R24 CAPACITY benchmark not started: " + ex.Message); }

            // Defer SciChart and GPU initialization until a chart that
            // actually uses it is constructed. Snapshot restart-bound settings
            // now, preserving the existing "takes effect after restart" rule.
            bool scSoftware = Config.Performance.SoftwareRender;
            bool scFullscreenAa = Config.Performance.RenderFullscreenAa;
            bool scSeriesAa = Config.Performance.RenderSeriesAa;
            string scDirectX = Config.Performance.RenderDirectX;
            bool scGpuWait = Config.Performance.RenderForceGpuWait;
            double scFrameCap = Config.Performance.RenderMaxFps;
            Enf.OcsFFT.Charting.ChartingBoot.ConfigureLazyInitialization(delegate {
                InitializeSciChart(scSoftware,scFullscreenAa,scSeriesAa,scDirectX,scGpuWait,scFrameCap);
            });
            Log.Info("Host identity — " + Enf.OcsFFT.Core.HostIdentity.Describe());
            try
            {
                int renderTier = System.Windows.Media.RenderCapability.Tier >> 16;
                var procRenderMode = System.Windows.Media.RenderOptions.ProcessRenderMode;
                bool ps20 = System.Windows.Media.RenderCapability.IsPixelShaderVersionSupported(2, 0);
                var maxTex = System.Windows.Media.RenderCapability.MaxHardwareTextureSize;
                Log.Info(string.Format(CultureInfo.InvariantCulture,
                    "WPF/GC telemetry — RenderTier={0} ({1}), ProcessRenderMode={2}, PS20={3}, MaxTex={4}x{5}, ServerGC={6}, GCLatency={7}",
                    renderTier,
                    renderTier >= 2 ? "FullHW" : (renderTier == 1 ? "PartialHW" : "Software"),
                    procRenderMode,
                    ps20 ? "yes" : "no",
                    (int)maxTex.Width,
                    (int)maxTex.Height,
                    System.Runtime.GCSettings.IsServerGC ? "on" : "off",
                    System.Runtime.GCSettings.LatencyMode));
            }
            catch (Exception ex)
            {
                Log.Warn("WPF/GC telemetry read failed: " + ex.Message);
            }
            Log.Info("SciChart initialization deferred until a SciChart view is opened.");

            // Keep the startup splash for the main window. All instrument
            // views now render through 100% native WPF surfaces; SciChart
            // initialization stays strictly deferred and is never warmed at startup.
            SplashScreen splash = new SplashScreen("splash.png");
            splash.Show(false);

            try
            {
                var window = new MainWindow();
                if (notice != null)
                {
                    window.ShowConfigNotice(notice);
                }
                MainWindow = window;
                window.Show();
                splash.Close(TimeSpan.FromMilliseconds(400));   // R251o: the real UI is up — fade
            }
            catch (Exception ex)
            {
                try { splash.Close(TimeSpan.Zero); } catch (Exception) { }   // R251o: never a splash over an error box
                Log.Error("Fatal startup failure", ex);
                MessageBox.Show(
                    "The application failed to start:\n\n" + ex.Message +
                    "\n\nDetails were written to the log.", "ENF Instrument Studio",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(-1);
            }
        }

        private static void InitializeSciChart(bool software, bool fullscreenAa, bool seriesAa,
            string directX, bool gpuWait, double frameCap)
        {
            string key = SciChartRuntimeLicense.Resolve();
            Log.Info("SciChart runtime licence — " + SciChartRuntimeLicense.Describe());
            if (!Enf.OcsFFT.Charting.ChartingBoot.ApplyRuntimeLicense(key))
                Log.Warn("SciChart runtime licence could not be applied (" + Enf.OcsFFT.Charting.ChartingBoot.LastApplyError + ") — charts run with the trial watermark.");
            if (!Enf.OcsFFT.Charting.ChartingBoot.ApplyRendererPreference(software))
                Log.Warn("SciChart software-render preference could not be applied (" + Enf.OcsFFT.Charting.ChartingBoot.LastRendererError + ").");
            Log.Info("SciChart renderer — " + Enf.OcsFFT.Charting.ChartingBoot.DescribeRenderer() + ".");
            Log.Info("SciChart libraries — " + Enf.OcsFFT.Charting.ChartingBoot.DescribeLibraryVersions());
            Enf.OcsFFT.Charting.ChartingBoot.FullscreenAa=fullscreenAa;
            Enf.OcsFFT.Charting.ChartingBoot.SeriesAa=seriesAa;
            if (!Enf.OcsFFT.Charting.ChartingBoot.ApplyEngineTuning(directX,gpuWait))
                Log.Warn("SciChart engine tuning could not be applied (" + Enf.OcsFFT.Charting.ChartingBoot.LastEngineError + ").");
            Log.Info("SciChart engine backend — " + Enf.OcsFFT.Charting.ChartingBoot.DescribeEngineBackend() + ".");
            Log.Info("SciChart engine force-wait for GPU — " + (gpuWait ? "on" : "off") + ".");
            Log.Info("SciChart anti-aliasing — fullscreen " + Enf.OcsFFT.Charting.ChartingBoot.DescribeEngineAntiAliasing()
                + " · series smoothing " + (seriesAa ? "on" : "off") + ".");
            Enf.OcsFFT.Charting.ChartingBoot.FrameCap=frameCap;
            Log.Info("SciChart chart frame cap — " + (frameCap>0 ? frameCap.ToString("0",CultureInfo.InvariantCulture) + " FPS" : "unlimited") + ".");
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                if (Config != null && Store != null)
                {
                    Store.Save(Config);
                }
                Log.Info("OcsFFT exited cleanly.");
            }
            catch (Exception ex)
            {
                Log.Error("Exit save failed", ex);
            }
            // R8-2 (the audit's close-path item): the app's exit is the
            // ONE place the board's teardown gets a bounded wait — R255-b's
            // blind-STOP-before-exit law ("a leftover session must not
            // outlive the app"), moved here from the window's close (which
            // froze the closing UI up to five seconds on EVERY close). The
            // registry holds every scope window's live teardown; each gets
            // the same 5 s bound the close path used to pay, and a stuck
            // teardown is NAMED, never silent.
            try
            {
                foreach (Task teardown in Enf.OcsFFT.App.Views.OscilloscopeWindow.LiveDeviceTeardowns())
                {
                    if (!teardown.Wait(5000))
                    {
                        Log.Error("App exit: a device teardown did not finish within 5 s — the board's session is named, never silently orphaned (R8-2).");
                    }
                }
            }
            catch (Exception)
            {
            }
            // R152: the app session's one close — the board device is
            // no longer disposed by any scope teardown (it is borrowed
            // per run; the Digital Output rack opens it too). After the
            // teardown drain above, the session closes: blind STOP to
            // the board, serial + UDP released.
            try
            {
                Enf.OcsFFT.App.Services.BoardSession.Shutdown();
            }
            catch (Exception)
            {
            }
            // R94: stop the freeze watchdog's timers (tidy shutdown).
            if (_freezeMonitorTimer != null)
            {
                _freezeMonitorTimer.Dispose();
                _freezeMonitorTimer = null;
            }
            if (_uiHeartbeatTimer != null)
            {
                _uiHeartbeatTimer.Stop();
                _uiHeartbeatTimer = null;
            }
            // R682 (F8): the last breadcrumb of an ORDERLY exit. Its
            // presence in flight.rec is what makes its ABSENCE meaningful
            // -- a ring whose final mark is not "app.exit" recorded a
            // process that did not get to leave.
            Enf.OcsFFT.Core.Diagnostics.FlightRecorder.Mark("app.exit", e != null ? e.ApplicationExitCode : 0, 0);
            Enf.OcsFFT.Core.Diagnostics.FlightRecorder.Shutdown();
            base.OnExit(e);
        }

        // R109 (S17d-03): the UI FAULT GATE. The old handler showed a
        // MODAL MessageBox for EVERY unhandled exception — a fault that
        // fires per tick/render pass (the classic storm) turned the app
        // into a modal box machine: dismiss one, the next was already
        // up, and the UI never recovered even though e.Handled kept the
        // app alive. THE LAW: a fault's FAMILY is its type + message;
        // the modal is earned at most ONCE per family per session, and
        // at most ONE modal per 5-second window whatever the family;
        // every suppressed fault is still LOGGED (the log keeps them
        // all) and counted, and the non-modal notice (the MainWindow
        // config-notice surface) carries the count. The gate changes
        // the PRESENTATION only — e.Handled stays true either way.
        private readonly object _faultGate = new object();
        private string _lastFaultFamily;
        private long _lastFaultModalTicks;
        private long _suppressedFaults;
        private long _stormWindowStartTicks;
        private int _stormBurstCount;
        private static readonly TimeSpan FaultModalCooldown = TimeSpan.FromSeconds(5.0);
        private static readonly TimeSpan FaultStormWindow = TimeSpan.FromSeconds(10.0);
        private const int FaultStormStopThreshold = 5;

        private void OnDispatcherUnhandledException(object sender,
            System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            ScopeDiag.FaultDump("UI unhandled exception — " + e.Exception.GetType().Name);   // R282at-B22: the ring's tail rides the UI fault too
            Log.Error("Unhandled UI exception", e.Exception);
            Enf.OcsFFT.Core.Diagnostics.CrashWatch.WriteReport(e.Exception, "dispatcher");   // R153: the report file
            string family = e.Exception.GetType().FullName + ": " + e.Exception.Message;
            bool modal;
            bool stopActiveRun = false;
            long suppressed;
            lock (_faultGate)
            {
                long nowTicks = DateTime.UtcNow.Ticks;
                if (_stormWindowStartTicks == 0 || nowTicks - _stormWindowStartTicks > FaultStormWindow.Ticks)
                {
                    _stormWindowStartTicks = nowTicks;
                    _stormBurstCount = 1;
                }
                else
                {
                    _stormBurstCount++;
                    if (_stormBurstCount >= FaultStormStopThreshold)
                    {
                        stopActiveRun = true;
                        _stormBurstCount = 0;
                        _stormWindowStartTicks = nowTicks;
                    }
                }
                if (family == _lastFaultFamily
                    || nowTicks - _lastFaultModalTicks < FaultModalCooldown.Ticks)
                {
                    modal = false;
                    _suppressedFaults++;
                }
                else
                {
                    modal = true;
                    _lastFaultFamily = family;
                    _lastFaultModalTicks = nowTicks;
                }
                suppressed = _suppressedFaults;
            }
            MainWindow window = MainWindow as MainWindow;
            bool stoppedRun = false;
            if (stopActiveRun && window != null)
            {
                try { stoppedRun = window.StopActiveRunOnFaultStorm(); }
                catch (Exception) { }
            }
            if (modal)
            {
                MessageBox.Show(
                    "An unexpected error occurred:\n\n" + e.Exception.Message +
                    "\n\nThe application will try to continue. Details were written to the log"
                    + (stoppedRun ? " (active acquisition was stopped to break a UI fault storm)." : "")
                    + (suppressed > 0
                        ? " (" + suppressed.ToString(CultureInfo.InvariantCulture)
                          + " earlier fault(s) of the same storm were logged silently)."
                        : "."),
                    "ENF Instrument Studio", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            else
            {
                // the non-modal surface: the notice the MainWindow already
                // owns — the storm is VISIBLE, never a stack of boxes
                if (window != null)
                {
                    window.ShowConfigNotice("An unexpected error occurred: "
                        + e.Exception.Message
                        + (stoppedRun ? " — active run stopped to halt the fault storm" : " — the app keeps running")
                        + "; details in the log ("
                        + suppressed.ToString(CultureInfo.InvariantCulture)
                        + " fault(s) in this storm so far).");
                }
            }
            e.Handled = true;
        }

        // R93 (stage 8.4): background threads. The process usually cannot be
        // saved here, but the failure is LOGGED and the user is told — never a
        // silent vanishing act.
        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception
                ?? new Exception(Convert.ToString(e.ExceptionObject));
            ScopeDiag.FaultDump("domain unhandled (terminating) — the last trail");   // R282at-B22: the last chance to name the moment
            Log.Error("Unhandled non-UI exception (terminating: " + e.IsTerminating + ")", ex);
            Enf.OcsFFT.Core.Diagnostics.CrashWatch.WriteReport(ex, "domain");   // R153: the report file
            try
            {
                MessageBox.Show(
                    "A background error occurred:\n\n" + ex.Message +
                    "\n\nDetails were written to the log. " + (e.IsTerminating
                        ? "The application must close."
                        : "The application will try to continue."),
                    "ENF Instrument Studio", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception)
            {
                // No interactive session (e.g. during shutdown) — the log has it.
            }
        }

        // R93 (stage 8.4): fire-and-forget tasks. Logged and observed — a
        // background fault must not take the whole bench down unannounced.
        private void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            Log.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        }

        // R94 (stage 8.5): the UI heartbeat — one beat per dispatcher tick.
        private void OnUiHeartbeatTick(object sender, EventArgs e)
        {
            _freezeWatchdog.Heartbeat();
            // R282at-B9: the dispatcher's own liveness rides the trail —
            // a "freeze" with beats missing but frames flowing names the
            // dispatcher-priority class, not a block.
            Enf.OcsFFT.Core.UiStallTrail.Mark("beat");
        }

        private void OnUiFreezeStarted(object sender, UiFreezeEventArgs e)
        {
            Log.Warn("UI freeze detected — no UI heartbeat for "
                + e.DurationMs.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)
                + " ms. trail: " + Enf.OcsFFT.Core.UiStallTrail.LastMarks());   // R282at-B9: the stall names its street
        }

        private void OnUiFreezeEnded(object sender, UiFreezeEventArgs e)
        {
            Log.Warn("UI freeze ended — unresponsive for "
                + e.DurationMs.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " ms.");
        }
    }
}
