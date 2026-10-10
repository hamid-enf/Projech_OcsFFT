// =====================================================================
// ENF OcsFFT — App / Dialogs / SettingsDialog.xaml.cs
// ---------------------------------------------------------------------------
// Tabbed settings: Terminal · Commands · Appearance · Performance · Licensing.
// Ported from serial_console/ui/dialogs/settings_dialog.py and extended with
// the ENF performance-profile foundation.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Licensing;
// Type-name disambiguation:
using LicenseManager = Enf.OcsFFT.Licensing.LicenseManager;
using ThemeMode = Enf.OcsFFT.Core.ThemeMode;   // vs System.Windows.ThemeMode (new in WPF on .NET 9/10)

namespace Enf.OcsFFT.App.Dialogs
{
    public partial class SettingsDialog : Window
    {
        private static readonly string[] EncodingChoices = new[]
        {
            "utf-8", "ascii", "windows-1252", "iso-8859-1", "utf-16"
        };

        private readonly AppConfig _config;
        private readonly HardwareCapabilities _hardware;
        private bool _suppress;

        /// <summary>True when OK was pressed and the config was updated.</summary>
        public bool Accepted { get; private set; }

        public SettingsDialog(AppConfig config)
        {
            InitializeComponent();
            _config = config;
            _hardware = HardwareCapabilities.Detect();

            _suppress = true;

            // ---- Terminal ----
            for (int i = 0; i < BufferPresets.Labels.Length; i++)
            {
                BufferCombo.Items.Add(BufferPresets.Labels[i]);
                if (config.Terminal.MaxBufferBytes == BufferPresets.Bytes[i])
                {
                    BufferCombo.SelectedIndex = i;
                }
            }
            if (BufferCombo.SelectedIndex < 0) BufferCombo.SelectedIndex = 1;

            foreach (string encoding in EncodingChoices)
            {
                EncodingCombo.Items.Add(encoding);
            }
            EncodingCombo.SelectedItem = string.IsNullOrEmpty(config.Terminal.Encoding)
                ? "utf-8"
                : config.Terminal.Encoding.ToLowerInvariant();
            if (EncodingCombo.SelectedItem == null) EncodingCombo.SelectedIndex = 0;

            HexPerLineBox.Text = config.Terminal.HexBytesPerLine.ToString(CultureInfo.InvariantCulture);
            TerminalFontBox.Text = config.Appearance.TerminalFontSize.ToString(CultureInfo.InvariantCulture);
            TimestampCheck.IsChecked = config.Terminal.ShowTimestamp;
            AutoScrollCheck.IsChecked = config.Terminal.AutoScroll;
            EchoCheck.IsChecked = config.Terminal.EchoTx;

            // ---- Commands ----
            for (int i = 1; i <= 8; i++) ColumnsCombo.Items.Add(i.ToString());
            ColumnsCombo.SelectedItem = config.Appearance.CommandButtonColumns.ToString(CultureInfo.InvariantCulture);
            if (ColumnsCombo.SelectedItem == null) ColumnsCombo.SelectedItem = "2";

            HistoryLimitBox.Text = config.Commands.HistoryLimit.ToString(CultureInfo.InvariantCulture);
            ConfirmDeleteCheck.IsChecked = config.Commands.ConfirmDelete;
            FlashCheck.IsChecked = config.Commands.FlashOnSend;

            // ---- Appearance ----
            ThemeCombo.SelectedIndex = config.Appearance.Theme == ThemeMode.Light ? 1 : 0;
            FontBox.Text = config.Appearance.FontSize.ToString(CultureInfo.InvariantCulture);
            TouchCheck.IsChecked = config.Appearance.TouchMode;

            // ---- Performance ----
            SoftwareRenderCheck.IsChecked = config.Performance.SoftwareRender;
            RenderDirectXCombo.SelectedIndex = config.Performance.RenderDirectX == "d3d9" ? 1
                : config.Performance.RenderDirectX == "d3d11" ? 2 : 0;
            ForceGpuWaitCheck.IsChecked = config.Performance.RenderForceGpuWait;
            FrameCapCombo.SelectedIndex = config.Performance.RenderMaxFps >= 60 ? 1
                : config.Performance.RenderMaxFps >= 30 ? 2
                : config.Performance.RenderMaxFps >= 20 ? 3 : 0;
            FullscreenAaCheck.IsChecked = config.Performance.RenderFullscreenAa;
            SeriesAaCheck.IsChecked = config.Performance.RenderSeriesAa;
            HardwareText.Text = _hardware.Describe();
            SelectPerfRadio(config.Performance.Tier);
            UpdatePerfDescription();

            // ---- Licensing ----
            DevUnlockCheck.IsChecked = config.License.DevUnlockAll;
            EditionInfo.Text = LicenseManager.Describe();

            _suppress = false;
        }

        // ------------------------------------------------------------------
        private void SelectPerfRadio(PerformanceTier tier)
        {
            PerfAuto.IsChecked = tier == PerformanceTier.Auto;
            PerfLow.IsChecked = tier == PerformanceTier.Low;
            PerfBalanced.IsChecked = tier == PerformanceTier.Balanced;
            PerfHigh.IsChecked = tier == PerformanceTier.High;
            PerfMaximum.IsChecked = tier == PerformanceTier.Maximum;
        }

        private PerformanceTier SelectedTier()
        {
            if (PerfLow.IsChecked == true) return PerformanceTier.Low;
            if (PerfBalanced.IsChecked == true) return PerformanceTier.Balanced;
            if (PerfHigh.IsChecked == true) return PerformanceTier.High;
            if (PerfMaximum.IsChecked == true) return PerformanceTier.Maximum;
            return PerformanceTier.Auto;
        }

        private void UpdatePerfDescription()
        {
            PerformanceTier tier = SelectedTier();
            PerformanceProfile profile = PerformanceProfile.For(tier, _hardware);
            string source = tier == PerformanceTier.Auto
                ? "Auto → " + PerformanceProfile.ResolveAuto(_hardware) + " on this machine"
                : tier.ToString();
            PerfDescription.Text = "Effective profile: " + source + "\n" + profile.Describe();
        }

        private void OnPerfChanged(object sender, RoutedEventArgs e)
        {
            if (_suppress) return;
            UpdatePerfDescription();
        }

        // ------------------------------------------------------------------
        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (_suppress) return;

            // Repair-not-reject: bad numbers fall back to the previous value.
            TerminalSettings t = _config.Terminal;
            int bufferIndex = Math.Max(0, BufferCombo.SelectedIndex);
            if (bufferIndex < BufferPresets.Bytes.Length)
            {
                t.MaxBufferBytes = BufferPresets.Bytes[bufferIndex];
            }
            t.Encoding = Convert.ToString(EncodingCombo.SelectedItem ?? "utf-8");
            t.HexBytesPerLine = ParseInt(HexPerLineBox.Text, t.HexBytesPerLine, 1, 64);
            t.ShowTimestamp = TimestampCheck.IsChecked == true;
            t.AutoScroll = AutoScrollCheck.IsChecked == true;
            t.EchoTx = EchoCheck.IsChecked == true;

            _config.Appearance.TerminalFontSize = ParseDouble(TerminalFontBox.Text, _config.Appearance.TerminalFontSize, 8, 40);
            _config.Appearance.CommandButtonColumns = Math.Max(1, Math.Min(8,
                ParseInt(ColumnsCombo.Text, _config.Appearance.CommandButtonColumns, 1, 8)));
            _config.Commands.HistoryLimit = ParseInt(HistoryLimitBox.Text, _config.Commands.HistoryLimit, 0, 10000);
            _config.Commands.ConfirmDelete = ConfirmDeleteCheck.IsChecked == true;
            _config.Commands.FlashOnSend = FlashCheck.IsChecked == true;

            ThemeMode newTheme = ThemeCombo.SelectedIndex == 1 ? ThemeMode.Light : ThemeMode.Dark;
            _config.Appearance.Theme = newTheme;
            _config.Appearance.FontSize = ParseDouble(FontBox.Text, _config.Appearance.FontSize, 8, 40);
            _config.Appearance.TouchMode = TouchCheck.IsChecked == true;

            _config.Performance.Tier = SelectedTier();
            _config.Performance.SoftwareRender = SoftwareRenderCheck.IsChecked == true;
            _config.Performance.RenderDirectX = RenderDirectXCombo.SelectedIndex == 1 ? "d3d9"
                : RenderDirectXCombo.SelectedIndex == 2 ? "d3d11" : "auto";
            _config.Performance.RenderForceGpuWait = ForceGpuWaitCheck.IsChecked == true;
            _config.Performance.RenderMaxFps = FrameCapCombo.SelectedIndex == 1 ? 60
                : FrameCapCombo.SelectedIndex == 2 ? 30
                : FrameCapCombo.SelectedIndex == 3 ? 20 : 0;
            _config.Performance.RenderFullscreenAa = FullscreenAaCheck.IsChecked == true;
            _config.Performance.RenderSeriesAa = SeriesAaCheck.IsChecked == true;

            bool devUnlockChanged = DevUnlockCheck.IsChecked != _config.License.DevUnlockAll;
            _config.License.DevUnlockAll = DevUnlockCheck.IsChecked == true;
            if (devUnlockChanged)
            {
                LicenseManager.SetDevUnlockAll(_config.License.DevUnlockAll);
            }

            Accepted = true;
            DialogResult = true;
            Close();
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private static int ParseInt(string text, int fallback, int min, int max)
        {
            int value;
            if (int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return value < min ? min : (value > max ? max : value);
            }
            return fallback;
        }

        private static double ParseDouble(string text, double fallback, double min, double max)
        {
            double value;
            if (double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return value < min ? min : (value > max ? max : value);
            }
            return fallback;
        }
    }
}
