using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class MuxTests
    {
        // Authored only: NotRun in this source-only implementation round.
        public static void Construction()
        {
            var m=AnalogMultiplexerModel.Educational();
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit mux test assumption");
            string json=MuxJson.Write(m);
            Check(MuxJson.Write(MuxJson.Read(json))==json,"complete attributed model round trip");
            Check(m.Siemens(0,298.15)==1/m.V("offOhms"),"disabled gate retains off leakage");
            Check(m.Siemens(m.V("gateFull"),298.15)>m.Siemens(0,298.15),"actual gate controls channel conductance");
            Reject(()=>m.With("gateFull",m.V("gateThreshold"),evidence));
            Reject(()=>m.With("maximumStep",m.V("gateOnOhms")*m.V("gateFarads")*2,evidence));
            Reject(()=>MuxJson.Read(json.Replace("\"Version\": 1","\"Version\": 1, \"Version\": 1")));
            foreach(var experiment in Enum.GetValues<MuxExperiment>())
            {
                var design=MuxDesign.Educational(experiment);
                string recipe=MuxDesignJson.Write(design);
                Check(MuxDesignJson.Write(MuxDesignJson.Read(recipe))==recipe,"complete recipe assumptions round trip");
                var graph=MuxRecipes.Create(design);
                var part=graph.Components.Single(p=>p.Analog?.Multiplexer!=null);
                Check(part.Analog.Package.Pins.Count==10,"independent fixed ten pin package");
                Check(new MuxPackageReview(graph,part.Id).MinimumEndpointGap>0,"distinct terminal endpoints");
                Check(new MuxInitialInventory(graph,part.Id).FieldJoules>=0,"explicit nonnegative field inventory");
                string actual=PhysicalAssemblyJson.Write(graph);
                Check(PhysicalAssemblyJson.Write(PhysicalAssemblyJson.Read(actual))==actual,"actual finite sources and independent mux retained");
                string analog=AssemblyAnalogJson.Write(part.Analog);
                Reject(()=>AssemblyAnalogJson.Read(analog.Replace("\"Version\": 9","\"Version\": 8")));
            }
        }
        private static void Check(bool condition,string message)
        {
            if(!condition) throw new InvalidOperationException(message);
        }
        private static void Reject(Action action)
        {
            try {action();}
            catch(ArgumentException) {return;}
            throw new InvalidOperationException("Expected explicit mux refusal.");
        }
    }
}
