using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class MagneticAssemblyEditorWindow : Window
    {
        private readonly PartValue _initial;
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>();
        private readonly CheckBox _reverse=new CheckBox {Content="Reverse all secondary magnetic dot orientations (physical pin names stay fixed)",Margin=new Thickness(0,12,0,12)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new System.Windows.Media.FontFamily("Consolas")};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly Button _accept=new Button {Content="Use reviewed magnetic model",IsEnabled=false,Margin=new Thickness(4)};
        private readonly Button _export=new Button {Content="Export imposed-state matrix CSV",IsEnabled=false,Margin=new Thickness(4)};
        private PartValue _staged;
        private MagneticAssemblyCharacteristic _preview;
        private MagneticLoadedPort _loaded;
        private MagneticOpenShortCharacteristic _openShort;
        public PartValue ConfiguredValue { get; private set; }
        public MagneticAssemblyEditorWindow(PartTemplate template,PartValue initial)
        {
            if(template==null||!MagneticAssemblyModel.IsDefinition(template.Definition.Value)||initial?.Magnetic==null)
                throw new ArgumentException("Select an explicit magnetic assembly with saved winding coefficients.");
            _initial=initial; Title="Shared-core magnetic assembly · "+template.TechnologyName;
            Width=1100; Height=780; MinWidth=850; MinHeight=600;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto}); root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.Children.Add(new TextBlock {Text=initial.Magnetic.Describe(),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12)});
            var body=new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(340)}); body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel {Margin=new Thickness(0,0,12,0)};
            Add(form,"L","Primary self inductance [H]",initial.Primary.Typ);
            Add(form,"k","Shared-core coupling, 0 ≤ k ≤ 0.9999",initial.Magnetic.Coupling.Typ);
            Add(form,"turnsRatio","Each secondary / primary turns ratio",initial.Magnetic.TurnsRatio.Typ);
            Add(form,"Rw","DCR per winding [ohm]",initial.Magnetic.WindingResistance.Typ);
            _reverse.IsChecked=initial.Magnetic.ReverseSecondary; form.Children.Add(_reverse);
            Add(form,"frequency","Impedance-matrix preview frequency [Hz]",1000);
            Add(form,"sweepMin","Open/short fixture sweep minimum [Hz]",10);
            Add(form,"sweepMax","Open/short fixture sweep maximum [Hz]",100000);
            form.Children.Add(new TextBlock {Text="Imposed state preview only. These currents and derivatives do not create bench current sources, initialize storage or advance time. Actual winding currents are solved by the connected network.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,8)});
            Add(form,"drive","Separate loaded fixture primary drive [V RMS]",1);
            for(int i=1;i<initial.Magnetic.WindingCount;i++)
            {
                Add(form,"loadR"+i,"Secondary "+(i+1)+" load resistance [ohm]; -1 means open",1000);
                Add(form,"loadX"+i,"Secondary "+(i+1)+" load reactance [ohm]",0);
            }
            for(int i=0;i<initial.Magnetic.WindingCount;i++)
            {
                Add(form,"i"+i,"Winding "+(i+1)+" imposed dot-to-end current [A]",.01);
                Add(form,"d"+i,"Winding "+(i+1)+" imposed derivative [A/s]",i==0?1:0);
            }
            body.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}); Grid.SetColumn(_report,1); body.Children.Add(_report);
            Grid.SetRow(body,1); root.Children.Add(body);
            var actions=new WrapPanel(); var review=new Button {Content="Review actual constitutive matrix",Margin=new Thickness(4)};
            actions.Children.Add(review); actions.Children.Add(_accept); actions.Children.Add(_export); actions.Children.Add(new Button {Content="Cancel · no changes",IsCancel=true,Margin=new Thickness(4)});
            Grid.SetRow(actions,2); root.Children.Add(actions); Grid.SetRow(_status,3); root.Children.Add(_status); Content=root;
            review.Click+=(s,e)=>Review(); _accept.Click+=(s,e)=> { if(_staged==null) return; ConfiguredValue=_staged; DialogResult=true; };
            _export.Click+=(s,e)=>Export();
            foreach(var field in _fields.Values) field.TextChanged+=(s,e)=>Invalidate(); _reverse.Checked+=(s,e)=>Invalidate(); _reverse.Unchecked+=(s,e)=>Invalidate();
            _report.Text=initial.Magnetic.Describe(); _status.Text="Review before accepting; no ideal k=1 singular constraint or arbitrary independent-winding fallback.";
        }
        private void Add(StackPanel form,string name,string label,double value)
        {
            form.Children.Add(new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap});
            var box=new TextBox {Text=value.ToString("G17",CultureInfo.InvariantCulture),MaxLength=50,Margin=new Thickness(0,3,0,10)}; _fields.Add(name,box); form.Children.Add(box);
        }
        private double Number(string key)
        {
            if(!double.TryParse(_fields[key].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite invariant number required: "+key);
            return value;
        }
        private ParameterSpec Coefficient(ParameterSpec previous)
        {
            double value=Number(previous.Name);
            return value==previous.Typ?previous:ParameterSpec.Exact(previous.Name,previous.Unit,value,new Provenance(SourceKind.UserDefined,"Explicit linear magnetic assembly editor; not manufacturer calibrated"));
        }
        private void Invalidate()
        {
            _staged=null; _preview=null; _loaded=null; _openShort=null; _accept.IsEnabled=false; _export.IsEnabled=false; _report.Clear(); _status.Text="Inputs changed; review the full winding matrix again.";
        }
        private void Review()
        {
            Invalidate();
            try
            {
                var old=_initial.Magnetic;
                var model=new MagneticAssemblyModel(old.WindingCount,_reverse.IsChecked==true,Coefficient(old.Coupling),Coefficient(old.TurnsRatio),Coefficient(old.WindingResistance));
                var value=new PartValue(Coefficient(_initial.Primary),magnetic:model);
                var current=new double[old.WindingCount]; var derivative=new double[current.Length];
                for(int i=0;i<current.Length;i++) { current[i]=Number("i"+i); derivative[i]=Number("d"+i); }
                var preview=MagneticAssemblyCharacteristic.Create(value,Number("frequency"),current,derivative);
                var loads=new Complex?[old.WindingCount-1];
                for(int i=1;i<old.WindingCount;i++)
                {
                    double resistance=Number("loadR"+i),reactance=Number("loadX"+i);
                    if(resistance== -1)
                    {
                        if(reactance!=0) throw new ArgumentException("An explicitly open load must have zero unused reactance.");
                        loads[i-1]=null;
                    }
                    else loads[i-1]=new Complex(resistance,reactance);
                }
                var loaded=MagneticLoadedPort.Evaluate(value,Number("frequency"),new Complex(Number("drive"),0),loads);
                var openShort=MagneticOpenShortCharacteristic.Sweep(value,Number("sweepMin"),Number("sweepMax"));
                _openShort=openShort;
                _report.Text=preview.Describe()+Environment.NewLine+loaded.Describe()+Environment.NewLine+openShort.Describe(); _preview=preview; _loaded=loaded; _staged=value; _accept.IsEnabled=true; _export.IsEnabled=true;
                _status.Text="Reviewed imposed constitutive state, not a bench solve. No core-loss, saturation, thermal, insulation or safe-operating claim.";
            }
            catch(ArgumentException ex) { _status.Text="Magnetic model refused: "+ex.Message; }
            catch(InvalidOperationException ex) { _status.Text="Magnetic preview refused: "+ex.Message; }
        }
        private void Export()
        {
            if(_preview==null) return;
            var dialog=new Microsoft.Win32.SaveFileDialog {Filter="CSV (*.csv)|*.csv",FileName="magnetic-imposed-state-matrix.csv"};
            if(dialog.ShowDialog(this)!=true) return;
            try { File.WriteAllText(dialog.FileName,_preview.ToCsv()+"\n"+_loaded.ToCsv()+"\n"+_openShort.ToCsv(),new UTF8Encoding(false)); _status.Text="Imposed-state matrix saved; no bench data was fabricated."; }
            catch(IOException ex) { _status.Text="Could not save matrix: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Could not save matrix: "+ex.Message; }
        }
    }
}
