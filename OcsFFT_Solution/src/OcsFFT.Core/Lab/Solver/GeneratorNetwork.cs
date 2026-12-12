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
            SignalGenerator generator,DcPowerSupply supply,double durationSeconds,double stepSeconds)
        {
            var failure=new TransientResult();
            if(supply!=null&&DcSupplyNetwork.HasAttachedTips(supply))
            { failure.FailureDetail="Unplug the DC supply tips: its regulator has no transient model yet."; return failure; }
            if(!(durationSeconds>0)||double.IsInfinity(durationSeconds)||!(stepSeconds>0)||double.IsInfinity(stepSeconds))
            { failure.FailureDetail="Duration and timestep must be finite and positive."; return failure; }
            double count=Math.Ceiling(durationSeconds/stepSeconds);
            if(count>20000||count<1||double.IsNaN(count)||count*elements.Count>2000000)
            { failure.FailureDetail="Run exceeds 20,000 steps or two million stored element samples. Shorten duration; do not undersample the waveform."; return failure; }
            int branches=0; foreach(var element in elements) if(element!=null&&(element.Kind==ElementKind.VoltageSource||element.Kind==ElementKind.Inductor)) branches++;
            double order=graph.Nets.Count+branches;
            if(count*order*order*order>2e8)
            { failure.FailureDetail="This dense-solver run exceeds the interactive work budget. Shorten the time window or simplify the connected network; do not coarsen below source sampling limits."; return failure; }
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>>();
            foreach(var c in generator.Channels)
            {
                if(!c.Connected||!c.Settings.Enabled) continue;
                if(stepSeconds>c.Settings.MaximumStepSeconds()*(1+1e-10))
                { failure.FailureDetail="CH "+c.Number+": timestep too coarse. Maximum is "+c.Settings.MaximumStepSeconds().ToString("G6",System.Globalization.CultureInfo.InvariantCulture)+" s."; return failure; }
                if(Math.Max(c.Settings.MaximumFrequencyHz,c.Settings.NoiseRmsVolts>0?c.Settings.NoiseKnotRateHz:0)>100000)
                { failure.FailureDetail="CH "+c.Number+": carrier/noise knot rate above 100 kHz, this bench offers mathematical source preview only. No RF breadboard/parasitic/transmission-line model is implemented."; return failure; }
                try
                {
                    foreach(var element in elements) if(element!=null)
                    {
                        element.CheckRange(c.Settings.MinimumFrequencyHz);
                        element.CheckRange(Math.Max(c.Settings.MaximumFrequencyHz,c.Settings.NoiseRmsVolts>0?c.Settings.NoiseKnotRateHz:0));
                    }
                }
                catch(InvalidOperationException ex) { failure.FailureDetail=ex.Message; return failure; }
                drives.Add(SourceOwner(c.Number),c.Settings.SourceVolts);
            }
            if(drives.Count==0) { failure.FailureDetail="Enable a generator channel and connect both its tips."; return failure; }
            return TransientSolver.RunDriven(elements,graph,drives,stepSeconds,(int)count,IntegrationMethod.BackwardEuler,diodes);
        }
    }
}
