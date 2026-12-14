using System;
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
        private TransientResult _magneticPriorPublication;
        private TransientResult _magneticCurrentPublication;
        private void RememberMagneticPublication(TransientResult run)
        {
            if(ReferenceEquals(run,_magneticCurrentPublication)) return;
            if(run?.Time==null||run.Time.Length==0) return;
            if(_magneticCurrentPublication?.Time!=null&&_magneticCurrentPublication.Time.Length>0)
            {
                double old=_magneticCurrentPublication.Time[_magneticCurrentPublication.Time.Length-1];
                double next=run.Time[run.Time.Length-1];
                _magneticPriorPublication=next>old?_magneticCurrentPublication:null;
            }
            else _magneticPriorPublication=null;
            _magneticCurrentPublication=run;
        }
        private void OnShowMagneticEvidence(object sender,RoutedEventArgs e)
        {
            var component=_graph.Component(_lastPicked);
            if(component==null||!MagneticAssemblyModel.IsDefinition(component.Definition.Value)||!_values.TryGet(component.Id,out var value))
            {
                StatusLine.Text="Select a configured multiwinding magnetic assembly first.";
                return;
            }
            if(_runtimeBusy)
            {
                StatusLine.Text="Pause after an accepted publication to inspect an immutable magnetic endpoint.";
                return;
            }
            try
            {
                if(_runtimeLastPublished==null) throw new ArgumentException("No retained transient endpoint; run the connected circuit before requesting accepted evidence.");
                var binding=MagneticAssemblyBinding.Create(_graph,component,value,_elements);
                var evidence=binding.Endpoint(_runtimeLastPublished);
                MagneticStepWitness witness=null; string witnessStatus="No previous publication is retained.";
                if(_magneticPriorPublication!=null)
                {
                    try { witness=MagneticStepWitness.Create(binding,_magneticPriorPublication,_runtimeLastPublished); }
                    catch(ArgumentException ex) { witnessStatus=ex.Message; }
                }
                var window=new MagneticEvidenceWindow(evidence,value,witness,witnessStatus,value.Magnetic.Transformer==null?null:new TransformerProjectEndpoint(_graph,component,value,_elements,_runtimeLastPublished).Report()) {Owner=this};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle"); window.ShowDialog();
            }
            catch(ArgumentException ex) { StatusLine.Text="Magnetic evidence unavailable: "+ex.Message; }
            catch(InvalidOperationException ex) { StatusLine.Text="Magnetic evidence refused: "+ex.Message; }
        }
    }
    internal sealed class MagneticEvidenceWindow : Window
    {
        private readonly MagneticAssemblyEvidence _evidence;
        private readonly PartValue _value;
        private readonly MagneticStepWitness _witness;
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        public MagneticEvidenceWindow(MagneticAssemblyEvidence evidence,PartValue value,MagneticStepWitness witness=null,string witnessStatus="No matching single accepted step.",string transformerReport=null)
        {
            if(evidence==null||value?.Magnetic==null||evidence.Windings.Count!=value.Magnetic.WindingCount)
                throw new ArgumentException("Magnetic evidence and selected model must match.");
            _evidence=evidence; _value=value; _witness=witness;
            Title="Shared magnetic field · accepted electrical endpoint"; Width=1050; Height=750; MinWidth=800; MinHeight=550;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto}); root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var title=new TextBlock {Text="Read-only accepted winding currents, flux linkages, shared field energy and explicit copper dissipation. No new solve, waveform interpolation or physical-time advance occurs when this window opens.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12)};
            root.Children.Add(title);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Accepted endpoint",Content=Report(evidence.Describe())});
            if(transformerReport!=null) tabs.Items.Add(new TabItem {Header="Full transformer terminals",Content=Report(transformerReport)});
            tabs.Items.Add(new TabItem {Header="Actual model",Content=Report(value.Magnetic.Describe())});
            tabs.Items.Add(new TabItem {Header="CSV preview",Content=Report(evidence.ToCsv())});
            tabs.Items.Add(new TabItem {Header="Single-step constitutive witness",Content=Report(witness==null?"Unavailable: "+witnessStatus:witness.Describe())});
            Grid.SetRow(tabs,1); root.Children.Add(tabs);
            var actions=new WrapPanel();
            var csv=new Button {Content="Export accepted endpoint CSV",Margin=new Thickness(4)};
            var report=new Button {Content="Export evidence + model text",Margin=new Thickness(4)};
            var close=new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)};
            actions.Children.Add(csv); actions.Children.Add(report); actions.Children.Add(close);
            Grid.SetRow(actions,2); root.Children.Add(actions); Grid.SetRow(_status,3); root.Children.Add(_status); Content=root;
            csv.Click+=(s,e)=>Save(true); report.Click+=(s,e)=>Save(false);
            _status.Text="Shared energy is not independently stored once in each winding. Copper electrical loss does not establish core temperature, saturation or safety.";
        }
        private static TextBox Report(string text)
        {
            return new TextBox {Text=text,IsReadOnly=true,AcceptsReturn=true,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new System.Windows.Media.FontFamily("Consolas"),Padding=new Thickness(8)};
        }
        private void Save(bool csv)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export immutable accepted magnetic evidence",
                Filter=csv?"CSV (*.csv)|*.csv":"Text (*.txt)|*.txt",
                FileName=csv?"magnetic-accepted-endpoint.csv":"magnetic-accepted-evidence.txt",
                AddExtension=true,DefaultExt=csv?".csv":".txt"
            };
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                string text=csv?_evidence.ToCsv():_value.Magnetic.Describe()+Environment.NewLine+_evidence.Describe()+Environment.NewLine+(_witness?.Describe()??"No single-step witness available.");
                File.WriteAllText(dialog.FileName,text,new UTF8Encoding(false));
                _status.Text="Accepted endpoint exported. No source setting, electrical state or physical clock was changed.";
            }
            catch(IOException ex) { _status.Text="Could not save magnetic evidence: "+ex.Message; }
            catch(UnauthorizedAccessException ex) { _status.Text="Could not save magnetic evidence: "+ex.Message; }
        }
    }
}
