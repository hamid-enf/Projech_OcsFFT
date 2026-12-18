using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    /// <summary>The Circuit Laboratory scope's standard instrument
    /// timebase: an independent sample-rate axis and an independent
    /// time/div window (rewrite acceptance — the scope must behave like a
    /// real front panel, not like a viewer for the solver's adaptive
    /// steps). Pins: the settings contract, the uniform acquisition grid
    /// produced by BenchScopeAcquisition.FromTransient, the legacy
    /// solver-stream path staying byte-identical, and the two release
    /// fixes riding the same round — the physical datum fallback and the
    /// retained-part skip in the legacy builder.</summary>
    internal static class ScopeIndependentTimebaseTests
    {
        internal static void Run()
        {
            SampleRateSettingsContract();
            UniformGridHonoursTimeDivAndRate();
            RampReconstructionIsExactOnTheGrid();
            LegacySolverStreamPathIsUnchanged();
            RecordPointBoundIsEnforced();
            PhysicalCompileAcceptsAWiredInstrumentReturn();
            PhysicalCompileStillRefusesAFloatingSupply();
            LegacyBuilderSkipsRetainedPhysicalParts();
        }
        private static BenchOscilloscope Scope(double sampleRateHz)
        {
            var scope=new BenchOscilloscope();
            scope.Configure(new ScopeAcquisitionSettings(.0005,.00001,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Auto,.2,false,sampleRateHz));
            scope.Channel(1).Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            scope.Channel(1).Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            return scope;
        }
        private static TransientResult Constant(double step,int count,double volts,double origin=0)
        {
            var run=new TransientResult { Ok=true,Time=new double[count],StepSeconds=step };
            var values=new double[count];
            for(int i=0;i<count;i++) { run.Time[i]=origin+i*step; values[i]=volts; }
            run.VoltageByComponent.Add(BenchScopeNetwork.ReadOwner(1),values);
            return run;
        }
        private static TransientResult Ramp(double step,int count,double voltsPerSecond,double origin=0)
        {
            var run=new TransientResult { Ok=true,Time=new double[count],StepSeconds=step };
            var values=new double[count];
            for(int i=0;i<count;i++) { run.Time[i]=origin+i*step; values[i]=run.Time[i]*voltsPerSecond; }
            run.VoltageByComponent.Add(BenchScopeNetwork.ReadOwner(1),values);
            return run;
        }
        private static void SampleRateSettingsContract()
        {
            var settings=new ScopeAcquisitionSettings(.0005,.00001,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false,2000);
            SelfTestHost.Check(settings.SampleRateHz==2000,"timebase: sample rate is stored on the acquisition settings");
            var changed=settings.WithSampleRate(500000);
            SelfTestHost.Check(changed.SampleRateHz==500000&&changed.SecondsPerDivision==settings.SecondsPerDivision
                &&changed.StepSeconds==settings.StepSeconds&&changed.TriggerChannel==settings.TriggerChannel
                &&changed.TriggerLevelVolts==settings.TriggerLevelVolts&&changed.Slope==settings.Slope
                &&changed.Mode==settings.Mode&&changed.PretriggerFraction==settings.PretriggerFraction
                &&changed.BondCommonToGround==settings.BondCommonToGround,
                "timebase: WithSampleRate replaces only the horizontal rate");
            SelfTestHost.Check(new ScopeAcquisitionSettings(.0005,.00001,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false).SampleRateHz==0,
                "timebase: documents saved before the control read back 0 = solver stream");
            foreach(double bad in new[]{-1.0,0.5,1e9+1,double.NaN,double.PositiveInfinity})
            {
                double captured=bad;
                bool refused=false;
                try { new ScopeAcquisitionSettings(.0005,.00001,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false,captured); }
                catch(ArgumentException) { refused=true; }
                SelfTestHost.Check(refused,"timebase: out-of-range sample rate "+bad+" is refused");
            }
            bool recordRefused=false;
            try { new ScopeAcquisitionSettings(1.0,.1,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false,100001); }
            catch(ArgumentException) { recordRefused=true; }
            SelfTestHost.Check(recordRefused,"timebase: time/div × rate beyond the 1,000,000-point record is refused at construction");
            bool exactBoundAccepted=true;
            try { new ScopeAcquisitionSettings(1.0,.1,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false,100000); }
            catch(ArgumentException) { exactBoundAccepted=false; }
            SelfTestHost.Check(exactBoundAccepted,"timebase: exactly 1,000,000 points remains a legal record");
        }
        private static void UniformGridHonoursTimeDivAndRate()
        {
            // s/div 500 µs → window 5 ms; 2 kS/s → 11 grid points at 500 µs
            // spacing, pretrigger 20 % → grid runs −1 ms .. +4 ms around the
            // anchor, exactly the ten-division display window.
            var scope=Scope(2000);
            var run=Constant(.0001,100,5);
            var frame=BenchScopeAcquisition.FromTransient(scope,run,true);
            SelfTestHost.Check(frame.Ok&&frame.Acquisition!=null&&frame.Acquisition.SampleRateHz==2000,
                "timebase: independent rate reaches the captured frame",frame.Status);
            if(!frame.Ok) return;
            SelfTestHost.Check(frame.Time.Length==11,
                "timebase: window × rate produces the requested point count","points="+frame.Time.Length);
            double spacing=frame.Time[1]-frame.Time[0];
            bool uniform=true;
            for(int i=2;i<frame.Time.Length;i++) uniform&=Math.Abs((frame.Time[i]-frame.Time[i-1])-spacing)<1e-15;
            SelfTestHost.Check(uniform&&Math.Abs(spacing-0.0005)<1e-15,
                "timebase: the acquisition grid is uniform at 1/rate","spacing="+spacing);
            SelfTestHost.Check(Math.Abs(frame.Time[0]-(-0.001))<1e-12
                &&Math.Abs(frame.Time[frame.Time.Length-1]-0.004)<1e-12,
                "timebase: the grid spans exactly 10 × time/div around the trigger",
                "span="+frame.Time[0]+".."+frame.Time[frame.Time.Length-1]);
            SelfTestHost.Check(frame.Status.Contains("ACQ 11 pts @ 2000 Hz"),
                "timebase: the status names the acquisition grid",frame.Status);
            SelfTestHost.Check(Math.Abs(frame.Traces[0].Mean-5)<1e-12,
                "timebase: a 5 V DC source stays 5 V mean on the resampled record");
        }
        private static void RampReconstructionIsExactOnTheGrid()
        {
            // The receiver stream is sampled at 100 µs; the instrument asks
            // for 4 kS/s (250 µs grid). Linear reconstruction of a ramp is
            // exact, proving the grid interpolates the stream instead of
            // nearest-neighbour hold or shifted copies.
            var scope=Scope(4000);
            var run=Ramp(.0001,100,1000);
            var frame=BenchScopeAcquisition.FromTransient(scope,run,true);
            SelfTestHost.Check(frame.Ok&&frame.Time.Length==21,
                "timebase: 4 kS/s over the 5 ms window yields 21 points",frame.Status);
            if(!frame.Ok) return;
            double trigger=frame.TriggerAbsoluteSeconds.Value;
            var samples=frame.Traces[0].Samples;
            bool exact=true;
            for(int i=0;i<frame.Time.Length;i++)
            {
                double absolute=trigger+frame.Time[i];
                exact&=Math.Abs(samples[i]-absolute*1000)<1e-9;
            }
            SelfTestHost.Check(exact,
                "timebase: grid points are the exact linear reconstruction of the stream, not held or shifted samples");
        }
        private static void LegacySolverStreamPathIsUnchanged()
        {
            // SampleRateHz = 0 keeps the pre-rewrite capture: every accepted
            // solver sample inside the window, timestamps relative to the
            // anchor — no resampling, no invented points.
            var scope=Scope(0);
            var run=Constant(.0001,100,5);
            var frame=BenchScopeAcquisition.FromTransient(scope,run,true);
            SelfTestHost.Check(frame.Ok&&frame.Acquisition.SampleRateHz==0,
                "timebase: rate 0 selects the legacy solver-stream capture",frame.Status);
            if(!frame.Ok) return;
            SelfTestHost.Check(frame.Time.Length>=49&&frame.Time.Length<=53,
                "timebase: legacy path still copies exactly the in-window solver samples (≈50 at 100 µs over 5 ms)",
                "points="+frame.Time.Length);
            SelfTestHost.Check(!frame.Status.Contains("ACQ ")&&!frame.Status.Contains("uniform grid"),
                "timebase: the solver-stream path never claims an acquisition grid",frame.Status);
            bool onSolverGrid=true;
            foreach(double relative in frame.Time)
            {
                double absolute=relative+frame.TriggerAbsoluteSeconds.Value;
                double nearest=Math.Round(absolute/0.0001)*0.0001;
                onSolverGrid&=Math.Abs(absolute-nearest)<1e-12;
            }
            SelfTestHost.Check(onSolverGrid,
                "timebase: legacy timestamps remain the accepted solver instants");
        }
        private static void RecordPointBoundIsEnforced()
        {
            var scope=Scope(1000000);
            var run=Constant(.00001,2000,5);
            var frame=BenchScopeAcquisition.FromTransient(scope,run,true);
            // 5 ms window × 1 MS/s = 5,001 points: inside the bound and
            // far inside the 20 ms record, so the acquisition must succeed…
            SelfTestHost.Check(frame.Ok&&frame.Time.Length==5001,
                "timebase: a legal large record acquires its full point count","points="+(frame.Ok?frame.Time.Length:-1)+" "+frame.Status);
            // …while a settings object that would exceed the bound never
            // constructs (asserted in SampleRateSettingsContract).
        }
        private static BreadboardContactLocation BenchHole(int strip,int position)
        { return new BreadboardContactLocation(new NetId("bb.tl."+strip.ToString("00",System.Globalization.CultureInfo.InvariantCulture)),position,BreadboardContactKind.TerminalStrip); }
        private static LabProject WiredGeneratorProject()
        {
            var project=CircuitReviewFixture.Create();
            // The fixture wires First.N but leaves Second.N open; the
            // physical compiler (rightly) refuses unconnected terminals, so
            // complete the authored circuit before testing the datum rule.
            project.Graph.Connect(CircuitReviewFixture.Pin(CircuitReviewFixture.Second,"N"),CircuitReviewFixture.Return);
            project.Generator.Channel(1).Attach(true,BenchHole(0,2));
            project.Generator.Channel(1).Attach(false,BenchHole(1,2));
            project.Graph.AddNet(GeneratorNetwork.Terminal(1,false),false);
            return project;
        }
        private static void PhysicalCompileAcceptsAWiredInstrumentReturn()
        {
            // Source-free documents (no marker, no wired return, no
            // attached source) compile with independent-island numerical
            // datums — the legacy BenchReference policy — so a lone
            // retained part can start Main Play instead of refusing with
            // "found 0". An ATTACHED source with an unwired return still
            // refuses (asserted by the next case).
            var sourceFree=CircuitReviewFixture.Create();
            sourceFree.Graph.Connect(CircuitReviewFixture.Pin(CircuitReviewFixture.Second,"N"),CircuitReviewFixture.Return);
            var compiledFree=ProjectPhysicalCompiler.Compile(sourceFree);
            SelfTestHost.Check(compiledFree.Ok,
                "timebase: a source-free project compiles with independent-island numerical datums — Main Play can start",compiledFree.Describe());
            var wired=WiredGeneratorProject();
            var compiled=ProjectPhysicalCompiler.Compile(wired);
            SelfTestHost.Check(compiled.Ok,
                "timebase: a wired instrument return is an explicit datum — Main Play can start",compiled.Describe());
        }
        private static void PhysicalCompileStillRefusesAFloatingSupply()
        {
            // Connected leads but no graph net at the return: nothing was
            // wired into the circuit, so it cannot silently become ground.
            var project=CircuitReviewFixture.Create();
            project.Graph.Connect(CircuitReviewFixture.Pin(CircuitReviewFixture.Second,"N"),CircuitReviewFixture.Return);
            project.Generator.Channel(1).Attach(true,BenchHole(2,2));
            project.Generator.Channel(1).Attach(false,BenchHole(3,2));
            var compiled=ProjectPhysicalCompiler.Compile(project);
            SelfTestHost.Check(!compiled.Ok&&compiled.Describe().Contains("Exactly one explicit datum net is required"),
                "timebase: an unwired supply return never counts as a hidden reference",compiled.Describe());
        }
        private static void LegacyBuilderSkipsRetainedPhysicalParts()
        {
            var retained=CircuitReviewFixture.Part();
            var template=PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            SelfTestHost.Check(template!=null,"retained skip: metal-film fixture template resolves");
            var graph=new CircuitGraph();
            var q1=new ComponentInstanceId("q1");
            graph.AddComponent(q1,retained.Definition,"Q1");
            graph.SetPins(q1,retained.Pins.Select((pin,index)=>new PinDefinition(pin,PinElectricalType.Passive,index+1)).ToArray());
            var r1=new ComponentInstanceId("r1");
            graph.AddComponent(r1,template.Definition,"R1");
            graph.SetPins(r1,template.Pins);
            var high=new NetId("retained.high"); var low=new NetId("retained.low");
            graph.AddNet(high,false); graph.AddNet(low,true);
            foreach(string pin in retained.Pins) graph.Connect(PinId.Of(q1,pin),high);
            graph.Connect(PinId.Of(r1,"1"),high);
            graph.Connect(PinId.Of(r1,"2"),low);
            var elements=CircuitBuilder.Build(graph,new ValueMap(),out var report);
            SelfTestHost.Check(report.Skipped.Any(entry=>entry.Contains("q1")),
                "retained skip: the retained part is NAMED as skipped, never silently dropped",
                string.Join(" | ",report.Skipped));
            SelfTestHost.Check(elements.Count==1&&elements[0].Owner==r1,
                "retained skip: every other part still compiles — the bench view keeps working",
                "elements="+elements.Count);
        }
    }
}
