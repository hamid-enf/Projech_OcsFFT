// =====================================================================
// ENF OcsFFT — App / MainWindow.xaml.cs
// ---------------------------------------------------------------------------
// Controller: wires services, panels, menus, shortcuts, profiles and the
// autosave loop. The heavy lifting lives in the views and the core layer —
// this file orchestrates, it does not compute.
// =====================================================================

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
// Shapes' Path clashes with System.IO.Path — alias the ONE type we need
// (the established pattern in this file: LicenseManager, ValidationError).
using Ellipse = System.Windows.Shapes.Ellipse;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Automation;
using Enf.OcsFFT.Core.Signals.Decoders;
using Enf.OcsFFT.Licensing;
using Enf.OcsFFT.Transport;
using Microsoft.Win32;
// Type-name disambiguation (this file needs both WPF/BCL and our namespaces):
using LicenseManager = Enf.OcsFFT.Licensing.LicenseManager;   // vs System.ComponentModel.LicenseManager
using ValidationError = Enf.OcsFFT.Core.ValidationError;       // vs System.Windows.Controls.ValidationError
using AppTheme = Enf.OcsFFT.Core.ThemeMode;                    // vs System.Windows.ThemeMode (new in WPF on .NET 9/10 - his B50 run: 2x CS0104)

namespace Enf.OcsFFT.App
{
    public partial class MainWindow : Window
    {
        private readonly AppConfig _config;
        private readonly ConfigStore _store;
        private readonly ProfileManager _profiles = new ProfileManager();
        private readonly SerialService _service = new SerialService();
        private readonly System.Windows.Threading.DispatcherTimer _autosave;

        private SendHistory _history;
        private bool _closing;
        private string _configNotice;
        private string _lastActiveProfileId = "";
        private HardwareCapabilities _hardware;

        // Stage 3.9 workbench shell: single-instance instrument windows +
        // live busy states on the rail. Keyed by WorkbenchInstruments ids.
        private readonly Dictionary<string, Window> _instrumentWindows = new Dictionary<string, Window>();
        private readonly Dictionary<string, Button> _railButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, TextBlock> _railStatus = new Dictionary<string, TextBlock>();
        private readonly Dictionary<string, Ellipse> _railDots = new Dictionary<string, Ellipse>();
        private bool _showSimInstruments = false;
        private bool _simToggleGuard = false;

        public MainWindow()
        {
            var app = (App)Application.Current;
            _config = app.Config;
            _store = app.Store;

            InitializeComponent();

            // ---- workbench rail (stage 3.9 + R175 honest provenance): instruments + live busy dots ----
            BuildInstrumentRail();
            if (ShowSimInstrumentsCheck != null)
            {
                ShowSimInstrumentsCheck.Checked += OnShowSimCheckChanged;
                ShowSimInstrumentsCheck.Unchecked += OnShowSimCheckChanged;
            }
            UpdateRail();
            Workbench.Current.BusyChanged += OnWorkbenchBusyChanged;
            // R174.10: the max-performance LA holds instruments down; the
            // rail reads the same door.
            Workbench.Current.DisabledChanged += OnWorkbenchBusyChanged;
            Services.DspLabBridge.OpenInstrumentHandler = delegate (string instrumentId)
            {
                Dispatcher.BeginInvoke(new Action(delegate { ShowInstrument(instrumentId); }));
            };
            Services.DspLabBridge.FftHandoffHandler = delegate (Services.FftWaveHandoffPayload payload)
            {
                if (payload == null || payload.Primary == null || payload.Primary.Length == 0) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    string target = WorkbenchInstruments.ResolveActiveId(
                        payload.TargetInstrumentId ?? WorkbenchInstruments.ArbEditor);
                    ShowInstrument(target);
                    Window win;
                    if (!_instrumentWindows.TryGetValue(target, out win) || win == null) return;
                    if (win is Views.ArbWaveEditorWindow)
                    {
                        ((Views.ArbWaveEditorWindow)win).LoadExternalDualWaveform(
                            payload.Primary, payload.Secondary, payload.SampleRateHz, payload.Label);
                    }
                    else if (win is Views.SignalLabWindow)
                    {
                        var sl = (Views.SignalLabWindow)win;
                        if (payload.Secondary != null && payload.Secondary.Length > 0)
                            sl.LoadArbitraryPair(payload.Primary, payload.SampleRateHz, payload.Secondary, payload.SampleRateHz);
                        else
                            sl.LoadArbitraryTable(payload.Primary, payload.SampleRateHz);
                    }
                }));
            };
            Closed += delegate
            {
                Services.DspLabBridge.OpenInstrumentHandler = null;
                Services.DspLabBridge.FftHandoffHandler = null;
            };

            // R84 (stage 7.6): restore the saved touch mode (larger hit
            // targets) — its style dictionary merges AFTER the theme.
            ApplyTouchMode(_config.Appearance.TouchMode);

            // R110: merge the Str.* string table (English-only product —
            // fa-IR retired by ENF directive); theme swaps re-merge it.
            LanguageHelper.Reapply();

            // R282at-B22 (his order — the debug OPTION that stays on): the
            // runtime trace restores its armed state at startup from the
            // marker beside the exe; a crash-repro session never has to
            // remember to re-arm it.
            try
            {
                if (File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diag.trace")))
                {
                    Enf.OcsFFT.Core.ScopeDiag.Enable();
                    if (DiagTraceItem != null) DiagTraceItem.IsChecked = true;
                }
            }
            catch (Exception) { }   // the marker is best-effort; the menu toggle still owns the session

            // R282at-B24: the SCPI server restores its armed state the same
            // way — an automation host (Python/MATLAB) survives our restarts
            // too. The listener arms even before any scope window exists:
            // the first command materialises the scope (below).
            try
            {
                if (File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scpi.server")))
                {
                    StartScpiServer();
                    if (ScpiServerItem != null) ScpiServerItem.IsChecked = true;
                }
            }
            catch (Exception) { }   // best-effort, same law

            // ---- send history (owned by the active profile) ----
            _history = new SendHistory(_config.Commands.HistoryLimit);

            // ---- profiles (Changed fires during SetProfiles → loads history,
            //      panels and the profiles menu) ----
            _profiles.Changed += OnProfilesChanged;
            _profiles.SetProfiles(_config.Profiles, _config.ActiveProfileId);

            // ---- services wiring ----
            _service.EchoTx = _config.Terminal.EchoTx;
            _service.Buffer.ByteBudget = _config.Terminal.MaxBufferBytes;
            _service.ChunksAppended += OnChunksAppended;
            _service.StateChanged += OnConnectionStateChanged;
            _service.ErrorRaised += OnServiceError;
            _service.StatsChanged += OnStatsChanged;

            // ---- panels ----
            ConnectionBar.Initialize(_config.Serial);
            ConnectionBar.ConnectRequested += OnConnectClicked;
            ConnectionBar.RefreshRequested += RefreshPorts;

            Terminal.Initialize(_config.Terminal);
            Terminal.SetSourceBuffer(_service.Buffer);
            Terminal.SetServiceAccessor(delegate { return _service; });
            Terminal.SetFont(_config.Appearance.TerminalFontFamily, _config.Appearance.TerminalFontSize);
            Terminal.OptionsChanged += OnTerminalOptionsChanged;

            SendPanel.SendRequested += OnSendRequested;
            // R179 (C4): the XMODEM transfer dock rides the same service
            // (the TerminalView accessor pattern); while a transfer owns
            // the wire, the command panel must not send either.
            SendPanel.SetServiceAccessor(delegate { return _service; });
            SendPanel.TransferStateChanged += OnTransferStateChanged;
            // R175 (C3): the test sequences' send/expect steps talk through
            // the console's service (a tap and a push, never a detour).
            SequenceWireHost.Register(_service);
            SendPanel.SetHistoryEntries(_history.Entries);
            SendPanel.SetLineEnding(_config.Terminal.LineEnding);

            CommandPanel.Initialize(_config);
            CommandPanel.CommandSendRequested += OnCommandButtonSend;
            CommandPanel.CommandEditRequested += OnCommandButtonEdit;
            CommandPanel.CommandAddRequested += OnCommandButtonAdd;
            CommandPanel.CommandDeleteRequested += OnCommandButtonDelete;
            CommandPanel.CommandMoved += OnCommandButtonMoved;
            CommandPanel.LicensingNotice += OnLicensingNotice;
            LoadProfileIntoPanels();

            // ---- menus & shortcuts ----
            RefreshMenusFromConfig();

            // ---- performance profile (hardware-adaptive budgets) ----
            _hardware = HardwareCapabilities.Detect();
            ApplyPerformanceProfile();
            Log.Info("Hardware: " + _hardware.Describe());

            // ---- autosave ----
            _autosave = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(10)
            };
            _autosave.Tick += (s, e) => AutosaveNow();
            _autosave.Start();

            RefreshPorts();
            UpdateEditionUi();
            LicenseManager.LicenseChanged += OnLicenseChanged;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyWindowGeometry();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_closing)
            {
                _closing = true;
                try
                {
                    _service.Disconnect();
                    _service.Dispose();
                    PersistEverything(force: true);
                }
                catch (Exception ex)
                {
                    Log.Error("Shutdown persistence failed", ex);
                }
            }
            base.OnClosing(e);
        }

        // ==================================================================
        // Startup / shutdown helpers
        // ==================================================================
        public void ShowConfigNotice(string notice)
        {
            _configNotice = notice;
            BannerText.Text = notice;
        }

        public bool StopActiveRunOnFaultStorm()
        {
            Enf.OcsFFT.App.Views.OscilloscopeWindow scope = ActiveScopeWindow();
            return scope != null && scope.StopIfRunningForFaultStorm();
        }

        private void ApplyWindowGeometry()
        {
            AppearanceSettings a = _config.Appearance;
            try
            {
                if (!double.IsNaN(a.WindowLeft) && !double.IsNaN(a.WindowTop))
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = a.WindowLeft;
                    Top = a.WindowTop;
                }
                if (a.WindowWidth >= 400 && a.WindowHeight >= 300)
                {
                    Width = a.WindowWidth;
                    Height = a.WindowHeight;
                }
                if (a.WindowMaximized)
                {
                    WindowState = WindowState.Maximized;
                }
            }
            catch (Exception)
            {
                // Multi-monitor leftovers: keep defaults.
            }
        }

        private void PersistEverything(bool force)
        {
            try
            {
                // Serial settings as currently shown.
                _config.Serial = ConnectionBar.GetSettings();

                // Terminal settings as currently shown.
                Terminal.WriteBack(_config.Terminal);
                _config.Terminal.LineEnding = SendPanel.SelectedLineEnding;

                // Window geometry.
                AppearanceSettings a = _config.Appearance;
                WindowState normal = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
                if (normal == WindowState.Maximized)
                {
                    a.WindowMaximized = true;
                }
                else
                {
                    a.WindowMaximized = false;
                    a.WindowLeft = Left;
                    a.WindowTop = Top;
                    a.WindowWidth = Width;
                    a.WindowHeight = Height;
                }

                // Profiles + history.
                PersistHistoryIntoProfile();
                _config.Profiles = _profiles.Profiles.ToList();
                _config.ActiveProfileId = _profiles.ActiveProfileId;

                _store.MarkDirty();
                if (force) _store.Save(_config);
            }
            catch (Exception ex)
            {
                Log.Error("Persist failed", ex);
            }
        }

        private void AutosaveNow()
        {
            try
            {
                PersistEverything(force: false);
                _store.SaveIfDirty(_config);
            }
            catch (Exception ex)
            {
                Log.Error("Autosave failed", ex);
            }
        }

        // ==================================================================
        // Connection
        // ==================================================================
        private void OnToggleConnect(object sender, RoutedEventArgs e)
        {
            ConnectionBar.RequestToggleConnect();
        }

        private void OnConnectClicked(bool wantConnect)
        {
            if (wantConnect)
            {
                SerialSettings serial = ConnectionBar.GetSettings();
                if (BoardSession.IsPortInUseByBoard(serial.Port))
                {
                    ConnectionBar.SetConnected(false);
                    MessageBox.Show(this,
                        serial.Port + " is currently held by the active ENF Board Session (Scope / LA / MSO / Generator).\n\n"
                        + "Opening the same COM port in the raw Serial Terminal would close or disrupt the board control link. "
                        + "Close/disconnect the board instruments first if you want to use this port in the Terminal.",
                        "COM port in use by Board Session",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                _config.Serial = serial;
                _service.EchoTx = _config.Terminal.EchoTx;
                _service.Connect(_config.Serial);
            }
            else
            {
                _service.Disconnect();
            }
        }

        private void OnConnectionStateChanged(ConnectionState state)
        {
            ConnectionBar.SetConnected(state == ConnectionState.Connected ||
                                       state == ConnectionState.Connecting);
            switch (state)
            {
                case ConnectionState.Connecting:
                    StateDot.Fill = (Brush)FindResource("Brush.Warning");
                    StateText.Text = "Connecting…";
                    break;
                case ConnectionState.Connected:
                    StateDot.Fill = (Brush)FindResource("Brush.Success");
                    StateText.Text = "Connected · " + _service.PortSummary;
                    break;
                default:
                    StateDot.Fill = (Brush)FindResource("Brush.TextFaint");
                    StateText.Text = "Disconnected";
                    break;
            }
            OnStatsChanged();
        }

        private void OnServiceError(UserError error)
        {
            if (error == null) return;
            MessageBox.Show(this, error.Message + "\n\n" + (error.Hint ?? ""),
                error.Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void OnStatsChanged()
        {
            StatsText.Text = "RX " + Format.Bytes(_service.RxTotal) + " · " + Format.Rate(_service.RxRate) +
                             "   TX " + Format.Bytes(_service.TxTotal) + " · " + Format.Rate(_service.TxRate);
            BufferText.Text = "Buffer " + Format.Bytes(_service.BufferBytes) + " / " + Format.Bytes(_service.BufferBudget) +
                              (_service.DroppedBytes > 0 ? " · dropped " + Format.Bytes(_service.DroppedBytes) : "");
            Terminal.UpdateBufferLabel(_service.BufferBytes);
        }

        private void OnChunksAppended(IList<TerminalChunk> chunks)
        {
            Terminal.AppendChunks(chunks);
            SerialTapHub.FeedRx(chunks);   // stage 4.8: live RX -> scope channels
        }

        // ==================================================================
        // Sending
        // ==================================================================
        /// <summary>R179 (C4): while an XMODEM transfer owns the wire,
        /// the command buttons must not send (they share the same
        /// port).</summary>
        private void OnTransferStateChanged(bool active)
        {
            CommandPanel.IsEnabled = !active;
        }

        private void OnSendRequested(string text, bool hexMode, LineEnding lineEnding,
            CommandChecksumKind checksumKind)
        {
            try
            {
                // R161 (C1): append the checksum over the PAYLOAD BYTES
                // (no terminator) BEFORE building the wire payload - hex
                // mode then appends the checksum BYTES (binary framing),
                // text mode the readable hex. An empty send has nothing
                // to checksum and passes through untouched.
                if (checksumKind != CommandChecksumKind.None && text.Trim().Length > 0)
                {
                    byte[] dataOnly = Codec.BuildPayload(text, hexMode, LineEnding.None,
                        _config.Terminal.Encoding);
                    text = CommandChecksum.AppendTo(text, dataOnly, checksumKind);
                }
                byte[] payload = Codec.BuildPayload(text, hexMode, lineEnding, _config.Terminal.Encoding);
                if (payload.Length == 0 && !hexMode)
                {
                    return; // nothing to send (empty + no terminator)
                }
                if (_service.Send(payload))
                {
                    _history.Add(text);
                    SendPanel.SetHistoryEntries(_history.Entries);
                    _store.MarkDirty();
                    SendPanel.FlashSent();
                }
                else if (!_service.IsConnected)
                {
                    ShowNotConnectedHint();
                }
            }
            catch (ValidationError ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot send", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ShowNotConnectedHint()
        {
            Terminal.ShowNotice("⚠ Not connected — press Connect first (Ctrl+D).");
        }

        // ==================================================================
        // Terminal options
        // ==================================================================
        private void OnTerminalOptionsChanged()
        {
            _service.EchoTx = _config.Terminal.EchoTx;
            _service.Buffer.ByteBudget = _config.Terminal.MaxBufferBytes;
            _store.MarkDirty();
            RefreshMenusFromConfig();
        }

        private void RefreshMenusFromConfig()
        {
            TerminalSettings t = _config.Terminal;
            MenuModeAscii.IsChecked = t.DisplayMode == DisplayMode.Ascii;
            MenuModeHex.IsChecked = t.DisplayMode == DisplayMode.Hex;
            MenuModeBoth.IsChecked = t.DisplayMode == DisplayMode.Both;
            MenuTimestamps.IsChecked = t.ShowTimestamp;
            MenuAutoScroll.IsChecked = t.AutoScroll;
            MenuEchoTx.IsChecked = t.EchoTx;
            MenuThemeDark.IsChecked = _config.Appearance.Theme == AppTheme.Dark;
            MenuThemeLight.IsChecked = _config.Appearance.Theme == AppTheme.Light;
        }

        private void OnModeAscii(object sender, RoutedEventArgs e) { SetDisplayMode(DisplayMode.Ascii); }
        private void OnModeHex(object sender, RoutedEventArgs e) { SetDisplayMode(DisplayMode.Hex); }
        private void OnModeBoth(object sender, RoutedEventArgs e) { SetDisplayMode(DisplayMode.Both); }

        private void SetDisplayMode(DisplayMode mode)
        {
            _config.Terminal.DisplayMode = mode;
            Terminal.ApplyOptions(_config.Terminal);
            _store.MarkDirty();
            RefreshMenusFromConfig();
        }

        private void OnToggleTimestamps(object sender, RoutedEventArgs e)
        {
            _config.Terminal.ShowTimestamp = !_config.Terminal.ShowTimestamp;
            Terminal.ApplyOptions(_config.Terminal);
            _store.MarkDirty();
            RefreshMenusFromConfig();
        }

        private void OnToggleAutoScroll(object sender, RoutedEventArgs e)
        {
            _config.Terminal.AutoScroll = !_config.Terminal.AutoScroll;
            Terminal.ApplyOptions(_config.Terminal);
            _store.MarkDirty();
            RefreshMenusFromConfig();
        }

        private void OnToggleEchoTx(object sender, RoutedEventArgs e)
        {
            _config.Terminal.EchoTx = !_config.Terminal.EchoTx;
            _service.EchoTx = _config.Terminal.EchoTx;
            _store.MarkDirty();
            RefreshMenusFromConfig();
        }

        private void OnThemeDark(object sender, RoutedEventArgs e) { SetTheme(AppTheme.Dark); }
        private void OnThemeLight(object sender, RoutedEventArgs e) { SetTheme(AppTheme.Light); }

        private void SetTheme(AppTheme theme)
        {
            _config.Appearance.Theme = theme;
            ApplyTheme(theme);
            _store.MarkDirty();
            RefreshMenusFromConfig();
        }

        /// <summary>(Re-)apply the configured performance profile to all services.</summary>
        private void ApplyPerformanceProfile()
        {
            PerformanceProfile profile = PerformanceProfile.For(_config.Performance.Tier, _hardware);
            _service.ApplyProfile(profile);
        }

        private void ApplyTheme(AppTheme theme)
        {
            var dictionaries = Application.Current.Resources.MergedDictionaries;
            dictionaries.Clear();
            dictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("Themes/" + (theme == AppTheme.Light ? "Light" : "Dark") + ".xaml", UriKind.Relative)
            });
            // R102: the theme swap cleared the merged dictionaries — the
            // language strings must ride along on every swap.
            LanguageHelper.Reapply();
            // R84: touch mode must survive a theme switch — re-merge it on top.
            if (_config.Appearance.TouchMode) ApplyTouchMode(true);
            // Re-render: the terminal carries theme-dependent brushes in its runs.
            Terminal.ApplyOptions(_config.Terminal, forceRerender: true);
            OnConnectionStateChanged(_service.State);
            UpdateEditionUi();
        }

        // ------------------------------------------------------------------
        // R84 (stage 7.6): touch mode — LARGER HIT TARGETS. Implicit styles
        // derived IN CODE from the CURRENT theme's implicit styles and merged
        // after the theme dictionary so they win lookup. (Built in code
        // because a BasedOn StaticResource cannot cross ResourceDictionary
        // FILES — a separate Themes/Touch.xaml could not see the theme.)
        // Buttons also gain finger-sized padding; everything else keeps its
        // theme look and just grows to a 40 px minimum height.
        // ------------------------------------------------------------------
        private ResourceDictionary _touchDictionary;

        private void ApplyTouchMode(bool enabled)
        {
            if (_touchDictionary != null)
            {
                Application.Current.Resources.MergedDictionaries.Remove(_touchDictionary);
                _touchDictionary = null;
            }
            if (!enabled) return;
            var touch = new ResourceDictionary();
            AddTouchStyle(touch, typeof(Button), new Thickness(14, 8, 14, 8));
            AddTouchStyle(touch, typeof(CheckBox), null);
            AddTouchStyle(touch, typeof(ComboBox), null);
            AddTouchStyle(touch, typeof(TextBox), null);
            _touchDictionary = touch;
            Application.Current.Resources.MergedDictionaries.Add(touch);
        }

        private static void AddTouchStyle(ResourceDictionary target, Type controlType, Thickness? padding)
        {
            Style baseStyle = Application.Current.TryFindResource(controlType) as Style;
            if (baseStyle == null) return;
            var style = new Style(controlType, baseStyle);
            style.Setters.Add(new Setter(Control.MinHeightProperty, 40.0));
            if (padding != null)
            {
                style.Setters.Add(new Setter(Control.PaddingProperty, padding.Value));
            }
            target[controlType] = style;
        }

        // ==================================================================
        // Profiles
        // ==================================================================
        private void OnProfilesChanged()
        {
            Profile active = _profiles.ActiveProfile;
            string activeId = active == null ? "" : active.Id;

            if (!string.Equals(activeId, _lastActiveProfileId, StringComparison.Ordinal))
            {
                // The active profile switched (or the first load): swap the
                // send history. The previous profile's history was already
                // persisted by SwitchProfile() before the switch happened.
                _lastActiveProfileId = activeId;
                LoadHistoryFromProfile();
            }

            LoadProfileIntoPanels();
            RebuildProfilesMenu();
            ProfileText.Text = "Profile: " + (active == null ? "—" : active.Name);
            _store.MarkDirty();
        }

        /// <summary>
        /// Switch the active profile, saving the current profile's send
        /// history first so nothing is lost. All switch paths (menu, profile
        /// dialog) must go through here.
        /// </summary>
        public void SwitchProfile(string profileId)
        {
            if (string.IsNullOrEmpty(profileId)) return;
            if (_profiles.Find(profileId) == null) return;
            if (string.Equals(profileId, _profiles.ActiveProfileId, StringComparison.Ordinal)) return;

            PersistHistoryIntoProfile();
            _profiles.SetActive(profileId);
        }

        private void LoadHistoryFromProfile()
        {
            Profile active = _profiles.ActiveProfile;
            if (active == null) return;
            _history = new SendHistory(_config.Commands.HistoryLimit);
            for (int i = active.History.Count - 1; i >= 0; i--)
            {
                _history.Add(active.History[i]);
            }
            if (SendPanel != null) SendPanel.SetHistoryEntries(_history.Entries);
        }

        private void PersistHistoryIntoProfile()
        {
            Profile active = _profiles.ActiveProfile;
            if (active == null || _history == null) return;
            var entries = new List<string>(_history.Entries);
            entries.Reverse(); // history is newest-first; profile stores oldest-first like Python
            active.History = entries;
        }

        private void LoadProfileIntoPanels()
        {
            Profile active = _profiles.ActiveProfile;
            if (active == null) return;
            CommandPanel.SetProfile(active);
            ProfileText.Text = "Profile: " + active.Name;
        }

        private void RebuildProfilesMenu()
        {
            // Keep the single static entry ("Manage profiles…"), then rebuild.
            var staticItems = ProfilesMenu.Items.OfType<MenuItem>().Take(1).ToList();
            ProfilesMenu.Items.Clear();
            foreach (MenuItem item in staticItems) ProfilesMenu.Items.Add(item);
            ProfilesMenu.Items.Add(new Separator());

            foreach (Profile profile in _profiles.Profiles)
            {
                var item = new MenuItem
                {
                    Header = profile.Name,
                    IsCheckable = true,
                    IsChecked = profile.Id == _profiles.ActiveProfileId,
                    Tag = profile.Id
                };
                item.Click += OnProfileMenuItemClick;
                ProfilesMenu.Items.Add(item);
            }
        }

        private void OnProfileMenuItemClick(object sender, RoutedEventArgs e)
        {
            var item = (MenuItem)sender;
            string id = item.Tag as string;
            SwitchProfile(id);
        }

        private void OnManageProfiles(object sender, RoutedEventArgs e)
        {
            var dialog = new Dialogs.ProfileDialog(this, _profiles) { Owner = this };
            dialog.ShowDialog();
        }

        private void OnImportProfile(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Import profile",
                Filter = "Profile files (*.json)|*.json|All files (*.*)|*.*",
                InitialDirectory = AppPaths.DefaultProfileExportDir()
            };
            if (dialog.ShowDialog(this) == true)
            {
                try
                {
                    var dict = JsonDict.ReadFile(dialog.FileName);
                    if (dict == null) throw new ValidationError("The file is not a readable profile.");
                    Profile profile = Profile.FromDict(dict);
                    profile.Id = CommandButton.NewId();
                    _profiles.Add(profile);
                    MessageBox.Show(this, "Profile \"" + profile.Name + "\" imported with " +
                        profile.Buttons.Count + " command buttons.", "Import",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Import failed: " + ex.Message, "Import",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void OnExportProfile(object sender, RoutedEventArgs e)
        {
            Profile active = _profiles.ActiveProfile;
            if (active == null) return;
            PersistHistoryIntoProfile();

            var dialog = new SaveFileDialog
            {
                Title = "Export profile",
                Filter = "Profile files (*.json)|*.json",
                FileName = MakeSafeFileName(active.Name) + ".json",
                InitialDirectory = AppPaths.DefaultProfileExportDir()
            };
            if (dialog.ShowDialog(this) == true)
            {
                try
                {
                    File.WriteAllText(dialog.FileName, Json.Write(active.ToDict()));
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Export failed: " + ex.Message, "Export",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private static string MakeSafeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var sb = new System.Text.StringBuilder(name.Length);
            foreach (char c in name)
            {
                sb.Append(invalid.Contains(c) ? '_' : c);
            }
            return sb.Length == 0 ? "profile" : sb.ToString();
        }

        // ==================================================================
        // Command buttons
        // ==================================================================
        private void OnCommandButtonSend(CommandButton button)
        {
            try
            {
                LineEnding ending = button.ResolvedLineEnding(_config.Terminal.LineEnding);
                byte[] payload = Codec.BuildPayload(button.Command, button.HexMode, ending, _config.Terminal.Encoding);
                if (payload.Length == 0) return;
                if (!_service.Send(payload))
                {
                    ShowNotConnectedHint();
                }
            }
            catch (ValidationError ex)
            {
                MessageBox.Show(this, "\"" + button.Name + "\": " + ex.Message, "Cannot send",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnCommandButtonEdit(CommandButton button)
        {
            var dialog = new Dialogs.CommandEditorDialog(button) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                CommandPanel.RefreshButtons();
                _store.MarkDirty();
            }
        }

        private void OnCommandButtonAdd()
        {
            var button = new CommandButton { Name = "Command " + (CommandPanel.ButtonCount + 1) };
            var dialog = new Dialogs.CommandEditorDialog(button) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                CommandPanel.AddButton(button);
                _store.MarkDirty();
            }
        }

        private void OnCommandButtonDelete(CommandButton button)
        {
            Profile active = _profiles.ActiveProfile;
            if (active == null) return;
            if (_config.Commands.ConfirmDelete)
            {
                var result = MessageBox.Show(this,
                    "Delete command button \"" + button.Name + "\"?", "Delete",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (result != MessageBoxResult.Yes) return;
            }
            CommandPanel.RemoveButton(button);
            _store.MarkDirty();
        }

        private void OnCommandButtonMoved(CommandButton button, int delta)
        {
            CommandPanel.MoveButton(button, delta);
            _store.MarkDirty();
        }

        private void OnLicensingNotice(string message)
        {
            MessageBox.Show(this, message, "ENF Instrument Studio edition",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void OnStopAllAutoSend(object sender, RoutedEventArgs e)
        {
            CommandPanel.StopAllAutoSend();
        }

        // ==================================================================
        // Session save
        // ==================================================================
        private void OnSaveTxt(object sender, RoutedEventArgs e) { Terminal.SaveSessionText(this); }
        private void OnSaveCsv(object sender, RoutedEventArgs e) { Terminal.SaveSessionCsv(this); }
        private void OnSaveBinary(object sender, RoutedEventArgs e) { Terminal.SaveSessionBinary(this); }

        private void OnOpenSettings(object sender, RoutedEventArgs e)
        {
            var dialog = new Dialogs.SettingsDialog(_config) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                Views.CircuitLabWindow.NotifyElectricalVisualPreferencesChanged();
                ApplyTheme(_config.Appearance.Theme);   // re-merges the string table
                Terminal.ApplyOptions(_config.Terminal, forceRerender: true);
                Terminal.SetFont(_config.Appearance.TerminalFontFamily, _config.Appearance.TerminalFontSize);
                _service.EchoTx = _config.Terminal.EchoTx;
                _service.Buffer.ByteBudget = _config.Terminal.MaxBufferBytes;
                _history.Limit = _config.Commands.HistoryLimit;
                CommandPanel.ApplySettings(_config);
                ApplyPerformanceProfile();
                RefreshMenusFromConfig();
                UpdateEditionUi();
                _store.MarkDirty();
            }
        }

        private void OnOpenLogs(object sender, RoutedEventArgs e)
        {
            OpenFolderInExplorer(AppPaths.LogDir());
        }

        // R282at-B22 (his order: «تحت یک آپشن دیباگ مثلاً وجود داشته باشه …
        // تیکش که فعال باشه … فعال بمونن»): the debug OPTION — one checkbox,
        // persisted by a marker file beside the exe so it survives the
        // restarts a crash hunt always needs.
        private void OnToggleDiagTrace(object sender, RoutedEventArgs e)
        {
            MenuItem item = sender as MenuItem;
            bool on = item != null && item.IsChecked;
            string marker = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diag.trace");
            if (on)
            {
                Enf.OcsFFT.Core.ScopeDiag.Enable();
                try { File.WriteAllText(marker, "on"); }
                catch (Exception) { }   // read-only install: the session toggle still works
            }
            else
            {
                Enf.OcsFFT.Core.ScopeDiag.Disable();
                try { File.Delete(marker); }
                catch (Exception) { }
            }
        }

        // R282at-B24 (the V4 report's best idea — the engine existed, the
        // transport did not): one checkbox, persisted by the scpi.server
        // marker beside the exe (the diag.trace law). Loopback only — an
        // automation socket, never a LAN service.
        private void OnToggleScpiServer(object sender, RoutedEventArgs e)
        {
            MenuItem item = sender as MenuItem;
            bool on = item != null && item.IsChecked;
            string marker = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scpi.server");
            if (on)
            {
                if (!StartScpiServer() && item != null)
                {
                    item.IsChecked = false;   // the port refused — the checkbox tells the truth
                }
                else
                {
                    try { File.WriteAllText(marker, "on"); }
                    catch (Exception) { }
                }
            }
            else
            {
                StopScpiServer();
                try { File.Delete(marker); }
                catch (Exception) { }
            }
        }

        private bool StartScpiServer()
        {
            if (_scpiServer != null && _scpiServer.IsRunning) return true;
            _scpiServer = new Enf.OcsFFT.Core.Automation.ScpiTcpServer(
                ExecuteScpiOnOwner,
                (code, msg) =>
                {
                    if (_scpiServerEngine != null) _scpiServerEngine.QueueTransportError(code, msg);
                });
            return _scpiServer.Start(Enf.OcsFFT.Core.Automation.ScpiTcpServer.DefaultPort);
        }

        private void StopScpiServer()
        {
            if (_scpiServer != null)
            {
                _scpiServer.Dispose();
                _scpiServer = null;
            }
            _scpiServerEngine = null;
            _scpiServerScope = null;
        }

        /// <summary>One command, marshalled to the UI thread, spoken by the
        /// SAME engine the console speaks. Follows the active scope window
        /// (the console's own per-window law); when no scope exists yet the
        /// FIRST command materialises it — a scripted bench that connects
        /// after a cold start still finds its instrument.
        /// R109 (S17d2-02): THE HONEST TIME BOUND. The old synchronous
        /// Dispatcher.Invoke had no deadline — a remote SCPI client that
        /// connected while the UI was busy (a modal, a long render) held
        /// its TCP thread on the UI thread's schedule forever. The law:
        /// InvokeAsync + a 2 s wait — a free UI executes the command
        /// (the engine-binding law intact), a busy UI returns null at
        /// the bound (the wire's own silence), the connection STAYS and
        /// the next command runs fine. A command still QUEUED at timeout
        /// must not execute later when the UI unblocks; an already STARTED
        /// command cannot be rolled back and may finish after its caller
        /// timed out. Both outcomes are named in the log.</summary>
        private string ExecuteScpiOnOwner(string line)
        {
            string result = null;
            var ticket = new ScpiDispatchTicket();
            System.Windows.Threading.DispatcherOperation op =
                Dispatcher.InvokeAsync(new Action(delegate
            {
                if (!ticket.TryBegin()) return; // timeout won before ANY owner-side effect
                Enf.OcsFFT.App.Views.OscilloscopeWindow scope = ActiveScopeWindow();
                if (scope == null)
                {
                    ShowInstrument(WorkbenchInstruments.Oscilloscope);
                    scope = ActiveScopeWindow();
                }
                if (scope == null) return;   // no instrument to talk to — the wire stays silent
                if (!ReferenceEquals(scope, _scpiServerScope))
                {
                    _scpiServerScope = scope;
                    _scpiServerEngine = new ScpiEngine(scope.CreateScpiInstrument());
                    Log.Info("SCPI server — bound to the active scope window");
                }
                result = _scpiServerEngine.Execute(line);
            }));
            try
            {
                if (!op.Task.Wait(TimeSpan.FromSeconds(2.0)))
                {
                    bool cancelled = ticket.CancelPending();
                    Log.Info("SCPI server — a command timed out on the busy UI (2 s); "
                        + (cancelled ? "queued command cancelled" : "command already started; completion cannot be rolled back")
                        + "; the connection stays, the wire stays silent");
                    return null;
                }
            }
            catch (Exception)
            {
                ticket.CancelPending();
                return null;   // dispatch failed — an unstarted callback cannot act later
            }
            return result;
        }

        private Enf.OcsFFT.App.Views.OscilloscopeWindow ActiveScopeWindow()
        {
            Window window;
            if (!_instrumentWindows.TryGetValue(WorkbenchInstruments.Oscilloscope, out window))
                return null;
            return window as Enf.OcsFFT.App.Views.OscilloscopeWindow;
        }

        private void OnCopyCensus(object sender, RoutedEventArgs e)
        {
            // R251i: the one-click M->N record — the oscilloscope's last
            // ~64 census lines onto the clipboard. The paste carries its
            // own build id, so a performance report can never silently be
            // from a stale build.
            ShowInstrument(WorkbenchInstruments.Oscilloscope);
            Window window;
            if (!_instrumentWindows.TryGetValue(WorkbenchInstruments.Oscilloscope, out window)) return;
            var scope = window as Enf.OcsFFT.App.Views.OscilloscopeWindow;
            if (scope == null) return;
            string text = scope.CopyCensusToClipboard();
            MessageBox.Show(this,
                "The last ~64 seconds of the performance census are on the clipboard"
                + "\n(ready to paste into the chat). Preview:\n\n"
                + (text.Length > 600 ? text.Substring(0, 600) + "\n…" : text),
                "Performance census", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void OnOpenConfigFolder(object sender, RoutedEventArgs e)
        {
            OpenFolderInExplorer(AppPaths.AppDataDir());
        }

        private static void OpenFolderInExplorer(string path)
        {
            try
            {
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Log.Warn("Could not open folder " + path + ": " + ex.Message);
            }
        }

        // ==================================================================
        // Misc UI
        // ==================================================================
        private void OnRefreshPorts(object sender, RoutedEventArgs e) { RefreshPorts(); }

        private void RefreshPorts()
        {
            ConnectionBar.SetRefreshing(true);
            System.Threading.Tasks.Task.Run(delegate
            {
                List<PortInfo> ports;
                try
                {
                    ports = PortEnumerator.GetPorts();
                }
                catch (Exception ex)
                {
                    Log.Warn("Port enumeration failed: " + ex.Message);
                    ports = new List<PortInfo>();
                }
                Dispatcher.BeginInvoke((Action)(delegate
                {
                    ConnectionBar.PopulatePorts(ports);
                    ConnectionBar.SetRefreshing(false);
                }));
            });
        }

        private void OnExit(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OnScopeDemo(object sender, RoutedEventArgs e)
        {
            // Native chart smoke test: synthetic source + native chart surface
            // + performance profile budgets in one window.
            var demo = new Enf.OcsFFT.Charting.Views.ScopeDemoWindow(
                PerformanceProfile.For(_config.Performance.Tier, _hardware))
            {
                Owner = this
            };
            demo.Show();
        }

        // ==================================================================
        // Workbench shell (stage 3.9 + R175 honest provenance): rail +
        // single-instance instruments + live busy states + SIM quarantine.
        // ==================================================================
        private static Brush TierBadgeBrush(WorkbenchInstrumentTier tier, out Brush bg)
        {
            switch (tier)
            {
                case WorkbenchInstrumentTier.HardwareBoard:
                    bg = new SolidColorBrush(Color.FromArgb(44, 47, 179, 109));
                    return new SolidColorBrush(Color.FromRgb(78, 214, 138));
                case WorkbenchInstrumentTier.LiveTapOrSerial:
                    bg = new SolidColorBrush(Color.FromArgb(44, 59, 158, 255));
                    return new SolidColorBrush(Color.FromRgb(106, 184, 255));
                case WorkbenchInstrumentTier.FileAnalysis:
                    bg = new SolidColorBrush(Color.FromArgb(38, 139, 149, 167));
                    return new SolidColorBrush(Color.FromRgb(176, 185, 201));
                case WorkbenchInstrumentTier.DevelopmentLab:
                    bg = new SolidColorBrush(Color.FromArgb(44, 82, 157, 180));
                    return new SolidColorBrush(Color.FromRgb(113, 214, 231));
                default:
                    bg = new SolidColorBrush(Color.FromArgb(46, 217, 155, 38));
                    return new SolidColorBrush(Color.FromRgb(238, 182, 72));
            }
        }

        private void BuildInstrumentRail()
        {
            int simCount = WorkbenchInstruments.CountInTier(WorkbenchInstrumentTier.SimulationDemo);
            if (ShowSimInstrumentsCheck != null)
            {
                ShowSimInstrumentsCheck.Content = "Show SIM demos (" + simCount + ")";
            }

            foreach (WorkbenchInstruments.Instrument instrument in WorkbenchInstruments.All)
            {
                WorkbenchInstrumentTier tier = WorkbenchInstruments.TierOf(instrument.Id);
                string badgeText = WorkbenchInstruments.BadgeOf(instrument.Id);
                string tierDesc = WorkbenchInstruments.TierDescriptionOf(instrument.Id);

                var dot = new Ellipse { Opacity = 0.25, IsHitTestVisible = false };
                Brush badgeBg;
                Brush badgeFg = TierBadgeBrush(tier, out badgeBg);
                var badge = new Border
                {
                    Background = badgeBg,
                    BorderBrush = badgeFg,
                    BorderThickness = new Thickness(0.75),
                    CornerRadius = new CornerRadius(4),
                    Width = 36,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(0, 2, 0, 2),
                    Child = new TextBlock
                    {
                        Text = badgeText,
                        TextAlignment = TextAlignment.Center,
                        FontSize = 9.0,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = badgeFg
                    }
                };
                var title = new TextBlock
                {
                    Text = instrument.Label,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    TextAlignment = TextAlignment.Left,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold
                };
                title.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
                var status = new TextBlock
                {
                    Text = instrument.Id == WorkbenchInstruments.Console
                        ? "this window · " + tierDesc
                        : "idle · " + tierDesc,
                    FontSize = 10.0,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = TextAlignment.Left,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(0, 3, 0, 0)
                };
                status.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextDim");
                status.ToolTip = status.Text;

                // Fixed columns keep every label/status at the same left edge,
                // regardless of badge text, icon geometry or busy state.
                var row = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var icon = InstrumentRailIcons.Create(instrument.Id, dot);
                Grid.SetRowSpan(icon, 2);
                row.Children.Add(icon);
                Grid.SetColumn(title, 1);
                row.Children.Add(title);
                Grid.SetColumn(status, 1); Grid.SetRow(status, 1);
                row.Children.Add(status);
                Grid.SetColumn(badge, 2); Grid.SetRowSpan(badge, 2);
                row.Children.Add(badge);

                var button = new Button
                {
                    Tag = instrument.Id,
                    Style = (Style)FindResource("InstrumentRailCardStyle"),
                    Content = row,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    ToolTip = instrument.Id == WorkbenchInstruments.Console
                        ? "The serial console (this window) — " + tierDesc
                        : "Open / focus " + instrument.Label + " [" + badgeText + " · " + tierDesc + "]"
                };
                AutomationProperties.SetName(button, instrument.Label);
                button.Click += OnInstrumentRailClick;
                InstrumentRail.Children.Add(button);
                _railButtons[instrument.Id] = button;
                _railStatus[instrument.Id] = status;
                _railDots[instrument.Id] = dot;
            }
        }

        private void OnShowSimCheckChanged(object sender, RoutedEventArgs e)
        {
            if (_simToggleGuard || ShowSimInstrumentsCheck == null) return;
            SetShowSimInstruments(ShowSimInstrumentsCheck.IsChecked == true);
        }

        private void OnToggleShowSimMenu(object sender, RoutedEventArgs e)
        {
            if (_simToggleGuard || MenuShowSimInstruments == null) return;
            SetShowSimInstruments(MenuShowSimInstruments.IsChecked);
        }

        private void SetShowSimInstruments(bool show)
        {
            _showSimInstruments = show;
            _simToggleGuard = true;
            if (ShowSimInstrumentsCheck != null) ShowSimInstrumentsCheck.IsChecked = show;
            if (MenuShowSimInstruments != null) MenuShowSimInstruments.IsChecked = show;
            _simToggleGuard = false;
            UpdateRail();
        }

        private void OnInstrumentRailClick(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            string id = button != null ? button.Tag as string : null;
            if (string.IsNullOrEmpty(id)) return;
            if (id == WorkbenchInstruments.Console)
            {
                Activate();
                return;
            }
            ShowInstrument(id);
        }

        /// <summary>Single-instance semantics: focus an open window, or create it once.</summary>
        private void ShowInstrument(string id)
        {
            id = WorkbenchInstruments.ResolveActiveId(id);
            Window existing;
            if (_instrumentWindows.TryGetValue(id, out existing) && existing.IsLoaded)
            {
                existing.Activate();
                existing.Focus();
                UpdateRail();
                return;
            }

            Window window = CreateInstrumentWindow(id);
            if (window == null) return;
            window.Owner = this;
            window.Closed += delegate
            {
                _instrumentWindows.Remove(id);
                UpdateRail();
            };
            _instrumentWindows[id] = window;
            window.Show();
            UpdateRail();
        }

        private Window CreateInstrumentWindow(string id)
        {
            var profile = PerformanceProfile.For(_config.Performance.Tier, _hardware);
            switch (id)
            {
                case WorkbenchInstruments.SignalLab:
                    return new Enf.OcsFFT.App.Views.SignalLabWindow(profile);
                case WorkbenchInstruments.ArbEditor:
                    return new Enf.OcsFFT.App.Views.ArbWaveEditorWindow(profile);
                case WorkbenchInstruments.Oscilloscope:
                    return new Enf.OcsFFT.App.Views.OscilloscopeWindow(profile);
                case WorkbenchInstruments.DigitalScope:
                    return new Enf.OcsFFT.App.Views.DigitalScopeWindow(profile);
                case WorkbenchInstruments.MixedSignal:
                    return new Enf.OcsFFT.App.Views.MixedSignalWindow();
                case WorkbenchInstruments.MeasurementSuite:
                    return new Enf.OcsFFT.App.Views.MeasurementSuiteWindow();
                case WorkbenchInstruments.PatternOut:
                    return new Enf.OcsFFT.App.Views.PatternOutWindow();
                case WorkbenchInstruments.FftAnalyzer:
                    return new Enf.OcsFFT.App.Views.FftAnalyzerWindow(profile);
                case WorkbenchInstruments.Spectrogram:
                    return new Enf.OcsFFT.App.Views.SpectrogramWindow(profile);
                case WorkbenchInstruments.EyeJitter:
                    return new Enf.OcsFFT.App.Views.EyeJitterWindow();
                case WorkbenchInstruments.FraBode:
                    return new Enf.OcsFFT.App.Views.FraAnalyzerWindow();
                case WorkbenchInstruments.DspAnalogLab:
                    return CreateDspLabWindow(profile, Enf.OcsFFT.App.Views.DspLabDomain.Analog);
                case WorkbenchInstruments.DspDigitalLab:
                case WorkbenchInstruments.DspLab:
                case WorkbenchInstruments.FilterDesigner:
                case WorkbenchInstruments.AudioAnalyzer:
                    return CreateDspLabWindow(profile, Enf.OcsFFT.App.Views.DspLabDomain.Digital);
                case WorkbenchInstruments.RfLab:
                {
                    var lab = new Enf.OcsFFT.App.Views.RfLabWindow();
                    lab.OpenRfVnaRequested += delegate
                    {
                        ShowInstrument(WorkbenchInstruments.RfVna);
                    };
                    return lab;
                }
                case WorkbenchInstruments.RfVna:
                    return new Enf.OcsFFT.App.Views.RfVnaWindow();
                case WorkbenchInstruments.PartsVault:
                    return new Enf.OcsFFT.App.Views.PartsVaultWindow();
                case WorkbenchInstruments.Correlation:
                    return new Enf.OcsFFT.App.Views.CorrelationWindow();
                case WorkbenchInstruments.Modulation:
                    return new Enf.OcsFFT.App.Views.ModulationAnalyzerWindow();
                case WorkbenchInstruments.Impedance:
                    return new Enf.OcsFFT.App.Views.ImpedanceAnalyzerWindow();
                case WorkbenchInstruments.Scalogram:
                    return new Enf.OcsFFT.App.Views.ScalogramWindow();
                case WorkbenchInstruments.LogicAnalyzer:
                    return new Enf.OcsFFT.App.Views.LogicAnalyzerWindow(profile);
                case WorkbenchInstruments.TestSequences:
                    return new Enf.OcsFFT.App.Views.TestSequenceWindow();
                case WorkbenchInstruments.Dashboard:
                    return new Enf.OcsFFT.App.Views.DashboardWindow();
                case WorkbenchInstruments.Aetherion:
                {
                    var lab = new Enf.OcsFFT.App.Views.PowerLaboratoryWindow();
                    lab.OpenScopeRequested += delegate { ShowInstrument(WorkbenchInstruments.Oscilloscope); };
                    return lab;
                }
                case WorkbenchInstruments.Can:
                    return new Enf.OcsFFT.App.Views.CanAnalyzerWindow();
                case WorkbenchInstruments.LabPlayer:
                    return new Enf.OcsFFT.App.Views.LabPlayerWindow();
                case WorkbenchInstruments.RoboticsLab:
                    return new Enf.OcsFFT.App.Views.RoboticsLabWindow();
                case WorkbenchInstruments.NativeChartLab:
                    return new Enf.OcsFFT.App.Views.NativeChartLabWindow();
                case WorkbenchInstruments.Simulator:
                    return new Enf.OcsFFT.App.Views.SimulatorWindow();
                case WorkbenchInstruments.CircuitLab:
                    return new Enf.OcsFFT.App.Views.CircuitLabWindow();
                case WorkbenchInstruments.PowerLab:
                    return new Enf.OcsFFT.App.Views.PowerLabWindow();
                default:
                    return null;   // the console lives in this window
            }
        }

        private Enf.OcsFFT.App.Views.DspLabWindow CreateDspLabWindow(
            PerformanceProfile profile, Enf.OcsFFT.App.Views.DspLabDomain domain)
        {
            var lab = new Enf.OcsFFT.App.Views.DspLabWindow(profile, domain);
            lab.OpenAnalogLabRequested += delegate { ShowInstrument(WorkbenchInstruments.DspAnalogLab); };
            lab.OpenDigitalLabRequested += delegate { ShowInstrument(WorkbenchInstruments.DspDigitalLab); };
            return lab;
        }

        private void OnWorkbenchBusyChanged(object sender, BusyChangedEventArgs e)
        {
            if (Dispatcher.CheckAccess()) UpdateRail();
            else Dispatcher.BeginInvoke(new Action(UpdateRail));
        }

        /// <summary>Refresh every rail row: dot (busy), status text (idle/open/busy · reason), and R175 SIM quarantine visibility.</summary>
        private void UpdateRail()
        {
            int totalCount = WorkbenchInstruments.All.Length;
            int simCount = WorkbenchInstruments.CountInTier(WorkbenchInstrumentTier.SimulationDemo);
            int labCount = WorkbenchInstruments.CountInTier(WorkbenchInstrumentTier.DevelopmentLab);
            int realCount = totalCount - simCount - labCount;
            if (RailHeaderText != null)
            {
                RailHeaderText.Text = _showSimInstruments
                    ? "INSTRUMENTS · ALL (" + totalCount + ")"
                    : "INSTRUMENTS · " + realCount + " REAL · " + labCount + " LAB";
            }

            foreach (WorkbenchInstruments.Instrument instrument in WorkbenchInstruments.All)
            {
                TextBlock status;
                Ellipse dot;
                if (!_railStatus.TryGetValue(instrument.Id, out status)
                    || !_railDots.TryGetValue(instrument.Id, out dot)) continue;

                string tierDesc = WorkbenchInstruments.TierDescriptionOf(instrument.Id);
                Window open;
                bool isOpen = _instrumentWindows.TryGetValue(instrument.Id, out open) && open.IsLoaded;

                Button railButton;
                if (_railButtons.TryGetValue(instrument.Id, out railButton))
                {
                    bool quarantineHide = !_showSimInstruments
                        && WorkbenchInstruments.IsSimulationOnly(instrument.Id)
                        && !isOpen;
                    railButton.Visibility = quarantineHide ? Visibility.Collapsed : Visibility.Visible;
                }

                if (instrument.Id == WorkbenchInstruments.Console)
                {
                    status.Text = "this window · " + tierDesc;
                    status.ToolTip = status.Text;
                    continue;
                }

                bool busy = Workbench.Current.IsBusy(instrument.Id);
                string reason = Workbench.Current.BusyReason(instrument.Id);
                bool held = Workbench.Current.IsDisabled(instrument.Id);
                string heldReason = Workbench.Current.DisabledReason(instrument.Id);
                // R282i (his lights verdict — the scope's dot lights but
                // FFT/STFT's never did): the dot names its OWN state — a
                // merely-OPEN instrument reads at 0.6 (visible), a BUSY one
                // at full. The old law lit the dot for BUSY only, and only
                // the scope ever registers busy — the analyzer windows were
                // lit by nothing.
                dot.Opacity = busy ? 1.0 : (isOpen ? 0.6 : 0.25);
                // R174.10: a held-down instrument is NOT busy — it is blocked
                // from the board by the Logic Analyzer's max-performance toggle,
                // so its dot reads at 0.3 (a dim warning, not the busy full)
                // and its status names the holder.
                if (held)
                {
                    dot.Opacity = 0.3;
                }
                status.Text = busy
                    ? "busy · " + reason
                    : held
                        ? "held · " + heldReason
                        : (isOpen ? "open · " + tierDesc : "idle · " + tierDesc);
                status.ToolTip = status.Text;
            }
        }

        private ScpiConsoleWindow _scpiConsole;
        private Enf.OcsFFT.Core.Automation.ScpiTcpServer _scpiServer;   // R282at-B24: the IEEE 488.2 transport
        private Enf.OcsFFT.Core.Automation.ScpiEngine _scpiServerEngine;   // bound to ONE scope window (the console's own law)
        private Enf.OcsFFT.App.Views.OscilloscopeWindow _scpiServerScope;
        private ScriptLabWindow _scriptLab;
        private Window _scriptLabScope;
        private Window _scpiConsoleScope;

        private void OnDashboard(object sender, RoutedEventArgs e)
        {
            // R164 (C2): name=value frames from the console RX stream as
            // live workbench charts (the Serial Studio gap, our stack).
            ShowInstrument(WorkbenchInstruments.Dashboard);
        }

        private void OnMixedSignal(object sender, RoutedEventArgs e)
        {
            // R167 (L6): analog channels + LA lanes on ONE timebase (the
            // MSO view) — both charts render the same window slice.
            ShowInstrument(WorkbenchInstruments.MixedSignal);
        }

        private void OnMeasurementSuite(object sender, RoutedEventArgs e)
        {
            // R168 (S4+S5+S6): user measurement thresholds, waveform
            // histograms (vertical + horizontal) and measurement logging
            // with an alarms feed — the scope measurement bench.
            ShowInstrument(WorkbenchInstruments.MeasurementSuite);
        }

        // R170 (his order: «گزینش رو برداری»): the Pattern Out menu item and
        // its handler are GONE — not hidden, gone. The retired window kept a
        // second entry point alive and the census rightly called the handler
        // dead. Its useful surface (Formula, UART text, the shapes, the memory
        // ladder) has lived inside Digital Output since R152/R153.

        // ------------------------------------------------------------------
        // R281 (his order): the ENF wire tap — the scope's UDP link prints
        // in THIS console in its own color (Direction.Wire); the serial
        // link above stays its own unit, distinguishable at a glance. The
        // menu toggle owns the tap; a 500 ms rebind follows the scope's
        // runs (ScopeTapHub.LiveBoard — the scope owns the session, the
        // console only watches, it never opens a device).
        // ------------------------------------------------------------------
        private Enf.OcsFFT.Transport.EnfDevice _wireBoard;
        private System.Windows.Threading.DispatcherTimer _wireRebindTimer;

        private void OnEnfWireToggle(object sender, RoutedEventArgs e)
        {
            if (EnfWireMenu.IsChecked == true)
            {
                RebindEnfWire();
                if (_wireRebindTimer == null)
                {
                    _wireRebindTimer = new System.Windows.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(500)
                    };
                    _wireRebindTimer.Tick += delegate { RebindEnfWire(); };
                }
                _wireRebindTimer.Start();
                _service.EnqueueWire("— ENF wire tap on — the scope's UDP link prints here "
                    + "in its own color; the serial link stays its own unit —");
            }
            else
            {
                if (_wireRebindTimer != null) _wireRebindTimer.Stop();
                if (_wireBoard != null)
                {
                    _wireBoard.WireLine -= OnEnfWireLine;
                    _wireBoard = null;
                }
                _service.EnqueueWire("— ENF wire tap off —");
            }
        }

        private void RebindEnfWire()
        {
            Enf.OcsFFT.Transport.EnfDevice board = Services.ScopeTapHub.LiveBoard;
            if (board == _wireBoard)
            {
                return;
            }
            if (_wireBoard != null)
            {
                _wireBoard.WireLine -= OnEnfWireLine;
            }
            _wireBoard = board;
            if (board != null)
            {
                board.WireLine += OnEnfWireLine;
                _service.EnqueueWire("— ENF wire bound to the scope's board run —");
            }
            else
            {
                _service.EnqueueWire("— the scope's board run ended; waiting for the next run —");
            }
        }

        private void OnEnfWireLine(string line)
        {
            // the UDP pump thread — the enqueue is the thread-safe hop
            _service.EnqueueWire(line);
        }

        private void OnScpiConsole(object sender, RoutedEventArgs e)
        {
            // R116 (E2.4): the in-app SCPI console drives the oscilloscope
            // through the Core engine + the scope's instrument adapter.
            ShowInstrument(WorkbenchInstruments.Oscilloscope);
            Window window;
            if (!_instrumentWindows.TryGetValue(WorkbenchInstruments.Oscilloscope, out window)) return;
            var scope = window as Enf.OcsFFT.App.Views.OscilloscopeWindow;
            if (scope == null) return;
            if (_scpiConsole != null && _scpiConsole.IsLoaded
                && ReferenceEquals(_scpiConsoleScope, window))
            {
                _scpiConsole.Activate();
                return;
            }
            if (_scpiConsole != null && _scpiConsole.IsLoaded) _scpiConsole.Close();
            _scpiConsoleScope = window;
            _scpiConsole = new ScpiConsoleWindow(scope.CreateScpiInstrument()) { Owner = this };
            _scpiConsole.Show();
        }

        private void OnScriptLab(object sender, RoutedEventArgs e)
        {
            // R178 (E3.7): the in-app script editor — C# scripts drive the
            // oscilloscope through the same ScpiEngine the console speaks
            // (the Core ScriptHost owns every rule; this window owns the
            // editor, the worker thread and the marshalling).
            ShowInstrument(WorkbenchInstruments.Oscilloscope);
            Window window;
            if (!_instrumentWindows.TryGetValue(WorkbenchInstruments.Oscilloscope, out window)) return;
            var scope = window as Enf.OcsFFT.App.Views.OscilloscopeWindow;
            if (scope == null) return;
            if (_scriptLab != null && _scriptLab.IsLoaded
                && ReferenceEquals(_scriptLabScope, window))
            {
                _scriptLab.Activate();
                return;
            }
            if (_scriptLab != null && _scriptLab.IsLoaded) _scriptLab.Close();
            _scriptLabScope = window;
            _scriptLab = new ScriptLabWindow(scope.CreateScpiInstrument()) { Owner = this };
            _scriptLab.Show();
        }

        private void OnTestSequences(object sender, RoutedEventArgs e)
        {
            // R122 (E3.2/E3.3 UI): the YAML ATE workbench — validate, run,
            // inspect every step, save the self-contained HTML report.
            ShowInstrument(WorkbenchInstruments.TestSequences);
        }

        private void OnLabPlayer(object sender, RoutedEventArgs e)
        {
            // R145 (E4.4): the student workbench - labs, grading, hints.
            ShowInstrument(WorkbenchInstruments.LabPlayer);
        }

        private Views.LabExpansionHubWindow _labExpansionHub;
        private readonly Views.LabExpansionHubWindow[] _standaloneLabs = new Views.LabExpansionHubWindow[6];

        private void OpenStandaloneLab(int tabIndex)
        {
            if (tabIndex < 0 || tabIndex >= _standaloneLabs.Length) return;
            Views.LabExpansionHubWindow win = _standaloneLabs[tabIndex];
            if (win == null || !win.IsLoaded)
            {
                win = new Views.LabExpansionHubWindow(tabIndex, true) { Owner = this };
                int captured = tabIndex;
                win.Closed += delegate { _standaloneLabs[captured] = null; };
                _standaloneLabs[tabIndex] = win;
            }
            win.Show();
            win.Activate();
        }

        private void OnOpenCurrentHealthLab(object sender, RoutedEventArgs e) { OpenStandaloneLab(0); }
        private void OnOpenRfFilterLab(object sender, RoutedEventArgs e) { OpenStandaloneLab(1); }
        private void OnOpenOfflineAiLab(object sender, RoutedEventArgs e) { OpenStandaloneLab(2); }
        private void OnOpenAssistantLab(object sender, RoutedEventArgs e) { OpenStandaloneLab(3); }
        private void OnOpenRoboticsLab(object sender, RoutedEventArgs e) { ShowInstrument(WorkbenchInstruments.RoboticsLab); }
        private void OnOpenPipelineLab(object sender, RoutedEventArgs e) { OpenStandaloneLab(5); }

        private void OnLabExpansionHub(object sender, RoutedEventArgs e)
        {
            if (_labExpansionHub == null || !_labExpansionHub.IsLoaded)
            {
                _labExpansionHub = new Views.LabExpansionHubWindow { Owner = this };
                _labExpansionHub.Closed += delegate { _labExpansionHub = null; };
            }
            _labExpansionHub.Show();
            _labExpansionHub.Activate();
        }

        private void OnNativeChartLab(object sender, RoutedEventArgs e)
        {
            ShowInstrument(WorkbenchInstruments.NativeChartLab);
        }

        private void OnAudioAnalyzer(object sender, RoutedEventArgs e)
        {
            ShowInstrument(WorkbenchInstruments.DspLab);
        }

        private void OnCan(object sender, RoutedEventArgs e)
        {
            // R142 (E4.3): the CAN workbench - DBC, decode, log replay.
            ShowInstrument(WorkbenchInstruments.Can);
        }

        private void OnAetherion(object sender, RoutedEventArgs e)
        {
            // One Instrument owns the four power/motion workspaces. The old
            // IDs remain routed through WorkbenchInstruments.ResolveActiveId.
            ShowInstrument(WorkbenchInstruments.Aetherion);
        }

        private void OnOscilloscope(object sender, RoutedEventArgs e)
        {
            // Phase 4 analog instrument: CH1..CH4 rolling scope with live
            // measurements (synthetic test sources until Phase 7).
            ShowInstrument(WorkbenchInstruments.Oscilloscope);
        }

        private void OnDigitalScope(object sender, RoutedEventArgs e)
        {
            // Phase 4 digital instrument: D0..D15 logic lanes from a
            // synthetic bus source (per-line PWM / test patterns).
            ShowInstrument(WorkbenchInstruments.DigitalScope);
        }

        private void OnFftAnalyzer(object sender, RoutedEventArgs e)
        {
            // Phase 5 flagship instrument: spectrum analysis (stage 5.1)
            // over the FFTA-aligned host engine; editor + STFT follow.
            ShowInstrument(WorkbenchInstruments.FftAnalyzer);
        }

        private void OnEyeJitter(object sender, RoutedEventArgs e)
        {
            // R183 (S8): the eye diagram + TIE jitter analysis.
            ShowInstrument(WorkbenchInstruments.EyeJitter);
        }

        private void OnFraBode(object sender, RoutedEventArgs e)
        {
            // R191 (batch 1 of the R190b scan harvest, gap A1): the
            // frequency response analyzer — gain/phase vs frequency.
            ShowInstrument(WorkbenchInstruments.FraBode);
        }

        private void OnDspAnalogLab(object sender, RoutedEventArgs e)
        {
            ShowInstrument(WorkbenchInstruments.DspAnalogLab);
        }

        private void OnDspDigitalLab(object sender, RoutedEventArgs e)
        {
            ShowInstrument(WorkbenchInstruments.DspDigitalLab);
        }

        // Legacy callers of the combined DSP Lab land in the digital lab;
        // topic-specific dsp:* palette links use a domain-aware resolver.
        private void OnDspLab(object sender, RoutedEventArgs e)
        {
            ShowInstrument(WorkbenchInstruments.DspDigitalLab);
        }

        private void OnRfLab(object sender, RoutedEventArgs e)
        {
            ShowInstrument(WorkbenchInstruments.RfLab);
        }

        private void OnRfVna(object sender, RoutedEventArgs e)
        {
            ShowInstrument(WorkbenchInstruments.RfVna);
        }

        private void OnPartsVault(object sender, RoutedEventArgs e)
        {
            ShowInstrument(WorkbenchInstruments.PartsVault);
        }

        private void OnCorrelation(object sender, RoutedEventArgs e)
        {
            // R193 (batch 3 of the scan harvest, gap A8): the correlation
            // view — cross-correlation, coherence, cepstrum.
            ShowInstrument(WorkbenchInstruments.Correlation);
        }

        private void OnModulation(object sender, RoutedEventArgs e)
        {
            ShowInstrument(WorkbenchInstruments.Modulation);
        }

        private void OnImpedance(object sender, RoutedEventArgs e)
        {
            // R196 (batch 6 of the scan harvest, gap B2): the impedance /
            // LCR view — |Z| and phase over the computed R/L/C models,
            // the series-model readout, the resonance demo.
            ShowInstrument(WorkbenchInstruments.Impedance);
        }

        private void OnScalogram(object sender, RoutedEventArgs e)
        {
            // R196 (batch 6 of the scan harvest, gap B4): the Morlet
            // scalogram — the continuous wavelet transform view beside
            // the STFT spectrogram.
            ShowInstrument(WorkbenchInstruments.Scalogram);
        }

        private void OnSpectrogram(object sender, RoutedEventArgs e)
        {
            // Phase 5 stage 5.4: STFT spectrogram (time-frequency heatmap)
            // over the FFTA-aligned host engine.
            ShowInstrument(WorkbenchInstruments.Spectrogram);
        }

        private void OnSignalLab(object sender, RoutedEventArgs e)
        {
            // Create-Signal workbench: standardized recipes + preview +
            // record to .enfcap + replay (Phase 3 UI).
            ShowInstrument(WorkbenchInstruments.SignalLab);
        }

        private void OnArbWaveEditor(object sender, RoutedEventArgs e)
        {
            // Phase 3 stage 3.7: the arbitrary-waveform editor — points /
            // safe math expression / WAV+CSV import -> Signal Lab recipe.
            ShowInstrument(WorkbenchInstruments.ArbEditor);
        }

        private void OnPythonNotebook(object sender, RoutedEventArgs e)
        {
            // R125 (E3.4): Open in Python — a Jupyter notebook (plus a plain
            // .py twin) that loads the chosen file through the enf SDK.
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open in Python — pick a capture or session",
                Filter = "ENF capture (*.enfcap)|*.enfcap|ENF session (*.enfsession)|*.enfsession|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                string sdk = Enf.OcsFFT.Core.Automation.PythonNotebook.SdkPath() ?? "";
                bool isSession = dialog.FileName.EndsWith(".enfsession",
                    StringComparison.OrdinalIgnoreCase);
                string notebook = isSession
                    ? Enf.OcsFFT.Core.Automation.PythonNotebook.ForSession(dialog.FileName, sdk)
                    : Enf.OcsFFT.Core.Automation.PythonNotebook.ForCapture(dialog.FileName, sdk);
                string script = isSession
                    ? Enf.OcsFFT.Core.Automation.PythonNotebook.ScriptForSession(dialog.FileName, sdk)
                    : Enf.OcsFFT.Core.Automation.PythonNotebook.ScriptForCapture(dialog.FileName, sdk);
                string notebookPath = System.IO.Path.ChangeExtension(dialog.FileName, ".ipynb");
                string scriptPath = dialog.FileName + ".py";
                System.IO.File.WriteAllText(notebookPath, notebook,
                    new System.Text.UTF8Encoding(false));
                System.IO.File.WriteAllText(scriptPath, script,
                    new System.Text.UTF8Encoding(false));
                MessageBoxResult launch = MessageBox.Show(this,
                    "Notebook: " + notebookPath + "\nScript:  " + scriptPath
                    + "\n\nLaunch Jupyter now?",
                    "Open in Python", MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (launch == MessageBoxResult.Yes)
                {
                    try
                    {
                        System.Diagnostics.Process.Start("jupyter",
                            "notebook \"" + notebookPath + "\"");
                    }
                    catch (Exception launchEx)
                    {
                        MessageBox.Show(this,
                            "Could not launch Jupyter (" + launchEx.Message + ").\n\nRun one of:\n"
                            + "  jupyter notebook \"" + notebookPath + "\"\n"
                            + "  python \"" + scriptPath + "\"",
                            "Open in Python", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Open in Python",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnSelfTest(object sender, RoutedEventArgs e)
        {
            // The Test button (ENF brief): run the core suite in-app.
            var window = new Enf.OcsFFT.App.Dialogs.SelfTestWindow
            {
                Owner = this
            };
            window.Show();
        }

        private void OnAbout(object sender, RoutedEventArgs e)
        {
            var dialog = new Dialogs.AboutDialog { Owner = this };
            dialog.ShowDialog();
        }

        private void OnDismissBanner(object sender, RoutedEventArgs e)
        {
            LicenseBanner.Visibility = Visibility.Collapsed;
        }

        private void UpdateEditionUi()
        {
            Edition edition = LicenseManager.CurrentEdition;
            EditionText.Text = EditionFeatures.DisplayName(edition) + (LicenseManager.DevUnlockAll ? " · dev" : "");
            if (LicenseManager.DevUnlockAll)
            {
                BannerText.Text = _configNotice ??
                    "Development build — every feature is unlocked locally (license.dev_unlock_all = true). " +
                    "This switch must be OFF in release builds. The commercial activation model is being designed; see docs/ARCHITECTURE.md.";
                LicenseBanner.Visibility = Visibility.Visible;
            }
            else if (_configNotice != null)
            {
                BannerText.Text = _configNotice;
                LicenseBanner.Visibility = Visibility.Visible;
            }
            else
            {
                LicenseBanner.Visibility = Visibility.Collapsed;
            }
        }

        private void OnLicenseChanged(object sender, LicenseInfo info)
        {
            Dispatcher.BeginInvoke((Action)UpdateEditionUi);
        }

        // ==================================================================
        // Keyboard shortcuts (window level, preview so TextBoxes don't swallow)
        // ==================================================================
        // R181: Help -> Keyboard map (the keyboard-first operation map,
        // the free-SKU polish tier's discoverability half).
        private void OnKeyboardMap(object sender, RoutedEventArgs e)
        {
            var dialog = new Enf.OcsFFT.App.Dialogs.KeyboardMapWindow
            {
                Owner = this
            };
            dialog.ShowDialog();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Handled) return;

            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

            // R181: F1 = the keyboard map (a convention key — types nothing,
            // so it needs no text-entry guard)
            if (e.Key == Key.F1)
            {
                e.Handled = true;
                OnKeyboardMap(this, new RoutedEventArgs());
                return;
            }

            if (ctrl && !shift && e.Key == Key.D)
            {
                e.Handled = true;
                ConnectionBar.RequestToggleConnect();
            }
            else if (ctrl && !shift && e.Key == Key.R)
            {
                e.Handled = true;
                RefreshPorts();
            }
            else if (ctrl && !shift && e.Key == Key.L)
            {
                e.Handled = true;
                Terminal.ClearTerminal(_service);
            }
            else if (ctrl && !shift && e.Key == Key.S)
            {
                e.Handled = true;
                Terminal.SaveSessionText(this);
            }
            else if (ctrl && shift && e.Key == Key.S)
            {
                e.Handled = true;
                CommandPanel.StopAllAutoSend();
            }
            else if (ctrl && !shift && e.Key == Key.K)
            {
                e.Handled = true;
                OpenCommandPalette();
            }
        }

        private void OnCommandPalette(object sender, RoutedEventArgs e)
        {
            OpenCommandPalette();
        }

        private void OpenCommandPalette()
        {
            var dlg = new Dialogs.CommandPaletteDialog { Owner = this };
            if (dlg.ShowDialog() != true || string.IsNullOrEmpty(dlg.SelectedActionKey)) return;
            string k = dlg.SelectedActionKey;
            if (k == WorkbenchInstruments.DspAnalogLab || k.StartsWith(WorkbenchInstruments.DspAnalogLab + ":", StringComparison.Ordinal))
            {
                ShowInstrument(WorkbenchInstruments.DspAnalogLab);
                Window win;
                if (k.Length > WorkbenchInstruments.DspAnalogLab.Length + 1
                    && _instrumentWindows.TryGetValue(WorkbenchInstruments.DspAnalogLab, out win) && win is Views.DspLabWindow)
                    ((Views.DspLabWindow)win).SelectLabTabByQuery(k.Substring(WorkbenchInstruments.DspAnalogLab.Length + 1));
            }
            else if (k == WorkbenchInstruments.DspDigitalLab || k.StartsWith(WorkbenchInstruments.DspDigitalLab + ":", StringComparison.Ordinal))
            {
                ShowInstrument(WorkbenchInstruments.DspDigitalLab);
                Window win;
                if (k.Length > WorkbenchInstruments.DspDigitalLab.Length + 1
                    && _instrumentWindows.TryGetValue(WorkbenchInstruments.DspDigitalLab, out win) && win is Views.DspLabWindow)
                    ((Views.DspLabWindow)win).SelectLabTabByQuery(k.Substring(WorkbenchInstruments.DspDigitalLab.Length + 1));
            }
            else if (k == "dsp" || k.StartsWith("dsp:", StringComparison.Ordinal))
            {
                string query = k.Length > 4 ? k.Substring(4) : "";
                Views.DspLabDomain domain = Views.DspLabWindow.ResolveDomainForLegacyQuery(query);
                string target = domain == Views.DspLabDomain.Analog
                    ? WorkbenchInstruments.DspAnalogLab : WorkbenchInstruments.DspDigitalLab;
                ShowInstrument(target);
                Window win;
                if (query.Length > 0 && _instrumentWindows.TryGetValue(target, out win) && win is Views.DspLabWindow)
                    ((Views.DspLabWindow)win).SelectLabTabByQuery(query);
            }
            else if (k == WorkbenchInstruments.RfVna || k == WorkbenchInstruments.RfVnaAlias)
            {
                ShowInstrument(WorkbenchInstruments.RfVna);
            }
            else if (k == WorkbenchInstruments.RfVna || k == WorkbenchInstruments.RfVnaAlias)
            {
                ShowInstrument(WorkbenchInstruments.RfVna);
            }
            else if (k == "rf" || k.StartsWith("rf:", StringComparison.Ordinal))
            {
                ShowInstrument(WorkbenchInstruments.RfLab);
                Window win;
                if (k.Length > 3 && _instrumentWindows.TryGetValue(WorkbenchInstruments.RfLab, out win) && win is Views.RfLabWindow)
                    ((Views.RfLabWindow)win).SelectLabTabByQuery(k.Substring(3));
            }
            else if (k == "parts" || k == "vault")
            {
                ShowInstrument(WorkbenchInstruments.PartsVault);
            }
            else if (k == "robotics" || k.StartsWith("robotics:", StringComparison.Ordinal))
            {
                ShowInstrument(WorkbenchInstruments.RoboticsLab);
                Window win;
                if (k.Length > 9 && _instrumentWindows.TryGetValue(WorkbenchInstruments.RoboticsLab, out win) && win is Views.RoboticsLabWindow)
                    ((Views.RoboticsLabWindow)win).SelectLabTabByQuery(k.Substring(9));
            }
            else if (k == "scope") ShowInstrument(WorkbenchInstruments.Oscilloscope);
            else if (k == "fft") ShowInstrument(WorkbenchInstruments.FftAnalyzer);
            else if (k == "siglab") ShowInstrument(WorkbenchInstruments.SignalLab);
            else if (k == "hub") OnLabExpansionHub(this, new RoutedEventArgs());
        }
    }
}
