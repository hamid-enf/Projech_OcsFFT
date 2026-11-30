// =====================================================================
// Enf.OcsFFT — App / Views / DashboardWindow.xaml.cs
// ---------------------------------------------------------------------------
// R164 (C2): the serial dashboard window. A pure VIEW of the shared
// SerialTapHub.Dashboard engine: a 5 Hz refresh pulls channel snapshots
// onto the chart (fs = 1.0 — the X axis is the sample index, one frame
// per x unit; a dashboard has no sample rate to invent). No parser, no
// buffer, no state of its own — the one-engine rule.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class DashboardWindow : Window
    {
        private const int ChartLines = 7;   // NativeFftChart active traces subset
        private readonly DispatcherTimer _timer;

        public DashboardWindow()
        {
            InitializeComponent();

            // R199 (wave 2): the dashboard channels are index-spaced (rate
            // 1.0) - the axis says so honestly now
            Chart.SetAxisStyle("Sample", "Level",
                AxisTickStyle.Plain, AxisTickStyle.Plain);
            Chart.AutoStickyZoom = true;
            Chart.SetAxisAutoRange(true, true);
            ChartZoomBar.Target = Chart;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _timer.Tick += OnRefreshTick;
            _timer.Start();
            Refresh();
            Closed += OnWindowClosed;
        }

        private void OnRefreshTick(object sender, EventArgs e)
        {
            Refresh();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _timer.Stop();
        }

        private void Refresh()
        {
            FrameDashboard dashboard = SerialTapHub.Dashboard;
            string[] names = dashboard.ChannelNames();

            int drawn = Math.Min(names.Length, ChartLines);
            for (int i = 0; i < drawn; i++)
            {
                Chart.SetLineData(i, dashboard.Samples(names[i]), 1.0, 4096);
            }
            for (int i = drawn; i < ChartLines; i++)
            {
                Chart.ClearLine(i);
            }

            var items = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                double last;
                string value = dashboard.TryGetLast(names[i], out last)
                    ? last.ToString("0.####", CultureInfo.InvariantCulture)
                    : "-";
                string prefix = i < ChartLines
                    ? "line " + (i + 1) + "   "
                    : "(no line)   ";
                items.Add(prefix + names[i] + " = " + value + "   (" + dashboard.Count(names[i]) + " samples)");
            }
            ChannelList.ItemsSource = items;

            CounterText.Text = "frames " + dashboard.FramesParsed + " parsed / " + dashboard.FramesSkipped + " skipped"
                + "  \u00b7  pairs " + dashboard.PairsParsed + " parsed / " + dashboard.PairsSkipped
                + " skipped / " + dashboard.PairsRefused + " refused (cap " + ChartLines + ")"
                + "  \u00b7  " + dashboard.ValuesDropped + " values dropped (ring)";
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            SerialTapHub.Dashboard.Clear();
            Chart.ClearAll();
            Refresh();
        }

        private void OnRunTelemetryDemoAd(object sender, RoutedEventArgs e)
        {
            var m = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAC3Engine.RunMotorTestsBatteryAndBusAc3(400.0, 1.0, false);
            Chart.ClearAll();
            Chart.SetParametricData(0, m.TimeSec, m.BatteryTerminalVolts);
            Chart.SetParametricData(1, m.SlipAxis, m.TorqueNm);
            Chart.ZoomExtents();
            CounterText.Text = "[AD Offline IEEE 112/1451 Telemetry Demo] " + m.Summary;
        }
    }
}
