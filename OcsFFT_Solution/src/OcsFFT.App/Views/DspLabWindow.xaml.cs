// =====================================================================
// ENF OcsFFT — App / Views / DspLabWindow.xaml.cs
// ---------------------------------------------------------------------
// Domain-filtered DSP Lab workbench. Both destinations share this implementation,
// while XAML Tag="Analog"/"Digital"/"Both" keeps the main and nested workspaces
// discoverable in the right lab without dropping the existing simulations:
//   Analog: passive/active circuits, continuous-time and hybrid control, HIL,
//           mixed-signal aliasing/ZOH, acoustics, and the ADC/DAC bridge.
//   Digital: filter design/verification, FPGA IPs, FFT/STFT, spectral DSP,
//            digital audio, and algorithmic workspaces.
//   Shared: audio I/O, ADC/DAC and control bridge workflows, standards, and
//           guided learning. Legacy dsp:<topic> links route by topic.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Enf.OcsFFT.App.Views
{
    public enum DspLabDomain
    {
        Analog,
        Digital
    }

    public partial class DspLabWindow : Window
    {
        private static readonly object GatewayHardwareTapGate = new object();
        private static readonly object SharedSpeakerOutputGate = new object();
        private static readonly object SharedDspDacLeaseGate = new object();
        private static readonly object SharedDspDacCommandGate = new object();
        private static DspLabWindow _sharedSpeakerOutputOwner;
        private static int _gatewayHardwareTapUsers;
        private static ScopeTapHub.Tap _sharedGatewayHardwareTap;
        private static Func<double[]> _previousGatewayHardwareTapProvider;
        private static string _previousGatewayHardwareTapSource;
        private static readonly Func<double[]> SharedGatewayHardwareTapProvider = CaptureGatewayHardwareTap;
        private static readonly SharedDspDacLease[] SharedDspDacLeases = new SharedDspDacLease[2];
        private static int _sharedDspDacActiveMask;

        private sealed class SharedDspDacLease
        {
            public DspLabWindow Window;
            public object Token;
            public string Purpose;
        }

        private readonly PerformanceProfile _profile;
        private readonly DspLabDomain _domain;
        private readonly object _circuitDacLease = new object();
        private readonly object _sweepDacLease = new object();
        private readonly object _controlHilDacLease = new object();
        private readonly object _audioDacLease = new object();
        private bool _hasGatewayHardwareTapLease;
        private volatile bool _dspLabClosing;
        public event EventHandler OpenAnalogLabRequested;
        public event EventHandler OpenDigitalLabRequested;
        private readonly DispatcherTimer _hwTimer;

        // ---- Tab 1 state (RC / RL / RLC) ----
        private bool _userRanCircuitTab1;
        private CircuitSpec _lastCircuitSpec;
        private CircuitSimulationResult _lastCircuitSim;
        private CircuitBodeResult _lastCircuitBode;
        private MeasuredBodeResult _lastMeasuredBode;
        private CircuitMeasuredComparison _lastMeasuredCmp;
        private ComponentFitResult _lastComponentFit;
        private bool _hilDacBusy;
        private double[] _hilLastVinSlice;
        private double[] _hilLastVoutSlice;
        private double _hilLastSampleRateHz;
        private double _hilLastAmpVolts = 2.5;

        // ---- Tab 2 state (Filter Design) ----
        private double[] _fltFirTaps;
        private SosFilter _fltSos;
        private double[] _fltCustomB;
        private double[] _fltCustomA;
        private double _fltFs = 48000.0;
        private double _fltFc1 = 6000.0;
        private double _fltFc2 = 10000.0;
        private FilterPassType _fltPassType = FilterPassType.LowPass;
        private double[] _fltQuantTaps;
        private SosFilter _fltQuantSos;
        private double[] _fltFreqGrid;
        private double[] _fltMagFloat;
        private double[] _fltMagQuant;
        private double[] _fltPhaseDeg;
        private double[] _fltGroupDelay;
        private double[] _fltImpulse;
        private double[] _fltStep;
        private PoleZeroSystem _fltPz;
        private FilterHardwareMetrics _fltHwMetrics;
        private bool _audioPlaying;

        // ---- Tab 3 state (Vivado Filter Verification) ----
        private double[] _vfyInput;
        private double[] _vfyVivadoOut;
        private double _vfyFs = 48000.0;
        private string _vfySourceLabel = "Sim Target";
        private string _vfyTargetContextSig = "";
        private VivadoFilterVerificationReport _vfyReport;
        private int _vfyRunCounter;

        // ---- Tab 4 state (FFT / IFFT & Vivado XFFT) ----
        private double[] _xfftInRe;
        private double[] _xfftInIm;
        private double[] _xfftVivOutRe;
        private double[] _xfftVivOutIm;
        private double _xfftFs = 48000.0;
        private VivadoFftVerificationReport _xfftReport;
        private XfftScaleScheduleResult _xfftLastScaleSch;

        // ---- Tab 5 state (DSP Sandbox) ----
        private SandboxPipelineResult _sbxResult;

        // ---- Lazy per-tab / per-subtab initialization + Collapsible docks ----
        private readonly bool[] _tabInitialized = new bool[11];
        private readonly bool[] _tabChartsInitialized = new bool[11];
        private readonly bool[] _fpgaSubInitialized = new bool[5];
        private readonly bool[] _audSubInitialized = new bool[7];
        private readonly bool[] _ieeeSubInitialized = new bool[5];
        private readonly bool[] _dspAdvSubInitialized = new bool[5];
        private bool _topDockExpanded = true;
        private bool _paramsDockExpanded = true;
        private bool _schematicDockExpanded = true;

        // ---- Scope subscription & HIL DAC command generation ----
        // Lazy subscription: do NOT keep a live ScopeTapHub consumer active while DSP Lab sits idle.
        private ScopeTapHub.Tap _scopeTap;
        private int _hilDacCmdGen;
        private int _hilActiveDacMask; // successful uploads, independent of current selection

        // ---- Signal Lab Bridge cache ----
        private DspLabStimulusPayload _bridgePayload;
        private readonly NativeLinePlot ModCtrlTopChart = new NativeLinePlot();

        public DspLabWindow(PerformanceProfile profile = null)
            : this(profile, DspLabDomain.Digital)
        {
        }

        public DspLabWindow(PerformanceProfile profile, DspLabDomain domain)
        {
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());
            _domain = domain;
            InitializeComponent();
            ApplyLabDomain();

            int firstTab = FirstVisibleMainTab();
            if (firstTab < 0) firstTab = _domain == DspLabDomain.Analog ? 0 : 3;
            MainTabs.SelectedIndex = firstTab;
            EnsureTabChartsInitialized(firstTab);

            // Route mouse-wheel smoothly across read-only metric TextBoxes so
            // left-hand control ScrollViewers never lock up while scrolling.
            MainTabs.AddHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnWorkbenchPreviewMouseWheel), true);
            PreviewKeyDown += OnDspWindowPreviewKeyDown;

            DspLabBridge.StimulusPublished += OnBridgeStimulusPublished;
            DspLabStimulusPayload existing = DspLabBridge.LatestStimulus;
            if (existing != null)
            {
                _bridgePayload = existing;
                UpdateBridgeStatus();
            }

            _hwTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            _hwTimer.Tick += OnHardwarePollTick;
            _hwTimer.Start();

            Closed += delegate
            {
                _dspLabClosing = true;
                StopControlHilPid();
                StopHardwareSweepAndPwmOnClose();
                StopAudioLabResources();
                StopAllSharedDspDacOutputsOnClose();
                StopCurriculumTimers();
                _hwTimer.Stop();
                if (_scopeTap != null)
                {
                    _scopeTap.Dispose();
                    _scopeTap = null;
                }
                ReleaseGatewayHardwareTap();
                DspLabBridge.StimulusPublished -= OnBridgeStimulusPublished;
            };

            if (firstTab == 0)
            {
                RunCircuitSimulation();
                DrawCircuitSchematic();
                _tabInitialized[0] = true;
                AnnounceSim("Analog Lab ready · continuous-time circuits and HIL");
            }
            else if (firstTab == 3)
            {
                RunFilterDesign();
                _tabInitialized[3] = true;
                AnnounceSim("Digital Lab ready · filter design and FPGA verification");
            }
            UpdateWorkspaceSearchHint();
        }

        private void ApplyLabDomain()
        {
            bool analog = _domain == DspLabDomain.Analog;
            Title = analog
                ? "DSP Analog Lab — Circuits, Control & Mixed-Signal"
                : "DSP Digital Lab — Filters, Transforms & FPGA";
            if (LabTitleText != null)
                LabTitleText.Text = analog ? "DSP ANALOG LAB" : "DSP DIGITAL LAB";
            if (LabScopeText != null)
                LabScopeText.Text = analog
                    ? "Continuous-time circuits · control · HIL · ADC/DAC bridge · acoustics"
                    : "Discrete-time algorithms · filters · FFT/STFT · spectral DSP · FPGA";
            if (GlobalHintText != null)
                GlobalHintText.Text = analog
                    ? "Analog Lab — Passive/active circuits · continuous/discrete control · HIL · mixed-signal and ADC/DAC bridge · acoustic measurement."
                    : "Digital Lab — Filter design · Vivado verification · FPGA/DSP algorithms · FFT/STFT · spectral and digital-audio processing. Mic recording is routed through the shared Analog Lab path; speaker/DAC I/O remains shared.";
            if (AudioIoBridgeHintText != null)
                AudioIoBridgeHintText.Visibility = analog ? Visibility.Collapsed : Visibility.Visible;
            if (CtrlHilGroup != null)
                CtrlHilGroup.Visibility = analog ? Visibility.Visible : Visibility.Collapsed;
            if (CtrlHilDigitalBridgeGroup != null)
                CtrlHilDigitalBridgeGroup.Visibility = analog ? Visibility.Collapsed : Visibility.Visible;
            if (AudMicBtn != null) AudMicBtn.IsEnabled = analog && !_audMicBusy;
            if (AudMicStopBtn != null) AudMicStopBtn.IsEnabled = analog && _audMicBusy;
            if (AudPlayBtn != null) AudPlayBtn.IsEnabled = !_audioPlaying;
            if (AudStopPlayBtn != null) AudStopPlayBtn.IsEnabled = _audioPlaying;
            if (AudSendDacBtn != null) AudSendDacBtn.IsEnabled = !_audDacBusy;
            if (OpenAnalogLabBtn != null)
            {
                OpenAnalogLabBtn.IsEnabled = !analog;
                OpenAnalogLabBtn.Content = analog ? "● Analog" : "Analog";
            }
            if (OpenDigitalLabBtn != null)
            {
                OpenDigitalLabBtn.IsEnabled = analog;
                OpenDigitalLabBtn.Content = analog ? "Digital" : "● Digital";
            }

            ApplyDomainTabVisibility(MainTabs);
            ApplyDomainTabVisibility(AudioSubTabs);
            ApplyDomainTabVisibility(IeeeSubTabs);
            ApplyDomainTabVisibility(DspAdvSubTabs);
            ApplyDomainPresetVisibility();

            if (DspQuickStudioPanel != null)
            {
                foreach (UIElement child in DspQuickStudioPanel.Children)
                {
                    var item = child as FrameworkElement;
                    if (item == null || item.Tag == null) continue;
                    item.Visibility = IsDomainVisible(Convert.ToString(item.Tag, CultureInfo.InvariantCulture))
                        ? Visibility.Visible : Visibility.Collapsed;
                }
            }

            _schematicDockExpanded = analog;
            if (RightDockTitleText != null)
                RightDockTitleText.Text = analog ? "CIRCUIT SCHEMATIC & MODEL" : "DIGITAL LAB COMPANION";
            if (SchematicFormulaText != null)
                SchematicFormulaText.Text = analog
                    ? "H(s) = 1 / (1 + RCs)"
                    : "x[n] → H(z) → y[n] · FFT/STFT · FPGA";
            if (CircuitSchematicCanvas != null)
                CircuitSchematicCanvas.Visibility = analog ? Visibility.Visible : Visibility.Collapsed;
            if (DigitalRightDockContent != null)
                DigitalRightDockContent.Visibility = analog ? Visibility.Collapsed : Visibility.Visible;
            if (ToggleSchematicDockBtn != null)
                ToggleSchematicDockBtn.Visibility = Visibility.Visible;
            if (GripToggleSchematicDockBtn != null)
                GripToggleSchematicDockBtn.Visibility = Visibility.Visible;
            SetParamsDockVisible(_paramsDockExpanded);
            SetTopDockVisible(true);
            SetSchematicDockVisible(analog, false);
        }

        private void ApplyDomainPresetVisibility()
        {
            if (LabPresetCombo == null) return;
            int selected = LabPresetCombo.SelectedIndex;
            int firstVisible = -1;
            bool selectedVisible = false;
            for (int i = 0; i < LabPresetCombo.Items.Count; i++)
            {
                var item = LabPresetCombo.Items[i] as ComboBoxItem;
                if (item == null) continue;
                bool visible = IsDomainVisible(Convert.ToString(item.Tag, CultureInfo.InvariantCulture));
                item.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (visible && firstVisible < 0) firstVisible = i;
                if (i == selected && visible) selectedVisible = true;
            }
            if (!selectedVisible && firstVisible >= 0) LabPresetCombo.SelectedIndex = firstVisible;
        }

        private bool IsDomainVisible(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag) || string.Equals(tag, "Both", StringComparison.OrdinalIgnoreCase))
                return true;
            return (_domain == DspLabDomain.Analog && string.Equals(tag, "Analog", StringComparison.OrdinalIgnoreCase))
                || (_domain == DspLabDomain.Digital && string.Equals(tag, "Digital", StringComparison.OrdinalIgnoreCase));
        }

        private void ApplyDomainTabVisibility(TabControl tabs)
        {
            if (tabs == null) return;
            int firstVisible = -1;
            bool selectedVisible = false;
            int selected = tabs.SelectedIndex;
            for (int i = 0; i < tabs.Items.Count; i++)
            {
                var item = tabs.Items[i] as TabItem;
                if (item == null) continue;
                bool visible = IsDomainVisible(Convert.ToString(item.Tag, CultureInfo.InvariantCulture));
                item.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (visible && firstVisible < 0) firstVisible = i;
                if (i == selected && visible) selectedVisible = true;
            }
            if (!selectedVisible && firstVisible >= 0) tabs.SelectedIndex = firstVisible;
        }

        private int FirstVisibleMainTab()
        {
            if (MainTabs == null) return -1;
            for (int i = 0; i < MainTabs.Items.Count; i++)
            {
                var item = MainTabs.Items[i] as TabItem;
                if (item != null && item.Visibility == Visibility.Visible) return i;
            }
            return -1;
        }

        private static string NormalizeDspSearchText(string value)
        {
            var normalized = new StringBuilder();
            bool pendingSpace = false;
            string text = value ?? "";
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsLetterOrDigit(c))
                {
                    if (pendingSpace && normalized.Length > 0) normalized.Append(' ');
                    normalized.Append(char.ToUpperInvariant(c));
                    pendingSpace = false;
                }
                else pendingSpace = true;
            }
            return normalized.ToString();
        }

        private static bool SearchTextMatches(string text, string query)
        {
            if (text == null || string.IsNullOrWhiteSpace(query)) return false;
            if (text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string normalizedQuery = NormalizeDspSearchText(query);
            return normalizedQuery.Length > 0
                && NormalizeDspSearchText(text).IndexOf(normalizedQuery, StringComparison.Ordinal) >= 0;
        }

        private static int FindVisibleTabIndex(TabControl tabs, string query)
        {
            if (tabs == null || string.IsNullOrWhiteSpace(query)) return -1;
            for (int i = 0; i < tabs.Items.Count; i++)
            {
                var item = tabs.Items[i] as TabItem;
                if (item == null || item.Visibility != Visibility.Visible) continue;
                string header = Convert.ToString(item.Header, CultureInfo.InvariantCulture);
                if (SearchTextMatches(header, query)) return i;
            }
            return -1;
        }

        private Button FindVisibleQuickAction(string query)
        {
            if (DspQuickStudioPanel == null || string.IsNullOrWhiteSpace(query)) return null;
            foreach (UIElement child in DspQuickStudioPanel.Children)
            {
                var button = child as Button;
                if (button == null || button.Visibility != Visibility.Visible || !button.IsEnabled) continue;
                string label = Convert.ToString(button.Content, CultureInfo.InvariantCulture);
                if (SearchTextMatches(label, query)) return button;
            }
            return null;
        }

        private string FindWorkspaceHeader(string query)
        {
            int rootIndex = FindVisibleTabIndex(MainTabs, query);
            if (rootIndex >= 0)
                return Convert.ToString(((TabItem)MainTabs.Items[rootIndex]).Header, CultureInfo.InvariantCulture);

            TabControl[] nested = { FpgaSubTabs, AudioSubTabs, IeeeSubTabs, DspAdvSubTabs };
            int[] parentIndex = { 5, 8, 9, 10 };
            for (int n = 0; n < nested.Length; n++)
            {
                var parent = MainTabs.Items[parentIndex[n]] as TabItem;
                if (parent == null || parent.Visibility != Visibility.Visible) continue;
                int index = FindVisibleTabIndex(nested[n], query);
                if (index >= 0)
                    return Convert.ToString(((TabItem)nested[n].Items[index]).Header, CultureInfo.InvariantCulture);
            }
            Button quickAction = FindVisibleQuickAction(query);
            return quickAction == null
                ? null : Convert.ToString(quickAction.Content, CultureInfo.InvariantCulture);
        }

        private void UpdateWorkspaceSearchHint()
        {
            if (DspSearchResultText == null) return;
            string query = DspModuleSearchBox == null ? "" : DspModuleSearchBox.Text.Trim();
            if (query.Length == 0)
            {
                int index = MainTabs == null ? -1 : MainTabs.SelectedIndex;
                string active = index >= 0 && index < MainTabs.Items.Count
                    ? Convert.ToString(((TabItem)MainTabs.Items[index]).Header, CultureInfo.InvariantCulture) : "";
                DspSearchResultText.Text = string.IsNullOrEmpty(active) ? "Search visible workspaces…" : "Now: " + active;
                return;
            }
            string match = FindWorkspaceHeader(query);
            DspSearchResultText.Text = match == null ? "No workspace match" : "Jump to: " + match;
        }

        private void OnDspModuleSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateWorkspaceSearchHint();
        }

        private void OnDspModuleSearchGo(object sender, RoutedEventArgs e)
        {
            if (DspModuleSearchBox != null)
                SelectLabTabByQuery(DspModuleSearchBox.Text);
            UpdateWorkspaceSearchHint();
        }

        private void OnDspModuleSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                OnDspModuleSearchGo(sender, e);
                e.Handled = true;
            }
        }

        private void OnDspWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key == Key.F)
            {
                if (DspModuleSearchBox != null)
                {
                    DspModuleSearchBox.Focus();
                    DspModuleSearchBox.SelectAll();
                }
                e.Handled = true;
            }
        }

        private void OnRequestAnalogLab(object sender, RoutedEventArgs e)
        {
            EventHandler handler = OpenAnalogLabRequested;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void OnRequestDigitalLab(object sender, RoutedEventArgs e)
        {
            EventHandler handler = OpenDigitalLabRequested;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private bool EnsureAnalogHardwareAccess(string operation)
        {
            if (_domain == DspLabDomain.Analog) return true;
            string message = operation + " uses the shared physical I/O path in DSP Analog Lab. Open Analog Lab to run this hardware action.";
            if (GlobalHintText != null) GlobalHintText.Text = message;
            if (AudSrcStatusText != null) AudSrcStatusText.Text = message;
            if (CtrlHilStatusText != null) CtrlHilStatusText.Text = message;
            return false;
        }

        public static DspLabDomain ResolveDomainForLegacyQuery(string query)
        {
            string q = (query ?? "").Trim();
            if (q.Length == 0) return DspLabDomain.Digital;

            if (q.StartsWith("1.", StringComparison.OrdinalIgnoreCase)
                || q.StartsWith("2.", StringComparison.OrdinalIgnoreCase)
                || q.StartsWith("3.", StringComparison.OrdinalIgnoreCase)
                || q.StartsWith("7.", StringComparison.OrdinalIgnoreCase)
                || q.StartsWith("9A", StringComparison.OrdinalIgnoreCase)
                || q.StartsWith("9B", StringComparison.OrdinalIgnoreCase)
                || q.StartsWith("9C", StringComparison.OrdinalIgnoreCase)
                || q.StartsWith("9D", StringComparison.OrdinalIgnoreCase)
                || q.StartsWith("10A", StringComparison.OrdinalIgnoreCase))
                return DspLabDomain.Analog;

            string normalized = NormalizeDspSearchText(q);
            string padded = " " + normalized + " ";
            string[] analogTerms = { "ANALOG", "CIRCUIT", "SPICE", "RC", "RL", "RLC",
                "OP AMP", "BREADBOARD", "MNA", "PHASOR", "MIXED SIGNAL", "MIXEDSIGNAL",
                "ALIASING", "ZOH", "ADC", "DAC", "IEEE 1241", "PASSIVE", "I V",
                "PWM", "HIL", "PID", "CONTROL", "CONTINUOUS", "RIAA", "THD", "IMD",
                "SPEAKER", "ACOUSTIC", "ROOM", "FARINA ESS", "OCTAVE", "LUFS", "MIC", "WAV", "AUDIO I O" };
            for (int i = 0; i < analogTerms.Length; i++)
            {
                string term = " " + NormalizeDspSearchText(analogTerms[i]) + " ";
                if (padded.IndexOf(term, StringComparison.Ordinal) >= 0)
                    return DspLabDomain.Analog;
            }

            return DspLabDomain.Digital;
        }

        private bool TryAcquireSharedSpeakerOutput()
        {
            lock (SharedSpeakerOutputGate)
            {
                if (_sharedSpeakerOutputOwner != null && !object.ReferenceEquals(_sharedSpeakerOutputOwner, this))
                    return false;
                _sharedSpeakerOutputOwner = this;
                return true;
            }
        }

        private void ReleaseSharedSpeakerOutput()
        {
            lock (SharedSpeakerOutputGate)
            {
                if (object.ReferenceEquals(_sharedSpeakerOutputOwner, this))
                    _sharedSpeakerOutputOwner = null;
            }
        }

        private static string DspDacLabLabel(DspLabWindow window)
        {
            if (window == null) return "another DSP Lab";
            return window._domain == DspLabDomain.Analog ? "DSP Analog Lab" : "DSP Digital Lab";
        }

        private bool TryAcquireSharedDspDacLease(int channel, object token, string purpose, out string refusal)
        {
            refusal = null;
            if (channel < 0 || channel > 1)
            {
                refusal = "Board DAC channel must be 1 or 2.";
                return false;
            }
            if (_dspLabClosing)
            {
                refusal = "This DSP Lab is closing; no new DAC output can start.";
                return false;
            }

            int bit = 1 << channel;
            lock (SharedDspDacLeaseGate)
            {
                SharedDspDacLease lease = SharedDspDacLeases[channel];
                if (lease != null && object.ReferenceEquals(lease.Window, this)
                    && object.ReferenceEquals(lease.Token, token))
                {
                    if (string.Equals(lease.Purpose, "STOP recovery", StringComparison.Ordinal))
                    {
                        refusal = "DAC" + (channel + 1) + " STOP is unconfirmed; retry STOP before sending another waveform.";
                        return false;
                    }
                    lease.Purpose = purpose;
                    return true;
                }

                if (lease != null && lease.Window._dspLabClosing
                    && (_sharedDspDacActiveMask & bit) == 0)
                {
                    SharedDspDacLeases[channel] = null;
                    lease = null;
                }

                if (lease != null)
                {
                    if (object.ReferenceEquals(lease.Window, this))
                        refusal = "DAC" + (channel + 1) + " is already assigned to " + lease.Purpose
                            + " in this lab. Stop that output path first.";
                    else if (lease.Window._dspLabClosing)
                        refusal = "DAC" + (channel + 1) + " has active/unknown output from a closing "
                            + DspDacLabLabel(lease.Window) + ". Press Stop to recover it before sending again.";
                    else
                        refusal = "DAC" + (channel + 1) + " is in use by " + lease.Purpose + " in "
                            + DspDacLabLabel(lease.Window) + ". Stop it there before using this shared output.";
                    return false;
                }

                if ((_sharedDspDacActiveMask & bit) != 0)
                {
                    refusal = "DAC" + (channel + 1) + " output state is unknown; send STOP before reusing it.";
                    return false;
                }

                SharedDspDacLeases[channel] = new SharedDspDacLease
                {
                    Window = this,
                    Token = token,
                    Purpose = purpose ?? "DSP DAC output"
                };
                return true;
            }
        }

        private void ReleaseSharedDspDacLeaseIfIdle(int channel, object token)
        {
            if (channel < 0 || channel > 1) return;
            int bit = 1 << channel;
            lock (SharedDspDacLeaseGate)
            {
                SharedDspDacLease lease = SharedDspDacLeases[channel];
                if (lease != null && object.ReferenceEquals(lease.Window, this)
                    && object.ReferenceEquals(lease.Token, token)
                    && (_sharedDspDacActiveMask & bit) == 0)
                    SharedDspDacLeases[channel] = null;
            }
        }

        private EnfDacEcho SendSharedDspDacWaveform(EnfDevice board, int channel, object token,
            ushort[] codes, int psc, int arr, double targetLoopHz)
        {
            if (board == null) throw new InvalidOperationException("Board session is not open.");
            if (channel < 0 || channel > 1) throw new ArgumentOutOfRangeException("channel");
            int bit = 1 << channel;
            lock (SharedDspDacCommandGate)
            {
                lock (SharedDspDacLeaseGate)
                {
                    SharedDspDacLease lease = SharedDspDacLeases[channel];
                    if (_dspLabClosing || lease == null
                        || !object.ReferenceEquals(lease.Window, this)
                        || !object.ReferenceEquals(lease.Token, token))
                        throw new InvalidOperationException("Shared Board DAC lease expired before upload; no waveform was sent.");
                    // From this point a transport exception or an incomplete
                    // firmware echo leaves the physical output state unknown.
                    _sharedDspDacActiveMask |= bit;
                }
                return board.SetDacWaveform(channel, codes, psc, arr, targetLoopHz);
            }
        }

        private bool StopSharedDspDacOutput(EnfDevice board, int channel, object token, out string result)
        {
            result = null;
            if (board == null)
            {
                result = "Board not connected; DAC state is unchanged/unknown.";
                return false;
            }
            if (channel < 0 || channel > 1)
            {
                result = "Board DAC channel must be 1 or 2.";
                return false;
            }

            int bit = 1 << channel;
            lock (SharedDspDacCommandGate)
            {
                lock (SharedDspDacLeaseGate)
                {
                    SharedDspDacLease lease = SharedDspDacLeases[channel];
                    if (lease != null && !object.ReferenceEquals(lease.Window, this)
                        && !lease.Window._dspLabClosing)
                    {
                        result = "DAC" + (channel + 1) + " belongs to " + DspDacLabLabel(lease.Window)
                            + " (" + lease.Purpose + "); stop it from that active lab.";
                        return false;
                    }
                    if (lease != null && object.ReferenceEquals(lease.Window, this)
                        && !object.ReferenceEquals(lease.Token, token) && !_dspLabClosing)
                    {
                        result = "DAC" + (channel + 1) + " belongs to " + lease.Purpose
                            + "; stop it through that workflow.";
                        return false;
                    }
                    if (_dspLabClosing && lease == null && (_sharedDspDacActiveMask & bit) == 0)
                        return true;

                    // A closed sibling's unknown output is recoverable here;
                    // a failed recovery stays leased to this Stop action.
                    SharedDspDacLeases[channel] = new SharedDspDacLease
                    {
                        Window = this,
                        Token = token,
                        Purpose = "STOP recovery"
                    };
                }

                try
                {
                    board.SetDacStop(channel);
                }
                catch (Exception ex)
                {
                    lock (SharedDspDacLeaseGate)
                    {
                        _sharedDspDacActiveMask |= bit;
                        SharedDspDacLeases[channel] = new SharedDspDacLease
                        {
                            Window = this,
                            Token = token,
                            Purpose = "STOP recovery"
                        };
                    }
                    result = "DAC" + (channel + 1) + " STOP failed; output state UNKNOWN: " + ex.Message;
                    return false;
                }

                lock (SharedDspDacLeaseGate)
                {
                    _sharedDspDacActiveMask &= ~bit;
                    SharedDspDacLeases[channel] = null;
                }
                result = "DAC" + (channel + 1) + " STOP ACK (pin voltage not measured).";
                return true;
            }
        }

        private int SharedDspDacStopMask(int requestedMask)
        {
            lock (SharedDspDacLeaseGate)
            {
                int recoveryMask = 0;
                for (int channel = 0; channel < SharedDspDacLeases.Length; channel++)
                {
                    int bit = 1 << channel;
                    SharedDspDacLease lease = SharedDspDacLeases[channel];
                    if ((_sharedDspDacActiveMask & bit) != 0 && lease != null
                        && !object.ReferenceEquals(lease.Window, this) && lease.Window._dspLabClosing)
                        recoveryMask |= bit;
                }
                return recoveryMask != 0 ? recoveryMask : requestedMask;
            }
        }

        private void StopAllSharedDspDacOutputsOnClose()
        {
            EnfDevice board = BoardSession.Device;
            if (board == null) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (SharedDspDacCommandGate)
                {
                    for (int channel = 0; channel < SharedDspDacLeases.Length; channel++)
                    {
                        int bit = 1 << channel;
                        lock (SharedDspDacLeaseGate)
                        {
                            SharedDspDacLease lease = SharedDspDacLeases[channel];
                            if (lease == null || !object.ReferenceEquals(lease.Window, this)) continue;
                            if ((_sharedDspDacActiveMask & bit) == 0)
                            {
                                SharedDspDacLeases[channel] = null;
                                continue;
                            }
                        }

                        try
                        {
                            board.SetDacStop(channel);
                            lock (SharedDspDacLeaseGate)
                            {
                                _sharedDspDacActiveMask &= ~bit;
                                SharedDspDacLeases[channel] = null;
                            }
                        }
                        catch
                        {
                            // Preserve a closed-owner lease so a later DSP
                            // window must explicitly recover the unknown DAC.
                        }
                    }
                }
            });
        }

        private void AcquireGatewayHardwareTap()
        {
            if (_hasGatewayHardwareTapLease) return;
            lock (GatewayHardwareTapGate)
            {
                if (_hasGatewayHardwareTapLease) return;
                if (_gatewayHardwareTapUsers == 0)
                {
                    _previousGatewayHardwareTapProvider = OnlineLabGatewayEngine.LiveHardwareTapProvider;
                    _previousGatewayHardwareTapSource = OnlineLabGatewayEngine.LiveHardwareTapSource;
                    _sharedGatewayHardwareTap = ScopeTapHub.Subscribe();
                }
                _gatewayHardwareTapUsers++;
                _hasGatewayHardwareTapLease = true;
                OnlineLabGatewayEngine.LiveHardwareTapProvider = SharedGatewayHardwareTapProvider;
            }
        }

        private void ReleaseGatewayHardwareTap()
        {
            if (!_hasGatewayHardwareTapLease) return;
            ScopeTapHub.Tap release = null;
            lock (GatewayHardwareTapGate)
            {
                if (!_hasGatewayHardwareTapLease) return;
                _hasGatewayHardwareTapLease = false;
                if (_gatewayHardwareTapUsers > 0) _gatewayHardwareTapUsers--;
                if (_gatewayHardwareTapUsers == 0)
                {
                    if (object.ReferenceEquals(OnlineLabGatewayEngine.LiveHardwareTapProvider, SharedGatewayHardwareTapProvider))
                    {
                        OnlineLabGatewayEngine.LiveHardwareTapProvider = _previousGatewayHardwareTapProvider;
                        if (_previousGatewayHardwareTapSource != null)
                            OnlineLabGatewayEngine.LiveHardwareTapSource = _previousGatewayHardwareTapSource;
                    }
                    release = _sharedGatewayHardwareTap;
                    _sharedGatewayHardwareTap = null;
                    _previousGatewayHardwareTapProvider = null;
                    _previousGatewayHardwareTapSource = null;
                }
            }
            if (release != null) release.Dispose();
        }

        private static double[] CaptureGatewayHardwareTap()
        {
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (hdr == null || !hdr.Running || hdr.Channels == 0
                || hdr.SampleRateHz <= 0.0 || ScopeTapHub.Channels.Length == 0)
                return null;

            double[] samples = null;
            if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
            {
                double[][] planarSlots;
                double planarFs;
                long planarEnd;
                string planarRefusal;
                if (ScopeTapHub.TrySnapshotPlanarMso(hdr, 1024,
                    out planarSlots, out planarFs, out planarEnd, out planarRefusal)
                    && planarSlots != null && planarSlots.Length > 0
                    && planarSlots[0] != null && planarSlots[0].Length >= 4
                    && object.ReferenceEquals(hdr, ScopeTapHub.Current))
                    samples = planarSlots[0];
            }
            else
            {
                double[] buffer = new double[1024];
                long end;
                int got = ScopeTapHub.Channels[0].SnapshotLatestForMeasurement(buffer, hdr, out end);
                if (got >= 4 && end > 0 && object.ReferenceEquals(hdr, ScopeTapHub.Current))
                {
                    samples = new double[got];
                    Array.Copy(buffer, samples, got);
                }
            }

            if (samples != null)
                OnlineLabGatewayEngine.LiveHardwareTapSource = string.Format(CultureInfo.InvariantCulture,
                    "ScopeTapHub CH1 ({0:F0} Hz)", hdr.SampleRateHz);
            return samples;
        }

        private void EnsureScopeTapSubscribed()
        {
            if (_scopeTap == null) _scopeTap = ScopeTapHub.Subscribe();
        }

        private void ReleaseScopeTapSubscriptionIfUnused()
        {
            if (HilLiveScopeCheck != null && HilLiveScopeCheck.IsChecked == true) return;
            if (_sweptSineBusy || _ctrlHilRunning) return;
            if (_scopeTap != null)
            {
                _scopeTap.Dispose();
                _scopeTap = null;
            }
        }

        private bool TrySnapshotDspScopeChannel(ScopeTapRunHeader hdr, int chIndex, int maxSamples, out double[] samples)
        {
            samples = null;
            if (hdr == null || hdr.RunId <= 0 || !(hdr.SampleRateHz > 0.0)
                || chIndex < 0 || chIndex >= ScopeTapHub.Channels.Length)
                return false;

            if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
            {
                double[][] planarSlots;
                double planarFs;
                long planarEnd;
                string planarRefusal;
                if (ScopeTapHub.TrySnapshotPlanarMso(hdr, maxSamples,
                    out planarSlots, out planarFs, out planarEnd, out planarRefusal)
                    && planarSlots != null && chIndex < planarSlots.Length
                    && planarSlots[chIndex] != null && planarSlots[chIndex].Length >= 4
                    && ReferenceEquals(hdr, ScopeTapHub.Current))
                {
                    samples = planarSlots[chIndex];
                    return true;
                }
                return false;
            }

            EnsureScopeTapSubscribed();
            var buf = new double[maxSamples];
            long end;
            int got = ScopeTapHub.Channels[chIndex].SnapshotLatestForMeasurement(buf, hdr, out end);
            if (got < 4 || end <= 0 || !ReferenceEquals(hdr, ScopeTapHub.Current))
                return false;
            samples = new double[got];
            Array.Copy(buf, samples, got);
            return true;
        }

        private bool TrySnapshotDspScopeDualChannels(ScopeTapRunHeader hdr, int chA, int chB, int maxSamples, out double[] a, out double[] b)
        {
            a = null;
            b = null;
            if (hdr == null || hdr.RunId <= 0 || !(hdr.SampleRateHz > 0.0) || hdr.Channels < 2
                || chA < 0 || chB < 0 || chA >= ScopeTapHub.Channels.Length || chB >= ScopeTapHub.Channels.Length)
                return false;

            if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
            {
                double[][] planarSlots;
                double planarFs;
                long planarEnd;
                string planarRefusal;
                if (ScopeTapHub.TrySnapshotPlanarMso(hdr, maxSamples,
                    out planarSlots, out planarFs, out planarEnd, out planarRefusal)
                    && planarSlots != null && chA < planarSlots.Length && chB < planarSlots.Length
                    && planarSlots[chA] != null && planarSlots[chB] != null
                    && ReferenceEquals(hdr, ScopeTapHub.Current))
                {
                    int n = Math.Min(planarSlots[chA].Length, planarSlots[chB].Length);
                    if (n < 4) return false;
                    if (planarSlots[chA].Length == n)
                        a = planarSlots[chA];
                    else
                    {
                        a = new double[n];
                        Array.Copy(planarSlots[chA], planarSlots[chA].Length - n, a, 0, n);
                    }
                    if (planarSlots[chB].Length == n)
                        b = planarSlots[chB];
                    else
                    {
                        b = new double[n];
                        Array.Copy(planarSlots[chB], planarSlots[chB].Length - n, b, 0, n);
                    }
                    return true;
                }
                return false;
            }

            EnsureScopeTapSubscribed();
            var bufA = new double[maxSamples];
            var bufB = new double[maxSamples];
            long endA, verA, epA, endB, verB, epB;
            object winA, winB;
            int nA = ScopeTapHub.Channels[chA].SnapshotLatestForMeasurement(bufA, hdr, out endA, out winA, out verA, out epA);
            int nB = ScopeTapHub.Channels[chB].SnapshotLatestForMeasurement(bufB, hdr, out endB, out winB, out verB, out epB);
            if (nA < 4 || nB < 4 || epA != epB || endA != endB || !Equals(winA, winB)
                || !ReferenceEquals(hdr, ScopeTapHub.Current)
                || !ScopeTapHub.Channels[chA].IsMsoSnapshotCurrent(verA)
                || !ScopeTapHub.Channels[chB].IsMsoSnapshotCurrent(verB))
                return false;
            int nMin = Math.Min(nA, nB);
            a = new double[nMin];
            b = new double[nMin];
            Array.Copy(bufA, nA - nMin, a, 0, nMin);
            Array.Copy(bufB, nB - nMin, b, 0, nMin);
            return true;
        }

        private void EnsureFilterDesigned()
        {
            if (_fltFirTaps == null && _fltSos == null && _fltCustomB == null)
            {
                EnsureTabChartsInitialized(3);
                RunFilterDesign();
                _tabInitialized[3] = true;
            }
        }

        private void AnnounceSim(string summary)
        {
            string stamp = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            if (SimStatusBadgeText != null)
                SimStatusBadgeText.Text = "Simulated @ " + stamp;
            if (GlobalHintText != null && !string.IsNullOrEmpty(summary))
                GlobalHintText.Text = "[" + stamp + "] " + summary;
        }

        private void OnWorkbenchPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var dep = e.OriginalSource as DependencyObject;
            TextBox tb = FindAncestor<TextBox>(dep);
            if (tb != null && tb.IsReadOnly)
            {
                ScrollViewer parentSv = FindAncestor<ScrollViewer>(tb);
                if (parentSv != null)
                {
                    bool atTop = tb.VerticalOffset <= 0.5 && e.Delta > 0;
                    bool atBottom = (tb.VerticalOffset + tb.ViewportHeight >= tb.ExtentHeight - 0.5) && e.Delta < 0;
                    bool noScroll = tb.ExtentHeight <= tb.ViewportHeight + 1.0;
                    if (noScroll || atTop || atBottom)
                    {
                        parentSv.ScrollToVerticalOffset(parentSv.VerticalOffset - e.Delta * 0.45);
                        e.Handled = true;
                    }
                }
            }
        }

        private static T FindAncestor<T>(DependencyObject cur) where T : DependencyObject
        {
            while (cur != null)
            {
                if (cur is T typed) return typed;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return null;
        }

        private void OnMainTabSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || MainTabs == null || e.Source != MainTabs) return;
            InitializeMainTabContents(MainTabs.SelectedIndex);
        }

        private void InitializeMainTabContents(int idx)
        {
            if (MainTabs == null || idx < 0 || idx >= _tabInitialized.Length) return;
            EnsureTabChartsInitialized(idx);

            if (!_tabInitialized[idx])
            {
                _tabInitialized[idx] = true;
                switch (idx)
                {
                    case 0: RunCircuitSimulation(); break;
                    case 1: RunActiveLab(); break;
                    case 2: RunControlLab(); break;
                    case 3: RunFilterDesign(); break;
                    case 4: EnsureFilterDesigned(); BuildVerifyStimulus(); break;
                    case 5: EnsureSubTabFpgaInitialized(FpgaSubTabs != null ? FpgaSubTabs.SelectedIndex : 0); break;
                    case 6: RunMixedSignalLab(); break;
                    case 7: EnsureFilterDesigned(); RunSandboxPipeline(); break;
                    case 8: EnsureSubTabAudioInitialized(AudioSubTabs != null ? AudioSubTabs.SelectedIndex : 0); break;
                    case 9: EnsureSubTabIeeeInitialized(IeeeSubTabs != null ? IeeeSubTabs.SelectedIndex : 0); break;
                    case 10: EnsureSubTabDspAdvInitialized(DspAdvSubTabs != null ? DspAdvSubTabs.SelectedIndex : 0); break;
                }
            }

            if (idx == 0 || idx == 1 || idx == 2) DrawCircuitSchematic();
            ApplyParamsCollapseToCurrentVisuals();
            UpdateWorkspaceSearchHint();
        }

        private void OnFpgaSubTabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || FpgaSubTabs == null || e.Source != FpgaSubTabs) return;
            EnsureSubTabFpgaInitialized(FpgaSubTabs.SelectedIndex);
            ApplyParamsCollapseToCurrentVisuals();
        }

        private void EnsureSubTabFpgaInitialized(int subIdx)
        {
            if (subIdx < 0 || subIdx >= _fpgaSubInitialized.Length) return;
            if (_fpgaSubInitialized[subIdx]) return;
            _fpgaSubInitialized[subIdx] = true;
            switch (subIdx)
            {
                case 0: RunXfftReference(); break;
                case 1: RunCicCompDesign(); break;
                case 2: RunDdsSimulation(); break;
                case 3: RunCordicSimulation(); break;
                case 4: RunDdcChainSimulation(); break;
            }
        }

        private void OnAudioSubTabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || AudioSubTabs == null || e.Source != AudioSubTabs) return;
            EnsureSubTabAudioInitialized(AudioSubTabs.SelectedIndex);
            ApplyParamsCollapseToCurrentVisuals();
        }

        private void EnsureSubTabAudioInitialized(int subIdx)
        {
            if (subIdx < 0 || subIdx >= _audSubInitialized.Length) return;
            if (_audSubInitialized[subIdx]) return;
            _audSubInitialized[subIdx] = true;
            switch (subIdx)
            {
                case 0: RunAudioSpectrumLab(); break;
                case 1: RunAudioAnalogLab(); break;
                case 2: RunAudioRoomLab(); break;
                case 3: RunAudioSpeakerLab(); break;
                case 4: RunAudioDigitalLab(); break;
                case 5: RunDigitalMixerLab(); break;
                case 6: RunAncLab(); break;
            }
        }

        private void OnIeeeSubTabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || IeeeSubTabs == null || e.Source != IeeeSubTabs) return;
            EnsureSubTabIeeeInitialized(IeeeSubTabs.SelectedIndex);
            ApplyParamsCollapseToCurrentVisuals();
        }

        private void EnsureSubTabIeeeInitialized(int subIdx)
        {
            if (subIdx < 0 || subIdx >= _ieeeSubInitialized.Length) return;
            if (_ieeeSubInitialized[subIdx]) return;
            _ieeeSubInitialized[subIdx] = true;
            switch (subIdx)
            {
                case 0: RunIeee1241Lab(); break;
                case 1: RunIeee754Lab(); break;
                case 2: RunIeeeSpectralLab(); break;
                case 3: RunIeeeTfLab(); break;
                case 4: RunIeee181Lab(); break;
            }
        }

        // ---- Collapsible top, left parameter and right companion docks ----
        private void OnToggleTopDock(object sender, RoutedEventArgs e)
        {
            ToggleButton source = sender as ToggleButton;
            SetTopDockVisible(source == null ? !_topDockExpanded : source.IsChecked == true);
        }

        private void OnExpandTopDock(object sender, RoutedEventArgs e)
        {
            SetTopDockVisible(true);
        }

        private void SetTopDockVisible(bool visible)
        {
            _topDockExpanded = visible;
            if (DspTopDock != null)
                DspTopDock.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (TopDockRestoreHandle != null)
                TopDockRestoreHandle.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            if (ToggleTopDockBtn != null)
            {
                ToggleTopDockBtn.IsChecked = visible;
                ToggleTopDockBtn.Content = visible ? "Hide top ▲" : "Show top ▼";
            }
        }

        private void OnToggleParamsDock(object sender, RoutedEventArgs e)
        {
            ToggleButton source = sender as ToggleButton;
            SetParamsDockVisible(source == null ? !_paramsDockExpanded : source.IsChecked == true);
        }

        private void SetParamsDockVisible(bool expanded)
        {
            _paramsDockExpanded = expanded;
            if (ToggleParamsDockBtn != null)
            {
                ToggleParamsDockBtn.IsChecked = expanded;
                ToggleParamsDockBtn.Content = expanded ? "◀ Parameters" : "Parameters ▶";
            }
            if (GripToggleParamsDockBtn != null)
            {
                GripToggleParamsDockBtn.IsChecked = expanded;
                GripToggleParamsDockBtn.Content = expanded ? "Hide parameters ◀" : "Show parameters ▶";
            }
            ApplyParamsCollapseToCurrentVisuals();
        }

        private void ApplyParamsCollapseToCurrentVisuals()
        {
            if (MainTabs == null) return;
            ApplyCollapseRecursive(MainTabs, _paramsDockExpanded);
        }

        private static void ApplyCollapseRecursive(DependencyObject root, bool expanded)
        {
            if (root == null) return;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is Grid g && g.ColumnDefinitions.Count >= 2)
                {
                    ScrollViewer leftSv = null;
                    foreach (UIElement el in g.Children)
                    {
                        if (el is ScrollViewer sv && Grid.GetColumn(sv) == 0)
                        {
                            leftSv = sv;
                            break;
                        }
                    }
                    if (leftSv != null)
                    {
                        ColumnDefinition col0 = g.ColumnDefinitions[0];
                        if (!(col0.Tag is GridLength))
                            col0.Tag = col0.Width;
                        if (expanded)
                        {
                            col0.Width = (GridLength)col0.Tag;
                            leftSv.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            col0.Width = new GridLength(0.0);
                            leftSv.Visibility = Visibility.Collapsed;
                        }
                    }
                }
                ApplyCollapseRecursive(child, expanded);
            }
        }

        private void OnToggleSchematicDock(object sender, RoutedEventArgs e)
        {
            ToggleButton source = sender as ToggleButton;
            SetSchematicDockVisible(source == null ? !_schematicDockExpanded : source.IsChecked == true);
        }

        private void OnCloseSchematicDock(object sender, RoutedEventArgs e)
        {
            SetSchematicDockVisible(false);
        }

        private void SetSchematicDockVisible(bool visible, bool redraw = true)
        {
            _schematicDockExpanded = visible;
            if (RightSchematicDock != null)
                RightSchematicDock.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (SchematicDockSplitter != null)
                SchematicDockSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (SchematicDockCol != null)
                SchematicDockCol.Width = visible ? new GridLength(305.0) : new GridLength(0.0);

            string showText = _domain == DspLabDomain.Analog ? "Show schematic ▶" : "Show digital guide ▶";
            string hideText = _domain == DspLabDomain.Analog ? "Hide schematic ◀" : "Hide digital guide ◀";
            if (ToggleSchematicDockBtn != null)
            {
                ToggleSchematicDockBtn.IsChecked = visible;
                ToggleSchematicDockBtn.Content = visible ? hideText : showText;
                ToggleSchematicDockBtn.ToolTip = visible
                    ? "Collapse the right workspace dock" : "Expand the right workspace dock";
            }
            if (GripToggleSchematicDockBtn != null)
            {
                GripToggleSchematicDockBtn.IsChecked = visible;
                GripToggleSchematicDockBtn.Content = visible ? hideText : showText;
                GripToggleSchematicDockBtn.ToolTip = visible
                    ? "Collapse the right workspace dock" : "Expand the right workspace dock";
            }
            if (visible && redraw && _domain == DspLabDomain.Analog)
                DrawCircuitSchematic();
        }

        private void EnsureTabChartsInitialized(int idx)
        {
            if (idx < 0 || idx >= _tabChartsInitialized.Length) return;
            if (_tabChartsInitialized[idx]) return;
            _tabChartsInitialized[idx] = true;
            switch (idx)
            {
                case 0:
                    SetupChart(CircuitTimeChart, "Time (s)", "Voltage (V)", AxisTickStyle.Time, AxisTickStyle.Si);
                    SetupChart(CircuitBodeChart, "Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                    if (CircuitTimeChart != null)
                        CircuitTimeChart.CursorMoved += delegate { UpdateCursorReadout(CircuitTimeChart, CircuitCursorReadout, true); };
                    break;
                case 1:
                    SetupChart(ActTopChart, "Time (s)", "Voltage (V)", AxisTickStyle.Time, AxisTickStyle.Si);
                    SetupChart(ActBottomChart, "Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                    if (ActTopChart != null)
                        ActTopChart.CursorMoved += delegate { UpdateCursorReadout(ActTopChart, ActCursorReadout, ActModeCombo.SelectedIndex == 0 || ActModeCombo.SelectedIndex == 2); };
                    break;
                case 2:
                    SetupChart(CtrlStepChart, "Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                    SetupChart(CtrlBodeChart, "Frequency (rad/s)", "Magnitude (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                    SetupChart(CtrlNyquistChart, "Re(L(jw))", "Im(L(jw))", AxisTickStyle.Plain, AxisTickStyle.Plain);
                    SetupChart(CtrlRootLocusChart, "Real (sigma)", "Imag (j*omega)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                    if (CtrlStepChart != null)
                        CtrlStepChart.CursorMoved += delegate { UpdateCursorReadout(CtrlStepChart, CtrlStepCursorReadout, true); };
                    break;
                case 3:
                    SetupChart(FilterMagChart, "Frequency (Hz)", "|H(f)| (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                    SetupChart(FilterAuxChart, "Sample (n)", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                    if (FilterMagChart != null)
                        FilterMagChart.CursorMoved += delegate { UpdateCursorReadout(FilterMagChart, FltCursorReadout, false); };
                    break;
                case 4:
                    SetupChart(VfyTimeChart, "Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                    SetupChart(VfySpecChart, "Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                    if (VfyTimeChart != null)
                        VfyTimeChart.CursorMoved += delegate { UpdateCursorReadout(VfyTimeChart, VfyCursorReadout, true); };
                    break;
                case 5:
                    SetupChart(XfftMainChart, "Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                    SetupChart(XfftPhaseChart, "Frequency (Hz)", "Phase (deg) / Error (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                    SetupChart(CicMagChart, "Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                    SetupChart(CicStemChart, "Tap (n)", "Coefficient h[n]", AxisTickStyle.Plain, AxisTickStyle.Plain);
                    SetupChart(DdsSpecChart, "Frequency (Hz)", "Power (dBc)", AxisTickStyle.Si, AxisTickStyle.Plain);
                    SetupChart(DdsTimeChart, "Sample (n)", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                    SetupChart(CordicConvChart, "Iteration (K)", "Error", AxisTickStyle.Plain, AxisTickStyle.Plain);
                    SetupChart(DdcSpecChart, "Frequency (Hz)", "Power (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
                    SetupChart(DdcTimeChart, "Time (s)", "Baseband I/Q", AxisTickStyle.Time, AxisTickStyle.Plain);
                    break;
                case 6:
                    SetupChart(MixTimeChart, "Time (s)", "Voltage (V)", AxisTickStyle.Time, AxisTickStyle.Si);
                    SetupChart(MixSpecChart, "Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
                    if (MixTimeChart != null)
                        MixTimeChart.CursorMoved += delegate { UpdateCursorReadout(MixTimeChart, MixCursorReadout, true); };
                    break;
                case 7:
                    SetupChart(SbxTimeChart, "Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                    SetupChart(SbxSpecChart, "Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
                    if (SbxTimeChart != null)
                        SbxTimeChart.CursorMoved += delegate { UpdateCursorReadout(SbxTimeChart, SbxCursorReadout, true); };
                    break;
                case 8:
                    InitializeAudioLabCharts();
                    break;
                case 9:
                    InitializeIeeeLabCharts();
                    break;
                case 10:
                    if (DspModCtrlTopHost != null) DspModCtrlTopHost.HostContent = ModCtrlTopChart;
                    InitializeDspAdvLabCharts();
                    break;
            }
        }

        private static void SetupChart(NativeLinePlot chart, string xTitle, string yTitle, AxisTickStyle xTick, AxisTickStyle yTick)
        {
            chart.SetAxisStyle(xTitle, yTitle, xTick, yTick);
            chart.AutoStickyZoom = true;
            chart.EnableMouseDragPan = true;
            chart.IsOverviewVisible = false;
        }

        // ==================================================================
        // TOP BAR: BRIDGE, OSCILLOSCOPE & ONE-CLICK HTML REPORT
        // ==================================================================
        private void OnBridgeStimulusPublished(object sender, DspLabStimulusPayload payload)
        {
            if (payload == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _bridgePayload = payload;
                UpdateBridgeStatus();
                ApplyBridgePayloadToVerifyAndXfft(payload);
            }));
        }

        private void UpdateBridgeStatus()
        {
            if (_bridgePayload == null)
            {
                BridgeStatusText.Text = "Signal Lab bridge: no external waveform yet";
                return;
            }
            BridgeStatusText.Text = "Signal Lab: " + _bridgePayload.Label + " @ "
                + _bridgePayload.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";
        }

        private void OnPullFromSignalLab(object sender, RoutedEventArgs e)
        {
            DspLabStimulusPayload payload = DspLabBridge.LatestStimulus ?? _bridgePayload;
            if (payload == null || payload.Primary == null || payload.Primary.Length == 0)
            {
                GlobalHintText.Text = "No waveform has been sent from Signal Lab yet — click 'Send Signal to DSP Lab' in Signal Lab first.";
                return;
            }
            _bridgePayload = payload;
            UpdateBridgeStatus();
            ApplyBridgePayloadToVerifyAndXfft(payload);
        }

        private void ApplyBridgePayloadToVerifyAndXfft(DspLabStimulusPayload payload)
        {
            EnsureTabChartsInitialized(4);
            EnsureTabChartsInitialized(5);
            _vfyInput = (double[])payload.Primary.Clone();
            _vfyFs = payload.SampleRateHz;
            if (VfyNBox != null) VfyNBox.Text = _vfyInput.Length.ToString(CultureInfo.InvariantCulture);
            if (VfyFsBox != null) VfyFsBox.Text = _vfyFs.ToString("0.###", CultureInfo.InvariantCulture);
            if (VfyStimSourceCombo != null) VfyStimSourceCombo.SelectedIndex = 5;
            MarkVerifyTargetStaleIfPresent("Bridge stimulus replaced verify input.");

            _xfftInRe = (double[])payload.Primary.Clone();
            _xfftInIm = payload.Secondary != null && payload.Secondary.Length == payload.Primary.Length
                ? (double[])payload.Secondary.Clone()
                : new double[payload.Primary.Length];
            _xfftFs = payload.SampleRateHz;
            if (XfftFsBox != null) XfftFsBox.Text = _xfftFs.ToString("0.###", CultureInfo.InvariantCulture);
            if (XfftSourceCombo != null) XfftSourceCombo.SelectedIndex = 2;

            RunXfftReference();
            GlobalHintText.Text = "Loaded Signal Lab waveform ('" + payload.Label + "', layout=" + payload.ChannelLayout + ", units=" + payload.Units + ", "
                + payload.Primary.Length.ToString("N0", CultureInfo.InvariantCulture) + " samples @ "
                + payload.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz) into Filter Verification & XFFT tabs.";
        }

        private void OnOpenOscilloscope(object sender, RoutedEventArgs e)
        {
            DspLabBridge.RequestOpenInstrument(WorkbenchInstruments.Oscilloscope);
        }

        private void OnExportLabReport(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Export Unified DSP Lab Engineering Report (HTML)",
                DefaultExt = ".html",
                FileName = "dsp_lab_report_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".html",
                Filter = "HTML Report (*.html)|*.html|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string compFitText = _lastComponentFit != null
                    ? string.Format(CultureInfo.InvariantCulture,
                        "Component Fit: R={0:G5} Ohm ({1:+0.00;-0.00;0.00}%), L={2:G5} H ({3:+0.00;-0.00;0.00}%), C={4:G5} F ({5:+0.00;-0.00;0.00}%), RMSE={6:F2} mV",
                        _lastComponentFit.EstimatedROhms, _lastComponentFit.RDeltaPct,
                        _lastComponentFit.EstimatedLHenries, _lastComponentFit.LDeltaPct,
                        _lastComponentFit.EstimatedCFarads, _lastComponentFit.CDeltaPct,
                        _lastComponentFit.FitRmseVolts * 1000.0)
                    : "";
                string hwText = _fltHwMetrics != null ? _fltHwMetrics.Recommendation : "";
                string schText = _xfftLastScaleSch != null ? _xfftLastScaleSch.Summary : (XfftAdvancedBox != null ? XfftAdvancedBox.Text : "");
                string html = DspLabAdvancedEngine.BuildHtmlLabReport(
                    CircuitMetricsBox != null ? CircuitMetricsBox.Text : "",
                    compFitText,
                    FilterSummaryBox != null ? FilterSummaryBox.Text : "",
                    hwText,
                    VfyReportBox != null ? VfyReportBox.Text : "",
                    XfftReportBox != null ? XfftReportBox.Text : "",
                    schText,
                    SbxMetricsBox != null ? SbxMetricsBox.Text : "");
                var extSb = new StringBuilder();
                AppendCompleteLabHtmlSections(extSb);
                html = html.Replace("</body></html>", extSb.ToString() + "</body></html>");
                File.WriteAllText(dlg.FileName, html, new UTF8Encoding(false));
                GlobalHintText.Text = "Exported DSP Lab Engineering Report -> " + dlg.FileName;
            }
            catch (Exception ex)
            {
                GlobalHintText.Text = "Report export failed: " + ex.Message;
            }
        }

        private void OnHardwarePollTick(object sender, EventArgs e)
        {
            EnfDevice dev = BoardSession.Device;
            var app = Application.Current as App;
            string portLabel = app != null && app.Config != null && app.Config.EnfBoard != null && !string.IsNullOrEmpty(app.Config.EnfBoard.Port)
                ? app.Config.EnfBoard.Port
                : "USB";
            string boardDesc = dev != null ? ("Connected (" + portLabel + ")") : "Offline";
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            bool scopeLive = hdr != null && hdr.RunId > 0 && hdr.SampleRateHz > 0.0;
            string scopeDesc = scopeLive
                ? ("LIVE · " + hdr.Mode + " · " + FormatSiHz(hdr.SampleRateHz) + " · " + hdr.Channels + "ch")
                : "Idle (start Oscilloscope Run for live HIL)";
            HwStatusText.Text = "Board: " + boardDesc + "  |  Scope Tap: " + scopeDesc;

            if (HilLiveScopeCheck != null && HilLiveScopeCheck.IsChecked == true)
            {
                PollLiveScopeIntoCircuitLab(hdr);
            }
        }

        // ==================================================================
        // TAB 1: ANALOG CIRCUITS (RC / RL / RLC — SIM + 1/2-CH HIL + FIT)
        // ==================================================================
        private void OnCircuitParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded) RunCircuitSimulation();
        }

        private void OnCircuitAutoFreq(object sender, RoutedEventArgs e)
        {
            CircuitSpec spec;
            if (!TryReadCircuitSpec(out spec)) return;
            if (CircuitFreqBox != null)
                CircuitFreqBox.Text = spec.RecommendedSquareHz.ToString("0.###", CultureInfo.InvariantCulture);
            RunCircuitSimulation();
        }

        private void OnRunCircuitSim(object sender, RoutedEventArgs e)
        {
            _userRanCircuitTab1 = true;
            RunCircuitSimulation();
            AnnounceSim("Tab 1 Passive Circuit simulated (" + (_lastCircuitSpec != null ? _lastCircuitSpec.Topology.ToString() : "OK") + ")");
        }

        private bool TryReadCircuitSpec(out CircuitSpec spec)
        {
            spec = null;
            double r, l, c;
            if (!TryParseSi(CircuitRBox != null ? CircuitRBox.Text : "1k", out r) || !(r > 0.0))
            {
                GlobalHintText.Text = "Circuit error: R must be positive (e.g. 1k, 470, 10k).";
                return false;
            }
            if (!TryParseSi(CircuitLBox != null ? CircuitLBox.Text : "10m", out l) || !(l > 0.0))
            {
                GlobalHintText.Text = "Circuit error: L must be positive (e.g. 10m, 470u, 1.5m).";
                return false;
            }
            if (!TryParseSi(CircuitCBox != null ? CircuitCBox.Text : "100n", out c) || !(c > 0.0))
            {
                GlobalHintText.Text = "Circuit error: C must be positive (e.g. 100n, 1u, 470p).";
                return false;
            }
            var topo = (CircuitTopology)Math.Max(0, CircuitTopoCombo != null ? CircuitTopoCombo.SelectedIndex : 0);
            var node = (CircuitOutputNode)Math.Max(0, CircuitNodeCombo != null ? CircuitNodeCombo.SelectedIndex : 0);
            try
            {
                spec = CircuitLabEngine.Describe(topo, node, r, l, c);
                return true;
            }
            catch (Exception ex)
            {
                GlobalHintText.Text = "Circuit error: " + ex.Message;
                return false;
            }
        }

        private void RunCircuitSimulation()
        {
            CircuitSpec spec;
            if (!TryReadCircuitSpec(out spec)) return;
            _lastCircuitSpec = spec;

            double amp = 2.5, offset = 0.4, sqFreq = spec.RecommendedSquareHz, fs = spec.RecommendedSampleRateHz;
            if (!double.TryParse(CircuitAmpBox != null ? CircuitAmpBox.Text.Trim() : "2.5", NumberStyles.Float, CultureInfo.InvariantCulture, out amp) || !(amp > 0.0))
                amp = 2.5;
            if (!double.TryParse(CircuitOffsetBox != null ? CircuitOffsetBox.Text.Trim() : "0.4", NumberStyles.Float, CultureInfo.InvariantCulture, out offset))
                offset = 0.0;
            _hilLastAmpVolts = amp;

            string fText = CircuitFreqBox != null ? CircuitFreqBox.Text.Trim() : "auto";
            if (!string.Equals(fText, "auto", StringComparison.OrdinalIgnoreCase))
            {
                double parsedF;
                if (TryParseSi(fText, out parsedF) && parsedF > 0.0) sqFreq = parsedF;
            }
            string fsText = CircuitFsBox != null ? CircuitFsBox.Text.Trim() : "auto";
            if (!string.Equals(fsText, "auto", StringComparison.OrdinalIgnoreCase))
            {
                double parsedFs;
                if (TryParseSi(fsText, out parsedFs) && parsedFs >= 100.0) fs = parsedFs;
            }

            var stimMode = (CircuitStimulusMode)Math.Max(0, CircuitStimCombo != null ? CircuitStimCombo.SelectedIndex : 0);
            double spanSec = stimMode == CircuitStimulusMode.SquareChargeDischarge
                ? (2.0 / Math.Max(sqFreq, 1e-3))
                : Math.Max(spec.TauSeconds * 10.0, 10.0 / Math.Max(spec.CutoffOrResonanceHz, 1.0));
            int nSamples = (int)Math.Round(spanSec * fs);
            if (nSamples < 256) nSamples = 256;
            if (nSamples > 8192) nSamples = 8192;
            fs = nSamples / Math.Max(spanSec, 1e-6);

            double[] u = CircuitLabEngine.BuildStimulus(stimMode, fs, nSamples, amp, offset, sqFreq, spec);
            _lastCircuitSim = CircuitLabEngine.Simulate(spec.Topology, spec.OutputNode, spec.ROhms, spec.LHenries, spec.CFarads, u, fs);

            double fBodeMin = Math.Max(0.1, spec.CutoffOrResonanceHz / 50.0);
            double fBodeMax = Math.Min(1e8, Math.Max(100.0, spec.CutoffOrResonanceHz * 50.0));
            _lastCircuitBode = CircuitLabEngine.ComputeBode(spec.Topology, spec.OutputNode, spec.ROhms, spec.LHenries, spec.CFarads, fBodeMin, fBodeMax, 256);

            RenderCircuitCharts();
            RenderCircuitMetrics();
        }

        private void RenderCircuitCharts()
        {
            if (_lastCircuitSim == null) return;
            CircuitTimeChart.ClearAll();
            bool liveActive = _lastMeasuredCmp != null && _lastMeasuredCmp.Valid && HilLiveScopeCheck != null && HilLiveScopeCheck.IsChecked == true;
            if (liveActive)
            {
                bool twoCh = HilModeCombo != null && HilModeCombo.SelectedIndex == 1 && _hilLastVinSlice != null;
                if (twoCh && _hilLastVinSlice.Length >= _lastMeasuredCmp.AlignedTimeSeconds.Length)
                {
                    int len = _lastMeasuredCmp.AlignedTimeSeconds.Length;
                    int offset = _hilLastVinSlice.Length - len;
                    var vinAligned = new double[len];
                    Array.Copy(_hilLastVinSlice, offset, vinAligned, 0, len);
                    CircuitTimeChart.SetParametricData(0, _lastMeasuredCmp.AlignedTimeSeconds, vinAligned);
                    CircuitTimeChart.SetLineVisible(0, true);
                }
                else
                {
                    CircuitTimeChart.SetLineVisible(0, false);
                }
                CircuitTimeChart.SetParametricData(1, _lastMeasuredCmp.AlignedTimeSeconds, _lastMeasuredCmp.TheoryVolts);
                CircuitTimeChart.SetParametricData(2, _lastMeasuredCmp.AlignedTimeSeconds, _lastMeasuredCmp.MeasuredVolts);
                CircuitTimeChart.SetParametricData(3, _lastMeasuredCmp.AlignedTimeSeconds, _lastMeasuredCmp.ErrorVolts);
            }
            else
            {
                CircuitTimeChart.SetParametricData(0, _lastCircuitSim.TimeSeconds, _lastCircuitSim.InputVolts);
                CircuitTimeChart.SetParametricData(1, _lastCircuitSim.TimeSeconds, _lastCircuitSim.OutputVolts);
                CircuitTimeChart.SetLineVisible(0, true);
            }
            if (_circuitTimeGhostX != null && _circuitTimeGhostY != null)
                CircuitTimeChart.SetParametricData(4, _circuitTimeGhostX, _circuitTimeGhostY);
            CircuitTimeChart.ZoomExtents();

            DrawCircuitSchematic();
            RenderCircuitBode();
        }

        private void OnCircuitBodeModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded) RenderCircuitBode();
        }

        private void RenderCircuitBode()
        {
            if (_lastCircuitBode == null || _lastCircuitSpec == null) return;
            int mode = CircuitBodeModeCombo != null ? CircuitBodeModeCombo.SelectedIndex : 0;
            CircuitBodeChart.ClearAll();

            if (mode == 2 || mode == 3)
            {
                double fMin = Math.Max(0.1, _lastCircuitSpec.CutoffOrResonanceHz / 50.0);
                double fMax = Math.Min(1e8, Math.Max(100.0, _lastCircuitSpec.CutoffOrResonanceHz * 50.0));
                NetworkPolarResult pol = AnalogActiveLabEngine.ComputeNyquistNichols(_lastCircuitSpec, fMin, fMax, 240);
                CircuitBodeChart.SetHorizontalGuides(new double[0], new string[0], new bool[0]);
                if (mode == 2)
                {
                    CircuitBodeChart.SetAxisStyle("Re(H(jw))", "Im(H(jw))", AxisTickStyle.Plain, AxisTickStyle.Plain);
                    CircuitBodeChart.SetParametricData(4, pol.UnitCircleRe, pol.UnitCircleIm);
                    CircuitBodeChart.SetParametricData(0, pol.NyquistRe, pol.NyquistIm);
                    CircuitBodeLegendText.Text = "■ Nyquist Trajectory H(jw)  --- Unit Circle";
                }
                else
                {
                    CircuitBodeChart.SetAxisStyle("Open/Net Phase (deg)", "Magnitude (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                    CircuitBodeChart.SetParametricData(0, pol.PhaseDeg, pol.MagDb);
                    CircuitBodeLegendText.Text = "■ Nichols Chart (|H| dB vs Phase deg)";
                }
                CircuitBodeChart.ZoomExtents();
                return;
            }

            if (mode == 4 || mode == 5)
            {
                double fMin = Math.Max(1.0, _lastCircuitSpec.CutoffOrResonanceHz / 50.0);
                double fMax = Math.Min(1e8, Math.Max(200.0, _lastCircuitSpec.CutoffOrResonanceHz * 50.0));
                bool hasMeas = _hilLastVinSlice != null && _hilLastVoutSlice != null && _hilLastSampleRateHz > 0.0
                    && HilLiveScopeCheck != null && HilLiveScopeCheck.IsChecked == true;
                ImpedanceAnalyzerResult imp = AnalogActiveLabEngine.ComputeComplexImpedance(
                    _lastCircuitSpec, fMin, fMax, 240,
                    hasMeas ? _hilLastVinSlice : null,
                    hasMeas ? _hilLastVoutSlice : null,
                    hasMeas ? _hilLastSampleRateHz : 0.0);

                CircuitBodeChart.SetHorizontalGuides(new double[0], new string[0], new bool[0]);
                bool showImpPhase = mode == 5;
                CircuitBodeChart.SetAxisStyle("Frequency (Hz)", showImpPhase ? "Impedance Phase θ_Z (deg)" : "Impedance |Z(f)| (Ω)",
                    AxisTickStyle.LogDecade, showImpPhase ? AxisTickStyle.Plain : AxisTickStyle.Si);

                var impLogX = new double[imp.FreqHz.Length];
                for (int i = 0; i < impLogX.Length; i++) impLogX[i] = Math.Log10(imp.FreqHz[i]);
                CircuitBodeChart.SetParametricData(0, impLogX, showImpPhase ? imp.PhaseDeg : imp.MagOhms);

                if (imp.MeasuredFreqHz.Length >= 2)
                {
                    var mLog = new double[imp.MeasuredFreqHz.Length];
                    for (int i = 0; i < mLog.Length; i++) mLog[i] = Math.Log10(imp.MeasuredFreqHz[i]);
                    CircuitBodeChart.SetParametricData(2, mLog, showImpPhase ? imp.MeasuredPhaseDeg : imp.MeasuredMagOhms);
                }
                CircuitBodeLegendText.Text = imp.Summary;
                CircuitBodeChart.ZoomExtents();
                return;
            }

            bool showPhase = mode == 1;
            CircuitBodeChart.SetAxisStyle("Frequency (Hz)", showPhase ? "Phase (deg)" : "Magnitude |H(f)| (dB)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            int n = _lastCircuitBode.FrequenciesHz.Length;
            var logX = new double[n];
            for (int i = 0; i < n; i++) logX[i] = Math.Log10(_lastCircuitBode.FrequenciesHz[i]);
            CircuitBodeChart.SetParametricData(0, logX, showPhase ? _lastCircuitBode.PhaseDeg : _lastCircuitBode.MagnitudeDb);
            if (_circuitBodeGhostX != null && _circuitBodeGhostY != null)
                CircuitBodeChart.SetParametricData(4, _circuitBodeGhostX, _circuitBodeGhostY);

            if (_lastMeasuredBode != null && _lastMeasuredBode.FrequenciesHz.Length >= 2
                && (HilLiveScopeCheck != null && HilLiveScopeCheck.IsChecked == true || (_sweptSinePoints != null && _sweptSinePoints.Count >= 2)))
            {
                int mn = _lastMeasuredBode.FrequenciesHz.Length;
                var mLogX = new double[mn];
                for (int i = 0; i < mn; i++) mLogX[i] = Math.Log10(_lastMeasuredBode.FrequenciesHz[i]);
                CircuitBodeChart.SetParametricData(2, mLogX, showPhase ? _lastMeasuredBode.PhaseDeg : _lastMeasuredBode.MagnitudeDb);
                CircuitBodeLegendText.Text = "■ Theory  ■ Hardware Measured (avg " + _lastMeasuredBode.FramesAveraged + ")";
            }
            else
            {
                CircuitBodeLegendText.Text = "■ Theory Bode  --- Ghost";
            }

            if (!showPhase)
                CircuitBodeChart.SetHorizontalGuides(new[] { -3.01 }, new[] { "-3 dB" }, new[] { true });
            else
                CircuitBodeChart.SetHorizontalGuides(new double[0], new string[0], new bool[0]);
            CircuitBodeChart.ZoomExtents();
        }

        private void RenderCircuitMetrics()
        {
            if (_lastCircuitSpec == null || _lastCircuitSim == null) return;
            CircuitSpec s = _lastCircuitSpec;
            SystemMetrics m = _lastCircuitSim.StepMetrics;
            var sb = new StringBuilder();
            sb.AppendLine("Topology : " + s.Topology + " (" + s.DampingRegime + ")");
            sb.AppendLine("Tau (theory) : " + FormatSiSec(s.TauSeconds) + "  |  fc/f0 : " + FormatSiHz(s.CutoffOrResonanceHz));
            if (s.Topology == CircuitTopology.RlcSeries || s.Topology == CircuitTopology.RlcParallel)
            {
                sb.AppendLine("Zeta : " + s.Zeta.ToString("F4", CultureInfo.InvariantCulture)
                    + "  |  Q : " + (double.IsInfinity(s.QualityFactor) ? "inf" : s.QualityFactor.ToString("F3", CultureInfo.InvariantCulture))
                    + "  |  BW : " + FormatSiHz(s.BandwidthHz));
            }
            sb.AppendLine("Sim Rise (10-90%) : " + (double.IsNaN(m.RiseTime10To90Seconds) ? "-" : FormatSiSec(m.RiseTime10To90Seconds))
                + "  |  Overshoot : " + m.OvershootPct.ToString("F2", CultureInfo.InvariantCulture) + "%");
            sb.AppendLine("Sim Settle (2%)   : " + FormatSiSec(m.SettlingTime2PctSeconds)
                + "  |  Rec Sq Freq : " + FormatSiHz(s.RecommendedSquareHz));

            if (_lastMeasuredCmp != null && _lastMeasuredCmp.Valid)
            {
                sb.AppendLine("--- REAL-TIME SCOPE vs THEORY ---");
                sb.AppendLine("Meas Tau (63.2%)  : " + (double.IsNaN(_lastMeasuredCmp.MeasuredTauSeconds) ? "-" : FormatSiSec(_lastMeasuredCmp.MeasuredTauSeconds))
                    + (double.IsNaN(_lastMeasuredCmp.TauErrorPct) ? "" : (" (err " + _lastMeasuredCmp.TauErrorPct.ToString("F2", CultureInfo.InvariantCulture) + "%)")));
                sb.AppendLine("Meas Rise / OS    : " + (double.IsNaN(_lastMeasuredCmp.MeasuredRiseTimeSeconds) ? "-" : FormatSiSec(_lastMeasuredCmp.MeasuredRiseTimeSeconds))
                    + " / " + _lastMeasuredCmp.MeasuredOvershootPct.ToString("F2", CultureInfo.InvariantCulture) + "%");
                sb.AppendLine("Theory Fit RMSE   : " + (_lastMeasuredCmp.RmseVolts * 1000.0).ToString("F2", CultureInfo.InvariantCulture)
                    + " mV  |  r = " + _lastMeasuredCmp.Correlation.ToString("F5", CultureInfo.InvariantCulture));
            }
            if (_lastMeasuredBode != null && _lastMeasuredBode.FrequenciesHz.Length > 0)
            {
                sb.AppendLine("HW Bode: -3dB=" + (double.IsNaN(_lastMeasuredBode.MeasuredCutoff3DbHz) ? "-" : FormatSiHz(_lastMeasuredBode.MeasuredCutoff3DbHz))
                    + " | Peak=" + (double.IsNaN(_lastMeasuredBode.MeasuredPeakHz) ? "-" : FormatSiHz(_lastMeasuredBode.MeasuredPeakHz)));
            }
            if (_lastComponentFit != null)
            {
                sb.AppendLine("--- BREADBOARD COMPONENT FIT ---");
                sb.AppendLine("R_eff=" + _lastComponentFit.EstimatedROhms.ToString("G4", CultureInfo.InvariantCulture)
                    + " (" + _lastComponentFit.RDeltaPct.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "%)"
                    + " | L_eff=" + _lastComponentFit.EstimatedLHenries.ToString("G4", CultureInfo.InvariantCulture)
                    + " (" + _lastComponentFit.LDeltaPct.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "%)"
                    + " | C_eff=" + _lastComponentFit.EstimatedCFarads.ToString("G4", CultureInfo.InvariantCulture)
                    + " (" + _lastComponentFit.CDeltaPct.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "%)");
            }
            CircuitMetricsBox.Text = sb.ToString();
        }

        private void OnFitCircuitComponents(object sender, RoutedEventArgs e)
        {
            if (_lastCircuitSpec == null) return;
            try
            {
                if (_hilLastVinSlice != null && _hilLastVoutSlice != null && _hilLastSampleRateHz > 0.0)
                {
                    _lastComponentFit = CircuitLabEngine.EstimateComponentValues(_lastCircuitSpec, _hilLastVinSlice, _hilLastVoutSlice, _hilLastSampleRateHz);
                    HilStatusText.Text = "Component fit updated from live 2-Ch scope capture.";
                }
                else if (_lastCircuitSim != null)
                {
                    // Offline demonstration fit on simulated wave (verifies convergence)
                    _lastComponentFit = CircuitLabEngine.EstimateComponentValues(_lastCircuitSpec, _lastCircuitSim.InputVolts, _lastCircuitSim.OutputVolts, _lastCircuitSim.SampleRateHz);
                    HilStatusText.Text = "Offline component fit check complete (start 2-Ch HIL for real breadboard tolerance).";
                }
                RenderCircuitMetrics();
            }
            catch (Exception ex)
            {
                HilStatusText.Text = "Component fit failed: " + ex.Message;
            }
        }

        private void OnHilDacPinChanged(object sender, SelectionChangedEventArgs e)
        {
            if (HilSendDacBtn == null || HilDacPinCombo == null) return;
            HilSendDacBtn.Content = HilDacPinCombo.SelectedIndex == 1 ? "Send -> DAC2 (PA5)" : "Send -> DAC1 (PA4)";
        }

        private void OnHilSendDac(object sender, RoutedEventArgs e)
        {
            if (!EnsureAnalogHardwareAccess("Circuit HIL DAC output")) return;
            if (_hilDacBusy) return;
            if (_sweptSineBusy)
            {
                HilStatusText.Text = "Swept-Sine owns the shared DAC; cancel or wait for it to finish before sending a circuit stimulus.";
                return;
            }
            CircuitSpec spec;
            if (!TryReadCircuitSpec(out spec)) return;

            double amp = 2.5, offset = 0.4, vref = 3.3, sqFreq = spec.RecommendedSquareHz;
            if (!double.TryParse(CircuitAmpBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out amp) || !(amp > 0.0)) amp = 2.5;
            if (!double.TryParse(CircuitOffsetBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out offset)) offset = 0.0;
            if (!double.TryParse(HilVrefBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out vref) || vref <= 0.1 || vref > 10.0)
            {
                HilStatusText.Text = "Refused: DAC Vref must be in (0.1 .. 10.0] V.";
                return;
            }
            string fText = CircuitFreqBox.Text.Trim();
            if (!string.Equals(fText, "auto", StringComparison.OrdinalIgnoreCase))
            {
                double pf;
                if (TryParseSi(fText, out pf) && pf > 0.0) sqFreq = pf;
            }
            _hilLastAmpVolts = amp;

            int stimMode = CircuitStimCombo != null ? CircuitStimCombo.SelectedIndex : 0;
            var recipe = new SignalRecipe
            {
                SampleRateHz = Math.Max(48000.0, Math.Min(500000.0, sqFreq * 500.0)),
                DcOffset = offset + 0.5 * amp,
                Kind = SignalRecipeKind.Tones,
                Tones = new List<ToneRecipe>
                {
                    new ToneRecipe
                    {
                        FrequencyHz = sqFreq,
                        Amplitude = 0.5 * amp,
                        Shape = WaveShape.Square,
                        Duty = stimMode == 2 ? 0.05 : 0.5
                    }
                }
            };
            if (stimMode == 3)
            {
                recipe.Kind = SignalRecipeKind.Sweep;
                recipe.SweepStartHz = Math.Max(10.0, spec.CutoffOrResonanceHz * 0.1);
                recipe.SweepEndHz = Math.Min(recipe.SampleRateHz * 0.4, Math.Max(100.0, spec.CutoffOrResonanceHz * 5.0));
                recipe.SweepPeriodSec = 1.0 / Math.Max(sqFreq, 1.0);
                recipe.SweepMode = SweepMode.Exponential;
            }

            int dacCh = HilDacPinCombo != null ? HilDacPinCombo.SelectedIndex : 0;
            if (dacCh < 0 || dacCh > 1)
            {
                HilStatusText.Text = "DAC output refused: select DAC1 or DAC2.";
                return;
            }
            CalTable activeCal = BoardSession.ActiveCalibration;
            SignalLabDacPlan plan = SignalLabDacPlanner.PlanWithMath(
                recipe,
                SignalLabDacRoute.ChannelA,
                SignalLabMathOp.Sum,
                1000,
                vref,
                false,
                true,
                SignalLabDacPlanner.DefaultTimclkHz,
                activeCal.FindDac(dacCh));

            if (!plan.Ok)
            {
                HilStatusText.Text = "DAC plan refused: " + plan.Refusal;
                return;
            }
            string leaseRefusal;
            if (!TryAcquireSharedDspDacLease(dacCh, _circuitDacLease, "Circuit HIL", out leaseRefusal))
            {
                HilStatusText.Text = leaseRefusal;
                return;
            }

            var app = Application.Current as App;
            EnfBoardSettings link = app != null && app.Config != null ? app.Config.EnfBoard : new EnfBoardSettings();
            int cmdGen = Interlocked.Increment(ref _hilDacCmdGen);
            _hilDacBusy = true;
            HilSendDacBtn.IsEnabled = false;
            HilStatusText.Text = "Uploading stimulus (" + FormatSiHz(sqFreq) + ") to STM32H743 DAC" + (dacCh + 1) + "…";

            ThreadPool.QueueUserWorkItem(delegate
            {
                string verdict = "DAC upload cancelled.";
                bool ok = false;
                bool commandAttempted = false;
                try
                {
                    EnfDevice board = BoardSession.Device ?? BoardSession.EnsureOpen(link);
                    if (Interlocked.CompareExchange(ref _hilDacCmdGen, 0, 0) != cmdGen)
                        return;
                    if (!SignalLabDacPlanner.IsHardwareChannelSupported(board.Capabilities, dacCh))
                    {
                        verdict = "DAC" + (dacCh + 1) + " (" + (dacCh == 0 ? "PA4" : "PA5")
                            + ") unavailable — board exposes "
                            + SignalLabDacPlanner.SupportedDacChannels(board.Capabilities) + " hardware DAC channel(s).";
                    }
                    else
                    {
                        commandAttempted = true;
                        EnfDacEcho echo = SendSharedDspDacWaveform(board, dacCh, _circuitDacLease,
                            plan.Codes, plan.ClockPlan.Psc, plan.ClockPlan.Arr, plan.TargetLoopHz);
                        ok = echo.Received == echo.Points && echo.Running;
                        verdict = ok
                            ? "DAC" + (dacCh + 1) + " firmware RUNNING ACK @ "
                                + FormatSiHz(plan.ClockPlan.Fout) + " (pin NOT measured; " + plan.Summary + ")"
                            : "DAC upload: incomplete/not-running echo; output not verified.";
                    }
                }
                catch (Exception ex)
                {
                    verdict = "DAC upload failed: " + ex.Message;
                }
                finally
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!commandAttempted)
                            ReleaseSharedDspDacLeaseIfIdle(dacCh, _circuitDacLease);
                        if (Interlocked.CompareExchange(ref _hilDacCmdGen, 0, 0) == cmdGen)
                        {
                            _hilDacBusy = false;
                            HilSendDacBtn.IsEnabled = true;
                            HilStatusText.Text = verdict;
                            if (commandAttempted) _hilActiveDacMask |= 1 << dacCh;
                            if (ok)
                                ScopeTapHub.ReportAwgLive(dacCh, plan.ClockPlan.Fout, plan.ClockPlan.Path == "exact");
                        }
                    }));
                }
            });
        }

        private void OnHilStopDac(object sender, RoutedEventArgs e)
        {
            if (_sweptSineBusy)
            {
                _sweptSineCancelRequested = true;
                HilStatusText.Text = "Swept-Sine cancellation requested; its worker will stop the shared DAC after the current point.";
                return;
            }
            EnfDevice board = BoardSession.Device;
            if (board == null) { HilStatusText.Text = "Board not connected; DAC state is unchanged/unknown."; return; }
            if (_hilDacBusy)
            {
                HilStatusText.Text = "DAC command in flight; wait for its ACK before stopping (STOP must not be overtaken by upload).";
                return;
            }
            int selected = HilDacPinCombo != null ? HilDacPinCombo.SelectedIndex : 0;
            if (selected < 0 || selected > 1) selected = 0;
            int mask = _hilActiveDacMask != 0 ? _hilActiveDacMask : 1 << selected;
            mask = SharedDspDacStopMask(mask);
            int cmdGen = Interlocked.Increment(ref _hilDacCmdGen);
            _hilDacBusy = true;
            HilSendDacBtn.IsEnabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string[] results = new string[2];
                int stopped = 0;
                for (int ch = 0; ch < 2; ch++)
                {
                    int bit = 1 << ch;
                    if ((mask & bit) == 0) continue;
                    string result;
                    if (StopSharedDspDacOutput(board, ch, _circuitDacLease, out result))
                        stopped |= bit;
                    results[ch] = result;
                }
                string msg = results[0] != null && results[1] != null
                    ? results[0] + " " + results[1]
                    : results[0] ?? results[1] ?? "No DAC output selected for STOP.";
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (Interlocked.CompareExchange(ref _hilDacCmdGen, 0, 0) == cmdGen)
                    {
                        _hilActiveDacMask &= ~stopped;
                        _hilActiveDacMask |= mask & ~stopped;
                        _hilDacBusy = false;
                        HilSendDacBtn.IsEnabled = true;
                        HilStatusText.Text = msg;
                    }
                }));
            });
        }

        private void OnHilLiveToggle(object sender, RoutedEventArgs e)
        {
            if (HilLiveScopeCheck != null && HilLiveScopeCheck.IsChecked == true)
            {
                ScopeTapRunHeader hdr = ScopeTapHub.Current;
                if (!ScopeTapHub.IsPlanarFftActiveFor(hdr))
                    EnsureScopeTapSubscribed();
                return;
            }
            if (HilLiveScopeCheck != null && HilLiveScopeCheck.IsChecked != true)
            {
                ReleaseScopeTapSubscriptionIfUnused();
                _lastMeasuredCmp = null;
                _lastMeasuredBode = null;
                RenderCircuitCharts();
                RenderCircuitMetrics();
                HilStatusText.Text = "Live scope capture paused (showing simulation only).";
            }
        }

        private void PollLiveScopeIntoCircuitLab(ScopeTapRunHeader hdr)
        {
            if (_lastCircuitSpec == null) return;
            if (hdr == null || hdr.RunId <= 0 || !(hdr.SampleRateHz > 0.0))
            {
                HilStatusText.Text = "Waiting for Oscilloscope Run… Click 'Open Oscilloscope' and start Run.";
                return;
            }
            int voutCh = HilScopeChCombo != null ? HilScopeChCombo.SelectedIndex : 1;
            if (voutCh < 0 || voutCh >= ScopeTapHub.Channels.Length) voutCh = 0;
            int vinCh = HilVinChCombo != null ? HilVinChCombo.SelectedIndex : 0;
            if (vinCh < 0 || vinCh >= ScopeTapHub.Channels.Length) vinCh = 0;

            int want = 4096;
            bool isPlanar = ScopeTapHub.IsPlanarFftActiveFor(hdr);
            if (!isPlanar && string.Equals(hdr.Mode, "triggered", StringComparison.Ordinal))
            {
                int wLen = ScopeTapHub.Channels[voutCh].LastChunkLength;
                if (wLen >= 32 && wLen <= 16384) want = wLen;
            }
            bool requestedTwoCh = HilModeCombo != null && HilModeCombo.SelectedIndex == 1;
            if (requestedTwoCh && (hdr.Channels < 2 || vinCh == voutCh))
            {
                _hilLastVinSlice = _hilLastVoutSlice = null;
                _lastMeasuredCmp = null;
                _lastMeasuredBode = null;
                HilStatusText.Text = "2-Ch HIL refused: enable two distinct Scope channels; no one-channel fallback.";
                RenderCircuitCharts();
                RenderCircuitMetrics();
                return;
            }

            if (requestedTwoCh)
            {
                double[] vinSlice, voutMatched;
                if (!TrySnapshotDspScopeDualChannels(hdr, vinCh, voutCh, want, out vinSlice, out voutMatched)
                    || vinSlice.Length < 32 || voutMatched.Length < 32)
                {
                    _hilLastVinSlice = _hilLastVoutSlice = null;
                    _lastMeasuredCmp = null;
                    _lastMeasuredBode = null;
                    HilStatusText.Text = "2-Ch HIL refused: run/feed positions or window differ; no one-channel fallback.";
                    RenderCircuitCharts();
                    RenderCircuitMetrics();
                    return;
                }
                _hilLastVinSlice = vinSlice;
                _hilLastVoutSlice = voutMatched;
                _hilLastSampleRateHz = hdr.SampleRateHz;

                _lastMeasuredCmp = CircuitLabEngine.AnalyzeDualChannelTransient(_lastCircuitSpec, vinSlice, voutMatched, hdr.SampleRateHz);
                if (vinSlice.Length >= 128)
                {
                    try { _lastMeasuredBode = CircuitLabEngine.ComputeMeasuredBode(vinSlice, voutMatched, hdr.SampleRateHz, Math.Min(1024, vinSlice.Length)); }
                    catch (Exception) { _lastMeasuredBode = null; }
                }
                HilStatusText.Text = _lastMeasuredCmp.StatusMessage
                    + (isPlanar ? " (Planar lockstep)" : " (software-aligned only; physical channel synchrony unverified)");
                RenderCircuitCharts();
                RenderCircuitMetrics();
                return;
            }

            double[] voutSlice;
            if (!TrySnapshotDspScopeChannel(hdr, voutCh, want, out voutSlice) || voutSlice.Length < 32)
            {
                _hilLastVinSlice = _hilLastVoutSlice = null;
                _lastMeasuredCmp = null;
                _lastMeasuredBode = null;
                HilStatusText.Text = "Scope CH" + (voutCh + 1)
                    + " has no valid current-run samples; measurement stale (no fallback).";
                RenderCircuitCharts();
                RenderCircuitMetrics();
                return;
            }
            _hilLastVoutSlice = voutSlice;
            _hilLastSampleRateHz = hdr.SampleRateHz;
            _hilLastVinSlice = null;
            _lastMeasuredBode = null;
            _lastMeasuredCmp = CircuitLabEngine.AnalyzeMeasuredStepResponse(_lastCircuitSpec, voutSlice, hdr.SampleRateHz, _hilLastAmpVolts);
            HilStatusText.Text = _lastMeasuredCmp.StatusMessage;
            RenderCircuitCharts();
            RenderCircuitMetrics();
        }

        // ==================================================================
        // TAB 2: FILTER DESIGN, AUTO-SPEC, BIT-GROWTH, AUDIO & VIVADO TB
        // ==================================================================
        private void OnFilterFamilyChanged(object sender, SelectionChangedEventArgs e)
        {
            if (FltCustomBaPanel == null || FltFamilyCombo == null) return;
            FltCustomBaPanel.Visibility = FltFamilyCombo.SelectedIndex == 8 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnAutoFilterFromSpec(object sender, RoutedEventArgs e)
        {
            double fs, fc1, fc2, rip, atten;
            if (!double.TryParse(FltFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs) || !(fs > 0.0)) fs = 48000.0;
            if (!double.TryParse(FltFc1Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fc1) || !(fc1 > 0.0)) fc1 = 6000.0;
            if (!double.TryParse(FltFc2Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fc2) || !(fc2 > 0.0)) fc2 = fc1 * 1.5;
            if (!double.TryParse(FltParamBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rip) || !(rip > 0.0) || rip > 6.0) rip = 0.2;
            if (!double.TryParse(FltAttenBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out atten) || !(atten > 10.0)) atten = 60.0;

            var pass = (FilterPassType)Math.Max(0, FltPassCombo.SelectedIndex);
            FilterSpecEstimate est = DspLabAdvancedEngine.EstimateFilterSpecOrder(pass, fc1, fc2, fc1, fc2, rip, atten, fs);

            int fam = Math.Max(0, FltFamilyCombo.SelectedIndex);
            if (fam == 0)
            {
                FltWindowCombo.SelectedIndex = 5; // Kaiser
                FltOrderBox.Text = est.KaiserTaps.ToString(CultureInfo.InvariantCulture);
                FltParamBox.Text = est.KaiserBeta.ToString("F2", CultureInfo.InvariantCulture);
            }
            else if (fam == 1) FltOrderBox.Text = est.EquirippleTaps.ToString(CultureInfo.InvariantCulture);
            else if (fam == 2) FltOrderBox.Text = est.ButterworthOrder.ToString(CultureInfo.InvariantCulture);
            else if (fam == 3 || fam == 4 || fam == 6) FltOrderBox.Text = est.ChebyshevOrder.ToString(CultureInfo.InvariantCulture);
            else if (fam == 5) FltOrderBox.Text = est.EllipticOrder.ToString(CultureInfo.InvariantCulture);

            RunFilterDesign();
            GlobalHintText.Text = "Auto-Order Estimate: " + est.Summary;
        }

        private void OnPlayFilterAudio(object sender, RoutedEventArgs e)
        {
            if (_audioPlaying) { GlobalHintText.Text = "Audio preview is already playing…"; return; }
            if (_fltFirTaps == null && _fltSos == null && _fltCustomB == null) RunFilterDesign();

            const double playFs = 48000.0;
            const int n = 57600; // 1.2s stereo clip
            var raw = new double[n];
            double fStart = 180.0, fEnd = 16000.0;
            double totalT = n / playFs;
            double k = Math.Log(fEnd / fStart) / totalT;
            for (int i = 0; i < n; i++)
            {
                double t = i / playFs;
                double env = Math.Min(1.0, Math.Min(i / 480.0, (n - 1 - i) / 480.0));
                raw[i] = 2.5 * env * Math.Sin(2.0 * Math.PI * fStart * (Math.Exp(k * t) - 1.0) / k);
            }

            double[] filtered;
            if (_fltFirTaps != null) filtered = FilterVerifier.RunReference(_fltFirTaps, raw);
            else if (_fltSos != null) filtered = FilterVerifier.RunReference(_fltSos, raw);
            else if (_fltCustomB != null && _fltCustomA != null) filtered = RationalFilter.Apply(raw, _fltCustomB, _fltCustomA);
            else filtered = (double[])raw.Clone();

            if (!TryAcquireSharedSpeakerOutput())
            {
                GlobalHintText.Text = "Speaker output is busy in the sibling DSP Lab; wait for playback to finish.";
                return;
            }
            _audioPlaying = true;
            _audPlayStopRequested = false;
            if (AudPlayBtn != null) AudPlayBtn.IsEnabled = false;
            if (AudStopPlayBtn != null) AudStopPlayBtn.IsEnabled = true;
            GlobalHintText.Text = "Playing 1.2s stereo chirp audition (Left = Raw Sweep, Right = Active Filtered Output)…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                try
                {
                    var engine = new SpeakerEngine(playFs, true, true, 0.8, 65536);
                    using (var spk = new WaveOutSpeaker(engine, -1))
                    {
                        if (!spk.IsOpen)
                        {
                            msg = "Audio output unavailable: " + spk.OpenError;
                        }
                        else
                        {
                            engine.WriteChunk(raw, filtered);
                            engine.Flush();
                            int waitMs = 0;
                            while (waitMs < 1350 && !_audPlayStopRequested)
                            {
                                Thread.Sleep(50);
                                waitMs += 50;
                            }
                            msg = _audPlayStopRequested
                                ? "Audio preview stopped."
                                : "Audio preview finished (Left=Raw, Right=Filtered).";
                        }
                    }
                }
                catch (Exception ex) { msg = "Audio preview failed: " + ex.Message; }
                finally { ReleaseSharedSpeakerOutput(); }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _audioPlaying = false;
                    if (AudPlayBtn != null) AudPlayBtn.IsEnabled = true;
                    if (AudStopPlayBtn != null) AudStopPlayBtn.IsEnabled = false;
                    GlobalHintText.Text = msg;
                }));
            });
        }

        private void OnGenerateFirTestbench(object sender, RoutedEventArgs e)
        {
            FixedPointFormat fp = ReadFilterFixedPoint();
            int growth = _fltHwMetrics != null ? _fltHwMetrics.WorstCaseBitGrowth : 2;
            int outBits = Math.Min(48, 16 + fp.WordBits + growth);
            string tb = VivadoTestbenchGenerator.GenerateFirTestbenchVerilog(
                "fir_compiler_0", "vivado_stimulus.mem", "vivado_fir_out.txt", 1024, 16, outBits, 100.0);

            var dlg = new SaveFileDialog
            {
                Title = "Save Vivado AXI4-Stream FIR Testbench (.v)",
                DefaultExt = ".v",
                FileName = "tb_fir_compiler_0.v",
                Filter = "Verilog Testbench (*.v;*.sv)|*.v;*.sv|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            File.WriteAllText(dlg.FileName, tb, new UTF8Encoding(false));
            GlobalHintText.Text = "Saved Vivado FIR AXI-Stream Testbench -> " + IOPath.GetFileName(dlg.FileName);
        }

        private void OnDesignFilter(object sender, RoutedEventArgs e)
        {
            RunFilterDesign();
        }

        private void RunFilterDesign()
        {
            double fs, fc1, fc2, param, atten;
            int order;
            if (!double.TryParse(FltFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs) || !(fs > 0.0))
            { GlobalHintText.Text = "Filter error: fs must be positive."; return; }
            if (!double.TryParse(FltFc1Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fc1) || !(fc1 > 0.0) || !(fc1 < fs * 0.5))
            { GlobalHintText.Text = "Filter error: fc1 must be in (0, fs/2)."; return; }
            if (!double.TryParse(FltFc2Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fc2))
                fc2 = Math.Min(fs * 0.45, fc1 * 2.0);
            if (!int.TryParse(FltOrderBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out order) || order < 1)
            { GlobalHintText.Text = "Filter error: Taps / Order must be a positive integer."; return; }
            if (!double.TryParse(FltParamBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out param) || !(param > 0.0))
                param = 0.7071;
            if (!double.TryParse(FltAttenBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out atten) || !(atten > 0.0))
                atten = 60.0;

            int fam = Math.Max(0, FltFamilyCombo.SelectedIndex);
            var pass = (FilterPassType)Math.Max(0, FltPassCombo.SelectedIndex);
            bool isBand = pass == FilterPassType.BandPass || pass == FilterPassType.BandStop;
            if (isBand && fam != 8 && (!(fc2 > fc1) || !(fc2 < fs * 0.5)))
            {
                GlobalHintText.Text = "Filter error: Band-Pass/Band-Stop requires 0 < fc1 < fc2 < fs/2.";
                return;
            }

            _fltFirTaps = null;
            _fltSos = null;
            _fltCustomB = null;
            _fltCustomA = null;
            _fltQuantTaps = null;
            _fltQuantSos = null;
            _fltFs = fs;
            _fltFc1 = fc1;
            _fltFc2 = fc2;
            _fltPassType = pass;
            MarkVerifyTargetStaleIfPresent("Filter design parameters updated.");

            try
            {
                switch (fam)
                {
                    case 0: // FIR Windowed-Sinc
                    {
                        if (order < 3 || order % 2 == 0) order = Math.Max(3, order | 1);
                        int wIdx = Math.Max(0, FltWindowCombo.SelectedIndex);
                        if (wIdx == 5)
                        {
                            _fltFirTaps = FirDesign.DesignKaiser(order, pass, fc1, fc2, fs, Math.Max(0.5, param));
                        }
                        else
                        {
                            var wk = (WindowKind)wIdx;
                            if (pass == FilterPassType.LowPass) _fltFirTaps = FirDesign.LowPass(order, fc1, fs, wk);
                            else if (pass == FilterPassType.HighPass) _fltFirTaps = FirDesign.HighPass(order, fc1, fs, wk);
                            else if (pass == FilterPassType.BandPass) _fltFirTaps = FirDesign.BandPass(order, fc1, fc2, fs, wk);
                            else _fltFirTaps = FirDesign.BandStop(order, fc1, fc2, fs, wk);
                        }
                        break;
                    }
                    case 1: // FIR Parks-McClellan Equiripple
                    {
                        if (order < 5 || order % 2 == 0) order = Math.Max(5, order | 1);
                        double nyq = fs * 0.5;
                        double trans = Math.Max(fs * 0.02, Math.Min(nyq * 0.12, fc1 * 0.15));
                        if (pass == FilterPassType.LowPass)
                        {
                            double fStop = Math.Min(nyq * 0.96, fc1 + trans);
                            double fPass = Math.Max(nyq * 0.02, fc1 - 0.3 * trans);
                            if (fStop <= fPass) { fPass = fc1 * 0.85; fStop = Math.Min(nyq * 0.96, fc1 * 1.15); }
                            _fltFirTaps = ClassicFilterDesign.ParksMcClellanFir(order, new[] { 0.0, fPass, fStop, nyq }, new[] { 1.0, 0.0 }, new[] { 1.0, 2.0 }, fs);
                        }
                        else if (pass == FilterPassType.HighPass)
                        {
                            double fStop = Math.Max(nyq * 0.04, fc1 - trans);
                            double fPass = Math.Min(nyq * 0.96, fc1 + 0.3 * trans);
                            if (fPass <= fStop) { fStop = fc1 * 0.85; fPass = Math.Min(nyq * 0.96, fc1 * 1.15); }
                            _fltFirTaps = ClassicFilterDesign.ParksMcClellanFir(order, new[] { 0.0, fStop, fPass, nyq }, new[] { 0.0, 1.0 }, new[] { 2.0, 1.0 }, fs);
                        }
                        else if (pass == FilterPassType.BandPass)
                        {
                            double s1 = Math.Max(nyq * 0.02, fc1 - trans);
                            double s2 = Math.Min(nyq * 0.98, fc2 + trans);
                            _fltFirTaps = ClassicFilterDesign.ParksMcClellanFir(order,
                                new[] { 0.0, s1, fc1, fc2, s2, nyq },
                                new[] { 0.0, 1.0, 0.0 },
                                new[] { 2.0, 1.0, 2.0 }, fs);
                        }
                        else
                        {
                            double p1 = Math.Max(nyq * 0.02, fc1 - trans);
                            double p2 = Math.Min(nyq * 0.98, fc2 + trans);
                            _fltFirTaps = ClassicFilterDesign.ParksMcClellanFir(order,
                                new[] { 0.0, p1, fc1, fc2, p2, nyq },
                                new[] { 1.0, 0.0, 1.0 },
                                new[] { 1.0, 2.0, 1.0 }, fs);
                        }
                        break;
                    }
                    case 2: _fltSos = ClassicFilterDesign.Butterworth(Math.Min(16, order), fc1, fs, pass, fc2); break;
                    case 3: _fltSos = ClassicFilterDesign.ChebyshevI(Math.Min(16, order), fc1, fs, Math.Max(0.05, param), pass, fc2); break;
                    case 4: _fltSos = ClassicFilterDesign.ChebyshevII(Math.Min(16, order), fc1, fs, Math.Max(10.0, atten), pass, fc2); break;
                    case 5: _fltSos = ClassicFilterDesign.Elliptic(Math.Min(16, order), fc1, fs, Math.Max(0.05, param), Math.Max(10.0, atten), pass, fc2); break;
                    case 6: _fltSos = ClassicFilterDesign.Bessel(Math.Min(12, order), fc1, fs, pass, fc2); break;
                    case 7:
                    {
                        double[] bq = pass == FilterPassType.LowPass ? BiquadDesign.LowPass(fc1, fs, param)
                            : (pass == FilterPassType.HighPass ? BiquadDesign.HighPass(fc1, fs, param)
                            : (pass == FilterPassType.BandPass ? BiquadDesign.BandPass(fc1, fs, param)
                            : BiquadDesign.BandStop(fc1, fs, param)));
                        _fltSos = new SosFilter
                        {
                            SampleRateHz = fs,
                            Gain = 1.0,
                            Sos = new[,] { { bq[0], bq[1], bq[2], 1.0, bq[3], bq[4] } }
                        };
                        break;
                    }
                    case 8:
                    {
                        _fltCustomB = ParseNumList(FltCustomBBox.Text);
                        _fltCustomA = ParseNumList(FltCustomABox.Text);
                        if (_fltCustomB.Length == 0 || _fltCustomA.Length == 0 || _fltCustomA[0] == 0.0)
                            throw new ArgumentException("Provide valid non-empty b and a arrays (a[0] != 0).");
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                GlobalHintText.Text = "Filter design failed: " + ex.Message;
                return;
            }

            EvaluateFilterResponses();
            RenderFilterCharts();
            RenderFilterSummary();
        }

        private void EvaluateFilterResponses()
        {
            const int nPts = 513;
            _fltFreqGrid = new double[nPts];
            _fltMagFloat = new double[nPts];
            _fltMagQuant = new double[nPts];
            _fltPhaseDeg = new double[nPts];
            _fltGroupDelay = new double[nPts];

            FixedPointFormat fp = ReadFilterFixedPoint();
            bool quantOn = FltQuantEnableCheck != null && FltQuantEnableCheck.IsChecked == true;

            if (_fltFirTaps != null)
            {
                if (quantOn)
                {
                    long[] qInts = FilterCoefficientExporter.QuantizeToIntegers(_fltFirTaps, fp);
                    double scale = Math.Pow(2.0, fp.FractionalBits);
                    _fltQuantTaps = new double[qInts.Length];
                    for (int i = 0; i < qInts.Length; i++) _fltQuantTaps[i] = qInts[i] / scale;
                }
                for (int i = 0; i < nPts; i++)
                {
                    double f = (_fltFs * 0.5) * i / (nPts - 1);
                    _fltFreqGrid[i] = f;
                    double mag, ph;
                    FirDesign.FrequencyResponse(_fltFirTaps, _fltFs, f, out mag, out ph);
                    _fltMagFloat[i] = mag;
                    _fltPhaseDeg[i] = ph;
                    _fltGroupDelay[i] = FirDesign.GroupDelaySamples(_fltFirTaps, _fltFs, f);
                    _fltMagQuant[i] = _fltQuantTaps != null ? FirDesign.MagnitudeDb(_fltQuantTaps, _fltFs, f) : mag;
                }
                _fltImpulse = (double[])_fltFirTaps.Clone();
                _fltStep = FirDesign.StepResponse(_fltFirTaps, Math.Max(64, _fltFirTaps.Length + 16));
                _fltPz = null;
            }
            else if (_fltSos != null)
            {
                SosFrequencyResponse resp = _fltSos.FrequencyResponse(nPts);
                _fltFreqGrid = resp.FrequenciesHz;
                _fltMagFloat = resp.MagnitudeDb;
                for (int i = 0; i < nPts; i++)
                    _fltPhaseDeg[i] = Math.Atan2(resp.H[i].Imaginary, resp.H[i].Real) * (180.0 / Math.PI);
                double[] gdSec = _fltSos.GroupDelay(nPts);
                for (int i = 0; i < nPts; i++) _fltGroupDelay[i] = gdSec[i] * _fltFs;

                if (quantOn)
                {
                    int nSec = _fltSos.SectionCount;
                    var qSosMat = new double[nSec, 6];
                    double scale = Math.Pow(2.0, fp.FractionalBits);
                    for (int s = 0; s < nSec; s++)
                    {
                        var row = new[] { _fltSos.Sos[s, 0], _fltSos.Sos[s, 1], _fltSos.Sos[s, 2], _fltSos.Sos[s, 3], _fltSos.Sos[s, 4], _fltSos.Sos[s, 5] };
                        double maxAbs = 0.0;
                        for (int c = 0; c < 6; c++) maxAbs = Math.Max(maxAbs, Math.Abs(row[c]));
                        double stageDiv = maxAbs >= 1.0 ? Math.Pow(2.0, Math.Ceiling(Math.Log(maxAbs + 1e-12, 2.0))) : 1.0;
                        var scaledRow = new double[6];
                        for (int c = 0; c < 6; c++) scaledRow[c] = row[c] / stageDiv;
                        long[] qRow = FilterCoefficientExporter.QuantizeToIntegers(scaledRow, fp);
                        for (int c = 0; c < 6; c++) qSosMat[s, c] = (qRow[c] / scale) * stageDiv;
                        if (Math.Abs(qSosMat[s, 3]) < 1e-9) qSosMat[s, 3] = 1.0;
                    }
                    _fltQuantSos = new SosFilter { Sos = qSosMat, Gain = _fltSos.Gain, SampleRateHz = _fltFs };
                    _fltMagQuant = _fltQuantSos.FrequencyResponse(nPts).MagnitudeDb;
                }
                else
                {
                    _fltMagQuant = (double[])_fltMagFloat.Clone();
                }

                var imp = new double[128]; imp[0] = 1.0;
                var stp = new double[128]; for (int i = 0; i < 128; i++) stp[i] = 1.0;
                _fltImpulse = _fltSos.Apply(imp);
                _fltStep = _fltSos.Apply(stp);
                _fltPz = ExtractSosPolesZeros(_fltSos);
            }
            else if (_fltCustomB != null && _fltCustomA != null)
            {
                var unwrappedRad = new double[nPts];
                double prevRad = 0.0, accum = 0.0;
                for (int i = 0; i < nPts; i++)
                {
                    double f = (_fltFs * 0.5) * i / (nPts - 1);
                    _fltFreqGrid[i] = f;
                    double mag, ph;
                    RationalFilter.FrequencyResponse(_fltCustomB, _fltCustomA, _fltFs, f, out mag, out ph);
                    _fltMagFloat[i] = mag;
                    _fltMagQuant[i] = mag;
                    _fltPhaseDeg[i] = ph;
                    double rad = ph * Math.PI / 180.0;
                    if (i > 0)
                    {
                        double d = rad - prevRad;
                        while (d > Math.PI) d -= 2.0 * Math.PI;
                        while (d < -Math.PI) d += 2.0 * Math.PI;
                        accum += d;
                    }
                    else
                    {
                        accum = rad;
                    }
                    prevRad = rad;
                    unwrappedRad[i] = accum;
                }
                double dw = Math.PI / Math.Max(1, nPts - 1);
                for (int i = 0; i < nPts; i++)
                {
                    int i0 = Math.Max(0, i - 1), i1 = Math.Min(nPts - 1, i + 1);
                    double dPhi = unwrappedRad[i1] - unwrappedRad[i0];
                    _fltGroupDelay[i] = -dPhi / ((i1 - i0) * dw);
                }
                var imp = new double[128]; imp[0] = 1.0;
                var stp = new double[128]; for (int i = 0; i < 128; i++) stp[i] = 1.0;
                _fltImpulse = RationalFilter.Apply(imp, _fltCustomB, _fltCustomA);
                _fltStep = RationalFilter.Apply(stp, _fltCustomB, _fltCustomA);
                _fltPz = null;
            }

            _fltHwMetrics = DspLabAdvancedEngine.AnalyzeFilterHardware(
                _fltFirTaps, _fltSos, _fltQuantSos, _fltCustomB, _fltCustomA, 16, fp.WordBits);
        }

        private void RenderFilterCharts()
        {
            if (_fltFreqGrid == null) return;
            FilterMagChart.ClearAll();
            FilterMagChart.SetGapMode(6, false);
            FilterMagChart.SetParametricData(0, _fltFreqGrid, _fltMagFloat);
            bool quantOn = FltQuantEnableCheck != null && FltQuantEnableCheck.IsChecked == true;
            if (quantOn && _fltMagQuant != null)
                FilterMagChart.SetParametricData(1, _fltFreqGrid, _fltMagQuant);
            RenderFilterOverlaysHook();
            FilterMagChart.SetHorizontalGuides(new[] { -3.01 }, new[] { "-3 dB" }, new[] { true });
            FilterMagChart.ZoomExtents();

            RenderFilterAuxChart();
        }

        private void OnFilterAuxViewChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded) RenderFilterAuxChart();
        }

        private void RenderFilterAuxChart()
        {
            if (_fltFreqGrid == null) return;
            int mode = FilterAuxViewCombo != null ? FilterAuxViewCombo.SelectedIndex : 0;
            FilterAuxChart.ClearAll();
            FilterAuxChart.SetGapMode(2, false);
            FilterAuxChart.SetScatterMode(0, false);
            FilterAuxChart.SetScatterMode(1, false);
            FilterAuxChart.SetScatterMode(2, false);
            FilterAuxChart.SetScatterMode(5, false);
            FilterAuxChart.SetScatterMode(6, false);

            if (mode == 0 && _fltImpulse != null)
            {
                FilterAuxChart.SetAxisStyle("Sample (n)", "h[n]", AxisTickStyle.Plain, AxisTickStyle.Plain);
                if (FltStemCheck != null && FltStemCheck.IsChecked == true)
                    PlotStemSeries(FilterAuxChart, 2, 5, IndexAxis(_fltImpulse.Length), _fltImpulse);
                else
                    FilterAuxChart.SetParametricData(2, IndexAxis(_fltImpulse.Length), _fltImpulse);
                FilterAuxLegendText.Text = "■ Impulse h[n]";
            }
            else if (mode == 1 && _fltStep != null)
            {
                FilterAuxChart.SetAxisStyle("Sample (n)", "s[n]", AxisTickStyle.Plain, AxisTickStyle.Plain);
                FilterAuxChart.SetParametricData(2, IndexAxis(_fltStep.Length), _fltStep);
                FilterAuxLegendText.Text = "■ Step s[n]";
            }
            else if (mode == 2 && _fltPhaseDeg != null)
            {
                FilterAuxChart.SetAxisStyle("Frequency (Hz)", "Phase (deg)", AxisTickStyle.Si, AxisTickStyle.Plain);
                FilterAuxChart.SetParametricData(1, _fltFreqGrid, _fltPhaseDeg);
                FilterAuxLegendText.Text = "■ Phase (deg)";
            }
            else if (mode == 3 && _fltGroupDelay != null)
            {
                FilterAuxChart.SetAxisStyle("Frequency (Hz)", "Group Delay (samples)", AxisTickStyle.Si, AxisTickStyle.Plain);
                FilterAuxChart.SetParametricData(0, _fltFreqGrid, _fltGroupDelay);
                FilterAuxLegendText.Text = "■ Group Delay (samples)";
            }
            else if (mode == 4)
            {
                FilterAuxChart.SetAxisStyle("Re(z)", "Im(z)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                var ucX = new double[129];
                var ucY = new double[129];
                for (int i = 0; i <= 128; i++)
                {
                    double a = 2.0 * Math.PI * i / 128.0;
                    ucX[i] = Math.Cos(a);
                    ucY[i] = Math.Sin(a);
                }
                FilterAuxChart.SetParametricData(4, ucX, ucY);
                if (_fltPz != null)
                {
                    if (_fltPz.Zeros.Count > 0)
                    {
                        var zx = new double[_fltPz.Zeros.Count];
                        var zy = new double[_fltPz.Zeros.Count];
                        for (int i = 0; i < _fltPz.Zeros.Count; i++) { zx[i] = _fltPz.Zeros[i].Real; zy[i] = _fltPz.Zeros[i].Imaginary; }
                        FilterAuxChart.SetParametricData(1, zx, zy);
                        FilterAuxChart.SetScatterMode(1, true);
                    }
                    if (_fltPz.Poles.Count > 0)
                    {
                        var px = new double[_fltPz.Poles.Count];
                        var py = new double[_fltPz.Poles.Count];
                        for (int i = 0; i < _fltPz.Poles.Count; i++) { px[i] = _fltPz.Poles[i].Real; py[i] = _fltPz.Poles[i].Imaginary; }
                        FilterAuxChart.SetParametricData(6, px, py);
                        FilterAuxChart.SetScatterMode(6, true);
                    }
                    FilterAuxLegendText.Text = "● Zeros (cyan)  ● Poles (red)  -- Unit Circle";
                }
                else
                {
                    FilterAuxLegendText.Text = "FIR has all poles at origin z=0 (inherently stable)";
                }
            }
            FilterAuxChart.ZoomExtents();
        }

        private void RenderFilterSummary()
        {
            var sb = new StringBuilder();
            if (_fltFirTaps != null)
            {
                double sqnr = _fltQuantTaps != null ? ClassicFilterDesign.ComputeSqnrDb(_fltFirTaps, _fltQuantTaps) : double.PositiveInfinity;
                sb.AppendLine("Type: FIR (" + _fltFirTaps.Length + " taps)  |  fs=" + FormatSiHz(_fltFs) + "  |  fc=" + FormatSiHz(_fltFc1));
                sb.AppendLine("Coeff SQNR: " + (double.IsInfinity(sqnr) ? ">140 dB" : (sqnr.ToString("F1", CultureInfo.InvariantCulture) + " dB"))
                    + "  |  Linear-phase delay: " + (0.5 * (_fltFirTaps.Length - 1)).ToString("0.#", CultureInfo.InvariantCulture) + " samples");
                if (FltFamilyCombo.SelectedIndex == 0 && (_fltPassType == FilterPassType.LowPass || _fltPassType == FilterPassType.HighPass))
                {
                    sb.AppendLine("Scope MATH: " + (_fltPassType == FilterPassType.LowPass ? "fir" : "firhp")
                        + "(CH1, " + _fltFc1.ToString("0.###", CultureInfo.InvariantCulture) + ", " + _fltFirTaps.Length + ", " + Math.Min(4, FltWindowCombo.SelectedIndex) + ")");
                }
            }
            else if (_fltSos != null)
            {
                bool stable = _fltSos.IsStable();
                sb.AppendLine("Type: IIR SOS (" + _fltSos.SectionCount + " biquad sections)  |  Stable: " + (stable ? "YES" : "NO"));
                sb.AppendLine("fs=" + FormatSiHz(_fltFs) + "  |  fc=" + FormatSiHz(_fltFc1)
                    + (_fltPassType == FilterPassType.BandPass || _fltPassType == FilterPassType.BandStop ? (".." + FormatSiHz(_fltFc2)) : ""));
            }
            else if (_fltCustomB != null)
            {
                sb.AppendLine("Type: Custom Rational b/a (len(b)=" + _fltCustomB.Length + ", len(a)=" + _fltCustomA.Length + ")");
            }
            if (_fltHwMetrics != null)
            {
                sb.AppendLine("FPGA HW: " + _fltHwMetrics.Recommendation);
            }
            FilterSummaryBox.Text = sb.ToString();
        }

        private FixedPointFormat ReadFilterFixedPoint()
        {
            int w = 16, f = 15;
            int.TryParse(FltWordBitsBox != null ? FltWordBitsBox.Text.Trim() : "16", NumberStyles.Integer, CultureInfo.InvariantCulture, out w);
            int.TryParse(FltFracBitsBox != null ? FltFracBitsBox.Text.Trim() : "15", NumberStyles.Integer, CultureInfo.InvariantCulture, out f);
            w = Math.Max(4, Math.Min(48, w));
            f = Math.Max(0, Math.Min(46, f));
            return new FixedPointFormat
            {
                WordBits = w,
                FractionalBits = f,
                Signed = true,
                Round = FltTruncCheck != null && FltTruncCheck.IsChecked == true ? FixedRoundMode.Trunc : FixedRoundMode.Nearest
            };
        }

        private string BuildFilterExportString(out string ext)
        {
            int targetIdx = FltExportTargetCombo != null ? FltExportTargetCombo.SelectedIndex : 0;
            ExportTarget target = ExportTarget.XilinxCoe;
            bool bram = false;
            ext = ".coe";
            switch (targetIdx)
            {
                case 0: target = ExportTarget.XilinxCoe; bram = false; ext = ".coe"; break;
                case 1: target = ExportTarget.XilinxCoe; bram = true; ext = ".coe"; break;
                case 2: target = ExportTarget.MatlabFcf; ext = ".fcf"; break;
                case 3: target = ExportTarget.PlainCsv; ext = ".txt"; break;
                case 4: target = ExportTarget.CHeaderCmsisDsp; ext = ".h"; break;
                case 5: target = ExportTarget.CHeaderPlain; ext = ".h"; break;
                case 6: target = ExportTarget.PythonArray; ext = ".py"; break;
            }

            int radix = 10;
            if (FltRadixCombo != null)
            {
                if (FltRadixCombo.SelectedIndex == 1) radix = 16;
                else if (FltRadixCombo.SelectedIndex == 2) radix = 2;
            }

            SimNumberFormat csvFmt = SimNumberFormat.Float;
            if (FltCsvNumCombo != null)
            {
                if (FltCsvNumCombo.SelectedIndex == 1) csvFmt = SimNumberFormat.DecimalInt;
                else if (FltCsvNumCombo.SelectedIndex == 2) csvFmt = SimNumberFormat.Hex;
                else if (FltCsvNumCombo.SelectedIndex == 3) csvFmt = SimNumberFormat.BinaryInt;
            }

            string delim = ", ";
            if (FltDelimCombo != null)
            {
                switch (FltDelimCombo.SelectedIndex)
                {
                    case 1: delim = "\n"; break;
                    case 2: delim = " "; break;
                    case 3: delim = "\t"; break;
                    case 4: delim = "; "; break;
                    default: delim = ", "; break;
                }
            }

            bool quantOn = FltQuantEnableCheck != null && FltQuantEnableCheck.IsChecked == true;
            var opt = new FilterExportOptions
            {
                Target = target,
                FpFormat = quantOn ? ReadFilterFixedPoint() : null,
                CoeRadix = radix,
                CoeBlockMemoryFormat = bram,
                CsvNumberFormat = csvFmt,
                Delimiter = delim,
                NormalizeToUnity = FltNormalizeCheck != null && FltNormalizeCheck.IsChecked == true,
                SampleRateHz = _fltFs,
                IncludeHeader = true
            };

            if (_fltFirTaps != null) return FilterCoefficientExporter.ExportFir(_fltFirTaps, opt);
            if (_fltSos != null) return FilterCoefficientExporter.ExportSos(_fltSos, opt);
            if (_fltCustomB != null) return FilterCoefficientExporter.ExportFir(_fltCustomB, opt);
            throw new InvalidOperationException("Design a filter first.");
        }

        private void OnExportFilterCoeffs(object sender, RoutedEventArgs e)
        {
            try
            {
                string ext;
                string txt = BuildFilterExportString(out ext);
                var dlg = new SaveFileDialog
                {
                    Title = "Export Filter Coefficients (Vivado / MATLAB / C)",
                    DefaultExt = ext,
                    FileName = "filter_coeffs" + ext,
                    Filter = "Filter Export (*" + ext + ")|*" + ext + "|Xilinx COE (*.coe)|*.coe|MATLAB FCF (*.fcf)|*.fcf|Text/CSV (*.txt;*.csv)|*.txt;*.csv|C Header (*.h)|*.h|All files (*.*)|*.*"
                };
                if (dlg.ShowDialog(this) != true) return;
                File.WriteAllText(dlg.FileName, txt, new UTF8Encoding(false));
                GlobalHintText.Text = "Exported filter coefficients -> " + IOPath.GetFileName(dlg.FileName);
            }
            catch (Exception ex) { GlobalHintText.Text = "Export failed: " + ex.Message; }
        }

        private void OnCopyFilterCoeffs(object sender, RoutedEventArgs e)
        {
            try
            {
                string ext;
                string txt = BuildFilterExportString(out ext);
                Clipboard.SetText(txt);
                GlobalHintText.Text = "Copied formatted filter coefficients (" + ext + ") to clipboard.";
            }
            catch (Exception ex) { GlobalHintText.Text = "Copy failed: " + ex.Message; }
        }

        private void OnSendFilterToVerify(object sender, RoutedEventArgs e)
        {
            VfyFsBox.Text = _fltFs.ToString("0.###", CultureInfo.InvariantCulture);
            MainTabs.SelectedItem = VfyTabItem;
            BuildVerifyStimulus();
            GlobalHintText.Text = "Active filter loaded into Verification tab. Export stimulus for Vivado or test with Sim Q15 Target.";
        }

        // ==================================================================
        // TAB 3: VIVADO FILTER VERIFICATION + DECONVOLUTION + A/B HISTORY
        // ==================================================================
        private void OnBuildVerifyStimulus(object sender, RoutedEventArgs e)
        {
            BuildVerifyStimulus();
        }

        private void BuildVerifyStimulus()
        {
            int n = 1024;
            double fs = _fltFs;
            if (!int.TryParse(VfyNBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 16 || n > 262144) n = 1024;
            if (!double.TryParse(VfyFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs) || !(fs > 0.0)) fs = _fltFs;
            _vfyFs = fs;

            int src = VfyStimSourceCombo != null ? VfyStimSourceCombo.SelectedIndex : 0;
            if (src == 5 && _bridgePayload != null && _bridgePayload.Primary != null && _bridgePayload.Primary.Length >= 8)
            {
                _vfyInput = (double[])_bridgePayload.Primary.Clone();
                _vfyFs = _bridgePayload.SampleRateHz;
                VfyFileStatusText.Text = "Using Signal Lab stimulus (" + _vfyInput.Length + " samples @ " + FormatSiHz(_vfyFs) + ").";
                return;
            }

            var x = new double[n];
            double dt = 1.0 / fs;
            if (src == 0)
            {
                double f1 = Math.Max(50.0, _fltFc1 * 0.35);
                double f2 = Math.Min(fs * 0.45, Math.Max(f1 * 2.0, _fltFc1 * 1.8));
                double f3 = Math.Min(fs * 0.47, Math.Max(f2 * 1.2, _fltFc1 * 2.5));
                for (int i = 0; i < n; i++)
                {
                    double t = i * dt;
                    x[i] = 0.55 * Math.Sin(2.0 * Math.PI * f1 * t)
                         + 0.30 * Math.Sin(2.0 * Math.PI * f2 * t)
                         + 0.15 * Math.Sin(2.0 * Math.PI * f3 * t);
                }
            }
            else if (src == 1)
            {
                double f0 = Math.Max(20.0, fs * 0.002);
                double f1 = fs * 0.45;
                double totalT = n * dt;
                double k = Math.Log(f1 / f0) / Math.Max(totalT, 1e-9);
                for (int i = 0; i < n; i++)
                {
                    double t = i * dt;
                    x[i] = 0.85 * Math.Sin(2.0 * Math.PI * f0 * (Math.Exp(k * t) - 1.0) / k);
                }
            }
            else if (src == 2)
            {
                for (int i = 0; i < n; i++) x[i] = i < n / 8 ? 0.0 : ((i / Math.Max(16, n / 8)) % 2 == 0 ? 0.8 : -0.8);
            }
            else if (src == 3)
            {
                x[Math.Min(4, n - 1)] = 1.0;
            }
            else
            {
                var rng = new Random(1337);
                for (int i = 0; i < n; i++) x[i] = 0.6 * (2.0 * rng.NextDouble() - 1.0);
            }

            _vfyInput = x;
            MarkVerifyTargetStaleIfPresent("Verification stimulus rebuilt.");
            VfyFileStatusText.Text = "Stimulus ready (" + n.ToString("N0", CultureInfo.InvariantCulture) + " samples @ " + FormatSiHz(fs) + ").";
        }

        private string ComputeVerifyContextSig()
        {
            double inHash = 0.0;
            if (_vfyInput != null)
            {
                for (int i = 0; i < _vfyInput.Length; i += Math.Max(1, _vfyInput.Length / 32))
                    inHash = inHash * 1.00013 + _vfyInput[i] * (i + 1);
            }
            int tapCount = _fltFirTaps != null ? _fltFirTaps.Length : (_fltSos != null ? _fltSos.SectionCount * 6 : (_fltCustomB != null ? _fltCustomB.Length : 0));
            FixedPointFormat fp = ReadVerifyFp();
            return string.Format(CultureInfo.InvariantCulture,
                "{0}|{1:G6}|{2:G8}|{3:G6}|{4:G6}|{5}|{6}|{7}.{8}",
                _vfyInput != null ? _vfyInput.Length : 0, _vfyFs, inHash,
                _fltFs, _fltFc1, _fltPassType, tapCount, fp.WordBits, fp.FractionalBits);
        }

        private void MarkVerifyTargetStaleIfPresent(string reason)
        {
            if (_vfyVivadoOut != null && _vfyVivadoOut.Length > 0 && !string.IsNullOrEmpty(_vfyTargetContextSig))
            {
                string cur = ComputeVerifyContextSig();
                if (!string.Equals(cur, _vfyTargetContextSig, StringComparison.Ordinal) && VfyFileStatusText != null)
                    VfyFileStatusText.Text = "STALE TARGET: " + reason + " Reload or re-simulate Vivado target before verifying.";
            }
        }

        private void OnImportVerifyStimulus(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Import Stimulus Vector File",
                Filter = "Vector files (*.txt;*.csv;*.mem;*.coe)|*.txt;*.csv;*.mem;*.coe|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string txt = File.ReadAllText(dlg.FileName);
                SimImportResult res = dlg.FileName.EndsWith(".coe", StringComparison.OrdinalIgnoreCase)
                    ? SimDataImporter.ImportCoe(txt)
                    : SimDataImporter.Import(txt, null);
                if (res.Y.Length < 8) { VfyFileStatusText.Text = "Imported file has fewer than 8 samples."; return; }
                _vfyInput = res.Y;
                VfyNBox.Text = _vfyInput.Length.ToString(CultureInfo.InvariantCulture);
                VfyFileStatusText.Text = "Imported stimulus: " + _vfyInput.Length.ToString("N0", CultureInfo.InvariantCulture) + " samples.";
            }
            catch (Exception ex) { VfyFileStatusText.Text = "Stimulus import failed: " + ex.Message; }
        }

        private void OnExportVerifyStimulus(object sender, RoutedEventArgs e)
        {
            if (_vfyInput == null || _vfyInput.Length < 8) BuildVerifyStimulus();
            var dlg = new SaveFileDialog
            {
                Title = "Export Stimulus for Vivado Testbench",
                DefaultExt = ".mem",
                FileName = "vivado_stimulus.mem",
                Filter = "Vivado Hex ($readmemh) (*.mem)|*.mem|Plain Float TXT (*.txt)|*.txt|CSV (*.csv)|*.csv|Xilinx COE (*.coe)|*.coe|VHDL Array (*.vhd)|*.vhd"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                FixedPointFormat fp = ReadVerifyFp();
                var opt = new SignalExportOptions
                {
                    FpFmt = fp,
                    SampleRateHz = _vfyFs,
                    IncludeHeader = true,
                    Format = SimExportFileFormat.VerilogMemory,
                    NumFmt = SimNumberFormat.Hex
                };
                string ext = IOPath.GetExtension(dlg.FileName).ToLowerInvariant();
                if (ext == ".txt") { opt.Format = SimExportFileFormat.PlainColumn; opt.NumFmt = SimNumberFormat.Float; }
                else if (ext == ".csv") { opt.Format = SimExportFileFormat.CsvTwoColumn; opt.NumFmt = SimNumberFormat.Float; }
                else if (ext == ".coe") { opt.Format = SimExportFileFormat.XilinxCoe; opt.NumFmt = SimNumberFormat.Hex; }
                else if (ext == ".vhd") { opt.Format = SimExportFileFormat.VhdlArray; }

                File.WriteAllText(dlg.FileName, SimDataExporter.Export(_vfyInput, opt), new UTF8Encoding(false));
                VfyFileStatusText.Text = "Exported stimulus -> " + IOPath.GetFileName(dlg.FileName) + " (" + _vfyInput.Length + " samples).";
            }
            catch (Exception ex) { VfyFileStatusText.Text = "Export failed: " + ex.Message; }
        }

        private void OnImportVivadoFilterOutput(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Load Vivado Simulation Output File",
                Filter = "Simulation outputs (*.txt;*.csv;*.out;*.log;*.mem;*.coe)|*.txt;*.csv;*.out;*.log;*.mem;*.coe|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string txt = File.ReadAllText(dlg.FileName);
                SimImportResult res;
                if (dlg.FileName.EndsWith(".coe", StringComparison.OrdinalIgnoreCase))
                {
                    FixedPointFormat fp = ReadVerifyFp();
                    res = SimDataImporter.ImportCoe(txt, fp.WordBits, fp.FractionalBits, true);
                }
                else
                {
                    SimImportOptions opt = BuildVerifyImportOptions(txt);
                    res = SimDataImporter.Import(txt, opt);
                }
                if (res.Y.Length < 8)
                {
                    VfyFileStatusText.Text = "Loaded only " + res.Y.Length + " valid rows (" + res.WarningLines.Length + " warnings). Check delimiter / number format.";
                    return;
                }
                double scale = 1.0;
                if (!double.TryParse(VfyScaleBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out scale) || scale == 0.0)
                    scale = 1.0;
                if (Math.Abs(scale - 1.0) > 1e-12)
                    for (int i = 0; i < res.Y.Length; i++) res.Y[i] *= scale;

                _vfyVivadoOut = res.Y;
                _vfySourceLabel = IOPath.GetFileName(dlg.FileName);
                _vfyTargetContextSig = ComputeVerifyContextSig();
                VfyFileStatusText.Text = "Loaded " + res.LinesParsed.ToString("N0", CultureInfo.InvariantCulture)
                    + " Vivado output samples from " + _vfySourceLabel
                    + (res.WarningLines.Length > 0 ? (" (" + res.WarningLines.Length + " skipped lines)") : "") + ".";
                RunFilterVerification();
            }
            catch (Exception ex) { VfyFileStatusText.Text = "Vivado import failed: " + ex.Message; }
        }

        private void OnSimulateTargetFilter(object sender, RoutedEventArgs e)
        {
            EnsureFilterDesigned();
            if (_vfyInput == null || _vfyInput.Length < 8) BuildVerifyStimulus();
            double[] ideal = ComputeReferenceFilterOutput(_vfyInput, false);
            if (ideal == null) return;

            int delay = 4;
            var target = new double[ideal.Length];
            FixedPointFormat fp = ReadVerifyFp();
            double scale = Math.Pow(2.0, fp.FractionalBits);
            for (int i = delay; i < ideal.Length; i++)
                target[i] = Math.Round(ideal[i - delay] * scale) / scale;

            _vfyVivadoOut = target;
            _vfySourceLabel = "Sim Q" + (fp.WordBits - fp.FractionalBits) + "." + fp.FractionalBits + " (lag=" + delay + ")";
            _vfyTargetContextSig = ComputeVerifyContextSig();
            VfyFileStatusText.Text = "Simulated FPGA target output (" + _vfySourceLabel + ").";
            RunFilterVerification();
            AnnounceSim("Tab 5 Vivado Filter Target simulated: " + _vfySourceLabel);
        }

        private void OnRunFilterVerification(object sender, RoutedEventArgs e)
        {
            RunFilterVerification();
        }

        private void RunFilterVerification()
        {
            if (_vfyInput == null || _vfyInput.Length < 8) BuildVerifyStimulus();
            if (_vfyVivadoOut == null || _vfyVivadoOut.Length < 8)
            {
                VfyFileStatusText.Text = "Load a Vivado output file (or click 'Sim Q15 Target') first.";
                return;
            }
            double[] refOut = ComputeReferenceFilterOutput(_vfyInput, false);
            double[] qRefOut = ComputeReferenceFilterOutput(_vfyInput, true);
            if (refOut == null) return;

            string curSig = ComputeVerifyContextSig();
            bool isStale = !string.IsNullOrEmpty(_vfyTargetContextSig)
                && !string.Equals(curSig, _vfyTargetContextSig, StringComparison.Ordinal);

            bool autoAlign = VfyAutoAlignCheck == null || VfyAutoAlignCheck.IsChecked == true;
            _vfyReport = VivadoVerificationEngine.VerifyFilterWithVivado(
                _vfyInput, refOut, _vfyVivadoOut, _vfyFs, autoAlign, qRefOut, _fltFc1, _fltPassType);

            if (isStale)
            {
                _vfyReport.Verdict = VerdictStatus.Suspect;
                _vfyReport.Findings.Insert(0, "STALE TARGET: Stimulus, sample rate, Q-format, or Tab 2 filter changed after loading target output. Re-export stimulus and reload Vivado output.");
                VfyFileStatusText.Text = "STALE TARGET WARNING: input/filter modified since target load (" + _vfySourceLabel + ").";
            }

            _vfyRunCounter++;
            if (VfyHistoryList != null)
            {
                string sqnrStr = double.IsInfinity(_vfyReport.SqnrDb) ? ">140" : _vfyReport.SqnrDb.ToString("F1", CultureInfo.InvariantCulture);
                string entry = string.Format(CultureInfo.InvariantCulture,
                    "#{0} {1} | lag={2} | SQNR={3}dB | ENOB={4:F1}b | x{5:F3} | {6}",
                    _vfyRunCounter, _vfySourceLabel, _vfyReport.MeasuredLatencySamples,
                    sqnrStr, _vfyReport.EnobBits, _vfyReport.GainScaleRatio,
                    _vfyReport.Verdict.ToString().ToUpperInvariant());
                VfyHistoryList.Items.Insert(0, entry);
            }

            RenderVerificationChartsAndReport();
        }

        private void OnClearVfyHistory(object sender, RoutedEventArgs e)
        {
            if (VfyHistoryList != null) VfyHistoryList.Items.Clear();
            _vfyRunCounter = 0;
        }

        private void OnVfySpecModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && _vfyReport != null) RenderVerificationSpecChart();
        }

        private double[] ComputeReferenceFilterOutput(double[] input, bool quantized)
        {
            if (_fltFirTaps != null)
            {
                double[] taps = (quantized && _fltQuantTaps != null) ? _fltQuantTaps : _fltFirTaps;
                return FilterVerifier.RunReference(taps, input);
            }
            if (_fltSos != null)
            {
                SosFilter sos = (quantized && _fltQuantSos != null) ? _fltQuantSos : _fltSos;
                return FilterVerifier.RunReference(sos, input);
            }
            if (_fltCustomB != null && _fltCustomA != null)
                return RationalFilter.Apply(input, _fltCustomB, _fltCustomA);
            GlobalHintText.Text = "Design a filter in Tab 2 before running verification.";
            return null;
        }

        private void OnVfyLayerToggle(object sender, RoutedEventArgs e)
        {
            if (_vfyReport == null) return;
            VfyTimeChart.SetLineVisible(0, VfyShowInCheck.IsChecked == true);
            VfyTimeChart.SetLineVisible(2, VfyShowRefCheck.IsChecked == true);
            VfyTimeChart.SetLineVisible(1, VfyShowVivCheck.IsChecked == true);
            VfyTimeChart.SetLineVisible(3, VfyShowErrCheck.IsChecked == true);
        }

        private void RenderVerificationChartsAndReport()
        {
            if (_vfyReport == null) return;
            VivadoFilterVerificationReport r = _vfyReport;

            VfyTimeChart.ClearAll();
            VfyTimeChart.SetParametricData(0, r.TimeSeconds, r.AlignedInput);
            VfyTimeChart.SetParametricData(2, r.TimeSeconds, r.AlignedRef);
            VfyTimeChart.SetParametricData(1, r.TimeSeconds, r.AlignedVivado);
            VfyTimeChart.SetParametricData(3, r.TimeSeconds, r.ResidualError);
            OnVfyLayerToggle(null, null);
            VfyTimeChart.ZoomExtents();

            RenderVerificationSpecChart();

            PaintVerdictBadge(VfyVerdictBadge, VfyVerdictText, r.Verdict,
                "VERDICT: " + r.Verdict.ToString().ToUpperInvariant() + "  (SQNR "
                + (double.IsInfinity(r.SqnrDb) ? ">140" : r.SqnrDb.ToString("F1", CultureInfo.InvariantCulture)) + " dB)");

            var sb = new StringBuilder();
            if (r.FaultTags.Count > 0)
                sb.AppendLine("FAULT TAGS: [" + string.Join(", ", r.FaultTags) + "]");
            sb.AppendLine("Aligned N=" + r.AlignedLength + " | Latency=" + r.MeasuredLatencySamples + " samp");
            sb.AppendLine("SQNR: " + (double.IsInfinity(r.SqnrDb) ? ">140" : r.SqnrDb.ToString("F2", CultureInfo.InvariantCulture))
                + " dB  |  ENOB: " + r.EnobBits.ToString("F2", CultureInfo.InvariantCulture) + " bits");
            sb.AppendLine("RMSE: " + r.Rmse.ToString("G4", CultureInfo.InvariantCulture)
                + "  |  MaxErr: " + r.MaxAbsError.ToString("G4", CultureInfo.InvariantCulture)
                + "  |  r: " + r.Correlation.ToString("F6", CultureInfo.InvariantCulture));
            sb.AppendLine("Scale Ratio: " + r.GainScaleRatio.ToString("F4", CultureInfo.InvariantCulture)
                + "x  |  Spur Peak: " + r.SpuriousPeakDbfs.ToString("F1", CultureInfo.InvariantCulture)
                + " dBFS @ " + FormatSiHz(r.SpuriousFreqHz));
            if (!double.IsNaN(r.RefCutoff3DbHz) || !double.IsNaN(r.VivadoCutoff3DbHz))
            {
                sb.AppendLine("Cutoff (-3dB): Ref=" + (double.IsNaN(r.RefCutoff3DbHz) ? "-" : FormatSiHz(r.RefCutoff3DbHz))
                    + " vs Vivado=" + (double.IsNaN(r.VivadoCutoff3DbHz) ? "-" : FormatSiHz(r.VivadoCutoff3DbHz)));
            }
            if (!double.IsNaN(r.RefStopbandDb) || !double.IsNaN(r.VivadoStopbandDb))
            {
                sb.AppendLine("Stopband Avg: Ref=" + r.RefStopbandDb.ToString("F1", CultureInfo.InvariantCulture)
                    + " dB vs Vivado=" + r.VivadoStopbandDb.ToString("F1", CultureInfo.InvariantCulture) + " dB");
            }
            if (r.Strengths.Count > 0)
            {
                sb.AppendLine("[+] STRENGTHS:");
                for (int i = 0; i < r.Strengths.Count; i++) sb.AppendLine("  * " + r.Strengths[i]);
            }
            if (r.Findings.Count > 0)
            {
                sb.AppendLine("[!] WEAKNESSES / DIAGNOSTICS:");
                for (int i = 0; i < r.Findings.Count; i++) sb.AppendLine("  * " + r.Findings[i]);
            }
            VfyReportBox.Text = sb.ToString();
        }

        private void RenderVerificationSpecChart()
        {
            if (_vfyReport == null) return;
            VivadoFilterVerificationReport r = _vfyReport;
            int mode = VfySpecModeCombo != null ? VfySpecModeCombo.SelectedIndex : 0;
            if (mode == 2)
            {
                RenderVerifyHistogram();
                return;
            }
            bool transferMode = mode == 1;
            VfySpecChart.ClearAll();
            VfySpecChart.SetGapMode(3, false);
            VfySpecChart.SetScatterMode(5, false);
            if (transferMode)
            {
                VfySpecChart.SetAxisStyle("Frequency (Hz)", "Transfer |H(f)| (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                VfySpecChart.SetParametricData(2, r.FreqHz, r.RefTransferDb);
                VfySpecChart.SetParametricData(1, r.FreqHz, r.VivadoTransferDb);
                VfySpecLegendText.Text = "■ Ref |H(f)|  ■ Vivado Deconvolved |H(f)|";
            }
            else
            {
                VfySpecChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                VfySpecChart.SetParametricData(0, r.FreqHz, r.InputSpectrumDb);
                VfySpecChart.SetParametricData(2, r.FreqHz, r.RefSpectrumDb);
                VfySpecChart.SetParametricData(1, r.FreqHz, r.VivadoSpectrumDb);
                VfySpecChart.SetParametricData(3, r.FreqHz, r.ErrorSpectrumDb);
                VfySpecLegendText.Text = "■ Input  ■ SW Ref  ■ Vivado  ■ Error";
            }
            VfySpecChart.ZoomExtents();
        }

        private FixedPointFormat ReadVerifyFp()
        {
            int w = 18, f = 17;
            int.TryParse(VfyWordBitsBox != null ? VfyWordBitsBox.Text.Trim() : "18", NumberStyles.Integer, CultureInfo.InvariantCulture, out w);
            int.TryParse(VfyFracBitsBox != null ? VfyFracBitsBox.Text.Trim() : "17", NumberStyles.Integer, CultureInfo.InvariantCulture, out f);
            return new FixedPointFormat { WordBits = Math.Max(2, Math.Min(48, w)), FractionalBits = Math.Max(0, Math.Min(46, f)), Signed = true };
        }

        private SimImportOptions BuildVerifyImportOptions(string rawText)
        {
            int dIdx = VfyImpDelimCombo != null ? VfyImpDelimCombo.SelectedIndex : 0;
            SimImportOptions opt = dIdx == 0 ? SimDataImporter.AutoDetect(rawText) : new SimImportOptions();
            if (dIdx == 1) opt.Delimiter = " ";
            else if (dIdx == 2) opt.Delimiter = ",";
            else if (dIdx == 3) opt.Delimiter = "\t";
            else if (dIdx == 4) opt.Delimiter = ";";

            int nIdx = VfyImpNumCombo != null ? VfyImpNumCombo.SelectedIndex : 0;
            opt.NumFmt = nIdx == 1 ? SimNumberFormat.DecimalInt : (nIdx == 2 ? SimNumberFormat.Hex : (nIdx == 3 ? SimNumberFormat.BinaryInt : SimNumberFormat.Float));
            opt.FpFmt = ReadVerifyFp();

            int yCol = 0, skip = 0;
            int.TryParse(VfyYColBox != null ? VfyYColBox.Text.Trim() : "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out yCol);
            int.TryParse(VfySkipRowsBox != null ? VfySkipRowsBox.Text.Trim() : "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out skip);
            if (dIdx != 0) opt.YColumn = Math.Max(0, yCol);
            else if (yCol > 0) opt.YColumn = yCol;
            opt.XColumn = -1;
            opt.SkipRows = Math.Max(0, skip);
            return opt;
        }

        // ==================================================================
        // TAB 4: FFT / IFFT, XFFT SCALE_SCH OPTIMIZER & GOERTZEL / TSDFT
        // ==================================================================
        private void OnRunXfftRef(object sender, RoutedEventArgs e)
        {
            RunXfftReference();
        }

        private void BuildXfftStimulusIfNeeded(int nfft, double fs)
        {
            int src = XfftSourceCombo != null ? XfftSourceCombo.SelectedIndex : 0;
            if (src == 2 && _bridgePayload != null && _bridgePayload.Primary != null && _bridgePayload.Primary.Length >= 8)
            {
                _xfftInRe = new double[nfft];
                _xfftInIm = new double[nfft];
                int copy = Math.Min(nfft, _bridgePayload.Primary.Length);
                Array.Copy(_bridgePayload.Primary, _xfftInRe, copy);
                if (_bridgePayload.Secondary != null && _bridgePayload.Secondary.Length >= copy)
                    Array.Copy(_bridgePayload.Secondary, _xfftInIm, copy);
                return;
            }

            _xfftInRe = new double[nfft];
            _xfftInIm = new double[nfft];
            double dt = 1.0 / fs;
            if (src == 1)
            {
                double f0 = Math.Round(nfft * 0.125) * fs / nfft;
                for (int i = 0; i < nfft; i++)
                {
                    double ph = 2.0 * Math.PI * f0 * i * dt;
                    _xfftInRe[i] = 0.75 * Math.Cos(ph);
                    _xfftInIm[i] = 0.75 * Math.Sin(ph);
                }
            }
            else
            {
                double f1 = Math.Round(nfft * 0.08) * fs / nfft;
                double f2 = Math.Round(nfft * 0.22) * fs / nfft;
                for (int i = 0; i < nfft; i++)
                {
                    double t = i * dt;
                    _xfftInRe[i] = 0.65 * Math.Sin(2.0 * Math.PI * f1 * t) + 0.25 * Math.Sin(2.0 * Math.PI * f2 * t);
                }
            }
        }

        private void RunXfftReference()
        {
            int nfft = ReadSelectedNfft();
            double fs = 48000.0;
            if (!double.TryParse(XfftFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs) || !(fs > 0.0)) fs = 48000.0;
            _xfftFs = fs;
            BuildXfftStimulusIfNeeded(nfft, fs);

            bool isInv = XfftModeCombo != null && XfftModeCombo.SelectedIndex == 1;
            WindowKind win = ReadXfftWindow();

            bool hasTarget = _xfftVivOutRe != null && _xfftVivOutRe.Length == nfft;
            double[] targetRe = _xfftVivOutRe;
            double[] targetIm = _xfftVivOutIm;
            if (!hasTarget)
            {
                targetRe = (double[])_xfftInRe.Clone();
                targetIm = (double[])_xfftInIm.Clone();
                if (!isInv && win != WindowKind.Rect)
                {
                    for (int i = 0; i < nfft; i++)
                    {
                        double w = WindowFunctions.Value(win, i, nfft);
                        targetRe[i] *= w;
                        targetIm[i] *= w;
                    }
                }
                if (isInv) FftEngine.Inverse(targetRe, targetIm);
                else FftEngine.Forward(targetRe, targetIm);
            }

            _xfftReport = VivadoVerificationEngine.VerifyFftWithVivado(
                _xfftInRe, _xfftInIm, targetRe, targetIm, fs, isInv, win,
                hasTarget && XfftBitRevCheck != null && XfftBitRevCheck.IsChecked == true,
                !hasTarget || XfftAutoScaleCheck == null || XfftAutoScaleCheck.IsChecked == true);

            if (!hasTarget)
            {
                _xfftReport.Verdict = VerdictStatus.Suspect;
                _xfftReport.Strengths.Clear();
                _xfftReport.Findings.Clear();
                _xfftReport.Findings.Add("No Vivado XFFT target output loaded — showing IEEE-754 reference spectrum only.");
            }
            if (XfftSourceCombo != null && XfftSourceCombo.SelectedIndex == 2 && _bridgePayload != null)
            {
                if (Math.Abs(fs - _bridgePayload.SampleRateHz) > 0.5)
                    _xfftReport.Findings.Add(string.Format(CultureInfo.InvariantCulture,
                        "WARNING: Bridge payload Fs={0:0.###} Hz was overridden to {1:0.###} Hz without resampling; frequency axis is scaled.",
                        _bridgePayload.SampleRateHz, fs));
                _xfftReport.Findings.Add("Bridge payload metadata: layout=" + _bridgePayload.ChannelLayout + ", units=" + _bridgePayload.Units + ".");
            }

            RenderXfftChartsAndReport(hasTarget);
        }

        private void OnOptimizeXfftScaleSch(object sender, RoutedEventArgs e)
        {
            int nfft = ReadSelectedNfft();
            double fs = 48000.0;
            if (!double.TryParse(XfftFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs) || !(fs > 0.0)) fs = 48000.0;
            BuildXfftStimulusIfNeeded(nfft, fs);
            bool isInv = XfftModeCombo != null && XfftModeCombo.SelectedIndex == 1;
            FixedPointFormat fp = ReadXfftFp();

            _xfftLastScaleSch = DspLabAdvancedEngine.SimulateXfftScaleSchedule(_xfftInRe, _xfftInIm, fp.WordBits, isInv);
            var sb = new StringBuilder();
            sb.AppendLine(_xfftLastScaleSch.Summary);
            sb.Append("Stage shifts: [");
            for (int i = 0; i < _xfftLastScaleSch.Stages; i++)
                sb.Append((i > 0 ? "," : "") + _xfftLastScaleSch.StageShifts[i]);
            sb.AppendLine("]");
            sb.Append("Stage peaks:  ");
            for (int i = 0; i < _xfftLastScaleSch.Stages; i++)
                sb.Append((i > 0 ? " " : "") + _xfftLastScaleSch.StageMaxAbs[i].ToString("F2", CultureInfo.InvariantCulture));
            XfftAdvancedBox.Text = sb.ToString();
            XfftStatusText.Text = "Computed optimal Vivado SCALE_SCH = " + _xfftLastScaleSch.ScaleSchRadix4Text
                + " (0x" + _xfftLastScaleSch.ScaleSchMask.ToString("X", CultureInfo.InvariantCulture) + ").";
        }

        private void OnRunGoertzel(object sender, RoutedEventArgs e)
        {
            int nfft = ReadSelectedNfft();
            double fs = 48000.0;
            if (!double.TryParse(XfftFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs) || !(fs > 0.0)) fs = 48000.0;
            BuildXfftStimulusIfNeeded(nfft, fs);

            double fTarget = 3875.0;
            if (!double.TryParse(GoertzelFreqBox != null ? GoertzelFreqBox.Text.Trim() : "3875", NumberStyles.Float, CultureInfo.InvariantCulture, out fTarget)
                || !(fTarget > 0.0) || fTarget >= fs * 0.5)
            {
                fTarget = fs * 0.08;
            }
            GoertzelToneResult g = DspLabAdvancedEngine.ComputeGoertzelAndScalloping(_xfftInRe, fs, fTarget);
            var sb = new StringBuilder();
            sb.AppendLine("Goertzel @ " + FormatSiHz(g.TargetHz) + ": Mag=" + g.Magnitude.ToString("F4", CultureInfo.InvariantCulture)
                + " (" + g.MagnitudeDb.ToString("F2", CultureInfo.InvariantCulture) + " dB), Phase=" + g.PhaseDeg.ToString("F2", CultureInfo.InvariantCulture) + " deg");
            sb.AppendLine("Nearest Bin #" + g.NearestFftBin + " (" + FormatSiHz(g.NearestFftBinHz) + "):");
            sb.AppendLine("  Rect=" + g.FftRectMagDb.ToString("F2", CultureInfo.InvariantCulture) + "dB (scallop " + g.RectScallopingLossDb.ToString("F2", CultureInfo.InvariantCulture)
                + "dB) | Hann=" + g.FftHannMagDb.ToString("F2", CultureInfo.InvariantCulture) + "dB (scallop " + g.HannScallopingLossDb.ToString("F2", CultureInfo.InvariantCulture) + "dB)");
            sb.Append("  BH=" + g.FftBhMagDb.ToString("F2", CultureInfo.InvariantCulture)
                + "dB | FlatTop=" + g.FftFlatTopMagDb.ToString("F2", CultureInfo.InvariantCulture) + "dB (err " + g.FlatTopErrorDb.ToString("F2", CultureInfo.InvariantCulture) + "dB)");
            XfftAdvancedBox.Text = sb.ToString();
        }

        private void OnGenerateXfftTestbench(object sender, RoutedEventArgs e)
        {
            int nfft = ReadSelectedNfft();
            bool isInv = XfftModeCombo != null && XfftModeCombo.SelectedIndex == 1;
            FixedPointFormat fp = ReadXfftFp();
            if (_xfftLastScaleSch == null || _xfftLastScaleSch.Nfft != nfft)
                OnOptimizeXfftScaleSch(null, null);
            int mask = _xfftLastScaleSch != null ? _xfftLastScaleSch.ScaleSchMask : 0;
            string tb = VivadoTestbenchGenerator.GenerateXfftTestbenchVerilog(
                "xfft_0", "xfft_input_" + nfft + ".mem", "vivado_xfft_out.txt", nfft, fp.WordBits, isInv, mask, 100.0);

            var dlg = new SaveFileDialog
            {
                Title = "Save Vivado AXI4-Stream XFFT Testbench (.v)",
                DefaultExt = ".v",
                FileName = "tb_xfft_0_" + nfft + ".v",
                Filter = "Verilog Testbench (*.v;*.sv)|*.v;*.sv|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            File.WriteAllText(dlg.FileName, tb, new UTF8Encoding(false));
            XfftStatusText.Text = "Saved Vivado XFFT AXI-Stream Testbench -> " + IOPath.GetFileName(dlg.FileName);
        }

        private void OnExportXfftStimulus(object sender, RoutedEventArgs e)
        {
            int nfft = ReadSelectedNfft();
            double fs = 48000.0;
            if (!double.TryParse(XfftFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs) || !(fs > 0.0)) fs = 48000.0;
            BuildXfftStimulusIfNeeded(nfft, fs);

            var dlg = new SaveFileDialog
            {
                Title = "Export Vivado XFFT Stimulus ($readmemh Packed {Im, Re} or CSV)",
                DefaultExt = ".mem",
                FileName = "xfft_input_" + nfft + ".mem",
                Filter = "Vivado XFFT Packed Hex {Im,Re} (*.mem)|*.mem|2-Col Re/Im CSV (*.csv)|*.csv|TXT (*.txt)|*.txt"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                FixedPointFormat fp = ReadXfftFp();
                string ext = IOPath.GetExtension(dlg.FileName).ToLowerInvariant();
                string content = ext == ".mem"
                    ? SimDataExporter.ExportComplexXfftHex(_xfftInRe, _xfftInIm, fp, true, fs)
                    : SimDataExporter.ExportMulti(new[] { _xfftInRe, _xfftInIm }, new SignalExportOptions
                    {
                        Format = ext == ".csv" ? SimExportFileFormat.CsvMultiColumn : SimExportFileFormat.PlainColumn,
                        Delimiter = ext == ".csv" ? "," : " ",
                        NumFmt = SimNumberFormat.Float,
                        SampleRateHz = fs
                    });
                File.WriteAllText(dlg.FileName, content, new UTF8Encoding(false));
                XfftStatusText.Text = "Exported XFFT stimulus (" + nfft + " pts) -> " + IOPath.GetFileName(dlg.FileName);
            }
            catch (Exception ex) { XfftStatusText.Text = "Export failed: " + ex.Message; }
        }

        private void OnImportXfftOutput(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Load Vivado XFFT Simulation Output",
                Filter = "XFFT Outputs (*.txt;*.csv;*.mem;*.out;*.log)|*.txt;*.csv;*.mem;*.out;*.log|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string txt = File.ReadAllText(dlg.FileName);
                int shape = XfftOutShapeCombo != null ? XfftOutShapeCombo.SelectedIndex : 0;
                FixedPointFormat fp = ReadXfftFp();
                SimImportResult res;
                if (shape == 1)
                {
                    res = SimDataImporter.ImportVivadoXfftPackedHex(txt, fp.WordBits, fp.FractionalBits, true);
                    _xfftVivOutRe = res.Y;
                    _xfftVivOutIm = res.ExtraY.Length > 0 ? res.ExtraY[0] : new double[0];
                }
                else if (shape == 2)
                {
                    SimImportOptions opt = SimDataImporter.AutoDetect(txt);
                    opt.XColumn = -1;
                    opt.NumFmt = ReadXfftNumFmt();
                    opt.FpFmt = fp;
                    res = SimDataImporter.Import(txt, opt);
                    _xfftVivOutRe = res.Y;
                    _xfftVivOutIm = new double[0];
                }
                else
                {
                    SimImportOptions opt = SimDataImporter.AutoDetect(txt);
                    opt.XColumn = -1;
                    opt.YColumn = 0;
                    opt.ExtraChannels = new[] { 1 };
                    opt.NumFmt = ReadXfftNumFmt();
                    opt.FpFmt = fp;
                    res = SimDataImporter.Import(txt, opt);
                    _xfftVivOutRe = res.Y;
                    _xfftVivOutIm = res.ExtraY.Length > 0 ? res.ExtraY[0] : new double[0];
                }

                if (_xfftVivOutRe.Length < 4)
                {
                    XfftStatusText.Text = "Imported fewer than 4 XFFT rows; check Output Shape and Num Format.";
                    return;
                }
                XfftStatusText.Text = "Loaded " + _xfftVivOutRe.Length + " XFFT bins from " + IOPath.GetFileName(dlg.FileName);
                RunXfftReference();
            }
            catch (Exception ex) { XfftStatusText.Text = "XFFT import failed: " + ex.Message; }
        }

        private void OnSimulateXfftTarget(object sender, RoutedEventArgs e)
        {
            int nfft = ReadSelectedNfft();
            double fs = 48000.0;
            if (!double.TryParse(XfftFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs) || !(fs > 0.0)) fs = 48000.0;
            BuildXfftStimulusIfNeeded(nfft, fs);

            bool isInv = XfftModeCombo != null && XfftModeCombo.SelectedIndex == 1;
            WindowKind win = ReadXfftWindow();
            var re = (double[])_xfftInRe.Clone();
            var im = (double[])_xfftInIm.Clone();
            if (!isInv && win != WindowKind.Rect)
            {
                for (int i = 0; i < nfft; i++)
                {
                    double w = WindowFunctions.Value(win, i, nfft);
                    re[i] *= w;
                    im[i] *= w;
                }
            }
            if (isInv) FftEngine.Inverse(re, im);
            else FftEngine.Forward(re, im);

            FixedPointFormat fp = ReadXfftFp();
            double maxVal = 0.0;
            for (int i = 0; i < nfft; i++)
                maxVal = Math.Max(maxVal, Math.Max(Math.Abs(re[i]), Math.Abs(im[i])));
            double norm = maxVal > 1e-12 ? maxVal : 1.0;
            double scale = Math.Pow(2.0, fp.FractionalBits);
            for (int i = 0; i < nfft; i++)
            {
                re[i] = Math.Round((re[i] / norm) * scale) / scale * norm;
                im[i] = Math.Round((im[i] / norm) * scale) / scale * norm;
            }
            _xfftVivOutRe = re;
            _xfftVivOutIm = im;
            string qLbl = "Q" + (fp.WordBits - fp.FractionalBits) + "." + fp.FractionalBits;
            XfftStatusText.Text = "Simulated " + qLbl + " XFFT quantized target output (N=" + nfft + ").";
            RunXfftReference();
            AnnounceSim("Tab 6A XFFT Quantized Target simulated (" + qLbl + ", N=" + nfft + ")");
        }

        private void RenderXfftChartsAndReport(bool hasTarget)
        {
            if (_xfftReport == null) return;
            VivadoFftVerificationReport r = _xfftReport;

            if (Tab6aVcdWave != null) Tab6aVcdWave.Visibility = Visibility.Collapsed;
            if (Tab6aShowVcdBtn != null) Tab6aShowVcdBtn.IsChecked = false;
            XfftMainChart.Visibility = Visibility.Visible;
            XfftMainChart.ClearAll();
            if (r.IsInverse)
            {
                XfftTopChartTitle.Text = "IFFT TIME RECONSTRUCTION (Ref vs Vivado vs Error)";
                XfftMainChart.SetAxisStyle("Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                XfftMainChart.SetParametricData(2, r.TimeSeconds, r.RefTimeRe);
                XfftMainChart.SetParametricData(1, r.TimeSeconds, r.VivadoTimeRe);
                XfftMainChart.SetParametricData(3, r.TimeSeconds, r.TimeError);
            }
            else
            {
                XfftTopChartTitle.Text = "FFT MAGNITUDE SPECTRUM (dB vs Hz)";
                XfftMainChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                XfftMainChart.SetParametricData(2, r.FreqHz, r.RefMagDb);
                XfftMainChart.SetParametricData(1, r.FreqHz, r.VivadoMagDb);
                XfftMainChart.SetParametricData(3, r.FreqHz, r.ErrorMagDb);
            }
            XfftMainChart.ZoomExtents();

            XfftPhaseChart.ClearAll();
            XfftPhaseChart.SetParametricData(0, r.FreqHz, r.RefPhaseDeg);
            XfftPhaseChart.SetParametricData(1, r.FreqHz, r.VivadoPhaseDeg);
            XfftPhaseChart.SetParametricData(3, r.FreqHz, r.ErrorMagDb);
            XfftPhaseChart.ZoomExtents();

            PaintVerdictBadge(XfftVerdictBadge, XfftVerdictText, r.Verdict,
                hasTarget
                    ? ("VERDICT: " + r.Verdict.ToString().ToUpperInvariant() + "  (SQNR " + r.SpectralSqnrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB)")
                    : "REFERENCE ONLY (load XFFT output to compare)");

            var sb = new StringBuilder();
            sb.AppendLine((r.IsInverse ? "Inverse IFFT" : "Forward FFT") + " N=" + r.Nfft + " | fs=" + FormatSiHz(r.SampleRateHz));
            sb.AppendLine("Spectral SQNR: " + r.SpectralSqnrDb.ToString("F2", CultureInfo.InvariantCulture)
                + " dB  |  Complex EVM: " + r.ComplexEvmPct.ToString("F4", CultureInfo.InvariantCulture) + "%");
            sb.AppendLine("Peak Bin: Ref=" + r.RefPeakBin + " (" + FormatSiHz(r.RefPeakHz) + ") vs Vivado=" + r.VivadoPeakBin);
            sb.AppendLine("SFDR: Ref=" + r.RefSfdrDb.ToString("F1", CultureInfo.InvariantCulture)
                + " dB vs Vivado=" + r.VivadoSfdrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB");
            sb.AppendLine("Phase RMSE: " + r.PhaseRmseDeg.ToString("F3", CultureInfo.InvariantCulture)
                + " deg  |  Scale: " + r.DetectedScaleFactor.ToString("G4", CultureInfo.InvariantCulture) + "x");
            if (r.Strengths.Count > 0)
            {
                sb.AppendLine("[+] STRENGTHS:");
                for (int i = 0; i < r.Strengths.Count; i++) sb.AppendLine("  * " + r.Strengths[i]);
            }
            if (r.Findings.Count > 0)
            {
                sb.AppendLine("[!] WEAKNESSES / DIAGNOSTICS:");
                for (int i = 0; i < r.Findings.Count; i++) sb.AppendLine("  * " + r.Findings[i]);
            }
            XfftReportBox.Text = sb.ToString();
        }

        private int ReadSelectedNfft()
        {
            int[] sizes = { 128, 256, 512, 1024, 2048, 4096, 8192 };
            int idx = XfftSizeCombo != null ? XfftSizeCombo.SelectedIndex : 3;
            return idx >= 0 && idx < sizes.Length ? sizes[idx] : 1024;
        }

        private WindowKind ReadXfftWindow()
        {
            int idx = XfftWindowCombo != null ? XfftWindowCombo.SelectedIndex : 0;
            if (idx == 1) return WindowKind.Hann;
            if (idx == 2) return WindowKind.Hamming;
            if (idx == 3) return WindowKind.BlackmanHarris;
            return WindowKind.Rect;
        }

        private FixedPointFormat ReadXfftFp()
        {
            int w = 16, f = 15;
            int.TryParse(XfftWordBitsBox != null ? XfftWordBitsBox.Text.Trim() : "16", NumberStyles.Integer, CultureInfo.InvariantCulture, out w);
            int.TryParse(XfftFracBitsBox != null ? XfftFracBitsBox.Text.Trim() : "15", NumberStyles.Integer, CultureInfo.InvariantCulture, out f);
            return new FixedPointFormat { WordBits = Math.Max(2, Math.Min(31, w)), FractionalBits = Math.Max(0, Math.Min(30, f)), Signed = true };
        }

        private SimNumberFormat ReadXfftNumFmt()
        {
            int idx = XfftNumFmtCombo != null ? XfftNumFmtCombo.SelectedIndex : 0;
            if (idx == 1) return SimNumberFormat.DecimalInt;
            if (idx == 2) return SimNumberFormat.Hex;
            return SimNumberFormat.Float;
        }

        // ==================================================================
        // TAB 5: END-TO-END DSP SANDBOX PIPELINE
        // ==================================================================
        private void OnRunSandboxPipeline(object sender, RoutedEventArgs e)
        {
            RunSandboxPipeline();
        }

        private void RunSandboxPipeline()
        {
            double fs = 48000.0, f1 = 2500.0, f2 = 12500.0, noise = 0.002, jitter = 150.0;
            int adcBits = 12, outBits = 16;
            double.TryParse(SbxFsBox != null ? SbxFsBox.Text.Trim() : "48000", NumberStyles.Float, CultureInfo.InvariantCulture, out fs);
            double.TryParse(SbxF1Box != null ? SbxF1Box.Text.Trim() : "2500", NumberStyles.Float, CultureInfo.InvariantCulture, out f1);
            double.TryParse(SbxF2Box != null ? SbxF2Box.Text.Trim() : "12500", NumberStyles.Float, CultureInfo.InvariantCulture, out f2);
            double.TryParse(SbxNoiseBox != null ? SbxNoiseBox.Text.Trim() : "0.002", NumberStyles.Float, CultureInfo.InvariantCulture, out noise);
            double.TryParse(SbxJitterBox != null ? SbxJitterBox.Text.Trim() : "150", NumberStyles.Float, CultureInfo.InvariantCulture, out jitter);
            int.TryParse(SbxAdcBitsBox != null ? SbxAdcBitsBox.Text.Trim() : "12", NumberStyles.Integer, CultureInfo.InvariantCulture, out adcBits);
            int.TryParse(SbxOutBitsBox != null ? SbxOutBitsBox.Text.Trim() : "16", NumberStyles.Integer, CultureInfo.InvariantCulture, out outBits);

            WindowKind[] wins = { WindowKind.Rect, WindowKind.Hann, WindowKind.Hamming, WindowKind.BlackmanHarris, WindowKind.FlatTop };
            int wIdx = SbxWinCombo != null ? SbxWinCombo.SelectedIndex : 3;
            WindowKind win = wIdx >= 0 && wIdx < wins.Length ? wins[wIdx] : WindowKind.BlackmanHarris;

            var cfg = new SandboxPipelineConfig
            {
                SourceKind = SbxSourceCombo != null ? SbxSourceCombo.SelectedIndex : 1,
                SampleRateHz = Math.Max(100.0, fs),
                SampleCount = 2048,
                Freq1Hz = Math.Max(10.0, f1),
                Freq2Hz = Math.Max(10.0, f2),
                Amplitude = 0.8,
                NoiseRms = Math.Max(0.0, noise),
                JitterPicosec = Math.Max(0.0, jitter),
                InputAdcBits = Math.Max(4, Math.Min(24, adcBits)),
                OutputBits = Math.Max(4, Math.Min(24, outBits)),
                SaturateAdc = SbxSaturateCheck == null || SbxSaturateCheck.IsChecked == true,
                ApplyActiveFilter = SbxFilterCheck == null || SbxFilterCheck.IsChecked == true,
                FftWindow = win
            };

            _sbxResult = DspLabAdvancedEngine.RunSandboxPipeline(cfg, _fltFirTaps, _fltSos, _fltCustomB, _fltCustomA);

            SbxTimeChart.ClearAll();
            SbxTimeChart.SetParametricData(0, _sbxResult.TimeSeconds, _sbxResult.CleanSignal);
            SbxTimeChart.SetParametricData(1, _sbxResult.TimeSeconds, _sbxResult.NoisyAdcSignal);
            SbxTimeChart.SetParametricData(2, _sbxResult.TimeSeconds, _sbxResult.ProcessedSignal);
            if (_sbxTimeGhostX != null && _sbxTimeGhostY != null)
                SbxTimeChart.SetParametricData(4, _sbxTimeGhostX, _sbxTimeGhostY);
            SbxTimeChart.ZoomExtents();

            SbxSpecChart.ClearAll();
            SbxSpecChart.SetParametricData(0, _sbxResult.FreqHz, _sbxResult.CleanSpectrumDb);
            SbxSpecChart.SetParametricData(2, _sbxResult.FreqHz, _sbxResult.ProcessedSpectrumDb);
            if (_sbxSpecGhostX != null && _sbxSpecGhostY != null)
                SbxSpecChart.SetParametricData(4, _sbxSpecGhostX, _sbxSpecGhostY);
            SbxSpecChart.ZoomExtents();
            if (SbxBottomModeCombo != null && SbxBottomModeCombo.SelectedIndex == 1)
                RenderSandboxHeatmap();

            var sb = new StringBuilder();
            sb.AppendLine("Pipeline: " + cfg.InputAdcBits + "b ADC -> "
                + (cfg.ApplyActiveFilter ? "Active Tab-2 Filter" : "Bypass") + " -> " + cfg.OutputBits + "b Out");
            sb.AppendLine("SINAD : " + _sbxResult.SinadDb.ToString("F2", CultureInfo.InvariantCulture) + " dB");
            sb.AppendLine("ENOB  : " + _sbxResult.EnobBits.ToString("F2", CultureInfo.InvariantCulture) + " bits");
            sb.AppendLine("THD+N : " + _sbxResult.ThdPlusNDb.ToString("F2", CultureInfo.InvariantCulture) + " dB");
            sb.AppendLine("SFDR  : " + _sbxResult.SfdrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB");
            sb.Append("RMSE  : " + _sbxResult.RmsError.ToString("G4", CultureInfo.InvariantCulture));
            if (SbxMetricsBox != null) SbxMetricsBox.Text = sb.ToString();
        }

        // ==================================================================
        // HELPERS
        // ==================================================================
        private static void PaintVerdictBadge(Border badge, TextBlock txt, VerdictStatus verdict, string label)
        {
            if (txt != null) txt.Text = label;
            if (badge == null) return;
            if (verdict == VerdictStatus.Pass)
                badge.Background = new SolidColorBrush(Color.FromRgb(27, 94, 48));
            else if (verdict == VerdictStatus.Suspect)
                badge.Background = new SolidColorBrush(Color.FromRgb(140, 92, 14));
            else if (verdict == VerdictStatus.Fail)
                badge.Background = new SolidColorBrush(Color.FromRgb(138, 32, 32));
            else
                badge.Background = new SolidColorBrush(Color.FromRgb(45, 47, 56));
        }

        private static PoleZeroSystem ExtractSosPolesZeros(SosFilter sos)
        {
            var pz = new PoleZeroSystem { Gain = sos.Gain };
            for (int s = 0; s < sos.SectionCount; s++)
            {
                AddQuadraticRoots(sos.Sos[s, 0], sos.Sos[s, 1], sos.Sos[s, 2], pz.Zeros);
                AddQuadraticRoots(sos.Sos[s, 3], sos.Sos[s, 4], sos.Sos[s, 5], pz.Poles);
            }
            return pz;
        }

        private static void AddQuadraticRoots(double a, double b, double c, List<Complex> target)
        {
            if (Math.Abs(a) < 1e-18)
            {
                if (Math.Abs(b) > 1e-18) target.Add(new Complex(-c / b, 0.0));
                return;
            }
            double disc = b * b - 4.0 * a * c;
            if (disc >= 0.0)
            {
                double sq = Math.Sqrt(disc);
                target.Add(new Complex((-b + sq) / (2.0 * a), 0.0));
                target.Add(new Complex((-b - sq) / (2.0 * a), 0.0));
            }
            else
            {
                double sq = Math.Sqrt(-disc);
                target.Add(new Complex(-b / (2.0 * a), sq / (2.0 * a)));
                target.Add(new Complex(-b / (2.0 * a), -sq / (2.0 * a)));
            }
        }

        private static double[] IndexAxis(int n)
        {
            var xs = new double[n];
            for (int i = 0; i < n; i++) xs[i] = i;
            return xs;
        }

        private static double[] ParseNumList(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new double[0];
            string[] tokens = text.Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var list = new List<double>();
            for (int i = 0; i < tokens.Length; i++)
            {
                double v;
                if (double.TryParse(tokens[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                    list.Add(v);
            }
            return list.ToArray();
        }

        private static bool TryParseSi(string text, out double value)
        {
            value = 0.0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim();
            double mul = 1.0;
            char last = s[s.Length - 1];
            if (last == 'p' || last == 'P') { mul = 1e-12; s = s.Substring(0, s.Length - 1); }
            else if (last == 'n' || last == 'N') { mul = 1e-9; s = s.Substring(0, s.Length - 1); }
            else if (last == 'u' || last == 'U' || last == '\u00b5' || last == '\u03bc') { mul = 1e-6; s = s.Substring(0, s.Length - 1); }
            else if (last == 'm') { mul = 1e-3; s = s.Substring(0, s.Length - 1); }
            else if (last == 'k' || last == 'K') { mul = 1e3; s = s.Substring(0, s.Length - 1); }
            else if (last == 'M') { mul = 1e6; s = s.Substring(0, s.Length - 1); }
            else if (last == 'G') { mul = 1e9; s = s.Substring(0, s.Length - 1); }

            double baseVal;
            if (!double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out baseVal))
                return false;
            value = baseVal * mul;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string FormatSiSec(double sec)
        {
            if (double.IsNaN(sec) || double.IsInfinity(sec)) return "-";
            double a = Math.Abs(sec);
            if (a >= 1.0) return sec.ToString("F3", CultureInfo.InvariantCulture) + " s";
            if (a >= 1e-3) return (sec * 1e3).ToString("F3", CultureInfo.InvariantCulture) + " ms";
            if (a >= 1e-6) return (sec * 1e6).ToString("F2", CultureInfo.InvariantCulture) + " us";
            return (sec * 1e9).ToString("F2", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatSiHz(double hz)
        {
            if (double.IsNaN(hz) || double.IsInfinity(hz)) return "-";
            double a = Math.Abs(hz);
            if (a >= 1e6) return (hz / 1e6).ToString("F3", CultureInfo.InvariantCulture) + " MHz";
            if (a >= 1e3) return (hz / 1e3).ToString("F3", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("F2", CultureInfo.InvariantCulture) + " Hz";
        }
    }
}
