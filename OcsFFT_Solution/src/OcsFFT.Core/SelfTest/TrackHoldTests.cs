using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class TrackHoldTests
    {
        // Authored/registered only; NotRun in this source-only implementation round.
        public static void Construction()
        {
            var m=TrackHoldModel.Educational();
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit track/hold test assumption, not physical qualification");
            string json=TrackHoldJson.Write(m);
            Check(TrackHoldJson.Write(TrackHoldJson.Read(json))==json,"complete independent law round trip");
            Check(m.Siemens(0,298.15)==1/m.V("offOhms"),"actual off leakage retained");
            Reject(()=>m.With("gateFull",m.V("gateThreshold"),evidence));
            Reject(()=>m.With("initialAbsorptionVolts",m.V("maximumGateVolts")*2,evidence));
            foreach(var experiment in Enum.GetValues<TrackHoldExperiment>())
            {
                var design=TrackHoldDesign.Educational(experiment);
                string recipe=TrackHoldDesignJson.Write(design);
                Check(TrackHoldDesignJson.Write(TrackHoldDesignJson.Read(recipe))==recipe,"complete circuit assumptions round trip");
                var graph=TrackHoldRecipes.Create(design);
                var part=graph.Components.Single(p=>p.Analog?.TrackHold!=null);
                Check(part.PinIds.Count==6,"independent fixed six pin construction");
                Check(new TrackHoldInitialInventory(graph,part.Id).FieldJoules>=0,"initial fields explicit nonnegative inventory");
                string actual=PhysicalAssemblyJson.Write(graph);
                Check(PhysicalAssemblyJson.Write(PhysicalAssemblyJson.Read(actual))==actual,"actual graph sources storage and package round trip");
                string analog=AssemblyAnalogJson.Write(part.Analog);
                Reject(()=>AssemblyAnalogJson.Read(analog.Replace("\"Version\": 10","\"Version\": 9")));
                Check(new TrackHoldPackageReview(graph,part.Id).MinimumEndpointGap>0,"distinct fixed package endpoints");
            }
            if(!CircuitLabScope.AnalogOnly)
            {
            var frontend=TrackHoldAdcFrontEnd.Educational();
            var hold=frontend.Components.Single(p=>p.Analog?.TrackHold!=null);
            var adc=frontend.Components.Single(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.ParallelAdc8);
            Check(hold.Node("OUT")==adc.Node("AIN"),"actual shared frontend/ADC electrical node");
            Check(!frontend.Components.Any(p=>p.Id=="adc.analog-input-source"),"independent ADC signal source actually removed");
            }
            else SelfTestHost.Operation("[DEFERRED] ADC frontend — " + CircuitLabScope.DeferredReason);
        }
        private static void Check(bool condition,string message)
        {
            if(!condition) throw new InvalidOperationException(message);
        }
        private static void Reject(Action action)
        {
            try {action();}
            catch(ArgumentException) {return;}
            throw new InvalidOperationException("Expected explicit track/hold refusal.");
        }
    }
}
