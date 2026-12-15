using System;
using System.Linq;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.Core
{
    internal static class DeviceWorkbenchTests
    {
        public static void Run()
        {
            BoundaryRoundoff();
            foreach(var family in Enum.GetValues<DeviceFamily>())
            {
                foreach(var polarity in Enum.GetValues<DevicePolarity>())
                {
                    if(family==DeviceFamily.Igbt&&polarity==DevicePolarity.P) continue;
                    var model=EducationalDevices.Create(family,polarity);
                    var package=DevicePhysicalPackage.Educational(DeviceBodyStyle.PowerTab);
                    var experiment=new DeviceExperiment(model,package,DeviceFixtureSettings.Educational(family));
                    string json=DeviceExperimentJson.Write(experiment);
                    var copy=DeviceExperimentJson.Read(json);
                    SelfTestHost.Check(copy.Model.Parameters.Count==model.Parameters.Count,"complete device coefficient round trip: "+family+polarity);
                    SelfTestHost.Check(copy.Package.Pins.Select(p=>p.TerminalIndex).Distinct().Count()==3,"physical package preserves explicit pin permutation");
                    var coefficients=copy.Model.Parameters;
                    foreach(var coefficient in coefficients)
                        SelfTestHost.Check(coefficient.Typ==model.Value(coefficient.Name),"exact device coefficient preserved: "+coefficient.Name);
                    double sign=model.Sign;
                    var volts=new[] {sign*5,sign*(family==DeviceFamily.Bipolar?.65:5),0.0};
                    var state=family==DeviceFamily.Igbt?new[] {.1}:Array.Empty<double>();
                    var evaluation=DeviceLaws.Evaluate(model,volts,state,state,1e-6,true);
                    SelfTestHost.Check(Math.Abs(evaluation.Currents.Sum(c=>c.Value))<1e-12,"device conduction KCL: "+family+polarity);
                    SelfTestHost.Check(Math.Abs(evaluation.Charges.Sum(c=>c.Value))<1e-18,"device terminal charge conservation: "+family+polarity);
                    CheckDerivatives(model,volts,state,evaluation);
                    var run=experiment.Run();
                    SelfTestHost.Check(run.Samples.First().Seconds==0&&run.Samples.Last().Seconds==experiment.Fixture.Solve.DurationSeconds,"full accepted device history");
                    SelfTestHost.Check(run.Samples.All(s=>s.ResidualAmps<=experiment.Fixture.Solve.ResidualToleranceAmps),"accepted device residual budget");
                    SelfTestHost.Check(run.Samples.All(s=>Math.Abs(s.InstantaneousPowerResidualWatts)<1e-6),"device circuit terminal power balance");
                    var endpoint=run.Samples.Last().Devices.Single();
                    var inspection=new DeviceDifferentialInspection(model,endpoint);
                    SelfTestHost.Check(inspection.MaximumCurrentGaugeResidualSiemens<1e-8,"local differential gauge invariance");
                    Reject(()=>DeviceExperimentJson.Read(json.Replace("\"SchemaVersion\": 1","\"SchemaVersion\": 1, \"SchemaVersion\": 1")),"duplicate device JSON property refused");
                    Reject(()=>DeviceExperimentJson.Read(json.Replace("three-terminal-isothermal-charge-be-v1","unknown-law")),"unknown constitutive law refused");
                    Reject(()=>DeviceExperimentJson.Read(json.Replace("\"SchemaVersion\": 1","\"SchemaVersion\": 1, \"Unexpected\": 1")),"unknown document field refused");
                }
            }
            var igbt=EducationalDevices.Create(DeviceFamily.Igbt,DevicePolarity.N);
            var tail=DeviceLaws.Evaluate(igbt,new[] {5.0,0.0,0.0},new[] {.1},new[] {.2},1e-6,false);
            SelfTestHost.Check(tail.Currents[0].Value>0&&tail.Region.Contains("tail"),"IGBT retained carrier tail not a MOSFET alias");
            var reverse=DeviceLaws.Evaluate(igbt,new[] {-5.0,0.0,0.0},new[] {0.0},new[] {0.0},1e-6,true);
            SelfTestHost.Check(Math.Abs(reverse.Currents[0].Value)<1e-6,"IGBT without co-pack option has no fabricated intrinsic body diode");
            var mos=EducationalDevices.Create(DeviceFamily.Mosfet,DevicePolarity.N);
            var body=DeviceLaws.Evaluate(mos,new[] {-.6,0.0,0.0},Array.Empty<double>(),Array.Empty<double>(),1e-6,true);
            SelfTestHost.Check(body.Currents[0].Value<0,"MOSFET has explicit source-to-drain body diode");
            var circuit=DeviceFixtureSettings.Educational(DeviceFamily.Mosfet).Compile(mos);
            var options=DeviceFixtureSettings.Educational(DeviceFamily.Mosfet).Solve;
            var coarse=DeviceTransient.Run(circuit,options);
            var fine=DeviceTransient.Run(circuit,new DeviceSolveOptions(options.MaximumStepSeconds*.5,options.DurationSeconds));
            SelfTestHost.Check(new DeviceRefinementComparison(coarse,fine).Metrics.Count==3,"same retained circuit step refinement");
            var evidence=new Enf.OcsFFT.Core.Lab.Domain.Provenance(Enf.OcsFFT.Core.Lab.Domain.SourceKind.UserDefined,"Explicit high impedance convergence fixture");
            var highImpedance=new DeviceCircuit(new[] {
                new DeviceNode("zero",DeviceWaveform.Constant(0)),new DeviceNode("rail",DeviceWaveform.Constant(12)),new DeviceNode("high-z")
            },new[] {new DevicePassiveBranch("high-R","rail","high-z",1e12,0,evidence)},new[] {
                new DevicePlacement("idle-mos",mos,new[] {"zero","zero","zero"})
            });
            var highRun=DeviceTransient.Run(highImpedance,new DeviceSolveOptions(1e-6,1e-5));
            SelfTestHost.Check(Math.Abs(highRun.Samples[0].NodeVolts["high-z"]-12)<1e-6,"small absolute KCL cannot hide high-impedance voltage error");
            var insulatedGate=mos.With("gateLeakageS",0,evidence);
            var singular=new DeviceCircuit(new[] {
                new DeviceNode("zero",DeviceWaveform.Constant(0)),new DeviceNode("floating-gate")
            },Array.Empty<DevicePassiveBranch>(),new[] {new DevicePlacement("mos",insulatedGate,new[] {"zero","floating-gate","zero"})});
            Reject(()=>DeviceTransient.Run(singular,new DeviceSolveOptions(1e-6,1e-5)),"zero KCL cannot bypass DC singularity check");
            var token=new CancellationTokenSource();
            token.Cancel();
            bool cancelled=false;
            try { DeviceTransient.Run(circuit,options,token.Token); } catch(OperationCanceledException) { cancelled=true; }
            SelfTestHost.Check(cancelled,"device worker honors cancellation before acceptance");
            Reject(()=>EducationalDevices.Create(DeviceFamily.Igbt,DevicePolarity.P),"unsupported P-channel IGBT not invented");
        }
        private static void BoundaryRoundoff()
        {
            var model=EducationalDevices.Create(DeviceFamily.Bipolar,DevicePolarity.N);
            double knot=.0001;
            var drive=new DeviceWaveform(new[] {new DeviceWavePoint(0,0),new DeviceWavePoint(knot,1)});
            var circuit=new DeviceCircuit(new[] {new DeviceNode("g",DeviceWaveform.Constant(0)),new DeviceNode("v",drive),new DeviceNode("out")},
                new[] {new DevicePassiveBranch("load","out","g",1000,0,
                    new Enf.OcsFFT.Core.Lab.Domain.Provenance(Enf.OcsFFT.Core.Lab.Domain.SourceKind.UserDefined,"Synthetic boundary-roundoff fixture"))},
                new[] {new DevicePlacement("q",model,new[] {"out","v","g"})});
            double below=Math.BitDecrement(knot);
            SelfTestHost.Check(circuit.NextBoundary(0,below)==knot,"step end one ulp below drive knot lands on exact knot, not a subsequent roundoff sliver");
            SelfTestHost.Check(circuit.NextBoundary(0,knot-1e-9)==knot-1e-9,"distinct physical intervals are not merged by knot roundoff handling");
            SelfTestHost.Check(circuit.NextBoundary(knot,knot+1e-6)==knot+1e-6,"already accepted knot is not revisited");
        }
        private static void CheckDerivatives(DeviceDefinition model,double[] volts,double[] state,DeviceEvaluation evaluation)
        {
            const double delta=1e-6;
            for(int variable=0;variable<3;variable++)
            {
                var high=(double[])volts.Clone();
                var low=(double[])volts.Clone();
                high[variable]+=delta;
                low[variable]-=delta;
                var a=DeviceLaws.Evaluate(model,high,state,state,1e-6,true);
                var b=DeviceLaws.Evaluate(model,low,state,state,1e-6,true);
                for(int terminal=0;terminal<3;terminal++)
                {
                    double numeric=(a.Currents[terminal].Value-b.Currents[terminal].Value)/(2*delta);
                    double analytic=evaluation.Currents[terminal].Derivative(variable);
                    SelfTestHost.Check(Math.Abs(numeric-analytic)<1e-8+1e-5*Math.Abs(analytic),"analytic terminal current Jacobian");
                    double numericCharge=(a.Charges[terminal].Value-b.Charges[terminal].Value)/(2*delta);
                    double analyticCharge=evaluation.Charges[terminal].Derivative(variable);
                    SelfTestHost.Check(Math.Abs(numericCharge-analyticCharge)<1e-17+1e-5*Math.Abs(analyticCharge),"analytic terminal charge Jacobian");
                }
            }
        }
        private static void Reject(Action action,string message)
        {
            bool refused=false;
            try { action(); } catch(Exception ex) when(ex is ArgumentException||ex is System.Text.Json.JsonException||ex is InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,message);
        }
    }
}
