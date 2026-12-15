using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class AnalogLibraryWindow
    {
        private FrameworkElement BuildLayout()
        {
            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var introduction = new StackPanel();
            introduction.Children.Add(Text("Choose a component. Double-click to place it.", 20));
            introduction.Children.Add(Text("All existing analog models are together here. Saved defaults are ready to use; parameter editing is optional."));
            root.Children.Add(introduction);
            var filters = new Grid { Margin = new Thickness(0, 6, 0, 10) };
            filters.ColumnDefinitions.Add(new ColumnDefinition());
            filters.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var searchPanel = new DockPanel();
            var searchLabel = new Label
            {
                Content = "_Search",
                Target = _search,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(searchLabel, Dock.Left);
            searchPanel.Children.Add(searchLabel);
            searchPanel.Children.Add(_search);
            filters.Children.Add(searchPanel);
            Grid.SetColumn(_exactOnly, 1);
            filters.Children.Add(_exactOnly);
            Grid.SetRow(filters, 1);
            root.Children.Add(filters);
            var content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(205),
                MinWidth = 170
            });
            content.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
                MinWidth = 330
            });
            content.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(340),
                MinWidth = 280
            });
            content.Children.Add(_families);
            Grid.SetColumn(_rows, 1);
            content.Children.Add(_rows);
            var selection = BuildSelectionPanel();
            Grid.SetColumn(selection, 2);
            content.Children.Add(selection);
            Grid.SetRow(content, 2);
            root.Children.Add(content);
            var footer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            footer.Children.Add(_totals);
            footer.Children.Add(_status);
            Grid.SetRow(footer, 3);
            root.Children.Add(footer);
            var actions = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var hint = Text("Enter / double-click: place · Ctrl+F: search · Esc: cancel");
            DockPanel.SetDock(hint, Dock.Left);
            actions.Children.Add(hint);
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            buttons.Children.Add(_place);
            buttons.Children.Add(new Button
            {
                Content = "Cancel",
                IsCancel = true,
                MinWidth = 85,
                Margin = new Thickness(4)
            });
            actions.Children.Add(buttons);
            Grid.SetRow(actions, 4);
            root.Children.Add(actions);
            return root;
        }

        private FrameworkElement BuildSelectionPanel()
        {
            var panel = new StackPanel();
            var labels = new StackPanel();
            labels.Children.Add(_title);
            labels.Children.Add(_summary);
            labels.Children.Add(_evidence);
            panel.Children.Add(labels);
            var bottom = new StackPanel();
            bottom.Children.Add(_pins);
            bottom.Children.Add(_placement);
            var advancedBody = new StackPanel();
            advancedBody.Children.Add(Text("Optional: inspect saved model parameters or open the existing editor before placing. Nothing here is required for ordinary placement."));
            advancedBody.Children.Add(_advanced);
            advancedBody.Children.Add(_quantities);
            var oldBrowser = new Button
            {
                Content = "Source import and detailed evidence tools…",
                Margin = new Thickness(4)
            };
            oldBrowser.Click += (sender, args) =>
            {
                OpenAdvancedBrowser = true;
                DialogResult = true;
            };
            advancedBody.Children.Add(oldBrowser);
            var advanced = new Expander
            {
                Header = "Advanced parameters and source evidence",
                IsExpanded = false,
                Content = advancedBody,
                Margin = new Thickness(4, 8, 4, 4)
            };
            bottom.Children.Add(advanced);
            var border = new Border
            {
                Child = _preview,
                Margin = new Thickness(4),
                BorderThickness = new Thickness(1),
                MinHeight = 210,
                Height = 260
            };
            border.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            panel.Children.Add(border);
            panel.Children.Add(bottom);
            return new ScrollViewer
            {
                Content = panel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
        }
    }
}
