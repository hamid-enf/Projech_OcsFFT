using System;
using System.Linq;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class TransformerEditorWindow
    {
        private void AddInspectionActions(Panel actions)
        {
            var periods=Button("Compare two accepted source periods");
            var exportPeriods=Button("Export period differences…");
            var charge=Button("Inspect accepted reservoir charge balance");
            var capacitance=Button("Export terminal capacitance matrix…");
            actions.Children.Add(periods);
            actions.Children.Add(exportPeriods);
            actions.Children.Add(charge);
            actions.Children.Add(capacitance);
            periods.Click+=(s,e)=> {
                if(_cancellation!=null) return;
                try { _report.Text=new TransformerPeriodComparison(RequireRun()).Report(); }
                catch(Exception ex) when(InputError(ex)) { _status.Text="Period comparison refused: "+ex.Message; }
            };
            exportPeriods.Click+=(s,e)=>Export("transformer-period-differences.csv","CSV (*.csv)|*.csv",()=>new TransformerPeriodComparison(RequireRun()).Csv());
            charge.Click+=(s,e)=> {
                if(_cancellation!=null) return;
                try
                {
                    var run=RequireRun();
                    _report.Text=new TransformerRectifierChargeWitness(run,run.Samples[0].Rectifier?.ReservoirAmps.HasValue==true?0:1,run.Samples.Count-1).Report();
                }
                catch(Exception ex) when(InputError(ex)) { _status.Text="Reservoir charge witness refused: "+ex.Message; }
            };
            capacitance.Click+=(s,e)=>Export("transformer-terminal-capacitance.csv","CSV (*.csv)|*.csv",()=>new TransformerCapacitanceMatrix(RequireReview().Magnetic.Transformer).Csv());
            var statistics=Button("Inspect last-cycle sample statistics");
            var exportStatistics=Button("Export last-cycle statistics…");
            var inspect=Button("Inspect accepted core/gap/leakage");
            var exportConstitutive=Button("Export accepted linkage decomposition…");
            var rectifier=Button("Export accepted bridge / reservoir…");
            var connections=Button("Inspect winding and terminal contract");
            foreach(var button in new[] {statistics,exportStatistics,inspect,exportConstitutive,rectifier,connections}) actions.Children.Add(button);
            statistics.Click+=(s,e)=> {
                if(_cancellation!=null) return;
                try { _report.Text=LastCycle().Report(); }
                catch(Exception ex) when(InputError(ex)) { _status.Text="Window statistics refused: "+ex.Message; }
            };
            exportStatistics.Click+=(s,e)=>Export("transformer-last-cycle-statistics.csv","CSV (*.csv)|*.csv",()=>LastCycle().Csv());
            inspect.Click+=(s,e)=> {
                if(_cancellation!=null) return;
                try
                {
                    var sample=RequireRun().AtOrBefore(_time.Value);
                    _report.Text="Actual accepted t="+N(sample.Seconds)+" s\n"+Constitutive().Report();
                }
                catch(Exception ex) when(InputError(ex)) { _status.Text="Constitutive inspection refused: "+ex.Message; }
            };
            exportConstitutive.Click+=(s,e)=>Export("transformer-accepted-linkages.csv","CSV (*.csv)|*.csv",()=>Constitutive().Csv());
            rectifier.Click+=(s,e)=>Export("transformer-bridge-reservoir.csv","CSV (*.csv)|*.csv",()=>TransformerRectifierReport.Csv(RequireRun()));
            connections.Click+=(s,e)=>InspectConnections();
        }
        private TransformerWindowStatistics LastCycle()
        {
            var run=RequireRun();
            double end=run.Samples.Last().Seconds,start=end-1/run.Fixture.Settings.FrequencyHz;
            if(start<0) throw new ArgumentException("The completed history does not contain a full source cycle.");
            return new TransformerWindowStatistics(run,start,end);
        }
        private TransformerConstitutiveInspection Constitutive()
        {
            var run=RequireRun();
            var sample=run.AtOrBefore(_time.Value);
            return new TransformerConstitutiveInspection(run.Fixture.Value,sample.Windings.Select(w=>w.CurrentAmps).ToArray());
        }
        private void InspectConnections()
        {
            if(_cancellation!=null) return;
            try
            {
                var value=RequireReview();
                var c=value.Magnetic.Transformer;
                var rows=Enumerable.Range(0,c.WindingCount).Select(i=>new {
                    Winding=i+1,DotPin="w"+(i+1)+".dot",EndPin="w"+(i+1)+".end",Polarity=c.Dot(i),Turns=c.Value(TransformerConstruction.Key(i,"turns")),
                    RatioToWinding1=c.Ratio(i),DcrOhms=c.Resistance(i).Typ,SelfHenries=value.Magnetic.Inductance(value.Primary.Typ,i,i),
                    FirstPinNumber=i*2+1,SecondPinNumber=i*2+2,
                    DotXmetres=((double)(i*2)/(c.WindingCount*2-1)-.5)*_template.Footprint.PinPitchM,
                    EndXmetres=((double)(i*2+1)/(c.WindingCount*2-1)-.5)*_template.Footprint.PinPitchM
                }).ToList();
                var grid=new DataGrid {ItemsSource=rows,AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false};
                var panel=new DockPanel {Margin=new System.Windows.Thickness(10)};
                var notice=Note("Every winding has two separate physical endpoints. The project never joins winding returns implicitly. Dot signs change shared magnetic orientation, not pin names. The separate fixture explicitly grounds returns and may attach an explicit rectifier. X coordinates are local package SI coordinates before placement rotation.");
                DockPanel.SetDock(notice,Dock.Top);
                panel.Children.Add(notice);
                panel.Children.Add(grid);
                new System.Windows.Window {
                    Owner=this,Title="Transformer winding / physical terminal contract",Width=1200,Height=420,Content=panel,
                    WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner
                }.ShowDialog();
            }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Terminal contract inspection refused: "+ex.Message; }
        }
    }
}
