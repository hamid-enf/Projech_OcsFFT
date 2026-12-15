using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FunctionalJunctionWitness
    {
        public string Component { get; }
        public double InitialKelvin { get; }
        public double FinalKelvin { get; }
        public double MinimumKelvin { get; }
        public double MaximumKelvin { get; }
        public double IntegratedHeat { get; }
        public double AmbientExport { get; }
        public double ThermalIncrement { get; }
        public double MaximumIntervalResidual { get; }
        public double ShutdownSeconds { get; }
        public double Closure => IntegratedHeat-ThermalIncrement-AmbientExport;
        internal FunctionalJunctionWitness(PhysicalAssemblyRun run,AssemblyComponent part,int first,int last)
        {
            bool general=part.Analog?.GeneralIc!=null;
            var inputs=general?part.Analog.GeneralIc.Inputs:part.Analog?.LinearPass?.Inputs;
            if(inputs==null) throw new ArgumentException("No explicit thermal adapter; package appearance cannot invent a thermal law.");
            string state=general?GeneralIcModel.Junction:LinearPassIcModel.TemperatureState;
            string prefix=general?"general-ic.":"linear-pass.";
            double capacity=inputs[general?"thermalCapacity":"heatCapacity"];
            double conductance=general?inputs["ambientConductance"]:1/inputs["thermalResistance"];
            double temperature=run.Samples[first].State(run.Layout,part,state);
            double initial=temperature,minimum=temperature,maximum=temperature;
            double generated=0,ambient=0,thermal=0,residual=0,shutdown=0;
            for(int index=first+1;index<=last;index++)
            {
                var sample=run.Samples[index];
                var prior=run.Samples[index-1];
                double dt=sample.Seconds-prior.Seconds;
                double current=sample.State(run.Layout,part,state);
                double surroundings=part.Environment.At((sample.Seconds+prior.Seconds)*.5);
                if(!sample.Observations.TryGetValue(part.Id+"."+prefix+"heat",out var heat)||heat.Unit!="W")
                    throw new ArgumentException("Actual dimensioned junction heat observation required.");
                double made=dt*heat.Value;
                double exported=dt*conductance*(current-surroundings);
                double increment=capacity*(current-temperature);
                generated+=made;
                ambient+=exported;
                thermal+=increment;
                residual=Math.Max(residual,Math.Abs(made-exported-increment));
                string memory=general?GeneralIcHybrid.Key(part.Id,"shutdown"):part.Id+".linear-pass-shutdown";
                if(prior.NextMemory.Get(memory)!=0) shutdown+=dt;
                minimum=Math.Min(minimum,current);
                maximum=Math.Max(maximum,current);
                temperature=current;
            }
            Component=part.Id;
            InitialKelvin=initial;
            FinalKelvin=temperature;
            MinimumKelvin=minimum;
            MaximumKelvin=maximum;
            IntegratedHeat=generated;
            AmbientExport=ambient;
            ThermalIncrement=thermal;
            MaximumIntervalResidual=residual;
            ShutdownSeconds=shutdown;
        }
    }
    public sealed class FunctionalThermalReview
    {
        public IReadOnlyList<FunctionalJunctionWitness> Junctions { get; }
        public IReadOnlyList<string> WithoutThermalModel { get; }
        public FunctionalThermalReview(PhysicalAssemblyRun run,int first,int last)
        {
            if(run==null||first<0||last<=first||last>=run.Samples.Count)
                throw new ArgumentException("Actual retained nonempty thermal window required.");
            var modeled=run.Document.Components.Where(p=>p.Analog?.GeneralIc!=null||p.Analog?.LinearPass!=null).ToArray();
            Junctions=Array.AsReadOnly(modeled.Select(p=>new FunctionalJunctionWitness(run,p,first,last)).ToArray());
            WithoutThermalModel=Array.AsReadOnly(run.Document.Components.Where(p=>p.Analog!=null&&!modeled.Contains(p)).Select(p=>p.Id).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independent unit thermal receipts\n");
            foreach(var j in Junctions)
                text.AppendLine(j.Component+" | T initial/final "+N(j.InitialKelvin)+" / "+N(j.FinalKelvin)+" K | min/max "+N(j.MinimumKelvin)+" / "+N(j.MaximumKelvin)+" K | heat "+N(j.IntegratedHeat)+" J | ambient export "+N(j.AmbientExport)+" J | thermal increment "+N(j.ThermalIncrement)+" J | closure "+N(j.Closure)+" J | maximum interval residual "+N(j.MaximumIntervalResidual)+" J | shutdown exposure "+N(j.ShutdownSeconds)+" s");
            foreach(string id in WithoutThermalModel) text.AppendLine(id+": no thermal model in this adapter; no junction temperature is inferred from color, package size or electrical dissipation.");
            text.AppendLine("Each declared unit retains its own junction. No hidden inter-body heat path, PCB heat-spreading, commercial multiunit shared die, thermal impedance curve or manufacturer shutdown calibration is inferred. Negative ambient export means heat enters from the prescribed environment. Thermal increments are relative stored heat differences, not absolute available energy. Shutdown exposure uses the state actually in force during the preceding accepted interval.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,initial_K,final_K,min_K,max_K,heat_J,ambient_export_J,thermal_increment_J,closure_J,max_interval_residual_J,shutdown_s\n");
            foreach(var j in Junctions)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(j.Component),N(j.InitialKelvin),N(j.FinalKelvin),N(j.MinimumKelvin),N(j.MaximumKelvin),N(j.IntegratedHeat),N(j.AmbientExport),N(j.ThermalIncrement),N(j.Closure),N(j.MaximumIntervalResidual),N(j.ShutdownSeconds)));
            return text.ToString();
        }
    }
}
