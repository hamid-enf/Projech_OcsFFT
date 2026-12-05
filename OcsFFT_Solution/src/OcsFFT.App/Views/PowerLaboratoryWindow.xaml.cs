using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// Unified Aetherion instrument shell. It reads Scope run/provenance and
    /// read-only planar-tap availability for status only; it never opens another
    /// device session and does not yet consume blocks or calculate live power.
    /// </summary>
    public partial class PowerLaboratoryWindow : Window
    {
        private readonly DispatcherTimer _sourceStatusTimer;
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
                SourceStateText.Text = "NO ACTIVE SCOPE RUN";
                RunMetadataText.Text = "Open the Oscilloscope and start an acquisition. No power result is being calculated.";
                QualityGateText.Text = "Aetherion does not open a second board connection. Live power processing is not yet connected; the existing validated file-analysis workflows remain available in each module.";
                return;
            }

            AcquisitionProvenance provenance = header.Provenance ?? AcquisitionProvenance.Default;
            bool hardwareTransfer = provenance.Transfer != WireFamily.None;
            PlanarLiveReadOnlyTap planarTap = ScopeTapHub.LivePlanarReadOnlyTap;
            bool planarReady = header.Running && planarTap != null && planarTap.RunId == header.RunId;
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
                ? " A read-only planar block API is available; this status card does not consume its samples."
                : " No live planar read-only tap is published for this run.";
            if (!header.Running)
            {
                QualityGateText.Text = "Stopped Scope data is retained for inspection only. The Aetherion live processor is not yet connected; current module calculations still require their validated file inputs." + planarNote;
            }
            else if (!hardwareTransfer)
            {
                QualityGateText.Text = "This run is local/synthetic, not an ADC measurement. It is not presented as hardware power data. Live power processing is not yet connected; file workflows remain available." + planarNote;
            }
            else if (!rawUniform)
            {
                QualityGateText.Text = "METROLOGY HOLD — acquisition representation is " + provenance.Representation
                    + ", not a raw uniform waveform. Live power processing is not yet connected; do not interpret this run as a full-band power measurement." + planarNote;
            }
            else
            {
                QualityGateText.Text = "The Scope header reports a raw-uniform wire stream. This is not proof of calibration or continuity. The four existing analysis modules are now inside one Instrument; their calculations remain file-driven until the synchronized live processor is connected." + planarNote;
            }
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
