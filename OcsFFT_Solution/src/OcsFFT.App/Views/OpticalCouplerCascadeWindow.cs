using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class OpticalCouplerCascadeWindow : Window
    {
        private OpticalCouplerCascadeDesign _design=OpticalCouplerCascadeDesign.Educational();
        private readonly TextBox _json=new TextBox {AcceptsReturn=true,AcceptsTab=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private FunctionalGraphSession _session;
        public PhysicalAssemblyDocument Result { get; private set; }
        public OpticalCouplerCascadeWindow()
        {
            Title="Actual two-stage optical cascade / electrically loaded intermediate collector";
            Width=1050;
            Height=750;
            MinWidth=800;
            MinHeight=500;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var controls=new StackPanel {Width=320};
            var scroll=new ScrollViewer {Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            controls.Children.Add(new TextBlock {Text="The first actual collector drives the second LED through a finite resistor. There is NO second independent LED source. Both optical reservoirs, four die temperatures, output supplies and all barrier R/C remain independent. No logic bit or nominal gain is copied.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            Add(controls,"Write complete independent cascade assumptions",()=>_json.Text=OpticalCouplerCascadeJson.Write(_design));
            Add(controls,"Adopt complete cascade assumptions / rebuild graph",()=>
            {
                var next=OpticalCouplerCascadeJson.Read(_json.Text);
                var graph=OpticalCouplerCascade.Create(next);
                _session.Adopt(graph);
                _design=next;
                _status.Text="Complete independent assumptions adopted atomically; rebuilding replaced arbitrary prior graph edits.";
            });
            Add(controls,"Edit actual wiring / sources / fixed geometry…",()=>new FunctionalGraphEditorWindow(_session) {Owner=this}.ShowDialog());
            Add(controls,"Write ACTUAL complete graph JSON",()=>_json.Text=PhysicalAssemblyJson.Write(_session.Current));
            Add(controls,"Read ACTUAL complete graph JSON",()=>
            {
                var graph=PhysicalAssemblyJson.Read(_json.Text);
                if(System.Linq.Enumerable.Count(graph.Components,p=>p.Analog?.OpticalCoupler!=null)!=2) throw new ArgumentException("Two independent actual optical devices required; full arbitrary wiring remains explicit.");
                _session.Adopt(graph);
                _status.Text="Actual graph adopted. Original recipe assumptions remain separate from arbitrary source/wiring edits.";
            });
            Add(controls,"Export ACTUAL complete graph…",()=>
            {
                var dialog=new SaveFileDialog {FileName="actual-two-stage-optical-cascade.json",Filter="Complete actual graph JSON|*.json"};
                if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,PhysicalAssemblyJson.Write(_session.Current));
            });
            Add(controls,"Undo actual graph edit",()=>_session.Undo());
            Add(controls,"Redo actual graph edit",()=>_session.Redo());
            Add(controls,"Accept CURRENT actual graph",()=> {Result=_session.Current;DialogResult=true;});
            controls.Children.Add(new TextBlock {Text="Cascade recipe JSON retains both complete stage designs. Second input-source settings are not used to insert an EMF: input-supply maps to first collector, and its explicit initial voltage must match. The actual graph is authoritative after arbitrary edits. No solver or manufacturer qualification runs in this designer.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            root.Children.Add(_json);
            _session=new FunctionalGraphSession(OpticalCouplerCascade.Create(_design));
            _json.Text=OpticalCouplerCascadeJson.Write(_design);
            _status.Text="Actual shared-energy cascade constructed as a graph only; no runtime acceptance claimed.";
        }
        private void Add(Panel panel,string title,Action action)
        {
            var button=new Button {Content=new TextBlock {Text=title,TextWrapping=TextWrapping.Wrap},Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(_,__)=>
            {
                try {action();}
                catch(Exception error) {_status.Text=error.Message;}
            };
            panel.Children.Add(button);
        }
    }
}
