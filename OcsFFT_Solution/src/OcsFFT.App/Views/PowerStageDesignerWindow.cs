using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PowerStageDesignRow
    {
        public string Key { get; set; }
        public string Unit { get; set; }
        public string Value { get; set; }
        public string Meaning { get; set; }
    }
    internal sealed class PowerStageDesignerWindow : Window
    {
        private readonly ComboBox _topology=new ComboBox {Margin=new Thickness(5),MinWidth=220};
        private readonly DataGrid _grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,Margin=new Thickness(5)};
        private readonly ObservableCollection<PowerStageDesignRow> _rows=new ObservableCollection<PowerStageDesignRow>();
        private readonly TextBox _json=new TextBox {AcceptsReturn=true,AcceptsTab=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new System.Windows.Media.FontFamily("Consolas")};
        private readonly TextBox _attribution=new TextBox {Text="Explicit user-defined stage construction assumptions; not manufacturer calibrated",Margin=new Thickness(5)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        private readonly CheckBox _feedback=new CheckBox {Content="Build actual boost feedback / shunt / load-step experiment",Margin=new Thickness(5)};
        private readonly DataGrid _controlGrid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false};
        private readonly ObservableCollection<PowerStageDesignRow> _controlRows=new ObservableCollection<PowerStageDesignRow>();
        private PowerStageControlDesign _control=PowerStageControlDesign.Educational();
        private SwitchedPowerStageDesign _design;
        public PhysicalAssemblyDocument Result { get; private set; }
        public PowerStageDesignerWindow()
        {
            Title="Independent discrete power-stage design / actual wiring";
            Width=1130;
            Height=790;
            MinWidth=850;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            var settings=new StackPanel {Width=300};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            settings.Children.Add(new TextBlock {Text="Exact educational external stage topology",Margin=new Thickness(5)});
            settings.Children.Add(_topology);
            settings.Children.Add(_feedback);
            _topology.ItemsSource=Enum.GetValues<SwitchedPowerTopology>();
            settings.Children.Add(new TextBlock {Text="New coefficient attribution",Margin=new Thickness(5)});
            settings.Children.Add(_attribution);
            Add(settings,"Load explicit educational defaults",Defaults);
            Add(settings,"Validate all edited coefficients atomically",Apply);
            Add(settings,"Generate actual editable graph and install",()=>
            {
                Apply();
                Result=_feedback.IsChecked==true?ControlledBoostStageRecipes.Create(ReadControl()):SwitchedPowerStageRecipes.Create(_design);
                DialogResult=true;
            });
            Add(settings,"Write complete design JSON into tab",()=> {Apply();_json.Text=WriteDesign();});
            Add(settings,"Adopt complete strict JSON from tab",()=>ReadDesign(_json.Text));
            Add(settings,"Import complete design JSON…",()=>
            {
                var dialog=new OpenFileDialog {Filter="Complete power-stage design|*.json"};
                if(dialog.ShowDialog(this)==true) ReadDesign(File.ReadAllText(dialog.FileName));
            });
            Add(settings,"Export complete design JSON…",()=>
            {
                Apply();
                var dialog=new SaveFileDialog {Filter="Complete power-stage design|*.json",FileName="power-stage-design.json"};
                if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,WriteDesign());
            });
            settings.Children.Add(new TextBlock {
                Text="This builds independent external switches, rectifiers, L/C, ESR/DCR, load, sources and explicit two-phase clocks. It is NOT a commercial converter IC/module, automatic regulator, offline mains circuit or certified isolation design. It never launches a solve. Installing replaces the current experimental graph only after explicit confirmation here.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)
            });
            settings.Children.Add(_status);
            var tabs=new TabControl();
            root.Children.Add(tabs);
            tabs.Items.Add(new TabItem {Header="Independent attributed coefficients",Content=_grid});
            tabs.Items.Add(new TabItem {Header="Complete strict stage JSON",Content=_json});
            Column("Coefficient","Key",155,true);
            Column("Unit","Unit",70,true);
            Column("Selected value","Value",115,false);
            Column("Meaning / model limitation","Meaning",420,true);
            tabs.Items.Add(new TabItem {Header="Independent actual boost control coefficients",Content=_controlGrid});
            foreach(string path in new[] {"Key","Unit","Value","Meaning"})
                _controlGrid.Columns.Add(new DataGridTextColumn {Header=path,Binding=new System.Windows.Data.Binding(path),IsReadOnly=path!="Value",Width=path=="Meaning"?430:130});
            _controlGrid.ItemsSource=_controlRows;
            LoadControl(_control);
            _grid.ItemsSource=_rows;
            _topology.SelectedIndex=0;
            Defaults();
        }
        private void LoadControl(PowerStageControlDesign control)
        {
            _control=control;
            _controlRows.Clear();
            foreach(var p in control.Inputs.Export())
                _controlRows.Add(new PowerStageDesignRow {Key=p.Name,Unit=p.Unit,Value=p.Typ.ToString("G17",CultureInfo.InvariantCulture),Meaning=PowerStageControlDesign.Rules.Single(r=>r.Key==p.Name).Meaning});
        }
        private PowerStageControlDesign ReadControl()
        {
            _controlGrid.CommitEdit(DataGridEditingUnit.Cell,true);
            _controlGrid.CommitEdit(DataGridEditingUnit.Row,true);
            var evidence=new Provenance(SourceKind.UserDefined,_attribution.Text.Trim());
            var values=_controlRows.Select(row=>
            {
                if(!double.TryParse(row.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                    throw new ArgumentException("Finite explicit control coefficient required: "+row.Key);
                var old=_control.Inputs.Export().Single(p=>p.Name==row.Key);
                return old.Typ==value?old:ParameterSpec.Exact(row.Key,row.Unit,value,evidence);
            }).ToArray();
            return new PowerStageControlDesign(_design,values);
        }
        private string WriteDesign()
        {
            return _feedback.IsChecked==true?PowerStageControlJson.Write(ReadControl()):SwitchedPowerStageJson.Write(_design);
        }
        private void ReadDesign(string text)
        {
            if(_feedback.IsChecked==true)
            {
                var control=PowerStageControlJson.Read(text);
                Load(control.PowerStage);
                LoadControl(control);
            }
            else Load(SwitchedPowerStageJson.Read(text));
        }
        private void Defaults()
        {
            if(!(_topology.SelectedItem is SwitchedPowerTopology topology)) throw new ArgumentException("Select an explicit topology.");
            Load(SwitchedPowerStageDesign.Educational(topology));
        }
        private void Load(SwitchedPowerStageDesign design)
        {
            _design=design;
            _topology.SelectedItem=design.Topology;
            _rows.Clear();
            foreach(var value in design.Inputs.Export())
                _rows.Add(new PowerStageDesignRow {Key=value.Name,Unit=value.Unit,Value=value.Typ.ToString("G17",CultureInfo.InvariantCulture),Meaning=SwitchedPowerStageDesign.Rules.Single(r=>r.Key==value.Name).Meaning});
            _status.Text="Complete retained design loaded. Geometry remains independent; no manufacturer values or safety ratings are inferred.";
        }
        private void Apply()
        {
            _grid.CommitEdit(DataGridEditingUnit.Cell,true);
            _grid.CommitEdit(DataGridEditingUnit.Row,true);
            if(!(_topology.SelectedItem is SwitchedPowerTopology topology)) throw new ArgumentException("Select topology.");
            if(string.IsNullOrWhiteSpace(_attribution.Text)) throw new ArgumentException("New explicit educational assumption evidence required.");
            var evidence=new Provenance(SourceKind.UserDefined,_attribution.Text.Trim());
            var values=_rows.Select(row=>
            {
                if(!double.TryParse(row.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                    throw new ArgumentException("Finite invariant-culture coefficient required: "+row.Key);
                var old=_design.Inputs.Export().Single(p=>p.Name==row.Key);
                return old.Typ==value?old:ParameterSpec.Exact(row.Key,row.Unit,value,evidence);
            }).ToArray();
            var replacement=new SwitchedPowerStageDesign(_design.Id,topology,values);
            _design=replacement;
            _status.Text="All coupled clock/support/budget constraints accepted as a complete design. Build and numerical validation remain owner-run.";
        }
        private void Column(string title,string path,double width,bool readOnly)
        {
            _grid.Columns.Add(new DataGridTextColumn {Header=title,Binding=new System.Windows.Data.Binding(path),Width=width,IsReadOnly=readOnly});
        }
        private void Add(Panel panel,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(6),HorizontalContentAlignment=HorizontalAlignment.Left};
            button.Click+=(sender,args)=>
            {
                try {action();}
                catch(Exception error) {_status.Text=error.Message;}
            };
            panel.Children.Add(button);
        }
    }
}
