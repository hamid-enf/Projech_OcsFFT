using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalMutualFieldWindow : Window
    {
        private readonly ProjectPhysicalRun _run;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _field=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _drive=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _frequency=Input("1000");
        private readonly TextBox _sourceOhms=Input("50");
        private readonly TextBox _loads=Input("source;1000");
        private readonly Slider _index=new Slider {Minimum=1,Maximum=1,IsSnapToTickEnabled=true,TickFrequency=1,Value=1,Margin=new Thickness(4)};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(5),TextWrapping=TextWrapping.Wrap};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private AssemblyComponent Component => _run.Run.Document.Components.Single(c=>c.Id==(string)_component.SelectedItem);
        private string Field => _field.SelectedItem as string??throw new ArgumentException("Select an actual retained field.");
        public PhysicalMutualFieldWindow(ProjectPhysicalRun run)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            if(run.Samples.Count<2) throw new ArgumentException("Actual accepted coupled-winding trajectory required.");
            Title="Independent shared magnetic field / actual winding ports";
            Width=1150;
            Height=770;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=325,Margin=new Thickness(5)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual field work / terminal matrix",Content=_report});
            tabs.Items.Add(new TabItem {Header="Declared body / accepted current",Content=_preview});
            root.Children.Add(tabs);
            Heading(settings,"Existing actual shared-field body");
            settings.Children.Add(_component);
            settings.Children.Add(_field);
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            _field.SelectionChanged+=(s,e)=>Guard(SelectField);
            Heading(settings,"Actual accepted interval endpoint");
            _index.Maximum=run.Samples.Count-1;
            _index.Value=_index.Maximum;
            settings.Children.Add(_index);
            _index.ValueChanged+=(s,e)=>Guard(Accepted);
            Add(settings,"Inspect actual field work",Accepted);
            Add(settings,"Export actual magnetic interval history…",()=>Save("actual-mutual-field.csv",PhysicalMutualFieldReceipt.Csv(_run.Run,Component.Id,Field)));
            Heading(settings,"Separate LOCAL construction characterization / Hz");
            settings.Children.Add(_frequency);
            Add(settings,"Inspect complete winding impedance matrix",()=>_report.Text=Matrix().Describe());
            Add(settings,"Export complete winding matrix…",()=>Save("local-mutual-impedance.csv",Matrix().Csv()));
            Heading(settings,"LOCAL driven winding (not a main rewiring)");
            settings.Children.Add(_drive);
            settings.Children.Add(_sourceOhms);
            Heading(settings,"Every local winding termination, separated by semicolon");
            settings.Children.Add(_loads);
            Add(settings,"Evaluate explicit LOCAL loading",EvaluateLocalLoading);
            settings.Children.Add(new TextBlock {Text="Use source at the selected driven winding; use open or positive resistance in ohm at every receiving winding. Nothing here inserts sources/loads or changes MAIN wiring. Driving winding 2 instead of winding 1 naturally reverses step-up/down behavior.",Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
            settings.Children.Add(new TextBlock {Text="The representative cutaway's displayed turns are illustrative, not the retained electrical turns ratio or manufacturer CAD. Gold marks declared dots; copper color indicates current magnitude, not temperature. Full field energy is reconstructed from actual independent winding states.",Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
            var components=run.Run.Document.Components.Where(c=>c.Infrastructure?.MutualFields.Count>0).Select(c=>c.Id).ToArray();
            if(components.Length==0) throw new ArgumentException("No legacy shared-field construction in this actual main run. Full transformer constructions keep their own existing inspection path.");
            _component.ItemsSource=components;
            _component.SelectedIndex=0;
        }
        private void SelectComponent()
        {
            if(_component.SelectedItem==null) return;
            _field.ItemsSource=Component.Infrastructure.MutualFields.Select(f=>f.Id).ToArray();
            _field.SelectedIndex=0;
        }
        private void SelectField()
        {
            if(_field.SelectedItem==null) return;
            var field=Component.Infrastructure.MutualFields.Single(f=>f.Id==Field);
            _drive.ItemsSource=Enumerable.Range(1,field.Windings.Count).ToArray();
            _drive.SelectedIndex=0;
            _loads.Text=string.Join(";",Enumerable.Range(0,field.Windings.Count).Select(i=>i==0?"source":"1000"));
            Accepted();
        }
        private void Accepted()
        {
            if(_component.SelectedItem==null||_field.SelectedItem==null) return;
            int index=Math.Clamp((int)_index.Value,1,_run.Samples.Count-1);
            var receipt=new PhysicalMutualFieldReceipt(_run.Run,Component.Id,Field,index);
            _report.Text=receipt.Describe();
            _preview.SetAssembly(RetainedMutualFieldVisual.Create(Component,_run.Run.Samples[index],true),Component.Span*1.6,"Actual common-field body and accepted winding-current indicators. Representative winding/core layout; electrical coefficients remain independent.");
            _status.Text=(_run.IsComplete?"Complete finite record":"ACCEPTED PREFIX ONLY")+" | t="+receipt.End.ToString("G9",CultureInfo.InvariantCulture)+" s | field work residual "+receipt.Residual.ToString("G9",CultureInfo.InvariantCulture)+" J";
        }
        private PhysicalMutualFieldCharacterization Matrix() => new PhysicalMutualFieldCharacterization(Component,Field,Number(_frequency.Text));
        private void EvaluateLocalLoading()
        {
            var matrix=Matrix();
            if(_drive.SelectedItem==null) throw new ArgumentException("Choose the actual driven winding explicitly.");
            int driven=(int)_drive.SelectedItem-1;
            var tokens=_loads.Text.Split(';',StringSplitOptions.TrimEntries);
            if(tokens.Length!=matrix.Ports.Count) throw new ArgumentException("One explicit termination for every actual winding required.");
            var loads=new double?[tokens.Length];
            for(int index=0;index<tokens.Length;index++)
            {
                if(index==driven)
                {
                    if(tokens[index]!="source") throw new ArgumentException("The selected driven winding must be explicitly marked source; no second load is inferred.");
                }
                else if(tokens[index]!="open") loads[index]=Number(tokens[index]);
            }
            _report.Text=matrix.Describe()+"\n"+matrix.Loaded(driven,Number(_sourceOhms.Text),loads).Describe();
        }
        private void Save(string name,string text)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Add(Panel panel,string text,Action action)
        {
            var button=new Button {Content=text,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Actual shared magnetic operation refused: "+ex.Message;}
        }
        private static void Heading(Panel panel,string text) => panel.Children.Add(new TextBlock {Text=text,Margin=new Thickness(4,9,4,4),FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap});
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture scalar required.");
            return value;
        }
    }
}
