using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ProjectPhysicalPartWindow : Window
    {
        private readonly RetainedParameterPanel _parameters = new RetainedParameterPanel();
        private string _parameterRecord = "";
        private ProjectPhysicalCatalogEntry _shownEntry;
        private bool _restoringSelection;
        private readonly ProjectPhysicalCatalog _catalog=new ProjectPhysicalCatalog();
        private readonly DataGrid _entries=new DataGrid {AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,SelectionMode=DataGridSelectionMode.Single};
        private readonly TextBox _search=new TextBox {Margin=new Thickness(5),MinWidth=200};
        private readonly TextBox _name=new TextBox {Margin=new Thickness(5)};
        private readonly TextBox _catalogId=new TextBox {Margin=new Thickness(5)};
        private readonly TextBox _record=new TextBox {AcceptsReturn=true,AcceptsTab=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _notice=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly CheckBox _useCarrier=new CheckBox
        {
            Content="Separate DIP breakout adapter (optional; original package and named leads retained)",
            Margin=new Thickness(5),
            ToolTip="Leave unchecked for original leads. Exact breadboard fit is reviewed at insertion; checking this does not certify a fit."
        };
        private double _carrierPitch=DipBreakoutCarrier.StandardPitch;
        private double _carrierRows=4*DipBreakoutCarrier.StandardPitch;
        private readonly TextBox[] _pose=Enumerable.Range(0,4).Select(_=>new TextBox {Width=75,Margin=new Thickness(4)}).ToArray();
        public ProjectPhysicalPart Result { get; private set; }
        public Placement Placement { get; private set; }
        public ProjectPhysicalPartWindow(ProjectPhysicalPart existing=null,Placement? placement=null)
        {
            SetResourceReference(StyleProperty,"WindowStyle");
            SetResourceReference(BackgroundProperty,"Brush.Window");
            SetResourceReference(ForegroundProperty,"Brush.Text");
            Title=existing==null?"Place a retained physical part on the MAIN graph":"Edit retained main-project law and physical package";
            Width=1180;
            Height=820;
            MinWidth=760;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            var bottom=new StackPanel();
            DockPanel.SetDock(bottom,Dock.Bottom);
            root.Children.Add(bottom);
            bottom.Children.Add(_notice);
            bottom.Children.Add(_useCarrier);
            var actions=new StackPanel {Orientation=Orientation.Horizontal};
            Button(actions,existing==null?"Place on main graph":"Replace selected construction",Accept);
            Button(actions,"Preview staged construction",Preview);
            Button(actions,"Import one data-defined part…",Import);
            Button(actions,"Export staged part…",Export);
            bottom.Children.Add(new ScrollViewer {Content=actions,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled});
            var fields=new Grid();
            fields.ColumnDefinitions.Add(new ColumnDefinition());
            fields.ColumnDefinitions.Add(new ColumnDefinition());
            var idPanel=new StackPanel();
            idPanel.Children.Add(new TextBlock {Text="Stable data-defined catalog ID"});
            idPanel.Children.Add(_catalogId);
            fields.Children.Add(idPanel);
            var namePanel=new StackPanel();
            namePanel.Children.Add(new TextBlock {Text="Human name; never electrical identity"});
            namePanel.Children.Add(_name);
            Grid.SetColumn(namePanel,1);
            fields.Children.Add(namePanel);
            DockPanel.SetDock(fields,Dock.Top);
            root.Children.Add(fields);
            var posePanel=new WrapPanel();
            string[] names={"X m","Y m","Z m","Rotation degrees"};
            var p=placement??new Placement(.12,.08,.03,0);
            double[] values={p.X,p.Y,p.Z,p.RotationRadians*180/Math.PI};
            for(int i=0;i<4;i++)
            {
                posePanel.Children.Add(new TextBlock {Text=names[i],VerticalAlignment=VerticalAlignment.Center});
                _pose[i].Text=N(values[i]);
                posePanel.Children.Add(_pose[i]);
            }
            DockPanel.SetDock(posePanel,Dock.Top);
            root.Children.Add(posePanel);
            var split=new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(340)});
            split.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            root.Children.Add(split);
            var library=new DockPanel {Margin=new Thickness(4)};
            DockPanel.SetDock(_search,Dock.Top);
            library.Children.Add(_search);
            _search.ToolTip="Search stable IDs, all families, actuator/package variants and descriptions";
            _entries.Columns.Add(new DataGridTextColumn {Header="Family",Binding=new System.Windows.Data.Binding("Family"),Width=110});
            _entries.Columns.Add(new DataGridTextColumn {Header="Construction",Binding=new System.Windows.Data.Binding("Name"),Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
            library.Children.Add(_entries);
            split.Children.Add(library);
            var tabs=new TabControl {Margin=new Thickness(4)};
            tabs.Items.Add(new TabItem {Header="Physical preview",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Optional parameters",Content=_parameters});
            tabs.Items.Add(new TabItem {Header="Advanced complete record",Content=_record});
            _parameters.Applied += construction => {
                if (_record.Text != _parameterRecord)
                    throw new ArgumentException("The advanced record changed after these fields were loaded. Reload its fields before applying parameters.");
                _record.Text = PhysicalAssemblyJson.WriteComponentConstruction(construction);
                _parameterRecord = _record.Text;
            };
            Button(actions,"Reload parameters from advanced record",()=> {
                if (!_parameters.ConfirmDiscard(this)) return;
                var current = ReadStaged(false);
                _parameters.Load(current.Construction());
                _parameterRecord = _record.Text;
            });
            Grid.SetColumn(tabs,1);
            split.Children.Add(tabs);
            _entries.ItemsSource=AnalogEntries("");
            _search.TextChanged+=(s,e)=>_entries.ItemsSource=AnalogEntries(_search.Text);
            _entries.SelectionChanged+=(s,e)=>Guard(()=> {
                if (_restoringSelection || _entries.SelectedItem is not ProjectPhysicalCatalogEntry entry) return;
                if (!_parameters.ConfirmDiscard(this))
                {
                    _restoringSelection = true;
                    try { _entries.SelectedItem = _shownEntry; }
                    finally { _restoringSelection = false; }
                    return;
                }
                ShowPart(entry.Create(),entry.Description);
                _shownEntry = entry;
            });
            if(existing!=null) ShowPart(existing,"Existing retained main-project construction. External pin inventory must remain compatible with its real main-graph wiring.");
            else _entries.SelectedIndex=0;
        }
        private ProjectPhysicalCatalogEntry[] AnalogEntries(string query)
        {
            return _catalog.Search(query).Where(entry=>CircuitLabScope.Includes(entry.Create().Construction().Analog)).ToArray();
        }

        private void ShowPart(ProjectPhysicalPart part,string description)
        {
            _useCarrier.IsChecked=part.Carrier!=null;
            _carrierPitch=part.Carrier?.Pitch??DipBreakoutCarrier.StandardPitch;
            _carrierRows=part.Carrier?.RowSpacing??4*DipBreakoutCarrier.StandardPitch;
            _catalogId.Text=part.CatalogId;
            _name.Text=part.Name;
            _record.Text=PhysicalAssemblyJson.WriteComponentConstruction(part.Construction());
            _parameters.Load(part.Construction());
            _parameterRecord = _record.Text;
            _notice.Text=description+" No nominal primary/source placeholder is placed in ValueMap. Every pin will be a real main-graph terminal.";
            Preview();
        }
        private ProjectPhysicalPart ReadStaged(bool requireApplied = true)
        {
            if (requireApplied && _parameters.HasPendingChanges)
                throw new ArgumentException("Apply or reset the optional parameter entries before preview, export or placement.");
            var construction=PhysicalAssemblyJson.ReadComponentConstruction(_record.Text);
            if(!CircuitLabScope.Includes(construction.Analog))
                throw new ArgumentException(CircuitLabScope.DeferredReason);
            if(construction.Id!="construction"||construction.Terminals.Values.Any(n=>n!="unbound")||construction.Pose.X!=0||construction.Pose.Y!=0||construction.Pose.Z!=0||construction.Pose.Degrees!=0)
                throw new ArgumentException("This record owns laws/package/boundaries only. Edit actual wiring and placement in the main graph; do not embed a competing topology here.");
            var staged=new ProjectPhysicalPart(_catalogId.Text.Trim(),_name.Text.Trim(),construction);
            return _useCarrier.IsChecked==true?staged.WithCarrier(_carrierPitch,_carrierRows):staged;
        }
        private void Preview()
        {
            var part=ReadStaged();
            var body=BreakoutCarrierVisual.Wrap(part,PhysicalAssemblyVisual.Body(part.Construction(),null,null,true));
            _preview.SetAssembly(body,part.Span+.01,"Independent physical geometry; initial prescribed actuator/temperature only. Not an accepted electrical operating point or manufacturer CAD qualification.");
        }
        private void Accept()
        {
            Result=ReadStaged();
            Placement=new Placement(Number(_pose[0].Text),Number(_pose[1].Text),Number(_pose[2].Text),Number(_pose[3].Text)*Math.PI/180);
            Result.Bind("placement-check",Placement,Result.Pins.Select(pin=>new KeyValuePair<string,string>(pin,"unbound")));
            if(Math.Abs(Placement.X)+Result.Span>.5||Math.Abs(Placement.Y)+Result.Span>.5||Math.Abs(Placement.Z)+Result.Span>.5)
                throw new ArgumentException("Physical placement exceeds the supported one-metre shared workspace.");
            DialogResult=true;
        }
        private void Import()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog {Filter="Retained physical part JSON (*.json)|*.json"};
            if(dialog.ShowDialog(this)!=true) return;
            if (!_parameters.ConfirmDiscard(this)) return;
            if(new FileInfo(dialog.FileName).Length>8388608) throw new ArgumentException("Physical part file exceeds byte budget.");
            var record=ProjectPhysicalJson.Read(File.ReadAllText(dialog.FileName));
            if(record.parts.Count!=1) throw new ArgumentException("Import exactly one data-defined law/package record; this is not a graph-import operation.");
            var part=record.parts.Require(record.parts.Ids.Single());
            _catalog.AddDataDefined(part,"Imported attributed model/package data; manufacturer qualification is only what its retained evidence actually establishes.");
            _entries.ItemsSource=AnalogEntries(_search.Text);
            ShowPart(part,"Imported retained model. Exact assumptions are not manufacturer min/typ/max limits; unsupported/missing evidence remains unqualified.");
        }
        private void Export()
        {
            var part=ReadStaged();
            var map=new ProjectPhysicalPartMap();
            map.Set(new ComponentInstanceId("portable-definition"),part);
            var dialog=new Microsoft.Win32.SaveFileDialog {Filter="Retained physical part JSON (*.json)|*.json",FileName=part.CatalogId+".json"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,ProjectPhysicalJson.Write(map,new ProjectPhysicalSettings()));
        }
        private void Button(Panel parent,string text,Action action)
        {
            var b=new Button {Content=text,Margin=new Thickness(4),Padding=new Thickness(6,4,6,4)};
            b.Click+=(s,e)=>Guard(action);
            parent.Children.Add(b);
        }
        private void Guard(Action action)
        {
            try { action(); }
            catch(Exception ex) { _notice.Text="Physical construction refused: "+ex.Message; }
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI number required.");
            return value;
        }
    }
}
