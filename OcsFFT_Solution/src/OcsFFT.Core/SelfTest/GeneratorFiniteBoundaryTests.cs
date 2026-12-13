using System;
using System.Collections.Generic;
using System.Threading;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class GeneratorFiniteBoundaryTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"finite autonomous source boundary fixture")); }
        private static BreadboardContactLocation Hole(int i)
        { return new BreadboardContactLocation(new NetId("bb.tl."+i.ToString("00")),0,BreadboardContactKind.TerminalStrip); }
        private static GeneratorSettings Settings(GeneratorMode mode=GeneratorMode.Burst,double phase=90)
        { return new GeneratorSettings(GeneratorWaveform.Sine,mode,GeneratorLoadDisplay.HighImpedance,
            73,2,0,phase,50,1,50,151,.00237,10,.5,1,2,true,false,new[]{-1.0,1.0}); }
        private static SignalGenerator Generator(GeneratorMode mode=GeneratorMode.Burst,bool second=false)
        {
            var generator=new SignalGenerator();
            generator.Channel(1).Configure(Settings(mode));
            generator.Channel(1).Attach(true,Hole(0)); generator.Channel(1).Attach(false,Hole(1));
            if(second)
            {
                generator.Channel(2).Configure(Settings(mode));
                generator.Channel(2).Attach(true,Hole(2)); generator.Channel(2).Attach(false,Hole(3));
            }
            return generator;
        }
        private static BenchTransientPlan Plan(SignalGenerator generator,double duration=.04,bool capacitor=false)
        {
            var graph=new CircuitGraph();
            var elements=new List<LabElement>();
            foreach(var channel in generator.Channels) if(channel.Connected)
            {
                var p=GeneratorNetwork.Terminal(channel.Number,true); var n=GeneratorNetwork.Terminal(channel.Number,false);
                graph.AddNet(p,false); graph.AddNet(n,channel.Number==1);
                elements.Add(new LabElement(new ComponentInstanceId("finite.load."+channel.Number),ElementKind.Resistor,p,n,P("R","ohm",1000)));
                if(capacitor&&channel.Number==1)
                    elements.Add(new LabElement(new ComponentInstanceId("finite.cap"),ElementKind.Capacitor,p,n,P("C","F",1e-6)));
            }
            GeneratorNetwork.AddElements(graph,elements,generator);
            double step=1e-4;
            foreach(var channel in generator.Channels) if(channel.Connected&&channel.Settings.Enabled)
                step=Math.Min(step,channel.Settings.MaximumStepSeconds());
            return BenchTransientPlan.Create(graph,elements,null,generator,null,null,step,duration,1000);
        }
        internal static void Run()
        {
            PureFiniteLaw(); AcceptedLeftAndLater(); EndpointWithoutLater(); CancelDoesNotAcknowledge();
            CoincidentAndSweep(); ChangedBeforeLater(); OffDoesNotEvaluateDrive(); CaptureAndArchive(); StorageContinuity(); NeighborhoodOriginalSamples();
        }
        private static void UntilBoundary(TransientSession session,double boundary)
        {
            session.Play();
            for(int i=0;i<500&&session.Time<boundary&&session.State==SimulationRunState.Running;i++) session.Advance(1);
        }
        private static void PureFiniteLaw()
        {
            var generator=Generator(); var timeline=new GeneratorTimeline(generator,2);
            var boundary=timeline.FiniteBoundaries[0];
            double age=2.0/73;
            SelfTestHost.Check(boundary.PhysicalSeconds==2+age&&boundary.SourceAgeSeconds==age
                &&Math.Abs(boundary.BoundaryOpenCircuitLeftVolts()-1)<1e-12&&boundary.BoundaryOpenCircuitRightVolts()==0,
                "finite source boundary: phase-shifted burst has distinct exact open-circuit left/right laws, with no epsilon-time substitute");
            var ramp=new GeneratorSettings(GeneratorWaveform.Ramp,GeneratorMode.Burst,GeneratorLoadDisplay.HighImpedance,
                73,2,0,0,50,1,50,151,.00237,10,.5,1,2,true,false,new[]{-1.0,1.0});
            SelfTestHost.Check(ramp.SourceVoltsAtBurstEndLeft()==1&&ramp.SourceVolts(2.0/73)==0,
                "finite source burst: ramp's coincident wrap uses the actual mathematical left limit, not a periodic right-continuous sample");
            double next=timeline.NextFiniteBoundaryAfter(2).Value;
            timeline.OpenCircuitVolts(1,2.001);
            SelfTestHost.Check(timeline.NextFiniteBoundaryAfter(2)==next&&!timeline.NextFiniteBoundaryAfter(next).HasValue
                &&timeline.OpenCircuitVoltsAtIntervalEnd(1,next)==boundary.BoundaryOpenCircuitLeftVolts(),
                "finite source boundary: random-access search/evaluation never consumes or advances source state");
        }
        private static void AcceptedLeftAndLater()
        {
            var plan=Plan(Generator()); var session=plan.StartSession(); double boundary=2.0/73;
            UntilBoundary(session,boundary); var left=session.Snapshot();
            SelfTestHost.Check(left.Ok&&session.Time==boundary&&left.GeneratorBoundaryReceipts.Length==1
                &&left.GeneratorBoundaryReceipts[0].State==GeneratorBoundaryReceiptState.ReachedAwaitingLaterSample
                &&!left.GeneratorBoundaryReceipts[0].FirstLaterAcceptedSampleSeconds.HasValue,
                "finite source acceptance: non-grid burst end is an actual accepted left sample, not an early right-law receipt",left.FailureDetail);
            var load=new ComponentInstanceId("finite.load.1");
            SelfTestHost.Check(Math.Abs(left.ValueAt(load,boundary)-1000.0/1050)<1e-10,
                "finite source acceptance: boundary circuit solve uses loaded left waveform, not the post-burst offset");
            session.Advance(1); var right=session.Snapshot();
            SelfTestHost.Check(right.GeneratorBoundaryReceipts[0].State==GeneratorBoundaryReceiptState.LaterSampleAccepted
                &&right.GeneratorBoundaryReceipts[0].FirstLaterAcceptedSampleSeconds==session.Time
                &&Math.Abs(right.ValueAt(load,session.Time))<1e-12&&right.LastStepWork.StartsAtAcceptedLawBoundary
                &&session.MaximumStepSeconds==1e-4&&left.GeneratorBoundaryReceipts[0].State==GeneratorBoundaryReceiptState.ReachedAwaitingLaterSample,
                "finite source acceptance: first later right-law sample is separate and immutable prior snapshots remain pending");
        }
        private static void EndpointWithoutLater()
        {
            var plan=Plan(Generator(),2.0/73); var session=plan.StartSession(); UntilBoundary(session,2.0/73);
            var run=session.Snapshot();
            SelfTestHost.Check(session.State==SimulationRunState.Completed&&run.GeneratorBoundaryReceipts.Length==1
                &&run.GeneratorBoundaryReceipts[0].State==GeneratorBoundaryReceiptState.ReachedAwaitingLaterSample,
                "finite source endpoint: completing a bounded record at a burst end does not invent a right-side sample");
        }
        private static void CancelDoesNotAcknowledge()
        {
            var session=Plan(Generator()).StartSession(); session.Play();
            double next=session.NextAttemptTimeSeconds;
            using(var cancel=new CancellationTokenSource())
            {
                cancel.Cancel(); session.Advance(20,cancel.Token);
            }
            var run=session.Snapshot();
            SelfTestHost.Check(session.Time==0&&session.AcceptedSteps==0&&run.GeneratorBoundaryReceipts.Length==0
                &&session.NextAttemptTimeSeconds==next,
                "finite source cancellation: canceled work cannot consume boundary clocks or fabricate accepted receipts");
        }
        private static void CoincidentAndSweep()
        {
            var plan=Plan(Generator(second:true)); var clock=plan.FiniteSourceClock;
            SelfTestHost.Check(clock.IncludedSourceBoundaryCount==2&&clock.InteriorBoundaryTimeCount==1
                &&clock.Segments[0].BoundaryChannelsAtEnd.Count==2,
                "finite source clock: coincident channels share one physical accepted boundary, not two numerical steps");
            var session=plan.StartSession(); UntilBoundary(session,2.0/73);
            SelfTestHost.Check(session.Snapshot().GeneratorBoundaryReceipts.Length==2,
                "finite source clock: simultaneous source channels each retain their own accepted receipt");
            var sweep=Plan(Generator(GeneratorMode.LogSweep)); var run=sweep.StartSession();
            UntilBoundary(run,.00237);
            SelfTestHost.Check(run.Time==.00237&&run.Snapshot().GeneratorBoundaryReceipts[0].Kind==GeneratorFiniteBoundaryKind.SweepHoldStart
                &&run.Snapshot().GeneratorBoundaryReceipts[0].OpenCircuitLeftVolts==run.Snapshot().GeneratorBoundaryReceipts[0].OpenCircuitRightVolts,
                "finite source sweep: derivative-law boundary is accepted exactly without claiming a voltage jump");
        }
        private static void ChangedBeforeLater()
        {
            var generator=Generator(); var session=Plan(generator).StartSession(); UntilBoundary(session,2.0/73);
            session.Pause(); var changed=generator.Clone(); changed.Channel(1).Configure(Settings(GeneratorMode.Continuous));
            session.QueueGeneratorEdit(changed); session.Play(); session.Advance(1); var run=session.Snapshot();
            SelfTestHost.Check(run.GeneratorTimelineRevision==1&&run.GeneratorBoundaryReceipts[0].State==GeneratorBoundaryReceiptState.SourceChangedBeforeLaterSample
                &&!run.GeneratorBoundaryReceipts[0].FirstLaterAcceptedSampleSeconds.HasValue,
                "finite source edit: replacing the law before a later sample does not falsely acknowledge the old right law");
        }
        private static void OffDoesNotEvaluateDrive()
        {
            var generator=Generator(); var p=GeneratorNetwork.Terminal(1,true); var n=GeneratorNetwork.Terminal(1,false);
            var graph=new CircuitGraph(); graph.AddNet(n,true); graph.AddNet(p,false);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("off.load"),ElementKind.Resistor,p,n,P("R","ohm",1000))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            int evaluations=0;
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>>{{GeneratorNetwork.SourceOwner(1),t=>{ evaluations++; if(t>0) throw new ArgumentException("disabled law evaluated"); return 1; }}};
            var session=new TransientSession(elements,graph,drives,1e-4,.01,generator:generator);
            session.QueueAllGeneratorOutputsOff(); session.Play(); session.Advance(1); var run=session.Snapshot();
            SelfTestHost.Check(run.Ok&&run.GeneratorOutputsOff&&evaluations==1&&session.Time==1e-4,
                "generator OFF: accepted leakage replacement does not evaluate a disabled waveform/phase/noise delegate",run.FailureDetail);
        }
        private static void CaptureAndArchive()
        {
            var session=Plan(Generator()).StartSession(); UntilBoundary(session,2.0/73); session.Advance(2);
            var run=session.Snapshot(); var receipt=run.GeneratorBoundaryReceipts[0];
            var time=new[]{-.001,0.0,.001};
            var frame=new ScopeFrame("finite source raw fixture",time,new[]{new ScopeTrace(1,time,new[]{1.0,1.0,0.0})},
                triggerAbsoluteSeconds:receipt.BoundarySeconds,generatorBoundaries:run.GeneratorBoundaryReceipts);
            var entry=new ScopeCapturedGeneratorBoundaries(frame).RequireRawStepReference(receipt.Id);
            SelfTestHost.Check(entry.BoundaryRelativeSeconds==0&&entry.CanReferenceRawStep
                &&ScopeSignalAnalysisExport.Create(frame).ContainsKey("accepted-generator-boundaries.csv"),
                "finite source scope: captured receipt is positioned on the raw physical anchor and exported separately from ordinary schedules");
            var files=GeneratorBoundaryArchive.Create(run,.1);
            using(var json=JsonDocument.Parse(files["generator-boundary-evidence.json"]))
                SelfTestHost.Check(!json.RootElement.GetProperty("containsFullEditReplay").GetBoolean()
                    &&files["accepted-generator-boundaries.csv"].Contains("BurstEnd"),
                    "finite source archive: accepted evidence and hypothetical latest-law look-ahead remain explicitly different products");
        }
        private static void NeighborhoodOriginalSamples()
        {
            var session=Plan(Generator()).StartSession(); UntilBoundary(session,2.0/73); session.Advance(2);
            var receipt=session.Snapshot().GeneratorBoundaryReceipts[0];
            var time=new[]{-.002,-.001,0.0,.001,.002};
            var frame=new ScopeFrame("raw neighborhood fixture",time,new[]{new ScopeTrace(1,time,new[]{1.0,1.0,1.0,.5,0.0})},
                triggerAbsoluteSeconds:receipt.BoundarySeconds,generatorBoundaries:new[]{receipt});
            var request=new ScopeBoundaryNeighborhoodRequest(receipt.Id,ScopeBoundaryReferenceKind.FiniteGenerator,1,.0015,.0015);
            var report=ScopeBoundaryNeighborhood.FromFrame(frame,request);
            var coverage=new ScopeBoundarySamplingCoverage(report);
            var context=new ScopeBoundaryNeighborhoodContext(report);
            SelfTestHost.Check(report.WindowSampleCount==3&&report.LeftInclusiveWindowSampleCount==2
                &&report.StrictlyLaterWindowSampleCount==1&&report.ExactBoundarySample.ReceiverVolts==1
                &&report.LeftInclusiveStatistics.MeanVolts==1&&report.StrictlyLaterStatistics==null
                &&coverage.ExcludedCentralGapSeconds==.001&&context.SelectedReceiptFound
                &&!context.CompetingStoredReceiptsPresent,
                "raw boundary neighborhood: original sample inclusion, side moments and excluded central gap never insert requested endpoints");
            var files=ScopeBoundaryNeighborhoodExport.Create(report);
            using(var json=JsonDocument.Parse(files["boundary-neighborhood.json"]))
                SelfTestHost.Check(!json.RootElement.GetProperty("includesInterpolatedEndpoints").GetBoolean()
                    &&files["selected-original-receiver-samples.csv"].Contains("exact_boundary"),
                    "raw boundary neighborhood: archive explicitly exports original receiver samples, not a reconstructed transition");
            var tiny=ScopeBoundaryNeighborhood.FromFrame(frame,new ScopeBoundaryNeighborhoodRequest(receipt.Id,
                ScopeBoundaryReferenceKind.FiniteGenerator,1,1e-8,1e-8));
            SelfTestHost.Check(tiny.WindowSampleCount==1&&tiny.LeftInclusiveStatistics==null
                &&tiny.NearestStrictAfterInRecord!=null&&!tiny.NearestStrictAfterInRecord.InsideRequestedWindow,
                "raw boundary neighborhood: nearest full-record witness outside a tiny window is labelled, not smuggled into side statistics");
        }

        private static void StorageContinuity()
        {
            var session=Plan(Generator(),capacitor:true).StartSession(); UntilBoundary(session,2.0/73);
            var cap=new ComponentInstanceId("finite.cap"); var left=session.Snapshot(); double before=left.ValueAt(cap,session.Time);
            session.Advance(1); var right=session.Snapshot(); double after=right.ValueAt(cap,session.Time);
            SelfTestHost.Check(before>.5&&after>0&&after<before&&right.EnergyStored>0,
                "finite burst with storage: the first later solve discharges accepted capacitor state instead of reinitializing it to post-burst DC");
        }
    }
}
