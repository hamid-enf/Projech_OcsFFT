using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Optional typed controls backed by the retained models, not a second model store.</summary>
    internal sealed class RetainedParameterPanel : DockPanel
    {
        private readonly StackPanel _rows = new StackPanel();
        private readonly TextBox _search = new TextBox { Margin = new Thickness(4), MaxLength = 400 };
        private readonly TextBox _reference = new TextBox { Margin = new Thickness(4), MaxLength = 4000 };
        private readonly TextBox _uncertainty = new TextBox { Margin = new Thickness(4), MaxLength = 30 };
        private readonly CheckBox _changed = new CheckBox { Content = "Show changed fields only", Margin = new Thickness(4) };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5) };
        private readonly TextBlock _count = new TextBlock { Margin = new Thickness(4) };
        private readonly Dictionary<string, FrameworkElement> _cards = new Dictionary<string, FrameworkElement>(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBox> _inputs = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        private RetainedParameterDraft _draft;
        private bool _loading;
        internal event Action<AssemblyComponent> Applied;
        internal bool HasPendingChanges => _draft?.IsDirty == true;

        internal RetainedParameterPanel()
        {
            LastChildFill = true;
            var header = new StackPanel();
            SetDock(header, Dock.Top);
            Children.Add(header);
            header.Children.Add(new TextBlock
            {
                Text = "Optional parameters · keep the supplied defaults to place immediately",
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(5)
            });
            header.Children.Add(new TextBlock
            {
                Text = "Values use the original model's SI units and limits. Examples: 4.7k, 100n, 2.5mA. "
                    + "Only changed inputs become user-defined; unchanged evidence is retained. "
                    + "These controls do not edit package geometry, wiring, validity laws or initial operating results.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(5)
            });
            header.Children.Add(new TextBlock { Text = "Find a coefficient, meaning or unit", Margin = new Thickness(4) });
            header.Children.Add(_search);
            header.Children.Add(_changed);
            header.Children.Add(_count);
            var footer = new StackPanel();
            SetDock(footer, Dock.Bottom);
            Children.Add(footer);
            footer.Children.Add(new TextBlock { Text = "Source / assumption for changed values (required only for a change)", Margin = new Thickness(4) });
            footer.Children.Add(_reference);
            footer.Children.Add(new TextBlock { Text = "Optional uncertainty (%) — blank means not stated, not zero", Margin = new Thickness(4) });
            footer.Children.Add(_uncertainty);
            var actions = new WrapPanel();
            AddButton(actions, "Review changes", Review);
            AddButton(actions, "Apply parameters to staged part", Apply);
            AddButton(actions, "Reset parameter draft", Reset);
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            Children.Add(new ScrollViewer
            {
                Content = _rows,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            });
            _search.TextChanged += (sender, args) => Filter();
            _changed.Checked += (sender, args) => Filter();
            _changed.Unchecked += (sender, args) => Filter();
            _reference.TextChanged += (sender, args) =>
            {
                if (_draft != null && !_loading)
                    _draft.Reference = _reference.Text;
            };
            _uncertainty.TextChanged += (sender, args) =>
            {
                if (_draft != null && !_loading)
                    _draft.UncertaintyText = _uncertainty.Text;
            };
        }

        internal void Load(AssemblyComponent construction)
        {
            _loading = true;
            try
            {
                _draft = new RetainedParameterDraft(construction);
                _rows.Children.Clear();
                _cards.Clear();
                _inputs.Clear();
                _reference.Text = "";
                _uncertainty.Text = "";
                _search.Text = "";
                _changed.IsChecked = false;
                string previousGroup = null;
                foreach (var field in _draft.Fields)
                {
                    var card = BuildCard(field, field.Group != previousGroup);
                    _rows.Children.Add(card);
                    _cards.Add(field.Path, card);
                    previousGroup = field.Group;
                }
                if (_draft.Fields.Count == 0)
                {
                    _rows.Children.Add(new TextBlock
                    {
                        Text = "This existing construction has no scalar adapter in the simple editor. "
                            + "Its retained defaults remain usable without configuration. "
                            + "Use the advanced record only if you need its other existing settings.",
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(12)
                    });
                }
                _status.Text = "No parameters have been changed. Preview and placement retain the supplied model.";
            }
            finally
            {
                _loading = false;
            }
            Filter();
        }

        internal bool ConfirmDiscard(Window owner)
        {
            return !HasPendingChanges || MessageBox.Show(owner,
                "Discard unapplied parameter entries? Apply parameters first to retain them in the staged record.",
                "Unapplied parameters", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        }

        private FrameworkElement BuildCard(RetainedParameterField field, bool heading)
        {
            var content = new StackPanel { Margin = new Thickness(6) };
            if (heading)
            {
                content.Children.Add(new TextBlock
                {
                    Text = field.Group,
                    FontSize = 16,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 5, 0, 6)
                });
            }
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new Label { Content = field.Key, VerticalAlignment = VerticalAlignment.Center };
            top.Children.Add(label);
            var input = new TextBox
            {
                Text = field.ValueText,
                Tag = field.Path,
                IsReadOnly = field.HasRestrictedValidity,
                MaxLength = 120,
                Margin = new Thickness(4),
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = field.Meaning
            };
            _inputs.Add(field.Path, input);
            label.Target = input;
            Automation(input, field.Group + " " + field.Key + " in " + field.Unit);
            Grid.SetColumn(input, 1);
            top.Children.Add(input);
            var unit = new TextBlock { Text = field.Unit, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
            Grid.SetColumn(unit, 2);
            top.Children.Add(unit);
            var reset = new Button { Content = "Reset", Padding = new Thickness(5, 2, 5, 2), Margin = new Thickness(4) };
            reset.Click += (sender, args) =>
            {
                _draft.Reset(field.Path);
                input.Text = _draft.Text(field.Path);
            };
            Grid.SetColumn(reset, 3);
            top.Children.Add(reset);
            content.Children.Add(top);
            content.Children.Add(new TextBlock { Text = field.Meaning, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) });
            content.Children.Add(new TextBlock
            {
                Text = "Model limits: " + field.LimitsText + " " + field.Unit
                    + (field.HasRestrictedValidity ? " · restricted validity retained; advanced editing only" : ""),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4)
            });
            content.Children.Add(new TextBlock
            {
                Text = "Retained source: " + field.Evidence,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4),
                Opacity = .8
            });
            var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
            content.Children.Add(error);
            input.TextChanged += (sender, args) =>
            {
                if (_loading || _draft == null)
                    return;
                _draft.SetText(field.Path, input.Text);
                string message = _draft.ValidationError(field.Path);
                error.Text = message;
                input.ToolTip = message.Length == 0 ? field.Meaning : message;
                error.Foreground = message.Length == 0 ? Brushes.DarkGreen : Brushes.IndianRed;
                _status.Text = _draft.IsDirty
                    ? "Unapplied entries: review and apply before using preview, export or placement."
                    : "The supplied values are unchanged.";
                Filter();
            };
            return new Border
            {
                Child = content,
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(0, 0, 0, .5),
                Margin = new Thickness(3)
            };
        }

        private void Filter()
        {
            if (_loading || _draft == null)
                return;
            var shown = new HashSet<string>(_draft.Search(_search.Text, _changed.IsChecked == true).Select(field => field.Path), StringComparer.Ordinal);
            foreach (var pair in _cards)
                pair.Value.Visibility = shown.Contains(pair.Key) ? Visibility.Visible : Visibility.Collapsed;
            _count.Text = shown.Count + " of " + _draft.Fields.Count + " existing scalar inputs";
        }

        private void Review()
        {
            RequireDraft();
            var differences = _draft.Differences();
            _status.Text = differences.Count == 0
                ? "No numerical change; original coefficient evidence will be retained."
                : string.Join(Environment.NewLine, differences.Select(difference => difference.ToString()))
                    + Environment.NewLine + "Changed inputs are user-defined, never manufacturer-qualified by this editor.";
        }

        private void Apply()
        {
            RequireDraft();
            var changed = _draft.Commit();
            Applied?.Invoke(changed);
            Load(changed);
            _status.Text = "Parameters copied into the staged part; main-project adoption has not happened. "
                + "The complete existing model and package were strictly reopened. This is not a simulation result.";
        }

        private void Reset()
        {
            RequireDraft();
            if (!ConfirmDiscard(Window.GetWindow(this)))
                return;
            _draft.ResetAll();
            // Reconstruct controls from the original numeric fields without
            // executing Commit or replacing evidence on unchanged parameters.
            foreach (var pair in _inputs)
                pair.Value.Text = _draft.Text(pair.Key);
            _reference.Text = "";
            _uncertainty.Text = "";
            Filter();
            _status.Text = "Parameter draft reset; the staged part is unchanged.";
        }

        private void RequireDraft()
        {
            if (_draft == null)
                throw new InvalidOperationException("Choose a retained construction first.");
        }

        private void AddButton(Panel parent, string text, Action action)
        {
            var button = new Button { Content = text, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(4) };
            button.Click += (sender, args) =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    _status.Text = "Parameter edit refused; staged part unchanged: " + ex.Message;
                }
            };
            parent.Children.Add(button);
        }

        private static void Automation(DependencyObject input, string name)
        {
            System.Windows.Automation.AutomationProperties.SetName(input, name);
        }

    }
}
