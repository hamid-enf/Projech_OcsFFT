using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalInfrastructureReceiptWindow : Window
    {
        private readonly LabProject _project;
        private readonly ProjectPhysicalRun _run;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _branch=new ComboBox {Margin=new Thickness(4)};
        private readonly Slider _sample=new Slider {Minimum=1,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(5)};
        private readonly TextBox _detail=Report();
        private readonly TextBox _ledger=Report();
        private readonly TextBox _nodes=Report();
        private readonly TextBox _scope=Report();
        private readonly ComboBox _connectivity=new ComboBox {Margin=new Thickness(4),ItemsSource=Enum.GetValues(typeof(PhysicalConnectivityView)),SelectedIndex=0};
        private readonly ComboBox _fromNode=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _toNode=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _fromTime=new TextBox {Text="0",Margin=new Thickness(4)};
        private readonly TextBox _toTime=new TextBox {Margin=new Thickness(4)};
        private readonly TextBox _threshold=new TextBox {Text="0.01",Margin=new Thickness(4)};

        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private AssemblyComponent SelectedComponent => _run.Run.Document.Components.Single(c=>c.Id==(string)_component.SelectedItem);
        private InfrastructureBranch SelectedBranch => SelectedComponent.Infrastructure.Branches.Single(b=>b.Id==(string)_branch.SelectedItem);
        private int Sample => Math.Max(1,Math.Min(_run.Samples.Count-1,(int)Math.Round(_sample.Value)));
        public PhysicalInfrastructureReceiptWindow(LabProject project,ProjectPhysicalRun run)
        {
            if(project==null||run==null||!run.Matches(project)||run.Samples.Count<2)
                throw new ArgumentException("Matching main document and real accepted intervals required.");
            _project=project;
            _run=run;
            Title="Actual finite infrastructure / interval receipts";
            Width=1180;
            Height=780;
            MinWidth=850;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            var top=new StackPanel {Orientation=Orientation.Horizontal};
            AddButton(top,"First accepted interval",()=>_sample.Value=1);
            AddButton(top,"Previous interval",()=>_sample.Value=Math.Max(1,Sample-1));
            AddButton(top,"Next interval",()=>_sample.Value=Math.Min(_run.Samples.Count-1,Sample+1));
            AddButton(top,"Last accepted interval",()=>_sample.Value=_run.Samples.Count-1);
            var transport=new ScrollViewer {Content=top,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
            DockPanel.SetDock(transport,Dock.Top);
            root.Children.Add(transport);
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(330)});
            root.Children.Add(grid);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Accepted branch interval",Content=_detail});
            tabs.Items.Add(new TabItem {Header="Actual copper node KCL",Content=_nodes});
            tabs.Items.Add(new TabItem {Header="Independent original coefficients",Content=_ledger});
            tabs.Items.Add(new TabItem {Header="Scope receiver / supply",Content=_scope});
            grid.Children.Add(tabs);
            var settings=new StackPanel {Margin=new Thickness(6)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetColumn(scroll,1);
            grid.Children.Add(scroll);
            Heading(settings,"Actual derived network or passive equivalent");
            settings.Children.Add(_component);
            settings.Children.Add(_branch);
            settings.Children.Add(_sample);
            _sample.Maximum=run.Samples.Count-1;
            _sample.ValueChanged+=(s,e)=>Guard(RefreshInterval);
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            _branch.SelectionChanged+=(s,e)=>Guard(RefreshInterval);
            Heading(settings,"Independent represented-law audit");
            AddButton(settings,"Whole accepted-history summary",()=>_detail.Text=PhysicalInfrastructureReceipts.Describe(_run));
            AddButton(settings,"Review actual contact inventory",()=>_detail.Text=ProjectPhysicalContactInventory.Inspect(_project).Describe());
            AddButton(settings,"Export attributed branch intervals…",()=>Export("physical-branch-intervals.csv",writer=>PhysicalInfrastructureReceipts.WriteBranches(_run,writer)));
            AddButton(settings,"Export per-node KCL reconstruction…",()=>Export("physical-copper-kcl.csv",writer=>PhysicalInfrastructureReceipts.WriteNodes(_run,writer)));
            AddButton(settings,"Export weighted branch summaries…",()=>Export("physical-branch-summaries.csv",writer=>PhysicalInfrastructureReceipts.WriteSummaries(_run,writer)));
            AddButton(settings,"Export actual occupied apertures…",()=>Export("physical-aperture-inventory.csv",writer=>ProjectPhysicalContactInventory.Inspect(_project).WriteCsv(writer)));
            Heading(settings,"Declared branch-class connectivity / path");
            settings.Children.Add(_connectivity);
            settings.Children.Add(_fromNode);
            settings.Children.Add(_toNode);
            AddButton(settings,"Inspect branch-class graph islands",()=>_detail.Text=Topology().Describe());
            AddButton(settings,"Trace one explicit declared path",()=>_detail.Text=Topology().Path((string)_fromNode.SelectedItem,(string)_toNode.SelectedItem).Describe());
            AddButton(settings,"Export oriented branch incidence…",()=>Export("physical-branch-incidence.csv",writer=>Topology().WriteIncidence(writer)));
            Heading(settings,"Accepted interval window (SI seconds / amperes)");
            settings.Children.Add(new TextBlock {Text="From / to / strict absolute current threshold",TextWrapping=TextWrapping.Wrap});
            settings.Children.Add(_fromTime);
            settings.Children.Add(_toTime);
            settings.Children.Add(_threshold);
            _toTime.Text=N(run.Samples.Last().Seconds);
            AddButton(settings,"Measure selected actual branch window",()=>_detail.Text=WindowMeasurement().Describe());
            AddButton(settings,"Export represented branch-window measurement…",()=>Export("physical-branch-window.csv",writer=>writer.Write(WindowMeasurement().Csv())));
            Heading(settings,"Real front-end / accepted source state");
            AddButton(settings,"Replay actual scope acquisition",ReplayScope);
            AddButton(settings,"Review accepted supply endpoint",ReadSupply);
            settings.Children.Add(new TextBlock {Text="All navigation is read-only. Initial conditions have no fictitious current or interval-work receipt. Node and branch identities are kept separate from package/pin identities. Receiver replay never changes the accepted electrical solution or writes a trip back into the main document.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            settings.Children.Add(new TextBlock {Text="A small represented-law residual is not a convergence or hardware certificate. R/C/L work uses accepted backward-Euler endpoint quadrature. The supply protection decision applies to the next interval, not a hidden post-trip re-solve. A short scope record or unsupported receiver sampling can legitimately refuse acquisition.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            _component.ItemsSource=run.Run.Document.Components.Where(c=>c.Infrastructure!=null).Select(c=>c.Id).ToArray();
            if(_component.Items.Count==0) throw new ArgumentException("No retained finite infrastructure or nonideal linear passive equivalent in this solve.");
            _component.SelectedIndex=0;
            _sample.Value=1;
        }
        private void SelectComponent()
        {
            if(_component.SelectedItem==null) return;
            var component=SelectedComponent;
            _branch.ItemsSource=component.Infrastructure.Branches.Select(b=>b.Id).ToArray();
            _branch.SelectedIndex=0;
            _fromNode.ItemsSource=component.Infrastructure.Nodes.Select(n=>n.Id).ToArray();
            _toNode.ItemsSource=component.Infrastructure.Nodes.Select(n=>n.Id).ToArray();
            _fromNode.SelectedIndex=0;
            _toNode.SelectedIndex=Math.Min(1,_toNode.Items.Count-1);

            var text=new System.Text.StringBuilder(component.Infrastructure.Description+"\n\n");
            foreach(var node in component.Infrastructure.Nodes)
                text.Append(node.Id).Append(" | origin ").Append(node.Origin).Append(" | interface ").Append(node.Pin??"INTERNAL").Append(" | initial ").Append(N(node.Initial)).AppendLine(" V");
            foreach(var branch in component.Infrastructure.Branches)
            {
                text.Append(branch.Id).Append(" | ").Append(branch.Origin).Append(" | ").Append(branch.Kind).AppendLine();
                text.Append("  ").Append(branch.Positive).Append(" → ").Append(branch.Negative).Append(" | selected ").Append(N(branch.Value)).Append(" | original interval ").Append(N(branch.OriginalMinimum)).Append("..").AppendLine(N(branch.OriginalMaximum));
                text.Append("  ").Append(branch.EvidenceKind).Append(" | ").AppendLine(branch.Evidence);
            }
            _ledger.Text=text.ToString();
            RefreshInterval();
        }
        private void RefreshInterval()
        {
            if(_component.SelectedItem==null||_branch.SelectedItem==null) return;
            var component=SelectedComponent;
            var branch=SelectedBranch;
            var before=_run.Run.Samples[Sample-1];
            var after=_run.Run.Samples[Sample];
            var row=new PhysicalBranchReceipt(component,branch,before,after);
            var text=new System.Text.StringBuilder();
            text.AppendLine(_run.IsComplete?"Complete record / one accepted interval":"Accepted prefix only / not a completed record");
            text.Append(component.Id).Append('/').Append(branch.Id).Append(" → ").AppendLine(branch.Origin);
            Line("Interval start",row.Start,"s");
            Line("Interval end",row.End,"s");
            Line("Interval duration",row.End-row.Start,"s");
            Line("Positive minus negative voltage",row.Voltage,"V");
            Line("Into positive terminal current",row.Current,"A");
            Line("Absorbed endpoint power",row.Power,"W");
            Line("Absorbed endpoint-quadrature work",row.Work,"J");
            Optional("Stored before",row.StoredBefore,"J");
            Optional("Stored after",row.StoredAfter,"J");
            Optional("Backward-Euler method defect",row.MethodDefect,"J");
            Optional("Dissipated represented work",row.DissipatedWork,"J");
            Optional("Generated represented source work",row.SourceWork,"J");
            Optional("Regulator represented export",row.RegulatorExport,"J");
            Line("Represented interval identity residual",row.IdentityResidual,"J");
            text.AppendLine("\nExact retained interval observations:");
            string prefix=component.Id+"."+branch.Id+".";
            foreach(var observation in after.Observations.Where(p=>p.Key.StartsWith(prefix,StringComparison.Ordinal)).OrderBy(p=>p.Key,StringComparer.Ordinal))
                text.Append(observation.Key).Append(" = ").Append(N(observation.Value.Value)).Append(' ').AppendLine(observation.Value.Unit);
            _detail.Text=text.ToString();
            void Line(string label,double value,string unit) => text.Append(label).Append(": ").Append(N(value)).Append(' ').AppendLine(unit);
            void Optional(string label,double? value,string unit)
            {
                if(value.HasValue) Line(label,value.Value,unit);
                else text.Append(label).AppendLine(": not applicable to this independent branch law");
            }
            var nodes=new System.Text.StringBuilder("Copper-node current reconstruction at the same accepted endpoint:\n");
            foreach(var node in component.Infrastructure.Nodes)
            {
                var receipt=new PhysicalCopperReceipt(component,node,after);
                nodes.Append(node.Id).Append(" → ").AppendLine(node.Origin);
                nodes.Append("  ").Append(N(receipt.Voltage)).Append(" V; branch sum ").Append(N(receipt.BranchCurrentSum)).Append(" A; interface ").Append(receipt.IntoNetworkCurrent.HasValue?N(receipt.IntoNetworkCurrent.Value):"internal equation").Append("; residual ").Append(N(receipt.Residual)).AppendLine(" A");
            }
            _nodes.Text=nodes.ToString();
            _status.Text="Read-only accepted interval "+Sample+" / "+(_run.Samples.Count-1)+" · MAIN SHA-256 "+_run.DocumentFingerprint;
        }
        private void ReplayScope()
        {
            var frame=ProjectPhysicalBenchReadback.Scope(_project,_run);
            var text=new System.Text.StringBuilder(frame.Status+"\n");
            if(frame.Ok)
            {
                text.Append("Retained receiver samples: ").Append(frame.Time.Length).Append("; triggered: ").Append(frame.Triggered).AppendLine();
                text.Append("Integration step: ").Append((frame.IntegrationStepSeconds.HasValue?N(frame.IntegrationStepSeconds.Value):"unknown")).Append(" s; maximum retained step: ").Append((frame.MaximumIntegrationStepSeconds.HasValue?N(frame.MaximumIntegrationStepSeconds.Value):"unknown")).AppendLine(" s");
                text.AppendLine("Actual traces are published through the ordinary main scope display during runtime; this read-only replay does not overwrite main hold/settings or alter electrical loading.");
            }
            _scope.Text=text.ToString();
        }
        private void ReadSupply()
        {
            var supply=_project.DcSupply.Clone();
            ProjectPhysicalBenchReadback.Supply(_project,_run,supply);
            var text=new System.Text.StringBuilder("Last accepted endpoint; protection decisions take effect NEXT interval:\n");
            foreach(var channel in supply.Channels)
            {
                text.Append("CH ").Append(channel.Number).Append(" | ").Append(channel.Mode).Append(" | ").Append(channel.Trip).AppendLine();
                if(channel.HasReadback) text.Append("  ").Append(N(channel.MeasuredVoltage)).Append(" V | ").Append(N(channel.MeasuredCurrent)).Append(" A | ").Append(N(channel.MeasuredVoltage*channel.MeasuredCurrent)).AppendLine(" W delivered regulator endpoint product");
                else text.AppendLine("  disconnected / no accepted regulator branch receipt");
            }
            _scope.Text=text.ToString();
        }
        private PhysicalInfrastructureTopology Topology()
        {
            if(_connectivity.SelectedItem is not PhysicalConnectivityView view) throw new ArgumentException("Choose an explicit branch-class connectivity view.");
            return new PhysicalInfrastructureTopology(SelectedComponent.Infrastructure,view);
        }
        private PhysicalBranchWindowMeasurement WindowMeasurement()
        {
            return PhysicalBranchWindowMeasurement.Measure(_run,SelectedComponent.Id,SelectedBranch.Id,Number(_fromTime.Text),Number(_toTime.Text),Number(_threshold.Text));
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI number required.");
            return value;
        }
        private void Export(string name,Action<TextWriter> write)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv"};
            if(dialog.ShowDialog(this)!=true) return;
            string temporary=dialog.FileName+".physical-receipt.tmp";
            try
            {
                using(var writer=new StreamWriter(temporary,false,new System.Text.UTF8Encoding(true))) write(writer);
                File.Move(temporary,dialog.FileName,true);
                _status.Text="Exported exact accepted physical receipts. No rejected trial or inferred manufacturer value included.";
            }
            finally
            {
                if(File.Exists(temporary)) File.Delete(temporary);
            }
        }
        private void AddButton(Panel panel,string label,Action action)
        {
            var button=new Button {Content=label,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try { action(); }
            catch(Exception ex) { _status.Text="Physical receipt refused: "+ex.Message; }
        }
        private static TextBox Report() => new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        private static void Heading(Panel panel,string title) => panel.Children.Add(new TextBlock {Text=title,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,10,4,4)});
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
