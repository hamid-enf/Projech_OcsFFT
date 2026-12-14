using System;
using System.Collections.Generic;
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
    internal sealed class DifferentialBusDesignerWindow : Window
    {
        private DifferentialBusDesign _design=DifferentialBusDesign.Educational();
        private readonly ComboBox _experiment=new ComboBox {Margin=new Thickness(4),ItemsSource=Enum.GetValues<DifferentialBusExperiment>()};
        private readonly TextBox _evidence=new TextBox {Margin=new Thickness(4),Text="Explicit user reviewed finite shared differential bus assumptions"};
        private readonly Dictionary<string,TextBox> _circuit=new Dictionary<string,TextBox>();
        private readonly Dictionary<string,TextBox> _local=new Dictionary<string,TextBox>();
        private readonly Dictionary<string,TextBox> _remote=new Dictionary<string,TextBox>();
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(6),TextWrapping=TextWrapping.Wrap};
        private readonly TextBox _review=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        public PhysicalAssemblyDocument Result { get; private set; }
        public DifferentialBusDesignerWindow()
        {
            Title="Independent educational differential bus / two boards / actual finite paths";
            Width=1150;
            Height=820;
            MinWidth=850;
            MinHeight=560;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var header=new StackPanel();
            DockPanel.SetDock(header,Dock.Top);
            root.Children.Add(header);
            header.Children.Add(new TextBlock {Text="Actual A/B network, independent local/remote IC laws and fixed geometry. NOT certified RS485/CAN, a commercial PN, distributed cable, ESD or fault-protection model.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            header.Children.Add(_experiment);
            header.Children.Add(_evidence);
            var actions=new WrapPanel();
            header.Children.Add(actions);
            Add(actions,"Load educational experiment",()=>Load(DifferentialBusDesign.Educational((DifferentialBusExperiment)_experiment.SelectedItem)));
            Add(actions,"Review full exact assumptions",()=> {var design=Read();_review.Text=DifferentialBusDesignJson.Write(design);});
            Add(actions,"Import strict design…",Import);
            Add(actions,"Export strict design…",Export);
            Add(actions,"Adopt actual graph",()=> {Result=DifferentialBusRecipes.Create(Read());DialogResult=true;});
            var tabs=new TabControl();
            root.Children.Add(tabs);
            tabs.Items.Add(new TabItem {Header="External circuit / package",Content=Form(DifferentialBusDesign.Rules,_circuit)});
            tabs.Items.Add(new TabItem {Header="Local IC law",Content=Form(DifferentialLinkModel.Rules,_local)});
            tabs.Items.Add(new TabItem {Header="Remote IC law",Content=Form(DifferentialLinkModel.Rules,_remote)});
            tabs.Items.Add(new TabItem {Header="Complete retained design",Content=_review});
            Load(_design);
        }
        private static ScrollViewer Form(IReadOnlyList<InstrumentedRule> rules,Dictionary<string,TextBox> fields)
        {
            var panel=new StackPanel();
            foreach(var rule in rules)
            {
                var row=new DockPanel {Margin=new Thickness(4)};
                var field=new TextBox {Width=170,Margin=new Thickness(5),ToolTip=rule.Meaning};
                fields.Add(rule.Key,field);
                DockPanel.SetDock(field,Dock.Right);
                row.Children.Add(field);
                row.Children.Add(new TextBlock {Text=rule.Key+" ["+rule.Unit+"]\n"+rule.Meaning,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
                panel.Children.Add(row);
            }
            return new ScrollViewer {Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }
        private void Load(DifferentialBusDesign design)
        {
            _design=design;
            _experiment.SelectedItem=design.Experiment;
            Fill(_circuit,design.Inputs.Export());
            Fill(_local,design.Local.Inputs.Export());
            Fill(_remote,design.Remote.Inputs.Export());
            _review.Text=DifferentialBusDesignJson.Write(design);
            _status.Text="Exact educational assumptions loaded. Adopting constructs a graph only; it does not run or verify the solver.";
        }
        private static void Fill(Dictionary<string,TextBox> fields,IEnumerable<ParameterSpec> values)
        {
            foreach(var value in values) fields[value.Name].Text=value.Typ.ToString("G17",CultureInfo.InvariantCulture);
        }
        private DifferentialBusDesign Read()
        {
            if(_experiment.SelectedItem is not DifferentialBusExperiment experiment) throw new ArgumentException("Explicit experiment required.");
            var source=new Provenance(SourceKind.UserDefined,_evidence.Text.Trim());
            DifferentialLinkModel.RequireUser(source);
            IEnumerable<ParameterSpec> Values(IReadOnlyList<InstrumentedRule> rules,Dictionary<string,TextBox> fields,IEnumerable<ParameterSpec> prior)
            {
                var original=prior.ToDictionary(p=>p.Name,StringComparer.Ordinal);
                foreach(var rule in rules)
                {
                    if(!double.TryParse(fields[rule.Key].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant number required: "+rule.Key);
                    yield return original[rule.Key].Typ==value?original[rule.Key]:ParameterSpec.Exact(rule.Key,rule.Unit,value,source);
                }
            }
            var local=new DifferentialLinkModel(_design.Local.Id,Values(DifferentialLinkModel.Rules,_local,_design.Local.Inputs.Export()));
            var remote=new DifferentialLinkModel(_design.Remote.Id,Values(DifferentialLinkModel.Rules,_remote,_design.Remote.Inputs.Export()));
            return new DifferentialBusDesign(local,remote,experiment,Values(DifferentialBusDesign.Rules,_circuit,_design.Inputs.Export()));
        }
        private void Import()
        {
            var dialog=new OpenFileDialog {Filter="Complete differential bus design (*.json)|*.json"};
            if(dialog.ShowDialog(this)!=true) return;
            var info=new FileInfo(dialog.FileName);
            if(info.Length>524288) throw new ArgumentException("Bounded complete bus design required.");
            var design=DifferentialBusDesignJson.Read(File.ReadAllText(dialog.FileName));
            Load(design);
        }
        private void Export()
        {
            string text=DifferentialBusDesignJson.Write(Read());
            var dialog=new SaveFileDialog {FileName="independent-differential-bus.json",Filter="Complete differential bus design (*.json)|*.json"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Add(Panel parent,string label,Action action)
        {
            var button=new Button {Content=label,Margin=new Thickness(3),Padding=new Thickness(8,4,8,4)};
            button.Click+=(_,__)=>
            {
                try {action();}
                catch(Exception error) {_status.Text=error.Message;}
            };
            parent.Children.Add(button);
        }
    }
}
