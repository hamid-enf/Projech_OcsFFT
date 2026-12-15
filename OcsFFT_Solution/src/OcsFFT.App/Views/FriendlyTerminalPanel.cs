using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Human-readable choices, with actual typed identities carried by each item.</summary>
    internal sealed class FriendlyTerminalPanel : DockPanel
    {
        private readonly TextBox _search = new TextBox { MaxLength = 400, Margin = new Thickness(4) };
        private readonly CheckBox _unconnected = new CheckBox { Content = "Unconnected terminals only", Margin = new Thickness(4) };
        private readonly CheckBox _editable = new CheckBox { Content = "Hide breadboard-seated terminals", Margin = new Thickness(4) };
        private readonly DataGrid _terminals = new DataGrid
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
        private readonly ComboBox _destination = new ComboBox
        {
            Margin = new Thickness(4),
            IsEditable = false,
            MaxDropDownHeight = 300
        };
        private readonly TextBlock _selection = new TextBlock { Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _status = new TextBlock { Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap };
        private readonly TextBox _review = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MinHeight = 90,
            MaxHeight = 190,
            Margin = new Thickness(4)
        };
        private readonly TextBlock _count = new TextBlock { Margin = new Thickness(4) };
        private FriendlyTerminalWiring _draft;
        private bool _refreshing;
        internal event Action<string, Func<LabProject, LabProject>> StageRequested;
        internal bool HasPendingChanges => _draft?.PendingCount > 0;

        internal FriendlyTerminalPanel()
        {
            var header = new StackPanel();
            SetDock(header, Dock.Top);
            Children.Add(header);
            header.Children.Add(new TextBlock
            {
                Text = "Connect existing terminals without typing internal IDs",
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(5),
                TextWrapping = TextWrapping.Wrap
            });
            header.Children.Add(new TextBlock
            {
                Text = "Choose a component terminal, choose an existing named net, then queue the assignment. "
                    + "Review the entire batch before applying. Internal identities are shown only to distinguish duplicate human labels. "
                    + "No pin-number matching, implicit ground or automatic wire crossing is used.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(5)
            });
            header.Children.Add(new Label { Content = "Find reference, part, family or terminal", Target = _search });
            header.Children.Add(_search);
            var filters = new WrapPanel();
            filters.Children.Add(_unconnected);
            filters.Children.Add(_editable);
            header.Children.Add(filters);
            header.Children.Add(_count);
            var footer = new StackPanel();
            SetDock(footer, Dock.Bottom);
            Children.Add(footer);
            footer.Children.Add(_selection);
            footer.Children.Add(new Label { Content = "Destination — existing real main-graph net", Target = _destination });
            footer.Children.Add(_destination);
            var queue = new WrapPanel();
            Button(queue, "Queue selected assignment", Queue);
            Button(queue, "Reset selected terminal", ResetSelected);
            Button(queue, "Clear queued assignments", ResetAll);
            footer.Children.Add(queue);
            footer.Children.Add(_review);
            var actions = new WrapPanel();
            Button(actions, "Review queued wiring", Review);
            Button(actions, "Apply batch to staged document", Apply);
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            Column("Reference", "Reference", 85);
            Column("Terminal", "PinName", 90);
            Column("Part", "PartName", 180);
            Column("Family", "Family", 130);
            Column("Current net", "CurrentNet", 130);
            _terminals.Columns.Add(new DataGridCheckBoxColumn
            {
                Header = "Seated",
                Binding = new System.Windows.Data.Binding("IsSeated"),
                Width = 65
            });
            Children.Add(_terminals);
            _search.TextChanged += (sender, args) => Filter();
            _unconnected.Checked += (sender, args) => Filter();
            _unconnected.Unchecked += (sender, args) => Filter();
            _editable.Checked += (sender, args) => Filter();
            _editable.Unchecked += (sender, args) => Filter();
            _terminals.SelectionChanged += (sender, args) => Selected();
            System.Windows.Automation.AutomationProperties.SetName(_search, "Search real component terminals");
            System.Windows.Automation.AutomationProperties.SetName(_destination, "Existing destination main net");
            System.Windows.Automation.AutomationProperties.SetName(_terminals, "Retained physical terminals");
        }

        internal void Load(LabProject project)
        {
            _refreshing = true;
            try
            {
                _draft = new FriendlyTerminalWiring(project);
                _destination.ItemsSource = _draft.Nets;
                _destination.SelectedItem = null;
                _review.Text = _draft.Describe();
                _status.Text = "Choices reflect the current staged graph. The owner document is not adopted until Adopt is pressed.";
            }
            finally
            {
                _refreshing = false;
            }
            Filter();
        }

        internal void FocusTerminal(PinId pin)
        {
            RequireDraft();
            var terminal = _draft.Terminals.FirstOrDefault(item => item.Pin == pin)
                ?? throw new ArgumentException("This terminal is not a retained physical terminal supported by the named wiring tab. Use its existing native/instrument workflow.");
            _search.Text = "";
            _unconnected.IsChecked = false;
            _editable.IsChecked = false;
            Filter();
            _terminals.SelectedItem = terminal;
            _terminals.ScrollIntoView(terminal);
            Selected();
            _status.Text = "Terminal located from document review. Queued assignments were retained; no connection was changed.";
        }

        internal bool ConfirmDiscard(Window owner)
        {
            return !HasPendingChanges || MessageBox.Show(owner,
                "Discard queued terminal choices? They have not been applied to the staged document.",
                "Queued terminal wiring", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        }

        private void Filter()
        {
            if (_refreshing || _draft == null)
                return;
            var before = (_terminals.SelectedItem as FriendlyTerminal)?.Pin;
            var rows = _draft.Search(_search.Text, _unconnected.IsChecked == true, _editable.IsChecked == true);
            _terminals.ItemsSource = rows;
            if (before.HasValue)
                _terminals.SelectedItem = rows.FirstOrDefault(terminal => terminal.Pin == before.Value);
            _count.Text = rows.Count + " of " + _draft.Terminals.Count + " real retained terminals · "
                + _draft.Nets.Count + " existing nets · " + _draft.PendingCount + " queued change(s)";
            Selected();
        }

        private void Selected()
        {
            if (_refreshing || _draft == null)
                return;
            if (_terminals.SelectedItem is not FriendlyTerminal terminal)
            {
                _selection.Text = "Choose one actual terminal above.";
                _destination.SelectedItem = null;
                _destination.IsEnabled = false;
                return;
            }
            _selection.Text = terminal.Label + (terminal.IsSeated
                ? " — breadboard seated; detach the seat in the main workflow before free-wire reassignment."
                : " — choose an existing destination below.");
            _destination.IsEnabled = !terminal.IsSeated;
            _destination.SelectedItem = _draft.Destination(terminal.Pin);
        }

        private void Queue()
        {
            var terminal = RequireSelected();
            if (_destination.SelectedItem is not FriendlyNetChoice destination)
                throw new ArgumentException("Choose an existing net from the destination list.");
            _draft.Assign(terminal.Pin, destination.Id);
            _review.Text = _draft.Describe();
            Filter();
            _status.Text = "Assignment queued only. Review and apply the batch before adopting the staged document.";
        }

        private void ResetSelected()
        {
            var terminal = RequireSelected();
            _draft.Reset(terminal.Pin);
            _review.Text = _draft.Describe();
            Filter();
        }

        private void ResetAll()
        {
            RequireDraft();
            if (!ConfirmDiscard(Window.GetWindow(this)))
                return;
            _draft.ResetAll();
            _review.Text = _draft.Describe();
            Filter();
        }

        private void Review()
        {
            RequireDraft();
            _review.Text = _draft.Describe();
        }

        private void Apply()
        {
            RequireDraft();
            _draft.Plan();
            var owner = Window.GetWindow(this);
            if (MessageBox.Show(owner, _draft.Describe() + "\nApply these changes to the staged document?",
                "Review electrical connectivity", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            if (StageRequested == null)
                throw new InvalidOperationException("No staged document editor is attached.");
            var draft = _draft;
            StageRequested.Invoke("Named terminal wiring", current => draft.ApplyTo(current));
        }

        private FriendlyTerminal RequireSelected()
        {
            RequireDraft();
            return _terminals.SelectedItem as FriendlyTerminal
                ?? throw new ArgumentException("Choose a real terminal from the list first.");
        }

        private void RequireDraft()
        {
            if (_draft == null)
                throw new InvalidOperationException("Load the actual staged document first.");
        }

        private void Column(string header, string path, double width)
        {
            _terminals.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new System.Windows.Data.Binding(path),
                Width = width
            });
        }

        private void Button(Panel panel, string text, Action action)
        {
            var button = new Button { Content = text, Margin = new Thickness(4), Padding = new Thickness(5, 3, 5, 3) };
            button.Click += (sender, args) =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    _status.Text = "Terminal assignment refused; no staged document was adopted: " + ex.Message;
                }
            };
            panel.Children.Add(button);
        }
    }
}
