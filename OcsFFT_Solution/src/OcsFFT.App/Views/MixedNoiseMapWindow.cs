using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    internal sealed class MixedNoiseMapWindow : Window
    {
        private readonly MixedNoiseMapReport _report;
        private readonly ComboBox _scenario;
        private readonly TextBox _summary;
        private readonly DataGrid _emitters;
        private readonly DataGrid _sources;
        private readonly DataGrid _frequencies;
        private readonly DataGrid _bands;
        private readonly DataGrid _limits;
        private readonly DataGrid _signals;
        private readonly DataGrid _groups;
        private readonly DataGrid _dominance;
        private readonly DataGrid _gridAudit;
        private readonly DataGrid _neighbors;
        private readonly DataGrid _sourceSpectrum;
        private readonly ComboBox _source;
        private bool _ready;
        private sealed class SourceCell
        {
            public double FrequencyHz { get; set; }
            public double ColdTransferColdLaw { get; set; }
            public double ColdTransferHotLaw { get; set; }
            public double HotTransferColdLaw { get; set; }
            public double HotTransferHotLaw { get; set; }
        }
        internal MixedNoiseMapWindow(Window owner, MixedNoiseMapReport report)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            report.Validate();
            _report = report;
            Owner = owner;
            Title = "Mixed thermal/noise result snapshot — signed source/transfer accounting, not causal attribution";
            Width = 1220;
            Height = 800;
            MinWidth = 800;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var root = new DockPanel { Margin = new Thickness(8) };
            var toolbar = new WrapPanel();
            DockPanel.SetDock(toolbar, Dock.Top);
            root.Children.Add(toolbar);
            _scenario = new ComboBox { MinWidth = 310, Margin = new Thickness(4) };
            foreach (var scenario in report.OperatingMap.Scenarios)
                _scenario.Items.Add("#" + scenario.Index + " · " + N(scenario.AmbientCelsius) + " degC · " +
                    N(scenario.BiasValue) + " " + report.OperatingMap.Request.Bias.Unit);
            _scenario.SelectedIndex = 0;
            toolbar.Children.Add(_scenario);
            var operating = new Button { Content = "Show underlying thermal / AC map", Margin = new Thickness(4) };
            operating.Click += (s, e) => new ElectrothermalMapWindow(this, report.OperatingMap).Show();
            toolbar.Children.Add(operating);
            var export = new Button { Content = "Export complete noise map CSV", Margin = new Thickness(4) };
            export.Click += Export;
            toolbar.Children.Add(export);
            var notice = new TextBlock
            {
                Text = "CC/CH/HC/HH are counterfactual source-law/transfer pairings. Signed allocations add to the total variance change; they are not independent physical heating experiments. Viewer is a historical snapshot, not a live project view.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4)
            };
            DockPanel.SetDock(notice, Dock.Top);
            root.Children.Add(notice);
            var tabs = new TabControl();
            _summary = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            tabs.Items.Add(new TabItem { Header = "Readback / assumptions", Content = _summary });
            _emitters = AddTable(tabs, "Physical emitters");
            _sources = AddTable(tabs, "Signed source changes");
            _frequencies = AddTable(tabs, "Total spectra");
            _bands = AddTable(tabs, "Band partition");
            _limits = AddTable(tabs, "RMS limits");
            _signals = AddTable(tabs, "Sine / band-noise ratio");
            _groups = AddTable(tabs, "Mechanism groups");
            _dominance = AddTable(tabs, "Sampled dominant-source changes");
            _gridAudit = AddTable(tabs, "Observed grid curvature");
            _neighbors = AddTable(tabs, "Adjacent operating samples");
            var sourcePanel = new DockPanel();
            _source = new ComboBox { Margin = new Thickness(4), MinWidth = 300 };
            DockPanel.SetDock(_source, Dock.Top);
            sourcePanel.Children.Add(_source);
            _sourceSpectrum = Table();
            sourcePanel.Children.Add(_sourceSpectrum);
            tabs.Items.Add(new TabItem { Header = "Per-source spectra", Content = sourcePanel });
            root.Children.Add(tabs);
            Content = root;
            _scenario.SelectionChanged += (s, e) => { if (_ready) Select(); };
            _source.SelectionChanged += (s, e) => { if (_ready) SelectSource(); };
            _ready = true;
            Select();
        }
        private static string N(double value)
        {
            return value.ToString("G6", CultureInfo.InvariantCulture);
        }
        private static DataGrid Table()
        {
            return new DataGrid
            {
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                EnableRowVirtualization = true,
                EnableColumnVirtualization = true,
                SelectionMode = DataGridSelectionMode.Single
            };
        }
        private static DataGrid AddTable(TabControl tabs, string header)
        {
            var table = Table();
            tabs.Items.Add(new TabItem { Header = header, Content = table });
            return table;
        }
        private void Select()
        {
            int index = _scenario.SelectedIndex;
            if (index < 0)
                return;
            var scenario = _report.Scenarios[index];
            var point = _report.OperatingMap.Scenarios[index];
            var readback = _report.Readbacks(index);
            _emitters.ItemsSource = scenario.Emitters;
            _sources.ItemsSource = scenario.Sources;
            _frequencies.ItemsSource = scenario.Frequencies;
            _bands.ItemsSource = scenario.Bands;
            _limits.ItemsSource = scenario.Limits;
            _signals.ItemsSource = readback.Signals;
            _groups.ItemsSource = readback.Partitions;
            _dominance.ItemsSource = readback.DominanceChanges;
            _gridAudit.ItemsSource = _report.AuditGrid(index).Intervals;
            var adjacent = new List<MixedNoiseNeighbor>();
            foreach (var edge in _report.Neighbors())
                if (edge.LeftScenario == index || edge.RightScenario == index)
                    adjacent.Add(edge);
            _neighbors.ItemsSource = adjacent;
            _ready = false;
            _source.Items.Clear();
            foreach (var source in scenario.Sources)
                _source.Items.Add(source.Primitive.Value + " / " + source.Mechanism);
            _source.SelectedIndex = 0;
            _ready = true;
            SelectSource();
            var text = new StringBuilder();
            text.Append("Scenario ").Append(index).Append(": ").Append(N(point.AmbientCelsius)).Append(" degC; bias ")
                .Append(N(point.BiasValue)).Append(' ').AppendLine(_report.OperatingMap.Request.Bias.Unit);
            text.Append("Cold/hot RMS ").Append(N(scenario.Ambient.RmsVolts)).Append(" / ").Append(N(scenario.Heated.RmsVolts)).AppendLine(" V");
            text.Append("Signed variance change ").Append(N(scenario.VarianceChange)).Append(" V2; source-law / transfer allocations ")
                .Append(N(scenario.SourceLawAllocation)).Append(" / ").Append(N(scenario.TransferAllocation)).AppendLine(" V2");
            text.Append("Source/frequency/allocation residuals ").Append(N(scenario.SourceClosureResidual)).Append(" / ")
                .Append(N(scenario.FrequencyClosureResidual)).Append(" / ").Append(N(scenario.AllocationClosureResidual)).AppendLine(" V2");
            text.Append("Cold/hot observed nested-grid differences ").Append(N(scenario.Ambient.QuadratureDifference)).Append(" / ")
                .Append(N(scenario.Heated.QuadratureDifference)).AppendLine(" V2; not error bounds");
            text.Append("Noise RMS limits: ").AppendLine(_report.Settings.Limits.Count == 0 ? "none; pass is vacuous" :
                scenario.SampledLimitsMet ? "pass at sampled condition only" : "at least one explicit RMS bound violated");
            text.AppendLine("The sine/band-noise tab treats each signal frequency separately; not simultaneous multitone signal power. Peak phasors convert to RMS with 1/sqrt(2).");
            text.AppendLine("Signal and noise use the same ideal receiver pole. Noise covers only the requested finite band; zero noise leaves ratio undefined, not infinite.");
            text.AppendLine("No flicker, excess, avalanche, recombination, quantum, correlated or dynamic thermal-fluctuation noise. No continuous safe-area or model accuracy claim.");
            text.AppendLine("Dominance transitions only bracket a change between sampled largest sources. No solved crossover; exact ties retain stable first source.");
            text.AppendLine("Source-law allocation includes carrier bias and resistor value changes as well as T. Crossed spectra are descriptive accounting, not causal experiments.");
            text.AppendLine("\nACCEPTED COMMON EQUILIBRIUM / EXPLICIT INPUT BASIS");
            text.Append(point.Equilibrium.ToText());
            _summary.Text = text.ToString();
        }
        private void SelectSource()
        {
            int index = _scenario.SelectedIndex;
            int source = _source.SelectedIndex;
            if (index < 0 || source < 0)
                return;
            var scenario = _report.Scenarios[index];
            var rows = new List<SourceCell>();
            for (int f = 0; f < scenario.Frequencies.Count; f++)
                rows.Add(new SourceCell
                {
                    FrequencyHz = scenario.Frequencies[f].FrequencyHz,
                    ColdTransferColdLaw = scenario.Ambient.SourceSpectra[source].OutputDensities[f],
                    ColdTransferHotLaw = scenario.SourceChanged.SourceSpectra[source].OutputDensities[f],
                    HotTransferColdLaw = scenario.TransferChanged.SourceSpectra[source].OutputDensities[f],
                    HotTransferHotLaw = scenario.Heated.SourceSpectra[source].OutputDensities[f]
                });
            _sourceSpectrum.ItemsSource = rows;
        }
        private void Export(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export all mixed-noise scenarios, mechanisms and original thermal/AC map",
                Filter = "CSV (*.csv)|*.csv",
                DefaultExt = ".csv",
                AddExtension = true,
                FileName = "mixed-electrothermal-noise-map.csv"
            };
            if (dialog.ShowDialog(this) != true)
                return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName, _report.ToCsv(), new UTF8Encoding(false));
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this, ex.Message, "Mixed-noise map export refused", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
