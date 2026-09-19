// =====================================================================
// ENF OcsFFT — App / App.xaml.cs
// ---------------------------------------------------------------------------
// Composition root: paths, logging, config, licensing, then MainWindow.
// =====================================================================

using System;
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

        public App()
        {
            // Catch UI-thread failures (XAML binding explosions, etc.).
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            // R93 (stage 8.4): non-UI threads and unobserved tasks must not
            // die silently either — the log is the record either way.
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            AppPaths.EnsureDirs();
            Log.Init(AppPaths.LogDir());

            var store = new ConfigStore();
            Store = store;

            ConfigLoadResult loaded = store.Load();
            Config = loaded.Config;

            string notice = loaded.Describe();
            if (notice != null)
            {
                Log.Warn("Config: " + notice);
            }

            // Licensing: development provider while the activation model is
            // undecided. The dev master-switch comes from config so a release
            // build cannot accidentally ship unlocked.
            LicenseManager.Initialize(new DevLicenseProvider(), Config.License.DevUnlockAll);
            Log.Info("OcsFFT starting. " + LicenseManager.Describe());

            // SciChart runtime licence (Phase 2+): must be applied before the
            // first chart surface is created. The key is resolved from the
            // override file (exe folder / repo libs folder) or the embedded
            // authentic constant; the source and SHA-256 are logged so a key
            // problem is always verifiable. Failure is non-fatal — charts
            // then show the trial watermark and we record the reason.
            string scichartKey = SciChartRuntimeLicense.Resolve();
            Log.Info("SciChart runtime licence — " + SciChartRuntimeLicense.Describe());
            if (!Enf.OcsFFT.Charting.ChartingBoot.ApplyRuntimeLicense(scichartKey))
            {
                Log.Warn("SciChart runtime licence could not be applied ("
                    + Enf.OcsFFT.Charting.ChartingBoot.LastApplyError
                    + ") — charts run with the trial watermark.");
            }

            try
            {
                var window = new MainWindow();
                if (notice != null)
                {
                    window.ShowConfigNotice(notice);
                }
                MainWindow = window;
                window.Show();
            }
            catch (Exception ex)
            {
                Log.Error("Fatal startup failure", ex);
                MessageBox.Show(
                    "The application failed to start:\n\n" + ex.Message +
                    "\n\nDetails were written to the log.", "ENF OcsFFT",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(-1);
            }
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
            base.OnExit(e);
        }

        private void OnDispatcherUnhandledException(object sender,
            System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            Log.Error("Unhandled UI exception", e.Exception);
            MessageBox.Show(
                "An unexpected error occurred:\n\n" + e.Exception.Message +
                "\n\nThe application will try to continue. Details were written to the log.",
                "ENF OcsFFT", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }

        // R93 (stage 8.4): background threads. The process usually cannot be
        // saved here, but the failure is LOGGED and the user is told — never a
        // silent vanishing act.
        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception
                ?? new Exception(Convert.ToString(e.ExceptionObject));
            Log.Error("Unhandled non-UI exception (terminating: " + e.IsTerminating + ")", ex);
            try
            {
                MessageBox.Show(
                    "A background error occurred:\n\n" + ex.Message +
                    "\n\nDetails were written to the log. " + (e.IsTerminating
                        ? "The application must close."
                        : "The application will try to continue."),
                    "ENF OcsFFT", MessageBoxButton.OK, MessageBoxImage.Error);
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
    }
}
