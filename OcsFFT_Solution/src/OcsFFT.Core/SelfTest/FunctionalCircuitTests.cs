using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class FunctionalCircuitTests
    {
        public static void Run()
        {
            foreach(var kind in Enum.GetValues<FunctionalCircuitKind>())
            {
                if(!CircuitLabScope.Includes(kind))
                {
                    SelfTestHost.Operation("[DEFERRED] " + kind + " — " + CircuitLabScope.DeferredReason);
                    continue;
                }
                SelfTestHost.Operation("START functional construction " + kind);
                var design=FunctionalCircuitDesign.Educational(kind);
                string json=FunctionalCircuitJson.Write(design);
                SelfTestHost.Check(FunctionalCircuitJson.Write(FunctionalCircuitJson.Read(json))==json,"complete independent functional assumptions preserve exact attributed interchange");
                var graph=FunctionalCircuitRecipes.Create(design);
                SelfTestHost.Check(FunctionalCircuitRecipes.ExpectedUnits(kind).All(id=>graph.Components.Any(p=>p.Id==id&&p.Analog!=null)),"each functional construction contains independently wired actual active units");
                string complete=PhysicalAssemblyJson.Write(graph);
                SelfTestHost.Check(PhysicalAssemblyJson.Write(PhysicalAssemblyJson.Read(complete))==complete,"all external functional graphs preserve actual node and independent package construction");
                SelfTestHost.Check(!graph.Components.Any(p=>p.Primitive==AssemblyPrimitive.VoltageDriver&&p.Node("P")=="output"),"no functional output is forced by a hidden target source");
                foreach(var part in graph.Components.Where(p=>p.Analog!=null))
                    SelfTestHost.Check(part.PinIds.All(pin=>part.Analog.Package.Pins.Count(p=>p.Id==pin)==1),"independent body exposes the complete exact electrical named terminal inventory");
                EditUndo(graph);
                SelfTestHost.Operation("END functional construction " + kind);
            }
            var signal=FunctionalCircuitDesign.Educational(FunctionalCircuitKind.AudioAcCoupled);
            SelfTestHost.Check(signal.Supply==8,"audio starts with real supply margin above the independent amplifier minimum, not a nominal rail that collapses out of support under load");
            SelfTestHost.Check(FunctionalCircuitRecipes.Create(signal).Nodes.Single(n=>n.Id=="output").InitialVolts==signal.Supply*.5,"audio explicitly prebiases its retained signal state inside declared rail headroom; no unsupported cold-start recovery is invented");
            var pulse=FunctionalCircuitPrograms.Pulses(signal,1,4,.1,.25);
            SelfTestHost.Check(pulse.At(0)==1&&pulse.At(signal.Period*.2)==4&&pulse.At(signal.Period*.4)==1,"explicit finite source program levels and phase/duty are independent of output response");
            var sine=FunctionalCircuitPrograms.StaircaseSine(signal);
            SelfTestHost.Check(sine.Timeline.Edges.Count==(int)(signal.V("audioSteps")*signal.V("signalCycles")),"all actual sine staircase plateaus including final return are retained");
            Reject(()=>FunctionalCircuitJson.Read(FunctionalCircuitJson.Write(signal).Replace("\"Version\": 1","\"Version\": 1, \"Version\": 1")));
            Reject(()=>FunctionalCircuitJson.Read(FunctionalCircuitJson.Write(signal).Replace("AudioAcCoupled","8")));
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit owner-run invalid construction case");
            Reject(()=>signal.With("signalCycles",1.5,evidence));
            Reject(()=>signal.With("duration",.02,evidence));
            Network();
        }
        private static void EditUndo(PhysicalAssemblyDocument graph)
        {
            var session=new FunctionalGraphSession(graph);
            var passive=graph.Components.First(p=>p.Primitive==AssemblyPrimitive.Resistor);
            session.Passive(passive.Id,passive.Value.Typ*1.1,"Owner-run independently edited external resistance");
            SelfTestHost.Check(session.Current.Components.Single(p=>p.Id==passive.Id).Value.Typ==passive.Value.Typ*1.1,"graph edits change the actual external primitive rather than only a design table");
            session.Undo();
            SelfTestHost.Check(ReferenceEquals(session.Current,graph),"undo restores exact retained graph snapshot including provenance and physical geometry");
            session.Redo();
            var before=session.Current;
            var unit=before.Components.First(p=>p.Analog!=null);
            var pin=unit.Analog.Package.Pins[0];
            var end=new IsolatedPackagePoint(pin.End.X,pin.End.Y,pin.End.Z-.0001);
            session.PinGeometry(unit.Id,pin.Id,pin.Anchor,end,pin.Radius,"Owner-run independent named lead position edit");
            var changed=session.Current.Components.Single(p=>p.Id==unit.Id);
            SelfTestHost.Check(changed.Terminals.SequenceEqual(unit.Terminals),"lead geometry edits never implicitly rewire actual graph nodes");
            SelfTestHost.Check(changed.Analog.Package.Pins.Single(p=>p.Id==pin.Id).End.Z==end.Z,"actual exposed lead endpoint changes independently of fixed electrical model");
            SelfTestHost.Check(ReferenceEquals(changed.Analog.GeneralIc,unit.Analog.GeneralIc)&&ReferenceEquals(changed.Analog.Amplifier,unit.Analog.Amplifier)&&ReferenceEquals(changed.Analog.LinearPass,unit.Analog.LinearPass),"package lead edits preserve exact electrical construction identity");
            session.Undo();
            SelfTestHost.Check(ReferenceEquals(session.Current,before),"package edits are atomic undoable actual graph changes");
        }
        private static void Network()
        {
            foreach(var kind in Enum.GetValues<FunctionalCircuitKind>())
            {
                if(!CircuitLabScope.Includes(kind))
                {
                    SelfTestHost.Operation("[DEFERRED] " + kind + " — " + CircuitLabScope.DeferredReason);
                    continue;
                }
                var design=FunctionalCircuitDesign.Educational(kind);
                var clock=System.Diagnostics.Stopwatch.StartNew();
                SelfTestHost.Operation("START functional solve " + kind
                    + " duration_s=" + design.Duration.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                var graph=FunctionalCircuitRecipes.Create(design);
                if(kind==FunctionalCircuitKind.AdcDacLoop) ProbeReceipts(graph);
                var run=SolveRetained(graph,kind);
                SelfTestHost.Operation("END functional solve " + kind + " elapsed_ms=" + clock.ElapsedMilliseconds
                    + " samples=" + run.Samples.Count + " complete=" + run.IsComplete);
                SelfTestHost.Operation("START functional receipt/support/signal review " + kind);
                SelfTestHost.Check(run.IsComplete,"owner-run functional construction must complete before full-run evidence acceptance");
                SelfTestHost.Operation("START retained energy/KCL receipts " + kind);
                var receipts=new FunctionalCircuitReceipts(run,0,run.Samples.Count-1);
                SelfTestHost.Check(receipts.MaximumNodeResidual<1e-7,"actual installed multiunit circuit closes common-node KCL");
                SelfTestHost.Check(receipts.Passives.All(p=>Math.Abs(p.Closure)<1e-7&&p.MaximumLawResidual<1e-8),"actual timing feedback hold coupling output capacitors and resistors retain independent BE/heat receipts");
                SelfTestHost.Check(receipts.Sources.All(p=>Math.Abs(p.Closure)<1e-7&&p.MaximumLawResidual<1e-8),"actual finite input reference address reset and supply source work closes without hidden source replacement");
                SelfTestHost.Operation("START electrical/thermal support review " + kind);
                SelfTestHost.Check(new FunctionalCircuitSupportReview(run,0,run.Samples.Count-1).OutsideCount==0,"owner-run default electrical thermal step and signed support expectations");
                SelfTestHost.Operation("START junction/ambient thermal receipts " + kind);
                var thermal=new FunctionalThermalReview(run,0,run.Samples.Count-1);
                SelfTestHost.Check(thermal.Junctions.All(j=>Math.Abs(j.Closure)<1e-7),"actual independent unit junction/ambient receipts reconstruct without invented package heat paths: "+kind+"; "+string.Join("; ",thermal.Junctions.Select(j=>j.Component+" closure_J="+j.Closure+" max_interval_J="+j.MaximumIntervalResidual)));
                SelfTestHost.Operation("START finite-window signal review " + kind);
                var output=new FunctionalSignalReview(run,"output","0",0,design.Duration,1/design.Period);
                SelfTestHost.Check(output.Rms>=output.AcRms&&output.Maximum>=output.Minimum,"accepted right-held finite-window signal RMS and extrema remain ordered");
                SelfTestHost.Operation("START explicit-threshold pulse review " + kind);
                var pulses=new FunctionalPulseReview(run,"output","0",0,run.Samples.Count-1,design.Supply*.3,design.Supply*.7,false);
                SelfTestHost.Check(Math.Abs(pulses.HighSeconds+pulses.LowSeconds-design.Duration)<1e-12,"explicit threshold state dwell partitions the actual retained window");
                SelfTestHost.Operation("START functional sampled decision review " + kind);
                foreach(var unit in run.Document.Components.Where(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.TimerLatch||p.Analog?.GeneralIc?.Function==GeneralIcFunction.OpenDrainComparator))
                {
                    SelfTestHost.Operation("START sampled pin decision contract " + kind + " unit=" + unit.Id);
                    SelfTestHost.Check(new GeneralIcAnalogDecisionReview(run,unit.Id).MismatchCount==0,"real RC/positive feedback/window wiring obeys actual pin-based sampled decision contracts: " + kind + " / " + unit.Id);
                    SelfTestHost.Operation("END sampled pin decision contract " + kind + " unit=" + unit.Id);
                }
                if(kind==FunctionalCircuitKind.AdcDacLoop)
                {
                    SelfTestHost.Operation("START functional conversion link review " + kind);
                    var link=new FunctionalConversionLinkReview(run,"adc","dac");
                    SelfTestHost.Check(link.Captures>0&&link.InputMismatchCount==0&&link.CaptureMismatchCount==0,"actual loaded ADC bit voltages, sampled DAC inputs and LOADN captures agree independently");
                }
                SelfTestHost.Operation("END functional reviews " + kind + " elapsed_ms=" + clock.ElapsedMilliseconds);
            }
        }
        private static PhysicalAssemblyRun SolveRetained(PhysicalAssemblyDocument graph,FunctionalCircuitKind kind)
        {
            var session=new PhysicalAssemblySession(graph);
            var report=System.Diagnostics.Stopwatch.StartNew();
            session.Play();
            while(session.State==PhysicalAssemblySessionState.Running)
            {
                int accepted=session.AdvanceUntil(graph.Duration,.1);
                if(accepted==0&&session.State==PhysicalAssemblySessionState.Running)
                    throw new InvalidOperationException("Functional complete-run slice made no accepted advance: "+kind+" at "+session.Time);
                if(report.Elapsed.TotalSeconds>=2)
                {
                    SelfTestHost.Operation("functional solve " + kind
                        + " accepted_time_s=" + session.Time.ToString("R",System.Globalization.CultureInfo.InvariantCulture)
                        + " target_s=" + graph.Duration.ToString("R",System.Globalization.CultureInfo.InvariantCulture)
                        + " accepted_steps=" + session.AcceptedSteps);
                    report.Restart();
                }
            }
            if(session.State!=PhysicalAssemblySessionState.Completed)
                throw new InvalidOperationException("Functional run incomplete: "+kind+"; "+session.Failure);
            return session.Snapshot();
        }

        private static void ProbeReceipts(PhysicalAssemblyDocument graph)
        {
            SelfTestHost.Operation("START ADC/DAC residual/receipt separation regression");
            var initial=new PhysicalAssemblySession(graph).Snapshot();
            var layout=initial.Layout;
            var vector=initial.Samples[0].CopyVector();
            var interval=new AssemblyInterval(0,graph.Step,vector,initial.Samples[0].NextMemory);
            var retained=AssemblyDeviceStamps.Evaluate(layout,vector,interval,false);
            var residualOnly=AssemblyDeviceStamps.Evaluate(layout,vector,interval,false,false);
            SelfTestHost.Check(ReferenceEquals(layout.Variables,layout.Variables),"Newton variable inventory reuses one read-only view without per-row wrapper allocations");
            SelfTestHost.Check(retained.Residual.SequenceEqual(residualOnly.Residual),"ADC/DAC residual-only probes preserve every original equation exactly");
            SelfTestHost.Check(retained.Currents.Count==residualOnly.Currents.Count
                &&retained.Currents.All(pair=>residualOnly.Currents[pair.Key]==pair.Value),"ADC/DAC residual-only probes preserve all terminal currents and KCL validation");
            SelfTestHost.Check(retained.Observations.Count>0&&residualOnly.Observations.Count==0,"only discarded Newton probes omit receipt allocation; retained evaluation still contains the full observation inventory");
            SelfTestHost.CheckThrows<ArgumentException>(()=>AssemblyDeviceStamps.Evaluate(layout,vector,interval,true,false),"strict accepted evaluation cannot disable interval receipts");
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>residualOnly.Observe(graph.Components[0],"nonfinite-probe","W",double.NaN),"discarded receipt allocation never bypasses finite observation checks");
            SelfTestHost.Operation("END ADC/DAC residual/receipt separation regression");
        }

        private static void Reject(Action action)
        {
            bool refused=false;
            try {action();}
            catch(ArgumentException) {refused=true;}
            SelfTestHost.Check(refused,"incomplete duplicated or unsupported functional assumptions are rejected atomically");
        }
    }
}
