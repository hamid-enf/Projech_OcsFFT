using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnShowDiffusionCharge(object sender,RoutedEventArgs e)
        {
            var component=_graph.Component(_lastPicked);
            if(component==null||!_values.TryGet(component.Id,out var value)||value.Junction?.Diffusion==null)
            {
                StatusLine.Text="Select an explicitly configured PN diffusion-charge diode first.";
                return;
            }
            if(_runtimeBusy)
            {
                StatusLine.Text="Pause at an accepted publication before inspecting PN charge history.";
                return;
            }
            try
            {
                var window=new DiffusionChargeWindow(component.Id,value,_runtimeLastPublished,_elements,_diodes,_magneticPriorPublication) {Owner=this};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                window.ShowDialog();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                StatusLine.Text="PN charge inspection unavailable: "+ex.Message;
            }
        }
    }
    internal sealed class DiffusionChargeWindow : Window
    {
        private readonly ComponentInstanceId _owner;
        private readonly PartValue _value;
        private readonly TransientResult _run;
        private readonly IList<LabElement> _elements;
        private readonly IList<DiodeElement> _diodes;
        private readonly TransientResult _previous;
        private readonly TextBox _witnessText=Report("");
        private readonly TextBox _sensitivityText=Report("");
        private DiffusionChargeSensitivity _sensitivity;
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly TextBox _model=Report("");
        private readonly TextBox _accepted=Report("");
        private readonly TextBox _curveText=Report("");
        private readonly TextBox _recoveryText=Report("");
        private readonly DataGrid _curveGrid=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,CanUserDeleteRows=false};
        private readonly DataGrid _recoveryGrid=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,CanUserDeleteRows=false};
        private DiffusionChargeEvidence _evidence;
        private DiffusionStorageCharacteristic _curve;
        private ReverseChargeExtraction _recovery;
        private DiffusionPeriodicDrive _periodic;
        private readonly TextBox _periodicText=Report("");
        private readonly DataGrid _periodicGrid=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,CanUserDeleteRows=false};
        public DiffusionChargeWindow(ComponentInstanceId owner,PartValue value,TransientResult run,IList<LabElement> elements,IList<DiodeElement> diodes,TransientResult previous)
        {
            _owner=owner; _value=value; _run=run; _elements=elements; _diodes=diodes; _previous=previous;
            if(value?.Junction?.Diffusion==null) throw new ArgumentException("An explicit PN diffusion-charge model is required.");
            Title="PN charge · constitutive curve and accepted extraction";
            Width=1180; Height=820; MinWidth=860; MinHeight=570;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            ActionButton(actions,"Export accepted endpoint",()=>Save("PN accepted endpoint","csv",_evidence?.ToCsv()));
            ActionButton(actions,"Export imposed-bias table",()=>Save("PN imposed bias","csv",_curve?.ToCsv()));
            ActionButton(actions,"Export original-step extraction",()=>Save("PN original steps","csv",_recovery?.ToCsv()));
            ActionButton(actions,"Export local derivatives",()=>Save("PN coefficient derivatives","csv",_sensitivity?.ToCsv()));
            ActionButton(actions,"Export prescribed cycle",()=>Save("PN prescribed cycle","csv",_periodic?.ToCsv()));
            ActionButton(actions,"Export full report",()=>Save("PN charge report","txt",FullReport()));
            actions.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)});
            footer.Children.Add(actions); footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer);
            var note=new TextBlock
            {
                Text="Read-only analysis. Preview rows impose voltage and temperature; accepted rows inspect the existing solver publication. Neither mode changes the circuit, waveform, initial conditions or physical clock. Threshold reports are not manufacturer trr/Qrr certificates.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,0,5,10)
            };
            DockPanel.SetDock(note,Dock.Top); root.Children.Add(note);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Model and limits",Content=_model});
            tabs.Items.Add(new TabItem {Header="Accepted endpoint",Content=_accepted});
            tabs.Items.Add(new TabItem {Header="Imposed-bias Q(V)",Content=CurvePanel()});
            tabs.Items.Add(new TabItem {Header="Original-step reverse extraction",Content=RecoveryPanel()});
            tabs.Items.Add(new TabItem {Header="Prescribed periodic voltage",Content=PeriodicPanel()});
            tabs.Items.Add(new TabItem {Header="One accepted step",Content=_witnessText});
            tabs.Items.Add(new TabItem {Header="Local coefficient derivatives",Content=_sensitivityText});
            root.Children.Add(tabs); Content=root;
            _model.Text=value.Junction.Describe();
            RefreshAccepted();
            RefreshWitness();
            RefreshCurve();
        }
        private FrameworkElement CurvePanel()
        {
            var root=new DockPanel();
            var form=new WrapPanel();
            AddNumber(form,"ambient","Ambient [C]",25);
            AddNumber(form,"minimum","Preview minimum [V]",-.2);
            var law=new DiffusionChargeLaw(_value.Junction.Diffusion,new DiodeModel(_value.Primary,_value.Source,_value.SeriesResistance,298.15,extension:_value.Junction));
            AddNumber(form,"maximum","Preview maximum [V]",Math.Min(.5,law.AcceptedForwardCeiling*.9));
            AddNumber(form,"frequency","Tangent frequency [Hz]",1000);
            AddNumber(form,"rows","Rows [3..1025]",161);
            ActionButton(form,"Refresh imposed-bias table",RefreshCurve);
            DockPanel.SetDock(form,Dock.Top); root.Children.Add(form);
            _curveText.Height=175;
            DockPanel.SetDock(_curveText,Dock.Bottom); root.Children.Add(_curveText);
            root.Children.Add(_curveGrid);
            return root;
        }
        private FrameworkElement PeriodicPanel()
        {
            var root=new DockPanel();
            var form=new WrapPanel();
            AddNumber(form,"periodicBias","Prescribed bias [V]",.2);
            AddNumber(form,"periodicAmplitude","Peak amplitude [V]",.1);
            AddNumber(form,"periodicFrequency","Frequency [Hz]",1000);
            AddNumber(form,"periodicIntervals","Intervals [32..8192; /4]",512);
            ActionButton(form,"Evaluate imposed periodic law",RefreshPeriodic);
            DockPanel.SetDock(form,Dock.Top); root.Children.Add(form);
            _periodicText.Height=250;
            _periodicText.Text="No prescribed cycle computed. This tab evaluates an ideal imposed voltage, not the connected circuit. Ambient uses the imposed-bias tab's ambient field.";
            DockPanel.SetDock(_periodicText,Dock.Bottom); root.Children.Add(_periodicText);
            root.Children.Add(_periodicGrid);
            return root;
        }
        private void RefreshPeriodic()
        {
            _periodic=null; _periodicGrid.ItemsSource=null; _periodicText.Text="";
            try
            {
                double count=Number("periodicIntervals");
                if(count!=Math.Truncate(count)||count<32||count>8192||count%4!=0)
                    throw new ArgumentException("Periodic interval count must be a multiple of four from 32 through 8192.");
                var candidate=DiffusionPeriodicDrive.Create(_value,Number("ambient"),Number("periodicBias"),Number("periodicAmplitude"),Number("periodicFrequency"),(int)count);
                _periodic=candidate; _periodicGrid.ItemsSource=candidate.Points;
                _periodicText.Text=candidate.Describe();
                _status.Text="Prescribed constitutive cycle evaluated; no connected-circuit solve or physical-time advance.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
            {
                _periodicText.Text="Prescribed cycle refused: "+ex.Message;
                _status.Text="Previous prescribed-cycle result cleared; no invalid export retained.";
            }
        }
        private FrameworkElement RecoveryPanel()
        {
            var root=new DockPanel();
            var form=new WrapPanel();
            double start=_run?.Time!=null&&_run.Time.Length>0?_run.Time[0]:0;
            double end=_run?.Time!=null&&_run.Time.Length>0?_run.Time[_run.Time.Length-1]:0;
            AddNumber(form,"start","Exact retained start [s]",start);
            AddNumber(form,"end","Exact retained end [s]",end);
            AddNumber(form,"threshold","Reverse tail threshold [A]",1e-6);
            ActionButton(form,"Inspect original accepted intervals",RefreshRecovery);
            DockPanel.SetDock(form,Dock.Top); root.Children.Add(form);
            _recoveryText.Height=235;
            _recoveryText.Text="No extraction computed. Choose exact retained timestamps and an explicit threshold, then inspect. A single endpoint, sparse waveform or absent accepted run cannot establish reverse extraction.";
            DockPanel.SetDock(_recoveryText,Dock.Bottom); root.Children.Add(_recoveryText);
            root.Children.Add(_recoveryGrid);
            return root;
        }
        private void RefreshWitness()
        {
            try
            {
                var witness=DiffusionStepWitness.Create(_owner,_value,_previous,_run,_elements,_diodes);
                _witnessText.Text=witness.Describe();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                _witnessText.Text="One-step witness unavailable: "+ex.Message+"\nNo many-step endpoint approximation is substituted.";
            }
        }
        private void RefreshAccepted()
        {
            _evidence=null;
            try
            {
                _evidence=DiffusionChargeEvidence.Create(_owner,_value,_run,_elements,_diodes);
                _accepted.Text=_evidence.Describe();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                _accepted.Text="Accepted endpoint unavailable: "+ex.Message+"\nImposed-bias preview remains available independently and is not substituted for an accepted result.";
            }
        }
        private void RefreshCurve()
        {
            _curve=null; _curveGrid.ItemsSource=null; _curveText.Text="";
            _sensitivity=null; _sensitivityText.Text="No valid imposed-bias characteristic.";
            try
            {
                double count=Number("rows");
                if(count!=Math.Truncate(count)||count<3||count>1025) throw new ArgumentException("Row count must be an integer from 3 through 1025.");
                var candidate=DiffusionStorageCharacteristic.Create(_value,Number("ambient"),Number("minimum"),Number("maximum"),Number("frequency"),(int)count);
                _curve=candidate;
                _curveGrid.ItemsSource=candidate.Points;
                _curveText.Text=candidate.Describe();
                double derivativeBias=Math.Max(candidate.MinimumVoltage,Math.Min(candidate.MaximumVoltage,0));
                _sensitivity=DiffusionChargeSensitivity.Create(candidate.Law,derivativeBias);
                _sensitivityText.Text=_sensitivity.Describe();
                _status.Text="Imposed-bias characteristic refreshed; physical time unchanged.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
            {
                _curveText.Text="Preview refused: "+ex.Message;
                _status.Text="Invalid preview cleared; no earlier curve is exported as the new request.";
            }
        }
        private void RefreshRecovery()
        {
            _recovery=null; _recoveryGrid.ItemsSource=null; _recoveryText.Text="";
            try
            {
                var candidate=ReverseChargeExtraction.Create(_owner,_value,_run,_elements,_diodes,Number("start"),Number("end"),Number("threshold"));
                _recovery=candidate;
                _recoveryGrid.ItemsSource=candidate.Intervals;
                _recoveryText.Text=candidate.Describe();
                _status.Text="Original accepted-step extraction inspected; no new solve or synthetic samples.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
            {
                _recoveryText.Text="Extraction refused: "+ex.Message;
                _status.Text="No fallback recovery estimate was invented.";
            }
        }
        private void AddNumber(Panel parent,string key,string label,double value)
        {
            var cell=new StackPanel {Margin=new Thickness(4)};
            cell.Children.Add(new TextBlock {Text=label});
            var input=new TextBox {Text=value.ToString("G17",CultureInfo.InvariantCulture),Width=160,MaxLength=64,Margin=new Thickness(0,4,0,0)};
            cell.Children.Add(input); parent.Children.Add(cell); _fields.Add(key,input);
        }
        private double Number(string key)
        {
            if(!_fields.TryGetValue(key,out var field)||!double.TryParse(field.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Enter finite invariant SI value for "+key+".");
            return value;
        }
        private static void ActionButton(Panel parent,string label,Action action)
        {
            var button=new Button {Content=label,Margin=new Thickness(4),Padding=new Thickness(8,5,8,5)};
            button.Click+=(s,e)=>action(); parent.Children.Add(button);
        }
        private static TextBox Report(string text)
        {
            return new TextBox {Text=text,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(5)};
        }
        private string FullReport()
        {
            var text=new StringBuilder("PN electrical charge inspection\nOwner: "+_owner+"\n\n");
            text.AppendLine(_value.Junction.Describe());
            text.AppendLine("\nACCEPTED ENDPOINT\n").AppendLine(_accepted.Text);
            text.AppendLine("\nIMPOSED-BIAS PREVIEW\n").AppendLine(_curveText.Text);
            text.AppendLine("\nORIGINAL-STEP EXTRACTION\n").AppendLine(_recoveryText.Text);
            text.AppendLine("\nPRESCRIBED PERIODIC VOLTAGE\n").AppendLine(_periodicText.Text);
            text.AppendLine("\nONE ACCEPTED STEP\n").AppendLine(_witnessText.Text);
            text.AppendLine("\nLOCAL COEFFICIENT DERIVATIVES\n").AppendLine(_sensitivityText.Text);
            return text.ToString();
        }
        private void Save(string title,string extension,string content)
        {
            if(string.IsNullOrEmpty(content)) { _status.Text="Nothing valid to export for this analysis mode."; return; }
            var dialog=new Microsoft.Win32.SaveFileDialog {Title=title,FileName="pn-charge-"+extension+"."+extension,Filter=extension=="csv"?"CSV|*.csv":"Text|*.txt"};
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                // Atomic temp+replace, the same standard as every other export
                // in this window: an interrupted write keeps the previous file.
                string full=Path.GetFullPath(dialog.FileName);
                string dir=Path.GetDirectoryName(full);
                if(string.IsNullOrEmpty(dir)) dir=Environment.CurrentDirectory;
                string temporary=Path.Combine(dir,"."+Path.GetFileName(full)+"."+Guid.NewGuid().ToString("N")+".tmp");
                try
                {
                    File.WriteAllText(temporary,content,new UTF8Encoding(false));
                    File.Move(temporary,full,true);
                }
                finally
                {
                    try { if(File.Exists(temporary)) File.Delete(temporary); }
                    catch(IOException) { }
                    catch(UnauthorizedAccessException) { }
                }
                _status.Text="Export saved. Accepted and imposed-bias modes remain explicitly distinguished.";
            }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException)
            {
                _status.Text="Export failed: "+ex.Message;
            }
        }
    }
}
