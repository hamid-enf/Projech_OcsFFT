using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    internal sealed class ElectrothermalMapWindow : Window
    {
        private readonly ElectrothermalMapReport _report;
        private readonly ComboBox _quantity;
        private readonly ComboBox _owner;
        private readonly ComboBox _frequency;
        private readonly Grid _cells;
        private readonly TextBlock _legend;
        private readonly TextBox _selection;
        private readonly DataGrid _responses;
        private readonly DataGrid _thermal;
        private readonly DataGrid _limits;
        private readonly DataGrid _edges;
        private readonly Dictionary<Button, ElectrothermalMapScenario> _buttons;
        private ElectrothermalMapScenario _selected;
        private bool _ready;
        internal ElectrothermalMapWindow(Window owner, ElectrothermalMapReport report)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            report.Validate();
            _report = report;
            Owner = owner;
            Title = "Sampled electrothermal operating map — not continuous safe-area certification";
            Width = 1180;
            Height = 850;
            MinWidth = 760;
            MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            _buttons = new Dictionary<Button, ElectrothermalMapScenario>();
            var root = new DockPanel { Margin = new Thickness(8) };
            var toolbar = new WrapPanel();
            DockPanel.SetDock(toolbar, Dock.Top);
            root.Children.Add(toolbar);
            _quantity = new ComboBox { MinWidth = 220, Margin = new Thickness(4) };
            foreach (string quantity in new[] { "Sampled limit status", "Owner temperature (K)", "Owner rise (K)",
                "Owner power (W)", "Heated output magnitude (V)", "Complex response change (V)", "Relative complex change (%)" })
                _quantity.Items.Add(quantity);
            _quantity.SelectedIndex = 0;
            toolbar.Children.Add(_quantity);
            _owner = new ComboBox { MinWidth = 110, Margin = new Thickness(4) };
            foreach (var node in report.Scenarios[0].Thermal)
                _owner.Items.Add(node.Component.Value);
            _owner.SelectedIndex = 0;
            toolbar.Children.Add(_owner);
            _frequency = new ComboBox { MinWidth = 150, Margin = new Thickness(4) };
            foreach (double frequency in report.Request.Band.Frequencies())
                _frequency.Items.Add(N(frequency) + " Hz");
            _frequency.SelectedIndex = 0;
            toolbar.Children.Add(_frequency);
            var export = new Button { Content = "Export complete map CSV", Margin = new Thickness(4) };
            export.Click += Export;
            toolbar.Children.Add(export);
            _legend = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
            DockPanel.SetDock(_legend, Dock.Top);
            root.Children.Add(_legend);
            var split = new Grid();
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
            _cells = new Grid { Margin = new Thickness(4) };
            var scroll = new ScrollViewer
            {
                Content = _cells,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            split.Children.Add(scroll);
            var splitter = new GridSplitter
            {
                Height = 5,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = Brushes.Gray
            };
            Grid.SetRow(splitter, 1);
            split.Children.Add(splitter);
            var tabs = new TabControl();
            Grid.SetRow(tabs, 2);
            split.Children.Add(tabs);
            _selection = new TextBox
            {
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            tabs.Items.Add(new TabItem { Header = "Selected point / assumptions", Content = _selection });
            _thermal = Table();
            _responses = Table();
            _limits = Table();
            _edges = Table();
            tabs.Items.Add(new TabItem { Header = "Thermal owners", Content = _thermal });
            tabs.Items.Add(new TabItem { Header = "All AC samples", Content = _responses });
            tabs.Items.Add(new TabItem { Header = "User limit margins", Content = _limits });
            tabs.Items.Add(new TabItem { Header = "Adjacent secants / transitions", Content = _edges });
            root.Children.Add(split);
            Content = root;
            BuildCells();
            _quantity.SelectionChanged += Changed;
            _owner.SelectionChanged += Changed;
            _frequency.SelectionChanged += Changed;
            _ready = true;
            RefreshCells();
            Select(report.Scenarios[0]);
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
        private static string N(double value)
        {
            return value.ToString("G6", CultureInfo.InvariantCulture);
        }
        private static string Status(ElectrothermalMapScenario scenario)
        {
            return scenario.UndefinedLimitCount > 0 ? "UNDEFINED" : scenario.SampledLimitsMet ? "SAMPLED PASS" : "SAMPLED FAIL";
        }
        private static void Label(Grid grid, string text, int row, int column)
        {
            var label = new TextBlock
            {
                Text = text,
                Margin = new Thickness(5),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(label, row);
            Grid.SetColumn(label, column);
            grid.Children.Add(label);
        }
        private void BuildCells()
        {
            int na = _report.Request.Ambient.Values.Count;
            int nb = _report.Request.Bias.Values.Count;
            for (int i = 0; i <= na; i++)
                _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i <= nb; i++)
                _cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Label(_cells, "Ambient degC / DC bias " + _report.Request.Bias.Unit, 0, 0);
            for (int bi = 0; bi < nb; bi++)
                Label(_cells, N(_report.Request.Bias.Values[bi]), 0, bi + 1);
            for (int ai = 0; ai < na; ai++)
                Label(_cells, N(_report.Request.Ambient.Values[ai]), ai + 1, 0);
            foreach (var scenario in _report.Scenarios)
            {
                var button = new Button
                {
                    MinWidth = 100,
                    MinHeight = 50,
                    Margin = new Thickness(2),
                    Foreground = Brushes.White,
                    Tag = scenario
                };
                button.Click += (sender, args) => Select((ElectrothermalMapScenario)((Button)sender).Tag);
                Grid.SetRow(button, scenario.AmbientIndex + 1);
                Grid.SetColumn(button, scenario.BiasIndex + 1);
                _cells.Children.Add(button);
                _buttons.Add(button, scenario);
            }
        }
        private double? Value(ElectrothermalMapScenario scenario)
        {
            int quantity = _quantity.SelectedIndex;
            if (quantity >= 1 && quantity <= 3)
            {
                var row = scenario.Thermal[_owner.SelectedIndex];
                return quantity == 1 ? row.TemperatureKelvin : quantity == 2 ? row.RiseKelvin : row.PowerWatts;
            }
            var response = scenario.Responses[_frequency.SelectedIndex];
            if (quantity == 4)
                return response.HeatedMagnitude;
            if (quantity == 5)
                return response.ComplexChangeVolts;
            if (quantity == 6)
                return response.RelativeComplexChangePercent;
            return null;
        }
        private void Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_ready)
                RefreshCells();
        }
        private void RefreshCells()
        {
            bool status = _quantity.SelectedIndex == 0;
            _owner.IsEnabled = _quantity.SelectedIndex >= 1 && _quantity.SelectedIndex <= 3;
            _frequency.IsEnabled = _quantity.SelectedIndex >= 4;
            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;
            foreach (var scenario in _report.Scenarios)
            {
                var value = Value(scenario);
                if (value.HasValue)
                {
                    min = Math.Min(min, value.Value);
                    max = Math.Max(max, value.Value);
                }
            }
            foreach (var pair in _buttons)
            {
                var scenario = pair.Value;
                double? value = Value(scenario);
                var button = pair.Key;
                button.Content = "#" + scenario.Index + "\n" + (status ? Status(scenario) : value.HasValue ? N(value.Value) : "undefined");
                button.ToolTip = N(scenario.AmbientCelsius) + " degC; bias " + N(scenario.BiasValue) + " " + _report.Request.Bias.Unit +
                    "; " + Status(scenario) + ". Click for all retained samples. No interpolation between cells.";
                if (status)
                {
                    button.Background = scenario.UndefinedLimitCount > 0 ? Brushes.DimGray : scenario.SampledLimitsMet ? Brushes.DarkGreen : Brushes.DarkRed;
                }
                else if (!value.HasValue)
                {
                    button.Background = Brushes.DimGray;
                }
                else
                {
                    double fraction = max == min ? .5 : (value.Value - min) / (max - min);
                    byte red = (byte)(40 + 170 * fraction);
                    byte blue = (byte)(210 - 170 * fraction);
                    button.Background = new SolidColorBrush(Color.FromRgb(red, 55, blue));
                }
                button.BorderThickness = new Thickness(_selected == scenario ? 3 : 1);
                button.BorderBrush = _selected == scenario ? Brushes.Gold : Brushes.Gray;
            }
            _legend.Text = status ?
                "Each cell is one independently solved sample. Green/red/gray = sampled pass/fail/undefined. With no limits, pass is vacuous. NOT a certified safe operating area." :
                "Color scale for this selected metric: " + (double.IsFinite(min) ? N(min) + " .. " + N(max) : "all undefined") +
                ". Exact samples only, no interpolated surface. Other frequencies/owners remain available below.";
        }
        private void Select(ElectrothermalMapScenario scenario)
        {
            _selected = scenario;
            _thermal.ItemsSource = scenario.Thermal;
            _responses.ItemsSource = scenario.Responses;
            _limits.ItemsSource = scenario.LimitResults;
            var adjacent = new List<ElectrothermalMapEdge>();
            foreach (var edge in _report.Edges)
                if (edge.LeftScenario == scenario.Index || edge.RightScenario == scenario.Index)
                    adjacent.Add(edge);
            _edges.ItemsSource = adjacent;
            var text = new StringBuilder();
            text.Append("Scenario #").Append(scenario.Index).Append("; ambient ").Append(N(scenario.AmbientCelsius)).Append(" degC; DC bias ")
                .Append(N(scenario.BiasValue)).Append(' ').Append(_report.Request.Bias.Unit).Append("; ").AppendLine(Status(scenario));
            text.Append("Source ").Append(_report.Request.Source).Append("; AC drive real/imag ").Append(N(_report.Request.Drive.Real)).Append(" / ")
                .Append(N(_report.Request.Drive.Imaginary)).Append(" peak ").AppendLine(_report.Request.Bias.Unit);
            text.Append("Drive basis: ").AppendLine(_report.Request.DriveBasis);
            text.Append("Ambient basis: ").AppendLine(_report.Request.Ambient.Basis);
            text.Append("Bias basis: ").AppendLine(_report.Request.Bias.Basis);
            text.AppendLine("All other AC sources are zero; their configured DC biases remain. Small-signal drive does not contribute heating.");
            text.AppendLine("AC temperatures are frozen at accepted mixed equilibrium. No dynamic electrothermal poles, global stability or calibrated accuracy claim.");
            text.AppendLine("Adjacent secants/linear transition estimates are sampling aids, not solved crossings or continuous bounds.");
            text.AppendLine("Changing controls here only changes readback; original project, parameters and scene remain unchanged.");
            text.AppendLine("\nACCEPTED MIXED EQUILIBRIUM / EXPLICIT PHYSICAL ASSUMPTIONS");
            text.Append(scenario.Equilibrium.ToText());
            _selection.Text = text.ToString();
            RefreshCells();
        }
        private void Export(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export complete sampled electrothermal map, not only visible cells",
                Filter = "CSV (*.csv)|*.csv",
                DefaultExt = ".csv",
                AddExtension = true,
                FileName = "electrothermal-operating-map.csv"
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
                MessageBox.Show(this, ex.Message, "Operating-map export refused", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
