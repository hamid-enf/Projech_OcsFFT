using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Read-only document inspection with explicit navigation back to existing editing controls.</summary>
    internal sealed class CircuitReviewPanel : DockPanel
    {
        private readonly TextBox _search = new TextBox { Margin = new Thickness(4), MaxLength = CircuitReviewQuery.MaximumLength };
        private readonly ComboBox _kind = new ComboBox { Margin = new Thickness(4), MinWidth = 105 };
        private readonly ComboBox _sort = new ComboBox { Margin = new Thickness(4), MinWidth = 105, ItemsSource = Enum.GetValues<CircuitReviewSort>() };
        private readonly CheckBox _descending = new CheckBox { Content = "Descending", Margin = new Thickness(4) };
        private readonly CheckBox _attention = new CheckBox { Content = "Attention items only", Margin = new Thickness(4) };
        private readonly CheckBox _findings = new CheckBox { Content = "Findings only", Margin = new Thickness(4) };
        private readonly TextBlock _summary = new TextBlock { Margin = new Thickness(5), TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _status = new TextBlock { Margin = new Thickness(5), TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _filterLabel = new TextBlock { Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap };
        private readonly DataGrid _rows = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true,
            Margin = new Thickness(4)
        };
        private readonly TextBox _detail = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(4)
        };
        private readonly TextBox _existingWarnings = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(4)
        };
        private readonly ComboBox _related = new ComboBox { Margin = new Thickness(4), MaxDropDownHeight = 260 };
        private readonly DispatcherTimer _filterTimer;
        private CircuitReviewWorkspace _workspace;
        private bool _syncing;
        internal event Action<PinId> TerminalRequested;
        internal event Action<NetId> NetRequested;
        internal event Action<ComponentInstanceId> ComponentRequested;

        internal CircuitReviewPanel()
        {
            var header = new StackPanel();
            SetDock(header, Dock.Top);
            Children.Add(header);
            header.Children.Add(new TextBlock
            {
                Text = "Review the actual saved circuit before changing it",
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(5),
                TextWrapping = TextWrapping.Wrap
            });
            header.Children.Add(_summary);
            header.Children.Add(new TextBlock { Text = CircuitReviewSnapshot.Disclaimer, Margin = new Thickness(5), TextWrapping = TextWrapping.Wrap });
            header.Children.Add(new Label { Content = "Search components, terminals, nets, routes and review items", Target = _search });
            _search.ToolTip = CircuitReviewQuery.Help;
            header.Children.Add(_search);
            var filters = new WrapPanel();
            filters.Children.Add(new TextBlock { Text = "Show", Margin = new Thickness(4), VerticalAlignment = VerticalAlignment.Center });
            _kind.Items.Add("All objects");
            foreach (var kind in Enum.GetValues<CircuitReviewKind>())
                _kind.Items.Add(kind);
            _kind.SelectedIndex = 0;
            filters.Children.Add(_kind);
            filters.Children.Add(_findings);
            filters.Children.Add(_attention);
            filters.Children.Add(new TextBlock { Text = "Order", Margin = new Thickness(4), VerticalAlignment = VerticalAlignment.Center });
            _sort.SelectedItem = CircuitReviewSort.DocumentOrder;
            filters.Children.Add(_sort);
            filters.Children.Add(_descending);
            header.Children.Add(filters);
            var navigation = new WrapPanel();
            Button(navigation, "Back", () => NavigateHistory(false));
            Button(navigation, "Forward", () => NavigateHistory(true));
            Button(navigation, "Reset filters", ResetFilters);
            Button(navigation, "Related to selected object", ShowRelated);
            Button(navigation, "Clear related filter", () => { RequireWorkspace(); _workspace.ClearRelated(); RefreshRows(); });
            header.Children.Add(navigation);
            header.Children.Add(_filterLabel);
            var footer = new StackPanel();
            SetDock(footer, Dock.Bottom);
            Children.Add(footer);
            var actions = new WrapPanel();
            Button(actions, "Open selected terminal choices", OpenTerminal);
            Button(actions, "Use selected net in explicit operations", OpenNet);
            Button(actions, "Use selected component in existing operations", OpenComponent);
            Button(actions, "Export visible review…", () => Save(false));
            Button(actions, "Export visible CSV…", () => Save(true));
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            var split = new Grid();
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.1, GridUnitType.Star), MinHeight = 95 });
            split.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 100 });
            Column("Kind", "KindText", 85);
            Column("Severity", "SeverityText", 85);
            Column("Reference", "Reference", 85);
            Column("Name", "Name", 220);
            Column("State", "State", 190);
            Column("Net", "NetName", 150);
            split.Children.Add(_rows);
            var splitter = new GridSplitter { Height = 5, HorizontalAlignment = HorizontalAlignment.Stretch };
            Grid.SetRow(splitter, 1);
            split.Children.Add(splitter);
            var details = new DockPanel();
            Grid.SetRow(details, 2);
            split.Children.Add(details);
            var relatedBar = new DockPanel();
            SetDock(relatedBar, Dock.Top);
            details.Children.Add(relatedBar);
            var follow = new Button { Content = "Inspect related object", Margin = new Thickness(4), Padding = new Thickness(4) };
            SetDock(follow, Dock.Right);
            relatedBar.Children.Add(follow);
            relatedBar.Children.Add(_related);
            follow.Click += (sender, args) => Guard(FollowRelated);
            var tabs = new TabControl();
            tabs.Items.Add(new TabItem { Header = "Selected object / remedy", Content = _detail });
            tabs.Items.Add(new TabItem { Header = "Existing topology messages", Content = _existingWarnings });
            details.Children.Add(tabs);
            Children.Add(split);
            _filterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            _filterTimer.Tick += (sender, args) => { _filterTimer.Stop(); Guard(ApplyFilter); };
            _search.TextChanged += (sender, args) => ScheduleFilter();
            _kind.SelectionChanged += (sender, args) => ScheduleFilter();
            _sort.SelectionChanged += (sender, args) => ScheduleFilter();
            foreach (var check in new[] { _descending, _attention, _findings })
            {
                check.Checked += (sender, args) => ScheduleFilter();
                check.Unchecked += (sender, args) => ScheduleFilter();
            }
            _rows.SelectionChanged += (sender, args) => Guard(Selected);
            Unloaded += (sender, args) => _filterTimer.Stop();
            Loaded += (sender, args) => ScheduleFilter();
            Automation(_rows, "Saved circuit review inventory");
            Automation(_related, "Related actual circuit objects");
            Automation(_search, "Search saved circuit review");
        }

        internal void Load(LabProject project)
        {
            _filterTimer.Stop();
            if (_workspace == null)
                _workspace = new CircuitReviewWorkspace(project);
            else
                _workspace.Reload(project);
            SyncQueryControls();
            _summary.Text = _workspace.Snapshot.Counts.Summary;
            _existingWarnings.Text = string.Join(Environment.NewLine, _workspace.Snapshot.ExistingTopologyWarnings)
                + Environment.NewLine + CircuitReviewSnapshot.Disclaimer;
            RefreshRows();
            _status.Text = "Inspection refreshed from the staged document. No edit, repair, solver run or owner adoption occurred.";
        }

        private void ScheduleFilter()
        {
            if (_syncing || _workspace == null)
                return;
            _filterTimer.Stop();
            _filterTimer.Start();
        }

        private void ApplyFilter()
        {
            RequireWorkspace();
            CircuitReviewKind? kind = _kind.SelectedItem is CircuitReviewKind selectedKind ? selectedKind : null;
            var query = new CircuitReviewQuery(_search.Text, kind, findingsOnly: _findings.IsChecked == true,
                attentionOnly: _attention.IsChecked == true);
            var sort = _sort.SelectedItem is CircuitReviewSort selectedSort ? selectedSort : CircuitReviewSort.DocumentOrder;
            _workspace.Filter(query, sort, _descending.IsChecked == true);
            RefreshRows();
            _status.Text = "Literal review filter applied. No matches does not mean the full document has no findings.";
        }

        private void RefreshRows()
        {
            _syncing = true;
            try
            {
                _rows.ItemsSource = _workspace.Visible;
                _rows.SelectedItem = _workspace.Selected;
                _filterLabel.Text = _workspace.Visible.Count + " of " + _workspace.Snapshot.Rows.Count + " review rows shown"
                    + (_workspace.HasRelatedFilter ? " · related to " + _workspace.RelatedLabel : "");
                _detail.Text = _workspace.SelectionReport();
                _related.ItemsSource = _workspace.Selected?.Related;
                _related.SelectedIndex = -1;
            }
            finally
            {
                _syncing = false;
            }
        }

        private void Selected()
        {
            if (_syncing || _workspace == null)
                return;
            if (_rows.SelectedItem is CircuitReviewRow row)
                _workspace.Select(row.Key);
            else
                _workspace.ClearSelection();
            _detail.Text = _workspace.SelectionReport();
            _related.ItemsSource = _workspace.Selected?.Related;
            _related.SelectedIndex = -1;
        }

        private void ResetFilters()
        {
            RequireWorkspace();
            _workspace.ClearRelated();
            _workspace.Filter(new CircuitReviewQuery());
            SyncQueryControls();
            RefreshRows();
        }

        private void NavigateHistory(bool forward)
        {
            RequireWorkspace();
            if (forward)
                _workspace.Forward();
            else
                _workspace.Back();
            SyncQueryControls();
            RefreshRows();
            _rows.ScrollIntoView(_workspace.Selected);
        }

        private void ShowRelated()
        {
            var row = RequireSelection();
            _workspace.ShowRelated(row.Target);
            RefreshRows();
        }

        private void FollowRelated()
        {
            RequireWorkspace();
            if (_related.SelectedItem is not CircuitReviewTarget target)
                throw new ArgumentException("Choose a related actual document object first.");
            _workspace.Navigate(target);
            SyncQueryControls();
            RefreshRows();
            _rows.ScrollIntoView(_workspace.Selected);
        }

        private void SyncQueryControls()
        {
            _filterTimer.Stop();
            _syncing = true;
            try
            {
                _search.Text = _workspace.Query.Text;
                _kind.SelectedItem = _workspace.Query.Kind.HasValue ? (object)_workspace.Query.Kind.Value : "All objects";
                _findings.IsChecked = _workspace.Query.FindingsOnly;
                _attention.IsChecked = _workspace.Query.AttentionOnly;
                _sort.SelectedItem = _workspace.Sort;
                _descending.IsChecked = _workspace.Descending;
            }
            finally
            {
                _syncing = false;
            }
        }

        private void OpenTerminal()
        {
            var row = RequireSelection();
            if (!row.Target.Pin.HasValue)
                throw new ArgumentException("Select a terminal row or a terminal finding first.");
            if (TerminalRequested == null)
                throw new InvalidOperationException("No terminal editor is attached.");
            TerminalRequested.Invoke(row.Target.Pin.Value);
        }

        private void OpenNet()
        {
            var row = RequireSelection();
            if (!row.Target.Net.HasValue)
                throw new ArgumentException("Select a net or connected terminal row first.");
            if (NetRequested == null)
                throw new InvalidOperationException("No explicit net controls are attached.");
            NetRequested.Invoke(row.Target.Net.Value);
            _status.Text = "Actual net selected in existing explicit operations. No net operation has been applied.";
        }

        private void OpenComponent()
        {
            var row = RequireSelection();
            if (!row.Target.Component.HasValue)
                throw new ArgumentException("Select a component or its terminal first.");
            if (ComponentRequested == null)
                throw new InvalidOperationException("No component controls are attached.");
            ComponentRequested.Invoke(row.Target.Component.Value);
            _status.Text = "Actual component selected in existing controls. No duplication, movement or edit has occurred.";
        }

        private void Save(bool csv)
        {
            RequireWorkspace();
            ApplyFilter();
            string text = csv ? _workspace.VisibleCsv() : _workspace.VisibleReport();
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = csv ? "circuit-review-visible.csv" : "circuit-review-visible.txt",
                Filter = csv ? "Review CSV (*.csv)|*.csv" : "Review text (*.txt)|*.txt"
            };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true)
                return;
            File.WriteAllText(dialog.FileName, text);
            _status.Text = "Exported the visible filtered review only; not a project save, solver netlist or pass certificate.";
        }

        private CircuitReviewRow RequireSelection()
        {
            RequireWorkspace();
            return _workspace.Selected ?? throw new ArgumentException("Choose an actual review row first.");
        }

        private void RequireWorkspace()
        {
            if (_workspace == null)
                throw new InvalidOperationException("Load the staged main document before reviewing it.");
        }

        private void Column(string label, string path, double width)
        {
            _rows.Columns.Add(new DataGridTextColumn { Header = label, Binding = new System.Windows.Data.Binding(path), Width = width });
        }

        private void Button(Panel parent, string label, Action action)
        {
            var button = new Button { Content = label, Margin = new Thickness(4), Padding = new Thickness(5, 3, 5, 3) };
            button.Click += (sender, args) => Guard(action);
            parent.Children.Add(button);
        }

        private void Guard(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                _status.Text = "Review action refused; the main document is unchanged: " + ex.Message;
            }
        }

        private static void Automation(DependencyObject target, string name)
        {
            System.Windows.Automation.AutomationProperties.SetName(target, name);
        }
    }
}
