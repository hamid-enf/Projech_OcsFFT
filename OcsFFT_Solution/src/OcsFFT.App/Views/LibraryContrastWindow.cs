using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class LibraryContrastWindow : Window
    {
        private readonly DataGrid _ratios = Table("Resolved theme contrast pairs");
        private readonly DataGrid _brushes = Table("Resolved theme brush resources");
        private readonly TextBox _report = new TextBox
        {
            IsReadOnly = true,
            IsReadOnlyCaretVisible = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(4)
        };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
        private readonly StackPanel _samples = new StackPanel { Margin = new Thickness(8) };
        private readonly CheckBox _onlyFailures = new CheckBox { Content = "Below normal-text threshold only", Margin = new Thickness(4) };
        private LibraryThemeSnapshot _snapshot;

        public LibraryContrastWindow()
        {
            Title = "Library readability · resolved theme resources";
            Width = 1160;
            Height = 820;
            MinWidth = 820;
            MinHeight = 550;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(StyleProperty, "WindowStyle");
            var root = new DockPanel { Margin = new Thickness(12) };
            var heading = new TextBlock
            {
                Text = "Review actual inherited solid brushes, arithmetic contrast ratios and sample surfaces. "
                    + "This is not a rendered-pixel audit or an accessibility conformance certificate. "
                    + "Local workbench colors and custom drawing code require independent review.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 0, 4, 8)
            };
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);
            var footer = new StackPanel();
            footer.Children.Add(_status);
            var actions = new WrapPanel();
            var refresh = ActionButton("Resolve current resources", Refresh);
            var export = ActionButton("Export complete resource review…", Export);
            var close = ActionButton("Close", Close);
            close.IsCancel = true;
            actions.Children.Add(refresh);
            actions.Children.Add(export);
            actions.Children.Add(_onlyFailures);
            actions.Children.Add(close);
            footer.Children.Add(actions);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);
            var tabs = new TabControl();
            tabs.Items.Add(new TabItem { Header = "Ratios", Content = _ratios });
            tabs.Items.Add(new TabItem { Header = "Brush resources", Content = _brushes });
            tabs.Items.Add(new TabItem
            {
                Header = "Paired samples",
                Content = new ScrollViewer { Content = _samples, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            });
            tabs.Items.Add(new TabItem { Header = "Complete report", Content = _report });
            root.Children.Add(tabs);
            Content = root;
            Column(_ratios, "Context", nameof(LibraryContrastResult.Context), 270);
            Column(_ratios, "Contrast", nameof(LibraryContrastResult.RatioText), 100);
            Column(_ratios, "Normal-text threshold", nameof(LibraryContrastResult.Status), 240);
            Column(_ratios, "Large text ≥3:1", nameof(LibraryContrastResult.MeetsLargeText), 130);
            Column(_ratios, "Enhanced ≥7:1", nameof(LibraryContrastResult.MeetsEnhancedNormalText), 130);
            Column(_ratios, "Foreground key", nameof(LibraryContrastResult.ForegroundKey), 190);
            Column(_ratios, "Background key", nameof(LibraryContrastResult.BackgroundKey), 190);
            Column(_brushes, "Resource key", nameof(LibraryBrushRow.Key), 220);
            Column(_brushes, "ARGB color", nameof(LibraryBrushRow.Color), 150);
            Column(_brushes, "Resolution", nameof(LibraryBrushRow.Kind), 260);
            Column(_brushes, "Boundary", nameof(LibraryBrushRow.Boundary), 500);
            _onlyFailures.Checked += (s, e) => ApplyFilter();
            _onlyFailures.Unchecked += (s, e) => ApplyFilter();
            Loaded += (s, e) => Refresh();
            Activated += (s, e) => { if (IsLoaded) Refresh(); };
        }

        private void Refresh()
        {
            _snapshot = LibraryThemeSnapshot.Capture(this);
            _brushes.ItemsSource = _snapshot.Brushes;
            _report.Text = _snapshot.Describe();
            BuildSamples();
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            if (_snapshot == null) return;
            var visible = _snapshot.Rows.Where(row => _onlyFailures.IsChecked != true || !row.MeetsNormalText).ToList();
            _ratios.ItemsSource = visible;
            int below = _snapshot.Rows.Count(row => !row.MeetsNormalText);
            _status.Text = visible.Count + " visible pairs / " + _snapshot.Rows.Count + " measured; " + below
                + " below 4.5:1. Unmeasured findings: " + _snapshot.Findings.Count
                + ". Samples use captured colors; resolve again after changing the theme. Exports include all pairs.";
        }

        private void BuildSamples()
        {
            _samples.Children.Clear();
            if (_snapshot == null) return;
            foreach (var row in _snapshot.Rows)
            {
                var panel = new StackPanel { Margin = new Thickness(12) };
                var title = new TextBlock
                {
                    Text = row.Context + " · " + row.RatioText,
                    FontSize = 16,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap
                };
                var body = new TextBlock
                {
                    Text = "Component model 0123456789 · نام و مشخصات قطعه · R C L diode LED",
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 6, 0, 4)
                };
                var detail = new TextBlock
                {
                    Text = row.ForegroundKey + " / " + row.BackgroundKey + " · " + row.Status,
                    TextWrapping = TextWrapping.Wrap
                };
                Brush ink = Brush(row.CompositedForeground);
                title.Foreground = ink;
                body.Foreground = ink;
                detail.Foreground = ink;
                panel.Children.Add(title);
                panel.Children.Add(body);
                panel.Children.Add(detail);
                var surface = new Border
                {
                    Background = Brush(row.CompositedBackground),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 0, 8),
                    Child = panel
                };
                surface.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
                _samples.Children.Add(surface);
            }
        }

        private void Export()
        {
            if (_snapshot == null) return;
            SupportedLibraryWindow.SaveReport(this, "Export resolved theme review", "library-theme-contrast.txt", _snapshot.Describe(), false);
        }

        private static SolidColorBrush Brush(LibraryColor color)
        {
            var brush = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
            brush.Freeze();
            return brush;
        }

        private static DataGrid Table(string name)
        {
            var table = new DataGrid
            {
                IsReadOnly = true,
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                ClipboardCopyMode = DataGridClipboardCopyMode.IncludeHeader,
                SelectionUnit = DataGridSelectionUnit.CellOrRowHeader,
                SelectionMode = DataGridSelectionMode.Extended,
                EnableRowVirtualization = true,
                Margin = new Thickness(4)
            };
            AutomationProperties.SetName(table, name);
            return table;
        }

        private static void Column(DataGrid table, string title, string path, double width)
        {
            table.Columns.Add(new DataGridTextColumn { Header = title, Binding = new Binding(path), Width = width });
        }

        private static Button ActionButton(string title, Action action)
        {
            var button = new Button { Content = title, Margin = new Thickness(4), MinHeight = 32 };
            button.Click += (s, e) => action();
            return button;
        }
    }
}
