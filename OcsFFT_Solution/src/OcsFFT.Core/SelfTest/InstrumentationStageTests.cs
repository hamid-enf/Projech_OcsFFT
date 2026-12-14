using System;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentationStageTests
    {
        public static void Run()
        {
            var model=ThreeStageInstrumentationModel.Educational();
            var construction=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.ThreeStageInstrumentationAmplifier);
            SelfTestHost.Check(construction.Amplifier==null&&construction.Instrumentation!=null,"three-stage instrumentation is independent from an ordinary single-opamp law");
            SelfTestHost.Check(construction.Package.Pins.Count==8&&construction.Package.Pins.Any(p=>p.Id=="RG1")&&construction.Package.Pins.Any(p=>p.Id=="RG2"),"two actual external gain terminals exist in the physical package");
            SelfTestHost.Check(model.IdealExternalResistorGain(5000)==11,"explicit ideal external-resistor reference formula remains separate from the actual finite-gain circuit");
            string original=ThreeStageInstrumentationJson.Write(model);
            SelfTestHost.Check(ThreeStageInstrumentationJson.Write(ThreeStageInstrumentationJson.Read(original))==original,"every independent instrumentation scalar/evidence survives strict roundtrip");
            string analog=AssemblyAnalogJson.Write(construction);
            SelfTestHost.Check(AssemblyAnalogJson.Write(AssemblyAnalogJson.Read(analog))==analog,"complete three-stage package/electrical nested record roundtrips");
            var damaged=JsonNode.Parse(original).AsObject();
            damaged["Coefficients"][0]["Scalar"].AsObject().Remove("Selected");
            Reject(()=>ThreeStageInstrumentationJson.Read(damaged.ToJsonString()));
            Reject(()=>ThreeStageInstrumentationJson.Read(original.Replace("\"Version\": 1","\"Version\": 9")));
            Reject(()=>model.RequireSignalInputs(8,0,7.5,-7.5));
            Reject(()=>model.RequireGainPins(0,-8,7.5,-7.5));
            Reject(()=>model.CheckFrequency(model.Value("maximumFrequency")+1));
            Reject(()=>InstrumentationConstructionEdits.ParseBatch("feedbackOhms = 1000\nfeedbackOhms = 2000"));
            Reject(()=>InstrumentationConstructionEdits.ParseBatch("hiddenGainResistor = 5000"));
            var changes=InstrumentationConstructionEdits.ParseBatch("frontPoleHz = 10\nfrontSlew = 100000");
            SelfTestHost.Check(changes.Count==2,"independent coefficient batch preserves exact identities");
            var record=model.Inputs.Export().Single(p=>p.Name=="frontPoleHz");
            var changed=model.With("frontPoleHz",10,new Provenance(SourceKind.UserDefined,"Explicit changed stage pole assumption"));
            SelfTestHost.Check(changed.Value("frontPoleHz")==10&&model.Value("frontPoleHz")==record.Typ,"coefficient editing does not mutate original independent construction");
            SelfTestHost.Check(changed.Inputs.Export().Single(p=>p.Name=="frontSlew").Provenance.Reference==model.Inputs.Export().Single(p=>p.Name=="frontSlew").Provenance.Reference,"unmodified scalar evidence is not relabeled by another coefficient edit");
            var run=PhysicalAssemblyRun.Solve(ThreeStageInstrumentationRecipes.Wired());
            SelfTestHost.Check(run.IsComplete&&run.Samples.Count>2,"actual gain-port construction has represented accepted intervals");
            var history=new InstrumentationIntervalHistory(run,"instrumentation");
            SelfTestHost.Check(history.Intervals.Count==run.Samples.Count-1,"no initial-condition current or fabricated interval was inserted into stage history");
            SelfTestHost.Check(history.MaximumTerminalKclResidual<1e-10,"actual external instrumentation pins conserve charge");
            SelfTestHost.Check(Math.Abs(history.Closure)<1e-9,"actual stage ports, retained resistor paths, explicit capacitor storage and BE defect close");
            var point=new InstrumentationOperatingPoint(run,"instrumentation",run.Samples.Count-1);
            var matrix=new InstrumentationPortMatrix(point,1000);
            var local=new InstrumentationLoadedPorts(matrix,InstrumentationLoadedPorts.Differential(50,10000,1),5000);
            SelfTestHost.Check(local.MaximumKclResidual<1e-10,"explicit local port terminations solve their own KCL without changing main topology");
            SelfTestHost.Check(Math.Abs(local.LocalPowerBalance)<1e-10,"local Thevenin work, passive terminations and active signal ports close independently");
            var absentGain=new InstrumentationLoadedPorts(matrix,InstrumentationLoadedPorts.Differential(50,10000,1),null);
            SelfTestHost.Check(local.OutputRelativeReference.Magnitude>absentGain.OutputRelativeReference.Magnitude,"an actual explicit local gain resistor changes the port-network transfer rather than editing a hidden fixed gain");
            Reject(()=>new InstrumentationLoadedPorts(matrix,InstrumentationLoadedPorts.Differential(50,10000,1).Skip(1),5000));
            var excursion=new InstrumentationLocalExcursion(local);
            SelfTestHost.Check(excursion.Limits.Count==12&&excursion.TightestLinearEnvelopeScale.HasValue,"local normalized phasors carry explicit voltage-envelope warnings");
            var support=new InstrumentationSupportAudit(run,"instrumentation");
            SelfTestHost.Check(support.Summaries.Count==16&&support.Witnesses.Count==(run.Samples.Count-1)*16,"every represented endpoint retains independent dimensional stage-domain witnesses");
            var sweep=new InstrumentationFrequencySweep(point,10,100000,9,50,10000,1,5000);
            SelfTestHost.Check(sweep.Points.Count==9&&sweep.Points.First().Hertz==10&&sweep.Points.Last().Hertz==100000,"local log sweep retains exact requested endpoints and count");
            SelfTestHost.Check(sweep.Points.All(p=>p.LocalGroupDelaySeconds.HasValue),"local sampled phase derivative remains explicitly represented rather than a fabricated propagation specification");
            var zero=InstrumentationPortMatrix.SignalPins.ToDictionary(p=>p,p=>Complex.Zero);
            SelfTestHost.Check(matrix.Evaluate(zero).IntoDeviceAmps.Values.All(v=>v.Magnitude==0),"homogeneous local perturbation matrix does not reinsert DC input bias as AC current");
        }
        private static void Reject(Action action)
        {
            bool refused=false;
            try {action();}
            catch(ArgumentException) {refused=true;}
            SelfTestHost.Check(refused,"unsupported/incomplete independent instrumentation construction is explicitly refused");
        }
    }
}
