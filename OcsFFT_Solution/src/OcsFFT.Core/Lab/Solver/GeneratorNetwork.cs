using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class GeneratorNetwork
    {
        public static NetId Terminal(int number,bool positive)
        { return new NetId(BreadboardPhysicalNetworkBuilder.CopperNetPrefix+"generator."+number+(positive?".p":".n")); }
        public static ComponentInstanceId SourceOwner(int number) { return new ComponentInstanceId("$generator."+number); }
        private static ParameterSpec P(string name,string unit,double value,bool estimated=false)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(estimated?SourceKind.Estimated:SourceKind.UserDefined,
            "Circuit Laboratory waveform generator","ideal source with explicit finite impedance; not vendor calibration",estimated?100:0)); }
        public static void AddElements(CircuitGraph graph,List<LabElement> elements,SignalGenerator generator)
        {
            foreach(var c in generator.Channels)
            {
                NetId p=Terminal(c.Number,true),n=Terminal(c.Number,false);
                if(c.Settings.BondNegative&&c.Negative.HasValue)
                {
                    if(graph.Ground==null) throw new InvalidOperationException("Generator bond needs an existing reference net.");
                    elements.Add(new LabElement(new ComponentInstanceId("$generator.bond."+c.Number),ElementKind.Resistor,n,graph.Ground.Id,P("Rbond","ohm",.001,true)));
                }
                if(!c.Connected) continue;
                if(c.Settings.OutputCapacitanceFarads>0)
                    elements.Add(new LabElement(new ComponentInstanceId("$generator.cout."+c.Number),ElementKind.Capacitor,p,n,
                        P("Cout","F",c.Settings.OutputCapacitanceFarads)));
                if(c.Settings.Enabled)
                    elements.Add(new LabElement(SourceOwner(c.Number),ElementKind.VoltageSource,p,n,null,
                        P("Vsource","V",c.Settings.SourceVolts(0)),P("Rout","ohm",c.Settings.OutputResistance)));
                else elements.Add(new LabElement(new ComponentInstanceId("$generator.off."+c.Number),ElementKind.Resistor,p,n,P("Roff","ohm",1e6,true)));
            }
        }
        /// <summary>Real circuit response, not a plot of the mathematical
        /// setpoint. All four source drives share the same physical time axis.</summary>
        public static TransientResult Run(CircuitGraph graph,IList<LabElement> elements,IList<DiodeElement> diodes,
            SignalGenerator generator,DcPowerSupply supply,double durationSeconds,double stepSeconds,IReadOnlyList<ResistorThermalBinding> thermal=null,IReadOnlyList<NonlinearStorageBinding> storage=null)
        {
            try
            {
                bool active=false; foreach(var c in generator.Channels) active|=c.Connected&&c.Settings.Enabled;
                if(!active) return new TransientResult {FailureDetail="Enable a generator channel and connect both its tips."};
                var plan=BenchTransientPlan.CreateLive(graph,elements,diodes,generator,supply,null,stepSeconds,durationSeconds,20001,thermal,storage:storage);
                DcPowerSupply finalSupply; return plan.Run(out finalSupply);
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { return new TransientResult {FailureDetail=ex.Message}; }
        }
    }
}
