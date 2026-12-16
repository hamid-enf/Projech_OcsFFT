using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ExpandedComponentLibraryWindow : Window
    {
        private ExpandedComponentCatalog _catalog;
        private ExpandedComponentInspection _inspection;
        private string _comparisonPartId;
        private readonly TextBox _query=new TextBox {MinWidth=180,MaxLength=200,Margin=new Thickness(4)};
        private readonly ComboBox _family=new ComboBox {MinWidth=140,Margin=new Thickness(4)};
        private readonly ComboBox _priority=new ComboBox {MinWidth=100,Margin=new Thickness(4)};
        private readonly CheckBox _extracted=new CheckBox {Content="Extracted parts only",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8)};
        private readonly DataGrid _results=Grid();
        private readonly DataGrid _quantities=Grid();
        private readonly DataGrid _dimensions=Grid();
        private readonly DataGrid _pins=Grid();
        private readonly DataGrid _findings=Grid();
        private readonly TextBox _report=ReadOnlyText();
        private readonly DispatcherTimer _searchDelay = new DispatcherTimer();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly Button _reportExport=new Button {Content="Export selected report",Margin=new Thickness(4),IsEnabled=false};
        private readonly Button _quantityExport=new Button {Content="Export parameter CSV",Margin=new Thickness(4),IsEnabled=false};
        private readonly Button _dimensionExport=new Button {Content="Export dimension CSV",Margin=new Thickness(4),IsEnabled=false};
        public ExpandedComponentLibraryWindow()
        {
            Title="Component library expansion · extraction, package and behavior boundaries";
            Width=1350; Height=880; MinWidth=980; MinHeight=620; WindowStartupLocation=WindowStartupLocation.CenterOwner;
            _catalog=ExpandedComponentCatalogStorage.LoadBuiltIn();
            var root=new DockPanel {Margin=new Thickness(12)};
            var note=new TextBlock {
                Text="Inspection library — all requested families/types are searchable, but a family row is not an implemented component. Exact part rows retain extracted min/typ/max and source conditions. Package, pinout and dynamic law are independent. No placement or simulation is enabled by this browser.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,4,10)
            };
            DockPanel.SetDock(note,Dock.Top); root.Children.Add(note);
            var filter=new WrapPanel();
            filter.Children.Add(new TextBlock {Text="Search",VerticalAlignment=VerticalAlignment.Center}); filter.Children.Add(_query);
            _family.Items.Add("All families"); foreach(var value in Enum.GetValues<ExpandedFamily>()) _family.Items.Add(value); _family.SelectedIndex=0;
            _priority.Items.Add("All priorities"); for(int i=1;i<=4;i++) _priority.Items.Add(i); _priority.SelectedIndex=0;
            filter.Children.Add(_family); filter.Children.Add(_priority); filter.Children.Add(_extracted);
            DockPanel.SetDock(filter,Dock.Top); root.Children.Add(filter);
            var footer=new StackPanel(); var buttons=new WrapPanel();
            var load=new Button {Content="Load reviewed catalog JSON…",Margin=new Thickness(4)};
            var reset=new Button {Content="Restore built-in catalog",Margin=new Thickness(4)};
            var catalogExport=new Button {Content="Export current catalog JSON…",Margin=new Thickness(4)};
            var visibleExport=new Button {Content="Export visible catalog CSV…",Margin=new Thickness(4)};
            buttons.Children.Add(load); buttons.Children.Add(reset); buttons.Children.Add(catalogExport); buttons.Children.Add(visibleExport);
            var coverage=new Button {Content="Coverage report",Margin=new Thickness(4)};
            var remember=new Button {Content="Remember part for comparison",Margin=new Thickness(4)};
            var compare=new Button {Content="Compare independent part data",Margin=new Thickness(4)};
            var inventory=new Button {Content="Datasheet source inventory",Margin=new Thickness(4)};
            buttons.Children.Add(inventory);
            var instrumented=new Button {Content="Sensors / power / connectors / precision fixtures…",Margin=new Thickness(4)};
            instrumented.Click+=(s,e)=>new InstrumentedWorkbenchWindow {Owner=this}.ShowDialog();
            buttons.Children.Add(instrumented);
            var assembly=new Button {Content="Place / wire physical components…",Margin=new Thickness(4)};
            assembly.Click+=(s,e)=>new PhysicalAssemblyWindow {Owner=this}.ShowDialog();
            buttons.Children.Add(assembly);
            inventory.Click+=(s,e)=>ReviewText("Extraction source inventory",new ExpandedEvidenceInventory(_catalog).Report(),false);
            buttons.Children.Add(coverage); buttons.Children.Add(remember); buttons.Children.Add(compare);
            coverage.Click+=(s,e)=>ReviewText("Declared coverage, not readiness",ExpandedComponentCatalogStorage.CoverageReport(_catalog),false);
            remember.Click+=(s,e)=>RememberComparison(); compare.Click+=(s,e)=>CompareParts();
            buttons.Children.Add(_reportExport); buttons.Children.Add(_quantityExport); buttons.Children.Add(_dimensionExport);
            buttons.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)});
            footer.Children.Add(buttons); footer.Children.Add(_status); DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);
            var panes=new System.Windows.Controls.Grid();
            panes.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(.45,GridUnitType.Star)});
            panes.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(6)});
            panes.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(.55,GridUnitType.Star)});
            _results.AutoGenerateColumns=false;
            Column(_results,"Family","Family",125); Column(_results,"Type","Type",210);
            Column(_results,"Part number / scope","PartNumber",160); Column(_results,"Manufacturer","Manufacturer",110);
            Column(_results,"Status","Readiness",300); Column(_results,"Priority","Priority",60);
            panes.Children.Add(_results);
            var splitter=new GridSplitter {Width=6,HorizontalAlignment=HorizontalAlignment.Stretch};
            System.Windows.Controls.Grid.SetColumn(splitter,1); panes.Children.Add(splitter);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Evidence / boundaries",Content=_report});
            tabs.Items.Add(new TabItem {Header="Electrical / thermal",Content=_quantities});
            tabs.Items.Add(new TabItem {Header="Package dimensions",Content=_dimensions});
            tabs.Items.Add(new TabItem {Header="Pin functions",Content=_pins});
            tabs.Items.Add(new TabItem {Header="Validation findings",Content=_findings});
            System.Windows.Controls.Grid.SetColumn(tabs,2); panes.Children.Add(tabs); root.Children.Add(panes); Content=root;
            _searchDelay.Interval = TimeSpan.FromMilliseconds(120);
            _searchDelay.Tick += (s,e) => { _searchDelay.Stop(); Refresh(); };
            _query.TextChanged += (s,e) => { _searchDelay.Stop(); _searchDelay.Start(); };
            _family.SelectionChanged+=(s,e)=>Refresh(); _priority.SelectionChanged+=(s,e)=>Refresh();
            _extracted.Checked+=(s,e)=>Refresh(); _extracted.Unchecked+=(s,e)=>Refresh(); _results.SelectionChanged+=(s,e)=>Select();
            load.Click+=(s,e)=>LoadCatalog(); reset.Click+=(s,e)=>Replace(ExpandedComponentCatalogStorage.LoadBuiltIn());
            catalogExport.Click+=(s,e)=>Save("component-catalog.json","JSON (*.json)|*.json",()=>_catalog.ToJson());
            visibleExport.Click+=(s,e)=>Save("component-search.csv","CSV (*.csv)|*.csv",()=>ExpandedComponentCatalogStorage.SearchCsv(Visible()));
            _reportExport.Click+=(s,e)=>SaveSelected(false,false); _quantityExport.Click+=(s,e)=>SaveSelected(true,false); _dimensionExport.Click+=(s,e)=>SaveSelected(true,true);
            Closed += (s,e) => _searchDelay.Stop();
            Refresh();
        }
        private IReadOnlyList<ExpandedComponentSearchRow> Visible()
        {
            ExpandedFamily? family=_family.SelectedItem is ExpandedFamily selected?(ExpandedFamily?)selected:null;
            int? priority=_priority.SelectedItem is int value?(int?)value:null;
            return _catalog.Search(_query.Text,family,priority,_extracted.IsChecked==true);
        }
        private void Refresh()
        {
            if(_catalog==null) return;
            string selected=(_results.SelectedItem as ExpandedComponentSearchRow)?.Id;
            var rows=Visible(); _results.ItemsSource=rows;
            _results.SelectedItem=rows.FirstOrDefault(x=>x.Id==selected)??rows.FirstOrDefault();
            _status.Text=rows.Count+" visible rows; "+_catalog.Types.Count+" requested types; "+_catalog.Parts.Count+" exact extracted parts. Search results are not release-readiness claims.";
            Select();
        }
        private void Select()
        {
            _inspection=null; _quantities.ItemsSource=null; _dimensions.ItemsSource=null; _pins.ItemsSource=null; _findings.ItemsSource=null;
            _reportExport.IsEnabled=false; _quantityExport.IsEnabled=false; _dimensionExport.IsEnabled=false;
            var row=_results.SelectedItem as ExpandedComponentSearchRow;
            if(row==null) { _report.Text="No matching family or exact extracted part. No substitute selected."; return; }
            if(!row.HasExtractedPart)
            {
                _report.Text=ExpandedComponentCatalogStorage.TypeReport(_catalog,row.Definition);
                return;
            }
            _inspection=new ExpandedComponentInspection(_catalog,row.Part.Id);
            _report.Text=_inspection.Report(); _quantities.ItemsSource=_inspection.Quantities; _dimensions.ItemsSource=_inspection.Dimensions;
            _pins.ItemsSource=_inspection.Part.Pins.Select(p=>new {p.Number,p.Function,p.ElectricalRole,p.View,Page=p.Evidence.Page,Reference=p.Evidence.DocumentId}).ToList();
            _findings.ItemsSource=_inspection.Findings;
            _reportExport.IsEnabled=true; _quantityExport.IsEnabled=true; _dimensionExport.IsEnabled=true;
        }
        private void Replace(ExpandedComponentCatalog candidate)
        {
            _catalog=candidate; _inspection=null; _comparisonPartId=null; Refresh();
            _status.Text="Catalog replaced for inspection only. Project graph, placed parts, accepted history and solver state were not changed.";
        }
        private void LoadCatalog()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog {Filter="Component catalog JSON (*.json)|*.json",Multiselect=false};
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                var candidate=ExpandedComponentCatalogStorage.LoadFile(dialog.FileName);
                var review=new ExpandedCatalogRevisionReview(_catalog,candidate);
                if(ReviewText("Review replacement catalog — project remains unchanged",review.Report(),true)) Replace(candidate);
            }
            catch(Exception ex) when(ex is ArgumentException||ex is JsonException||ex is IOException||ex is UnauthorizedAccessException||ex is InvalidOperationException||ex is FormatException||ex is OverflowException)
            {
                _status.Text="Catalog refused; existing inspection data retained: "+ex.Message;
            }
        }
        private void RememberComparison()
        {
            if(_inspection==null)
            {
                _status.Text="Select an exact extracted part, not a family requirement row.";
                return;
            }
            _comparisonPartId=_inspection.Part.Id;
            _status.Text="Remembered "+_inspection.Part.Manufacturer+" / "+_inspection.Part.PartNumber+" for independent parameter comparison. No values copied.";
        }
        private void CompareParts()
        {
            if(_inspection==null||_comparisonPartId==null)
            {
                _status.Text="Remember an exact part, then select another exact extracted part. Matching package outlines will not copy electrical data.";
                return;
            }
            var comparison=new ExpandedPartComparison(_catalog,_comparisonPartId,_inspection.Part.Id);
            ReviewText("Independent physical/electrical record comparison",comparison.Report(),false);
        }
        private bool ReviewText(string title,string report,bool allowReplacement)
        {
            var window=new Window {Owner=this,Title=title,Width=1000,Height=720,MinWidth=700,MinHeight=480,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
            var root=new DockPanel {Margin=new Thickness(12)};
            var actions=new WrapPanel();
            var save=new Button {Content="Export this review…",Margin=new Thickness(4)};
            actions.Children.Add(save);
            if(allowReplacement)
            {
                var accept=new Button {Content="Accept inspection-catalog replacement only",Margin=new Thickness(4)};
                actions.Children.Add(accept); accept.Click+=(s,e)=>window.DialogResult=true;
            }
            actions.Children.Add(new Button {Content=allowReplacement?"Cancel replacement":"Close",IsCancel=true,Margin=new Thickness(4)});
            DockPanel.SetDock(actions,Dock.Bottom); root.Children.Add(actions);
            var content=ReadOnlyText(); content.Text=report; root.Children.Add(content); window.Content=root;
            save.Click+=(s,e)=> {
                var dialog=new Microsoft.Win32.SaveFileDialog {Filter="Text (*.txt)|*.txt",FileName="component-catalog-review.txt"};
                if(dialog.ShowDialog(window)!=true) return;
                try { ExpandedComponentCatalogStorage.WriteAtomic(dialog.FileName,report); }
                catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException)
                { MessageBox.Show(window,"Export failed: "+ex.Message,"Review export",MessageBoxButton.OK,MessageBoxImage.Warning); }
            };
            return window.ShowDialog()==true;
        }
        private void SaveSelected(bool csv,bool dimensions)
        {
            var inspection=_inspection;
            if(inspection==null) return;
            string name=inspection.Part.Id+(dimensions?"-dimensions":"-extraction")+(csv?".csv":".txt");
            Save(name,csv?"CSV (*.csv)|*.csv":"Text (*.txt)|*.txt",()=>csv?inspection.QuantitiesCsv(dimensions):inspection.Report());
        }
        private void Save(string filename,string filter,Func<string> content)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {Filter=filter,FileName=filename};
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                ExpandedComponentCatalogStorage.WriteAtomic(dialog.FileName,content());
                _status.Text="Inspection evidence exported. Unknown values and readiness restrictions are retained.";
            }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException)
            {
                _status.Text="Export failed: "+ex.Message;
            }
        }
        private static DataGrid Grid()
        {
            return new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,CanUserDeleteRows=false,SelectionMode=DataGridSelectionMode.Single,EnableRowVirtualization=true,EnableColumnVirtualization=true,Margin=new Thickness(4)};
        }
        private static TextBox ReadOnlyText()
        {
            return new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        }
        private static void Column(DataGrid grid,string title,string path,double width)
        {
            grid.Columns.Add(new DataGridTextColumn {Header=title,Binding=new System.Windows.Data.Binding(path),Width=new DataGridLength(width)});
        }
    }
    public partial class CircuitLabWindow
    {
        private void OnOpenPhysicalAssembly(object sender,RoutedEventArgs e)
        {
            new PhysicalAssemblyWindow {Owner=this}.ShowDialog();
        }
        private void OnOpenInstrumentedWorkbench(object sender,RoutedEventArgs e)
        {
            new InstrumentedWorkbenchWindow {Owner=this}.ShowDialog();
        }
        private void OnOpenCoupledFamilyWorkbench(object sender,RoutedEventArgs e)
        {
            new CoupledFamilyWorkbenchWindow {Owner=this}.ShowDialog();
        }
        private void OnOpenOperationalAmplifier(object sender,RoutedEventArgs e)
        {
            new OperationalAmplifierWindow {Owner=this}.ShowDialog();
        }
        private void OnOpenDigitalPotentiometer(object sender,RoutedEventArgs e)
        {
            new DigitalPotentiometerWindow {Owner=this}.ShowDialog();
        }
        private void OnOpenIncandescentLamp(object sender,RoutedEventArgs e)
        {
            new IncandescentLampWindow {Owner=this}.ShowDialog();
        }
        private void OnOpenDeviceWorkbench(object sender,RoutedEventArgs e)
        {
            new DeviceWorkbenchWindow {Owner=this}.ShowDialog();
        }
        private void OnOpenSwitchWorkbench(object sender,RoutedEventArgs e)
        {
            new SwitchWorkbenchWindow {Owner=this}.ShowDialog();
        }
        private void OnOpenExpandedComponentLibrary(object sender,RoutedEventArgs e)
        {
            try
            {
                var window=new ExpandedComponentLibraryWindow {Owner=this};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle"); window.ShowDialog();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is JsonException||ex is IOException||ex is InvalidOperationException)
            {
                StatusLine.Text="Expanded inspection library could not open: "+ex.Message;
            }
        }
    }
}
