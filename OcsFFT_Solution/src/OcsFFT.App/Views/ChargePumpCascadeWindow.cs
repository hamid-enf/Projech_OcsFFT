using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ChargePumpCascadeWindow : Window
    {
        private readonly ComboBox _mode=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _count=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _stage=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _tie=new TextBox {Text="1000",Margin=new Thickness(4)};
        private readonly TextBox _attribution=new TextBox {Text="Explicit independent educational pump cascade EN resistor edit",Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly TextBox _json=Editor(false);
        private readonly TextBox _stageJson=Editor(false);
        private readonly TextBox _graphJson=Editor(false);
        private readonly TextBox _review=Editor(true);
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private ChargePumpCascadeDesign _design;
        private FunctionalGraphSession _session;
        public PhysicalAssemblyDocument Result { get; private set; }
        public ChargePumpCascadeWindow()
        {
            Title="Actual shared-energy pump cascade / independent ICs and fields";
            Width=1250;
            Height=820;
            MinWidth=940;
            MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var controls=new StackPanel {Width=330};
            var scroll=new ScrollViewer {Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(controls,"Exact ladder mode",_mode);
            _mode.ItemsSource=Enum.GetValues<ChargePumpMode>();
            _mode.SelectedIndex=0;
            Label(controls,"Actual independent stage count",_count);
            _count.ItemsSource=new[] {2,3};
            _count.SelectedIndex=0;
            Add(controls,"Load explicit independent stage defaults / rebuild",Defaults);
            Label(controls,"Actual finite EN-to-local-VDD tie ohm",_tie);
            Label(controls,"Changed educational tie attribution",_attribution);
            Add(controls,"Apply finite ties / rebuild from recipe",Ties);
            Label(controls,"Selected independent recipe stage",_stage);
            Add(controls,"Write selected complete stage recipe into tab",WriteStage);
            Add(controls,"Adopt selected complete stage recipe / rebuild",ReadStage);
            Add(controls,"Write complete CASCADE recipe JSON",()=>_json.Text=ChargePumpCascadeJson.Write(_design));
            Add(controls,"Adopt complete CASCADE recipe JSON / rebuild",()=>Adopt(ChargePumpCascadeJson.Read(_json.Text)));
            Add(controls,"Edit ACTUAL shared circuit / geometry / sources…",()=>
            {
                new FunctionalGraphEditorWindow(_session) {Owner=this}.ShowDialog();
                Refresh();
            });
            Add(controls,"Write ACTUAL complete graph JSON",()=>_graphJson.Text=PhysicalAssemblyJson.Write(_session.Current));
            Add(controls,"Adopt ACTUAL complete graph JSON (not recipe)",()=>
            {
                var graph=PhysicalAssemblyJson.Read(_graphJson.Text);
                if(graph.Components.Count(p=>p.Analog?.ChargePump!=null)<2) throw new ArgumentException("At least two actual independent pump ICs required.");
                _session.Adopt(graph);
                Refresh();
            });
            Add(controls,"Undo actual graph edit",()=> {_session.Undo();Refresh();});
            Add(controls,"Redo actual graph edit",()=> {_session.Redo();Refresh();});
            Add(controls,"Import complete cascade recipe…",()=>
            {
                var dialog=new OpenFileDialog {Filter="Complete independent cascade recipe|*.json"};
                if(dialog.ShowDialog(this)==true) Adopt(ChargePumpCascadeJson.Read(File.ReadAllText(dialog.FileName)));
            });
            Add(controls,"Export complete cascade recipe…",()=>Save("pump-cascade-recipe.json",ChargePumpCascadeJson.Write(_design)));
            Add(controls,"Export ACTUAL complete shared graph…",()=>Save("pump-cascade-actual-graph.json",PhysicalAssemblyJson.Write(_session.Current)));
            Add(controls,"Accept CURRENT ACTUAL shared graph / install",()=> {Result=_session.Current;DialogResult=true;});
            controls.Children.Add(new TextBlock {
                Text="All stages have independent actual IC/thermal/clock states and external flying/input/output fields. Only the first power source remains; downstream input draws actual current from upstream output (doubling) or between reference and upstream negative return (inverting). EN is tied through a real resistor to each local actual VDD. No hidden interstage buffer, ideal multiplied rail, extra power source or automatic clock alignment is inserted. Recipe rebuilds replace arbitrary graph edits. Initial downstream fields are explicitly zero; other precharge uses actual graph editing.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)
            });
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Complete attributed CASCADE recipe",Content=_json});
            tabs.Items.Add(new TabItem {Header="Selected complete independent STAGE recipe",Content=_stageJson});
            tabs.Items.Add(new TabItem {Header="ACTUAL shared graph JSON",Content=_graphJson});
            tabs.Items.Add(new TabItem {Header="Actual independent network construction",Content=_review});
            root.Children.Add(tabs);
            Defaults();
        }
        private static TextBox Editor(bool readOnly) => new TextBox {IsReadOnly=readOnly,AcceptsReturn=true,AcceptsTab=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private static void Label(Panel parent,string text,UIElement field)
        {
            parent.Children.Add(new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,9,4,2)});
            parent.Children.Add(field);
        }
        private void Add(Panel parent,string text,Action action)
        {
            var button=new Button {Content=text,Margin=new Thickness(4),Padding=new Thickness(3)};
            button.Click+=(s,e)=>
            {
                try {action();}
                catch(Exception error) {_status.Text=error.Message;}
            };
            parent.Children.Add(button);
        }
        private void Defaults()
        {
            if(_mode.SelectedItem is not ChargePumpMode mode||_count.SelectedItem is not int count) throw new ArgumentException("Exact mode/stage count required.");
            Adopt(ChargePumpCascadeDesign.Educational(mode,count));
        }
        private void Adopt(ChargePumpCascadeDesign design)
        {
            var graph=ChargePumpCascade.Create(design);
            _design=design;
            _mode.SelectedItem=design.Stages[0].Model.Mode;
            _count.SelectedItem=design.Stages.Count;
            _tie.Text=design.EnableTieOhms.ToString("G17",CultureInfo.InvariantCulture);
            _stage.ItemsSource=Enumerable.Range(1,design.Stages.Count).ToArray();
            _stage.SelectedIndex=0;
            if(_session==null) _session=new FunctionalGraphSession(graph);
            else _session.Adopt(graph);
            _json.Text=ChargePumpCascadeJson.Write(design);
            WriteStage();
            Refresh();
        }
        private void Ties()
        {
            if(!double.TryParse(_tie.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite explicit enable-tie resistance required.");
            var evidence=new Provenance(SourceKind.UserDefined,_attribution.Text);
            Adopt(new ChargePumpCascadeDesign(_design.Stages,value,evidence));
        }
        private int StageIndex()
        {
            if(_stage.SelectedItem is not int index||index<1||index>_design.Stages.Count) throw new ArgumentException("Select an actual independent recipe stage.");
            return index-1;
        }
        private void WriteStage() => _stageJson.Text=ChargePumpDesignJson.Write(_design.Stages[StageIndex()]);
        private void ReadStage()
        {
            var replacement=ChargePumpDesignJson.Read(_stageJson.Text);
            int selected=StageIndex();
            var stages=_design.Stages.Select((stage,index)=>index==selected?replacement:stage).ToArray();
            Adopt(new ChargePumpCascadeDesign(stages,_design.EnableTieOhms,_design.EnableEvidence));
            _stage.SelectedItem=selected+1;
            WriteStage();
        }
        private void Refresh()
        {
            _review.Text=new ChargePumpNetworkReview(_session.Current).Describe()+"\n\n"+new FunctionalWiringReview(_session.Current).Describe();
            _status.Text="Actual shared graph revision "+_session.Revision+"; recipe-stage records remain separate from arbitrary edited graph. No simulation or qualification performed.";
        }
        private void Save(string name,string text)
        {
            var dialog=new SaveFileDialog {FileName=name,Filter="Complete independent pump JSON|*.json"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
    }
}
