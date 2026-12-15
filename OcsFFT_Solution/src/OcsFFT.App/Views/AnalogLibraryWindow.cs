using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// Simple placement surface for all existing analog models. Source import,
    /// law editing, and audit tools remain separate optional advanced workflows.
    /// </summary>
    internal sealed partial class AnalogLibraryWindow : Window
    {
        private readonly DiscreteSourceShelf _shelf;
        private readonly TextBox _search;
        private readonly TreeView _families;
        private readonly DataGrid _rows;
        private readonly ComponentAssemblyViewport _preview;
        private readonly TextBlock _title;
        private readonly TextBlock _summary;
        private readonly TextBlock _evidence;
        private readonly TextBlock _pins;
        private readonly TextBlock _placement;
        private readonly TextBlock _status;
        private readonly TextBlock _totals;
        private readonly Button _place;
        private readonly Button _advanced;
        private readonly CheckBox _exactOnly;
        private readonly DataGrid _quantities;
        private readonly DispatcherTimer _searchDelay;
        private readonly DispatcherTimer _previewDelay;
        private readonly Dictionary<string, Model3DGroup> _previewCache;
        private readonly Queue<string> _previewOrder;
        private AnalogCatalog _catalog;
        private string _family;
        private string _subgroup;
        private bool _closed;
        private bool _buildingTree;
        private bool _refreshing;
        private string _previewKey;
        private static string _lastKey;
        private static string _lastSearch = "";

        public AnalogCatalogEntry SelectedEntry { get; private set; }
        public bool EditBeforePlacement { get; private set; }
        public bool OpenAdvancedBrowser { get; private set; }

        public AnalogLibraryWindow(DiscreteSourceShelf shelf)
        {
            _shelf = shelf ?? throw new ArgumentNullException(nameof(shelf));
            Title = "Analog component library";
            Width = 1220;
            Height = 820;
            MinWidth = 960;
            MinHeight = 650;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(StyleProperty, "WindowStyle");
            SetResourceReference(BackgroundProperty, "Brush.Window");
            SetResourceReference(ForegroundProperty, "Brush.Text");
            _search = new TextBox
            {
                MaxLength = 300,
                Margin = new Thickness(0, 4, 12, 4),
                MinHeight = 32,
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "Search name, family, package or pin. All words must match; order does not matter."
            };
            _families = new TreeView
            {
                MinWidth = 180,
                Margin = new Thickness(0, 0, 10, 0)
            };
            _families.SetResourceReference(Control.BackgroundProperty, "Brush.Surface");
            _families.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
            _families.SetResourceReference(Control.BorderBrushProperty, "Brush.Border");
            _rows = CreateRows();
            _preview = new ComponentAssemblyViewport();
            _title = Text("Select a component", 19);
            _summary = Text("Defaults load automatically. Advanced editing is optional.");
            _evidence = Text("");
            _pins = Text("");
            _placement = Text("");
            _status = Text("Loading existing analog models…");
            _totals = Text("");
            _place = new Button
            {
                Content = "Place component",
                IsEnabled = false,
                MinWidth = 150,
                MinHeight = 38,
                Margin = new Thickness(4)
            };
            _advanced = new Button
            {
                Content = "Edit parameters first…",
                IsEnabled = false,
                Margin = new Thickness(4)
            };
            _exactOnly = new CheckBox
            {
                Content = "My exact source identities only",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4)
            };
            _quantities = CreateQuantities();
            _previewCache = new Dictionary<string, Model3DGroup>(StringComparer.Ordinal);
            _previewOrder = new Queue<string>();
            _searchDelay = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(120)
            };
            _previewDelay = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            Content = BuildLayout();
            InstallEvents();
            AutomationProperties.SetName(_search, "Search all analog components");
            AutomationProperties.SetName(_families, "Analog component families and subgroups");
            AutomationProperties.SetName(_rows, "Matching components; double-click or press Enter to place");
            AutomationProperties.SetName(_preview, "Actual component package preview");
            AutomationProperties.SetName(_place, "Place selected component with its saved defaults");
        }

        private static DataGrid CreateRows()
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                CanUserReorderColumns = false,
                SelectionMode = DataGridSelectionMode.Single,
                SelectionUnit = DataGridSelectionUnit.FullRow,
                EnableRowVirtualization = true,
                EnableColumnVirtualization = true,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeaderWidth = 0,
                MinWidth = 320,
                Margin = new Thickness(0, 0, 10, 0)
            };
            VirtualizingPanel.SetIsVirtualizing(grid, true);
            VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
            ScrollViewer.SetCanContentScroll(grid, true);
            Column(grid, "Component", nameof(AnalogCatalogEntry.Name), 2.4, 170);
            Column(grid, "Type", nameof(AnalogCatalogEntry.Subgroup), 1.4, 100);
            Column(grid, "Default", nameof(AnalogCatalogEntry.Defaults), 1.4, 110);
            Column(grid, "Pins", nameof(AnalogCatalogEntry.PinCount), .4, 45);
            return grid;
        }

        private static DataGrid CreateQuantities()
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                EnableRowVirtualization = true,
                MaxHeight = 220,
                HeadersVisibility = DataGridHeadersVisibility.Column
            };
            Column(grid, "Parameter", nameof(AnalogCatalogQuantity.Name), 2, 100);
            Column(grid, "Default", nameof(AnalogCatalogQuantity.Typical), 1, 75);
            Column(grid, "Unit", nameof(AnalogCatalogQuantity.Unit), .7, 50);
            Column(grid, "Basis", nameof(AnalogCatalogQuantity.Basis), 1, 80);
            return grid;
        }

        private static void Column(DataGrid grid, string title, string property, double weight, double minimum)
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = title,
                Binding = new Binding(property),
                Width = new DataGridLength(weight, DataGridLengthUnitType.Star),
                MinWidth = minimum
            });
        }

        private static TextBlock Text(string value, double size = 12)
        {
            var text = new TextBlock
            {
                Text = value,
                FontSize = size,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 3, 4, 5)
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
            return text;
        }
    }
}
