using System;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Power;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// Unified Aetherion instrument shell. It keeps Scope as the sole device
    /// owner and can explicitly start an independent read-only planar consumer
    /// for bounded, conditional time-domain power summaries.
    /// </summary>
    public partial class PowerLaboratoryWindow : Window
    {
        private readonly DispatcherTimer _sourceStatusTimer;
        private PowerLiveStreamRunner _liveRunner;
        private PlanarLiveReadOnlyTap _mappingTap;
        private int _liveGeneration;
        private bool _updatingMappings;
        private bool _closed;

        public event EventHandler OpenScopeRequested;

        public PowerLaboratoryWindow()
        {
            InitializeComponent();

            _sourceStatusTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _sourceStatusTimer.Tick += OnSourceStatusTick;
            ModuleTabs.SelectionChanged += OnModuleSelectionChanged;
            Loaded += OnLaboratoryLoaded;
            Closed += OnLaboratoryClosed;
        }

        private void OnLaboratoryLoaded(object sender, RoutedEventArgs e)
        {
            if (_closed) return;
            EnsureSelectedModuleLoaded();
            RefreshSourceStatus();
            _sourceStatusTimer.Start();
        }

        private void OnLaboratoryClosed(object sender, EventArgs e)
        {
            _closed = true;
            _sourceStatusTimer.Stop();
            _sourceStatusTimer.Tick -= OnSourceStatusTick;
            StopLiveProcessing("Laboratory closed; Scope acquisition was left untouched.");
        }

        private void OnSourceStatusTick(object sender, EventArgs e)
        {
            RefreshSourceStatus();
        }

        private void RefreshSourceStatus()
        {
            if (_closed) return;

            ScopeTapRunHeader header = ScopeTapHub.Current;
            if (header == null || header.RunId <= 0 || header.Channels <= 0)
            {
                if (_liveRunner != null) StopLiveProcessing("No active Scope run; live metrics stopped.");
                RefreshLiveMappings(null);
                SourceStateText.Text = "NO ACTIVE SCOPE RUN";
                RunMetadataText.Text = "Open the Oscilloscope and start an acquisition to enable the shared live reader.";
                QualityGateText.Text = "Aetherion reads only through an independent Scope-owned planar cursor. Live scalar results are conditional previews; configure channel scales and verify sensors/calibration before interpreting them.";
                return;
            }

            AcquisitionProvenance provenance = header.Provenance ?? AcquisitionProvenance.Default;
            bool hardwareTransfer = provenance.Transfer != WireFamily.None;
            PlanarLiveReadOnlyTap planarTap = ScopeTapHub.LivePlanarReadOnlyTap;
            bool planarReady = header.Running && planarTap != null && planarTap.RunId == header.RunId;
            if (_liveRunner != null && (!planarReady || _liveRunner.RunId != header.RunId))
                StopLiveProcessing("Scope run stopped or changed; live metrics were retired without stopping Scope.");
            RefreshLiveMappings(planarReady ? planarTap : null);
            string source = hardwareTransfer ? "SCOPE · WIRE STREAM" : "SCOPE · LOCAL / SYNTHETIC";
            if (!header.Running) source += " · STOPPED";
            if (planarReady) source += " · PLANAR READ-ONLY";
            SourceStateText.Text = source;

            string units = string.Empty;
            int unitChannels = Math.Min(header.Channels, 4);
            for (int channel = 0; channel < unitChannels; channel++)
            {
                if (channel > 0) units += " / ";
                units += "CH" + (channel + 1).ToString(CultureInfo.InvariantCulture)
                    + " " + header.UnitOf(channel);
            }
            if (header.Channels > unitChannels)
                units += " / +" + (header.Channels - unitChannels).ToString(CultureInfo.InvariantCulture) + " ch";

            RunMetadataText.Text = string.Format(CultureInfo.InvariantCulture,
                "run {0} · {1} ch · {2:0.###} MS/s · {3} · {4}",
                header.RunId, header.Channels, header.SampleRateHz / 1e6,
                header.Mode, units)
                + (planarReady ? string.Format(CultureInfo.InvariantCulture,
                    " · {0} synchronized planar planes (read-only)", planarTap.PlaneCount) : string.Empty);

            bool rawUniform = provenance.Representation == SampleRepresentation.RawUniform;
            string planarNote = planarReady
                ? " The status card is passive; the shared live reader runs only after explicit Start."
                : " No live planar read-only tap is published for this run.";
            if (!header.Running)
            {
                QualityGateText.Text = "The live reader stops when the Scope run stops and never controls Scope acquisition. Existing file workflows remain available; live summaries are conditional and not a calibration or continuity proof." + planarNote;
            }
            else if (!hardwareTransfer)
            {
                QualityGateText.Text = "This run is local/synthetic, not an ADC measurement. Live scalar results are labelled conditional and must not be presented as hardware power data." + planarNote;
            }
            else if (!rawUniform)
            {
                QualityGateText.Text = "METROLOGY HOLD — acquisition representation is " + provenance.Representation
                    + ", not a raw uniform waveform. Live scalar previews remain conditional; full-band AC power, phase and harmonic claims are disabled." + planarNote;
            }
            else
            {
                QualityGateText.Text = "The Scope header reports a raw-uniform wire stream, not calibration or continuity proof. Live scalar summaries show only mean/RMS/P/S/PF/charge/energy on a known contiguous segment; frequency, phase, harmonics and metrology acceptance are not implemented in this live MVP." + planarNote;
            }
        }

        private void RefreshLiveMappings(PlanarLiveReadOnlyTap tap)
        {
            if (object.ReferenceEquals(_mappingTap, tap))
            {
                StartLiveButton.IsEnabled = tap != null && !tap.IsRetired && _liveRunner == null;
                return;
            }

            if (_liveRunner != null)
                StopLiveProcessing("Scope planar run changed; the old read cursor was retired.");

            _mappingTap = tap;
            _updatingMappings = true;
            try
            {
                VoltageScopeChannelCombo.Items.Clear();
                CurrentScopeChannelCombo.Items.Clear();
                VoltageScopeChannelCombo.Items.Add(new ScopeChannelChoice(-1, -1, "(not mapped)"));
                if (tap != null && !tap.IsRetired)
                {
                    for (int plane = 0; plane < tap.PlaneCount; plane++)
                    {
                        int channel = tap.GetScopeChannelForPlane(plane);
                        var choice = new ScopeChannelChoice(plane, channel,
                            "CH" + (channel + 1).ToString(CultureInfo.InvariantCulture)
                            + " · plane " + plane.ToString(CultureInfo.InvariantCulture));
                        VoltageScopeChannelCombo.Items.Add(choice);
                        CurrentScopeChannelCombo.Items.Add(choice);
                    }
                }
                VoltageScopeChannelCombo.SelectedIndex = 0;
                if (CurrentScopeChannelCombo.Items.Count > 0) CurrentScopeChannelCombo.SelectedIndex = 0;
                StopLiveButton.IsEnabled = false;
                SetLiveMappingControlsEnabled(_liveRunner == null);
                StartLiveButton.IsEnabled = tap != null && !tap.IsRetired
                    && CurrentScopeChannelCombo.SelectedItem != null && _liveRunner == null;
            }
            finally { _updatingMappings = false; }

            LiveMetricsText.Text = tap == null
                ? "No active planar Scope run. Start acquisition in the Oscilloscope before enabling live metrics."
                : "Ready · map current and optional voltage channels. Operator scales are conditional inputs, not calibration evidence.";
        }

        private void OnStartLive(object sender, RoutedEventArgs e)
        {
            if (_updatingMappings || _closed) return;
            ScopeTapRunHeader header = ScopeTapHub.Current;
            PlanarLiveReadOnlyTap tap = ScopeTapHub.LivePlanarReadOnlyTap;
            if (header == null || !header.Running || tap == null || tap.RunId != header.RunId)
            {
                LiveMetricsText.Text = "Cannot start — no active Scope-owned planar run is available.";
                return;
            }
            if (!object.ReferenceEquals(tap, _mappingTap))
            {
                RefreshLiveMappings(tap);
                LiveMetricsText.Text = "Scope run changed — review the refreshed channel map before starting.";
                return;
            }

            var voltageChoice = VoltageScopeChannelCombo.SelectedItem as ScopeChannelChoice;
            var currentChoice = CurrentScopeChannelCombo.SelectedItem as ScopeChannelChoice;
            if (currentChoice == null || currentChoice.ScopeChannel < 0)
            {
                LiveMetricsText.Text = "Cannot start — select a current Scope channel.";
                return;
            }

            bool hasVoltage = voltageChoice != null && voltageChoice.ScopeChannel >= 0;
            double voltageScale = 1.0, currentScale;
            if (hasVoltage && !TryReadScale(VoltageScaleBox.Text, out voltageScale))
            {
                LiveMetricsText.Text = "Cannot start — V/unit must be a finite nonzero number.";
                return;
            }
            if (!TryReadScale(CurrentScaleBox.Text, out currentScale))
            {
                LiveMetricsText.Text = "Cannot start — A/unit must be a finite nonzero number.";
                return;
            }

            try
            {
                if (_liveRunner != null) StopLiveProcessing(null);
                int voltageScopeChannel = hasVoltage ? voltageChoice.ScopeChannel : -1;
                var config = new PowerStreamConfiguration(voltageScopeChannel,
                    currentChoice.ScopeChannel, voltageScale, currentScale);
                var runner = new PowerLiveStreamRunner(tap, config);
                runner.SnapshotAvailable += OnLiveSnapshotAvailable;
                runner.Ended += OnLiveProcessingEnded;
                _liveRunner = runner;
                Interlocked.Increment(ref _liveGeneration);
                runner.Start();
                StartLiveButton.IsEnabled = false;
                StopLiveButton.IsEnabled = true;
                SetLiveMappingControlsEnabled(false);
                LiveMetricsText.Text = "Starting at the current Scope live edge · run "
                    + header.RunId.ToString(CultureInfo.InvariantCulture)
                    + " · Scope Start/Stop remains owned by the Oscilloscope.";
            }
            catch (Exception ex)
            {
                StopLiveProcessing("Live start refused — " + ex.Message);
            }
        }

        private void OnStopLive(object sender, RoutedEventArgs e)
        {
            StopLiveProcessing("Live metrics stopped by the operator; Scope acquisition was not stopped.");
        }

        private void StopLiveProcessing(string message)
        {
            Interlocked.Increment(ref _liveGeneration);
            PowerLiveStreamRunner runner = _liveRunner;
            _liveRunner = null;
            if (runner != null)
            {
                runner.SnapshotAvailable -= OnLiveSnapshotAvailable;
                runner.Ended -= OnLiveProcessingEnded;
                runner.Stop();
                runner.Dispose();
            }
            StopLiveButton.IsEnabled = false;
            SetLiveMappingControlsEnabled(true);
            StartLiveButton.IsEnabled = _mappingTap != null && !_mappingTap.IsRetired;
            if (!string.IsNullOrEmpty(message)) LiveMetricsText.Text = message;
        }

        private void OnLiveSnapshotAvailable(object sender, PowerLiveStreamSnapshotEventArgs e)
        {
            int generation = Volatile.Read(ref _liveGeneration);
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_closed || generation != Volatile.Read(ref _liveGeneration)
                    || !object.ReferenceEquals(sender, _liveRunner)) return;
                RenderLiveSnapshot(e.Snapshot);
            }));
        }

        private void OnLiveProcessingEnded(object sender, PowerLiveStreamEndedEventArgs e)
        {
            int generation = Volatile.Read(ref _liveGeneration);
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_closed || generation != Volatile.Read(ref _liveGeneration)
                    || !object.ReferenceEquals(sender, _liveRunner)) return;
                PowerLiveStreamRunner runner = _liveRunner;
                _liveRunner = null;
                if (runner != null)
                {
                    runner.SnapshotAvailable -= OnLiveSnapshotAvailable;
                    runner.Ended -= OnLiveProcessingEnded;
                    runner.Dispose();
                }
                StopLiveButton.IsEnabled = false;
                SetLiveMappingControlsEnabled(true);
                StartLiveButton.IsEnabled = _mappingTap != null && !_mappingTap.IsRetired;
                LiveMetricsText.Text = e.Message;
            }));
        }

        private void SetLiveMappingControlsEnabled(bool enabled)
        {
            VoltageScopeChannelCombo.IsEnabled = enabled;
            CurrentScopeChannelCombo.IsEnabled = enabled;
            VoltageScaleBox.IsEnabled = enabled;
            CurrentScaleBox.IsEnabled = enabled;
        }

        private void RenderLiveSnapshot(PowerStreamSnapshot snapshot)
        {
            if (snapshot == null) return;
            if (!snapshot.HasData)
            {
                LiveMetricsText.Text = "LIVE HOLD · " + snapshot.Status
                    + " · no result published for this block.";
                return;
            }

            string text = "CONDITIONAL LIVE · run " + snapshot.RunId.ToString(CultureInfo.InvariantCulture)
                + " · epoch G" + snapshot.StoreGeneration.ToString(CultureInfo.InvariantCulture)
                + "/C" + snapshot.CalibrationTransitions.ToString(CultureInfo.InvariantCulture)
                + "/R" + snapshot.AcceptedRateTransitions.ToString(CultureInfo.InvariantCulture)
                + " · I CH" + (snapshot.CurrentScopeChannel + 1).ToString(CultureInfo.InvariantCulture)
                + " × " + FormatMetric(snapshot.CurrentAmpsPerUnit, "A/unit")
                + " · Imean " + FormatMetric(snapshot.MeanCurrentA, "A")
                + " · Irms " + FormatMetric(snapshot.CurrentRmsA, "A")
                + " · Charge " + FormatMetric(snapshot.ChargeCoulombs, "C");
            if (snapshot.HasVoltage)
            {
                text += " · V CH" + (snapshot.VoltageScopeChannel + 1).ToString(CultureInfo.InvariantCulture)
                    + " × " + FormatMetric(snapshot.VoltageVoltsPerUnit, "V/unit")
                    + " · Vrms " + FormatMetric(snapshot.VoltageRmsV, "V")
                    + " · P " + FormatMetric(snapshot.ActivePowerW, "W")
                    + " · S " + FormatMetric(snapshot.ApparentPowerVA, "VA")
                    + " · PF " + FormatMetric(snapshot.TruePowerFactor, "")
                    + " · E " + FormatMetric(snapshot.EnergyJoules, "J");
            }
            else text += " · voltage unmapped; AC power is not reported";

            text += " · segment " + snapshot.SegmentSampleCount.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatMetric(snapshot.SampleRateHz, "S/s")
                + " · start " + snapshot.StartSampleIndex.ToString(CultureInfo.InvariantCulture);
            if (snapshot.SegmentBoundary) text += " · NEW CONTIGUOUS SEGMENT";
            if (snapshot.GapDetected)
                text += " · GAP/OVERFLOW — integration does not bridge missing samples";
            if (snapshot.SampleIndexEstimated) text += " · sample index estimated";
            if (snapshot.RejectedIngressFrames > 0 || snapshot.ClockDomainRejectedFrames > 0
                || snapshot.IngressFaultCount > 0)
                text += " · ingress rejected " + snapshot.RejectedIngressFrames.ToString(CultureInfo.InvariantCulture)
                    + " / clock-domain " + snapshot.ClockDomainRejectedFrames.ToString(CultureInfo.InvariantCulture)
                    + " / faults " + snapshot.IngressFaultCount.ToString(CultureInfo.InvariantCulture);
            text += " · time-domain only; no live frequency/phase/THD/harmonics or metrology verdict";
            LiveMetricsText.Text = text;
        }

        private static bool TryReadScale(string text, out double value)
        {
            value = 0.0;
            return double.TryParse(text, System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value)
                && value != 0.0 && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string FormatMetric(double value, string unit)
        {
            if (double.IsNaN(value)) return "n/m";
            if (double.IsInfinity(value)) return "out of range";
            string number = value.ToString("G6", CultureInfo.InvariantCulture);
            return string.IsNullOrEmpty(unit) ? number : number + " " + unit;
        }

        private sealed class ScopeChannelChoice
        {
            public readonly int PlaneIndex;
            public readonly int ScopeChannel;
            private readonly string _label;

            public ScopeChannelChoice(int planeIndex, int scopeChannel, string label)
            {
                PlaneIndex = planeIndex;
                ScopeChannel = scopeChannel;
                _label = label ?? string.Empty;
            }

            public override string ToString() { return _label; }
        }

        private void OnModuleSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // SelectionChanged bubbles from controls inside a view as well;
            // this idempotent check safely loads only the active lab tab.
            EnsureSelectedModuleLoaded();
        }

        private void EnsureSelectedModuleLoaded()
        {
            TabItem selected = ModuleTabs != null ? ModuleTabs.SelectedItem as TabItem : null;
            if (selected == null || selected.Content != null) return;

            switch (selected.Tag as string)
            {
                case "Profile": selected.Content = new PowerProfilerView(); break;
                case "Ac": selected.Content = new AcPowerAnalyzerView(); break;
                case "Polyphase": selected.Content = new PolyPhaseAnalyzerView(); break;
                case "Motor": selected.Content = new MotorAnalyzerView(); break;
            }
        }

        private void OnOpenScope(object sender, RoutedEventArgs e)
        {
            EventHandler handler = OpenScopeRequested;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
