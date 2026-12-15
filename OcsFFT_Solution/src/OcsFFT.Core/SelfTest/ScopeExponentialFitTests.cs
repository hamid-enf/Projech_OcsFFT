using System;
using System.Text.Json;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ScopeExponentialFitTests
    {
        internal static void Run()
        {
            AnalyticIrregularDecay(); RisingTowardExplicitTarget(); TargetAndFloorRefusals();
            SparseAndFlat(); WindowUsesOriginalSamples(); ScaledGeometry();
            ResidualAndSensitivityEvidence(); PassiveReferences(); CaptureAndArchive(); InvalidRequests(); AcceptedRcRlTrajectories(); CapturedReceiverWitnesses(); ShallowRepresentableLogRatios();
        }

        private static double[] Time(int count,double duration,bool irregular=false)
        {
            var time=new double[count];
            for(int i=0;i<count;i++)
            {
                double fraction=(double)i/(count-1);
                time[i]=duration*(irregular?fraction*fraction:fraction);
            }
            return time;
        }
        private static double[] Decay(double[] time,double target,double amplitude,double tau)
        {
            var volts=new double[time.Length];
            for(int i=0;i<time.Length;i++) volts[i]=target+amplitude*Math.Exp(-(time[i]-time[0])/tau);
            return volts;
        }
        private static ScopeExponentialRequest Request(double start=0,double end=.004,double target=0,double floor=1e-9)
        { return new ScopeExponentialRequest(1,start,end,target,floor); }
        private static bool Near(double actual,double expected,double relative=1e-10)
        { return double.IsFinite(actual)&&Math.Abs(actual-expected)<=Math.Abs(expected)*relative+1e-14; }

        private static void AnalyticIrregularDecay()
        {
            foreach(bool irregular in new[]{false,true})
            {
                var time=Time(101,.004,irregular); var voltage=Decay(time,0,2,.001);
                var fit=new ScopeExponentialFit(time,voltage,Request());
                double sum=0; foreach(var sample in fit.Samples()) sum+=sample.NormalizedTimeSupportWeight;
                SelfTestHost.Check(fit.Available&&Near(fit.TimeConstantSeconds.Value,.001)
                    &&Near(fit.LogChangeOverActualSpan.Value,-4)&&fit.WeightedLogResidualRms<1e-12
                    &&Near(sum,1)&&fit.DecreasingAbsoluteErrorIntervalCount==100,
                    "conditional receiver decay: analytic one-pole samples recover explicit-target tau on uniform and irregular time axes without density-biased mean weighting");
            }
        }
        private static void RisingTowardExplicitTarget()
        {
            var time=Time(101,.004,true); var voltage=Decay(time,3,-2,.001);
            var fit=new ScopeExponentialFit(time,voltage,Request(target:3));
            SelfTestHost.Check(fit.Available&&fit.NegativeErrorSampleCount==101&&fit.PositiveErrorSampleCount==0
                &&Near(fit.TimeConstantSeconds.Value,.001)&&fit.FittedReceiverAtActualEndVolts<3,
                "conditional receiver decay: rising receiver approaching an explicit final level uses negative signed error, not an assumed falling waveform");
        }
        private static void TargetAndFloorRefusals()
        {
            var time=new[]{0.0,.001,.002,.003};
            var crossing=new ScopeExponentialFit(time,new[]{1.0,.5,-.1,-.2},Request(end:.003));
            var floor=new ScopeExponentialFit(time,new[]{1.0,.5,.1,.01},Request(end:.003,floor:.01));
            var touch=new ScopeExponentialFit(time,new[]{1.0,.5,.1,0.0},Request(end:.003));
            SelfTestHost.Check(crossing.Status==ScopeExponentialFitStatus.TargetCrossed&&!crossing.TimeConstantSeconds.HasValue
                &&floor.Status==ScopeExponentialFitStatus.ErrorAtOrBelowDeclaredFloor&&floor.SampleCount==4
                &&touch.Status==ScopeExponentialFitStatus.ErrorAtOrBelowDeclaredFloor&&touch.ZeroErrorSampleCount==1,
                "conditional receiver decay: target crossings, touches and declared-floor samples refuse the primary fit without silently pruning the tail");
            var overflow=new ScopeExponentialFit(time,new[]{double.MaxValue,double.MaxValue/2,double.MaxValue/3,double.MaxValue/4},
                Request(end:.003,target:-double.MaxValue,floor:1));
            SelfTestHost.Check(overflow.Status==ScopeExponentialFitStatus.UnrepresentableError,
                "conditional receiver decay: receiver-minus-target overflow is refused, not normalized into a fabricated finite error");
        }
        private static void SparseAndFlat()
        {
            var time=new[]{0.0,.001,.002,.003};
            var sparse=new ScopeExponentialFit(time,new[]{1.0,.9,.8,.7},Request(start:.0005,end:.0025));
            var empty=new ScopeExponentialFit(time,new[]{1.0,.9,.8,.7},Request(start:.004,end:.005));
            var flat=new ScopeExponentialFit(time,new[]{1.0,1.0,1.0,1.0},Request(end:.003));
            var growth=new ScopeExponentialFit(time,new[]{1.0,2.0,3.0,4.0},Request(end:.003));
            SelfTestHost.Check(sparse.Status==ScopeExponentialFitStatus.TooFewOriginalSamples&&sparse.SampleCount==2
                &&sparse.PositiveErrorSampleCount==2&&empty.SampleCount==0
                &&flat.Status==ScopeExponentialFitStatus.NonDecayingLogSlope&&!flat.TimeConstantSeconds.HasValue
                &&growth.Status==ScopeExponentialFitStatus.NonDecayingLogSlope,
                "conditional receiver decay: sparse/empty windows and nondecaying log slope cannot produce a positive fitted decay constant");
        }
        private static void WindowUsesOriginalSamples()
        {
            var time=Time(9,.004); var voltage=Decay(time,0,2,.001);
            var frame=new ScopeFrame("synthetic original-sample fit fixture",time,new[]{new ScopeTrace(1,time,voltage)},triggerAbsoluteSeconds:1);
            var capture=new ScopeExponentialCapture(frame,Request(.0002,.0038));
            var coverage=capture.WindowCoverage;
            SelfTestHost.Check(capture.Fit.SampleCount==7&&capture.Fit.ActualStartSeconds==.0005
                &&capture.Fit.ActualEndSeconds==.0035&&coverage.OriginalSamplesBeforeRequest==1&&coverage.OriginalSamplesAfterRequest==1
                &&!coverage.HasOriginalSampleAtRequestedStart&&!coverage.HasOriginalSampleAtRequestedEnd
                &&Near(coverage.ActualSelectedSampleSpanSeconds,.003),
                "conditional receiver decay: explicit request selects only original timestamps, with sample-edge gaps and exclusions disclosed");
        }
        private static void ScaledGeometry()
        {
            var time=new[]{1e9,1e9+.001,1e9+.002,1e9+.003,1e9+.004};
            var voltage=Decay(time,0,1e200,.001);
            var fit=new ScopeExponentialFit(time,voltage,Request(time[0],time[4],floor:1e180));
            SelfTestHost.Check(fit.Available&&Near(fit.TimeConstantSeconds.Value,.001,1e-8)
                &&double.IsFinite(fit.LogAbsoluteErrorAtActualStart.Value),
                "conditional receiver decay: centered normalized physical-time geometry and logarithmic amplitude avoid large-time/amplitude regression overflow");
        }
        private static void ResidualAndSensitivityEvidence()
        {
            var time=Time(101,.004,true); var voltage=Decay(time,0,2,.001);
            for(int i=0;i<voltage.Length;i++) voltage[i]*=Math.Exp(.02*Math.Sin(i*.2));
            var frame=new ScopeFrame("synthetic perturbed decay fixture",time,new[]{new ScopeTrace(1,time,voltage)},triggerAbsoluteSeconds:0);
            var capture=new ScopeExponentialCapture(frame,Request(),.01);
            int blocks=0; foreach(var block in capture.ResidualStructure.Blocks) blocks+=block.OriginalSampleCount;
            SelfTestHost.Check(capture.Fit.Available&&capture.Fit.WeightedLogResidualRms>0
                &&capture.Sensitivity.Rows.Count==6&&capture.Sensitivity.AvailableProbeCount>0
                &&capture.ResidualStructure.Available&&blocks==101
                &&capture.Intervals.Rows.Count==100,
                "conditional receiver decay: structured residuals, time-half/endpoint/target probes and adjacent original intervals remain explicit descriptive evidence");
        }
        private static void PassiveReferences()
        {
            var time=Time(101,.004); var fit=new ScopeExponentialFit(time,Decay(time,0,1,.001),Request());
            var rc=new ScopePassiveRelaxationReference(fit,new ScopePassiveRelaxationRequest(
                ScopePassiveRelaxationKind.CapacitorWithResistiveTheveninDrive,2000,2000,1e-6));
            var rl=new ScopePassiveRelaxationReference(fit,new ScopePassiveRelaxationRequest(
                ScopePassiveRelaxationKind.SeriesInductorLoop,500,500,1));
            SelfTestHost.Check(Near(rc.EffectiveResistanceOhms.Value,1000)&&Near(rc.TheoreticalTimeConstantSeconds.Value,.001)
                &&Near(rl.TheoreticalTimeConstantSeconds.Value,.001)&&Near(rc.FittedToTheoreticalTimeConstantRatio.Value,1),
                "declared passive reference: explicit RC shunt and RL series resistance topologies have independently calculated ideal relaxation constants");
            var overflow=new ScopePassiveRelaxationReference(fit,new ScopePassiveRelaxationRequest(
                ScopePassiveRelaxationKind.SeriesInductorLoop,double.MaxValue,double.MaxValue,1));
            SelfTestHost.Check(!overflow.TheoreticalTimeConstantAvailable&&!overflow.FittedToTheoreticalTimeConstantRatio.HasValue,
                "declared passive reference: unrepresentable series resistance does not become a zero relaxation time or false agreement");
        }
        private static void CaptureAndArchive()
        {
            var time=Time(31,.004); var voltage=Decay(time,0,2,.001);
            var frame=new ScopeFrame("synthetic pinned receiver",time,new[]{new ScopeTrace(1,time,voltage)},triggerAbsoluteSeconds:2);
            var capture=new ScopeExponentialCapture(frame,Request());
            time[0]=-100; voltage[0]=100;
            var files=ScopeExponentialExport.Create(capture);
            using(var json=JsonDocument.Parse(files["conditional-decay.json"]))
                SelfTestHost.Check(!json.RootElement.GetProperty("fittedTargetEstimated").GetBoolean()
                    &&!json.RootElement.GetProperty("hasCircuitIdentification").GetBoolean()
                    &&capture.Fit.ActualStartSeconds==0&&Near(capture.Fit.TimeConstantSeconds.Value,.001)
                    &&files.ContainsKey("original-receiver-fit-residuals.csv")&&files.ContainsKey("adjacent-original-error-intervals.csv"),
                    "conditional receiver archive: pinned raw capture and explicit target remain immutable and original residual/interval evidence is exported without identification claims");
            CheckArchiveValues(capture,files,false);
            var referenceCapture=new ScopeExponentialCapture(frame,Request(),passiveReference:new ScopePassiveRelaxationRequest(
                ScopePassiveRelaxationKind.CapacitorWithResistiveTheveninDrive,1000,null,1e-6));
            CheckArchiveValues(referenceCapture,ScopeExponentialExport.Create(referenceCapture),true);
            var unavailableFrame=new ScopeFrame("constant raw receiver",new[]{0.0,.001,.002},
                new[]{new ScopeTrace(1,new[]{0.0,.001,.002},new[]{0.0,0.0,0.0})},triggerAbsoluteSeconds:2);
            var unavailable=new ScopeExponentialCapture(unavailableFrame,Request());
            var unavailableFiles=ScopeExponentialExport.Create(unavailable);
            CheckArchiveValues(unavailable,unavailableFiles,false);
            SelfTestHost.Check(!unavailable.Fit.Available,"conditional receiver archive: refused fit is exported without inventing a time constant");
            bool refused=false;
            try { new ScopeExponentialCapture(new ScopeFrame("static",new[]{0.0,.001},new[]{new ScopeTrace(1,new[]{0.0,.001},new[]{1.0,1.0})},isStatic:true),Request()); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"conditional receiver decay: static operating-point replicas cannot masquerade as a raw decay record");
        }
        private static void CheckArchiveValues(ScopeExponentialCapture capture,IReadOnlyDictionary<string,string> files,bool hasReference)
        {
            using(var json=JsonDocument.Parse(files["conditional-decay.json"]))
            {
                var root=json.RootElement;
                var fit=root.GetProperty("fit");
                SelfTestHost.Check(fit.GetProperty("SampleCount").GetInt32()==capture.Fit.SampleCount
                    &&fit.GetProperty("Available").GetBoolean()==capture.Fit.Available
                    &&fit.GetProperty("Request").GetProperty("TargetVolts").GetDouble()==capture.Fit.Request.TargetVolts
                    &&fit.GetProperty("Reason").GetString()==capture.Fit.Reason
                    &&fit.GetProperty("Interpretation").GetString()==capture.Fit.Interpretation,
                    "conditional receiver archive: explicit fit projection preserves observations, request and limitations");
                var tau=fit.GetProperty("TimeConstantSeconds");
                SelfTestHost.Check(capture.Fit.TimeConstantSeconds.HasValue
                    ?tau.ValueKind==JsonValueKind.Number&&tau.GetDouble()==capture.Fit.TimeConstantSeconds.Value
                    :tau.ValueKind==JsonValueKind.Null,
                    "conditional receiver archive: available and refused time constants retain numeric/null distinction");
                var residual=root.GetProperty("ResidualStructure");
                SelfTestHost.Check(residual.GetProperty("Available").GetBoolean()==capture.ResidualStructure.Available
                    &&residual.GetProperty("Blocks").GetArrayLength()==capture.ResidualStructure.Blocks.Count,
                    "conditional receiver archive: residual projection retains availability and original display blocks");
                var reference=root.GetProperty("PassiveReference");
                SelfTestHost.Check(hasReference
                    ?reference.ValueKind==JsonValueKind.Object
                        &&reference.GetProperty("TheoreticalTimeConstantSeconds").GetDouble()==capture.PassiveReference.TheoreticalTimeConstantSeconds.Value
                    :reference.ValueKind==JsonValueKind.Null,
                    "conditional receiver archive: optional independent passive reference retains value/null contract");
            }
        }
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"conditional decay accepted-solver fixture; not calibration")); }

        private static void AcceptedRcRlTrajectories()
        {
            foreach(bool capacitor in new[]{true,false})
            {
                var ground=new NetId("decay.g"); var a=new NetId("decay.a"); var b=new NetId("decay.b");
                var source=new ComponentInstanceId("decay.source"); var resistor=new ComponentInstanceId("decay.r");
                var storage=new ComponentInstanceId("decay.storage");
                var graph=new CircuitGraph(); graph.AddNet(ground,true); graph.AddNet(a,false); graph.AddNet(b,false);
                var elements=new List<LabElement>
                {
                    new LabElement(source,ElementKind.VoltageSource,a,ground,null,P("V","V",1)),
                    new LabElement(resistor,ElementKind.Resistor,a,b,P("R","ohm",1000)),
                    new LabElement(storage,capacitor?ElementKind.Capacitor:ElementKind.Inductor,b,ground,
                        P(capacitor?"C":"L",capacitor?"F":"H",capacitor?1e-6:1))
                };
                double step=1e-5,tau=.001;
                var session=new TransientSession(elements,graph,null,step,.004,capacity:1000);
                session.ScheduleChange(new TransientScheduledChange("decay.off",0,
                    new LabElement(source,ElementKind.VoltageSource,a,ground,null,P("V","V",0))));
                session.Play();
                for(int batch=0;batch<20&&session.State==SimulationRunState.Running;batch++) session.Advance(64);
                var run=session.Snapshot();
                var values=run.Voltage(capacitor?storage:resistor);
                var request=Request(step,.004);
                var fit=new ScopeExponentialFit(run.Time,values,request);
                double discreteTau=step/Math.Log(1+step/tau);
                SelfTestHost.Check(run.Ok&&session.State==SimulationRunState.Completed&&fit.Available
                    &&Near(fit.TimeConstantSeconds.Value,discreteTau,1e-7)
                    &&fit.TimeConstantSeconds.Value>tau&&run.ScheduledEventReceipts.Length==1,
                    "accepted RC/RL decay: explicit-target receiver fit distinguishes the backward-Euler discrete decay constant from the ideal continuous pole",run.FailureDetail);
            }
        }

        private static void ShallowRepresentableLogRatios()
        {
            var time=new[]{0.0,1.0,2.0,3.0,4.0};
            var voltage=new double[5]; voltage[0]=1e200;
            for(int i=1;i<voltage.Length;i++) voltage[i]=Math.BitDecrement(voltage[i-1]);
            double change=ScopeDecayLogMath.LogRatio(voltage[0],voltage[1]);
            double expected=(voltage[1]-voltage[0])/voltage[0];
            var fit=new ScopeExponentialFit(time,voltage,Request(0,4,floor:1e180));
            SelfTestHost.Check(Math.Log(voltage[0])==Math.Log(voltage[1])&&change<0
                &&Math.Abs(change/expected-1)<1e-12&&fit.Available
                &&Math.Abs(fit.TimeConstantSeconds.Value*(-expected)-1)<1e-12
                &&fit.WeightedLogResidualRms<1e-28,
                "conditional receiver decay: representable shallow error changes survive a large common log baseline instead of vanishing in subtraction of rounded absolute logarithms");
        }

        private static void CapturedReceiverWitnesses()
        {
            var time=new[]{0.0,.001,.002,.003,.004};
            var voltage=new[]{1.0,1.0,.7,.4,.1};
            var settings=new ScopeChannelSettings(true,ScopeCoupling.AC,1,1,0,adcBits:8,adcFullScaleVolts:1,receiverBandwidthHz:1000);
            var frame=new ScopeFrame("declared receiver witness fixture",time,new[]{new ScopeTrace(1,time,voltage)},
                settings:new Dictionary<int,ScopeChannelSettings>{{1,settings}},triggerAbsoluteSeconds:0);
            var capture=new ScopeExponentialCapture(frame,Request());
            var evidence=capture.ReceiverEvidence;
            SelfTestHost.Check(evidence.CapturedSettingsAvailable&&evidence.CapturedCoupling==ScopeCoupling.AC
                &&evidence.AdcQuantizationEnabled&&evidence.AtOrAboveDeclaredPositiveRailSampleCount==2
                &&evidence.AtOrBelowDeclaredNegativeRailSampleCount==0&&evidence.ExactlyRepeatedAdjacentReceiverPairs==1
                &&evidence.LongestExactlyRepeatedReceiverSampleRun==2&&Near(evidence.DeclaredAdcCodeSpacingVolts.Value,2.0/255)
                &&Near(evidence.DeclaredReceiverPoleSeconds.Value,1/(2*Math.PI*1000)),
                "conditional receiver evidence: declared AC/ADC/bandwidth assumptions, repeated raw values and rail witnesses remain visible without claiming analog clipping or undoing filtering");
        }

        private static void InvalidRequests()
        {
            int refused=0;
            try { Request(floor:0); } catch(ArgumentException) { refused++; }
            try { Request(.1,.01); } catch(ArgumentException) { refused++; }
            try { Request(target:double.NaN); } catch(ArgumentException) { refused++; }
            try { new ScopeExponentialRequest(5,0,1,0,1e-9); } catch(ArgumentException) { refused++; }
            SelfTestHost.Check(refused==4,"conditional receiver decay: invalid channel, window, final target and nonpositive floor are rejected before fitting");
        }
    }
}
