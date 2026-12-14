using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitThermalRow
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public double Kelvin { get; }
        public double PreviousKelvin { get; }
        public double Ambient { get; }
        public double ReconstructedHeat { get; }
        public double StoredIncrement { get; }
        public double AmbientExport { get; }
        public double Closure { get; }
        public double ConditionalKelvin { get; }
        public double TemperatureResidual => Kelvin-ConditionalKelvin;
        internal IcCircuitThermalRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.GeneralIc;
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double dt=point.Seconds-previous.Seconds;
            Endpoint=endpoint;
            Seconds=point.Seconds;
            Kelvin=point.State(run.Layout,part,GeneralIcModel.Junction);
            PreviousKelvin=previous.State(run.Layout,part,GeneralIcModel.Junction);
            Ambient=part.Environment.At((point.Seconds+previous.Seconds)*.5);
            var graph=new IcCircuitGraph(run,component,endpoint);
            double watts=0;
            foreach(var element in graph.Elements)
            {
                if(element.Kind==IcCircuitElementKind.Resistor) watts+=element.Volts*element.Volts/element.Coefficient;
                if(element.Kind==IcCircuitElementKind.BiasCurrent) watts+=element.Volts*element.Amps;
            }
            ReconstructedHeat=watts;
            StoredIncrement=m.V("thermalCapacity")*(Kelvin-PreviousKelvin);
            AmbientExport=dt*m.V("ambientConductance")*(Kelvin-Ambient);
            Closure=StoredIncrement+AmbientExport-dt*watts;
            ConditionalKelvin=(m.V("thermalCapacity")*PreviousKelvin+dt*(watts+m.V("ambientConductance")*Ambient))/(m.V("thermalCapacity")+dt*m.V("ambientConductance"));
        }
    }
    public sealed class IcCircuitThermalIdentity
    {
        public IReadOnlyList<IcCircuitThermalRow> Rows { get; }
        public IcCircuitThermalIdentity(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty thermal-balance window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.GeneralIc==null) throw new ArgumentException("Actual general IC required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new IcCircuitThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual branch heat / single-die conditional thermal equation\n");
            text.AppendLine("Maximum thermal closure "+N(Rows.Max(p=>Math.Abs(p.Closure)))+" J; actual minus conditional scalar temperature "+N(Rows.Max(p=>Math.Abs(p.TemperatureResidual)))+" K");
            text.AppendLine("Total sensible increment "+N(Rows.Sum(p=>p.StoredIncrement))+" J; signed chamber export "+N(Rows.Sum(p=>p.AmbientExport))+" J");
            text.AppendLine("Resistor heat is explicitly reconstructed as V^2/R and bias heat as V*I; capacitor work/BE defect is excluded. Branch inventory originates in shared GeneralIcInterval, so this is not independent topology proof. The scalar conditional temperature holds actual heat fixed; coupled electrical temperature dependence is not re-solved. Negative ambient export imports chamber heat. The chamber is prescribed and its source energy is not hidden inside resistor heat. No spatial junction/package gradient, thermal impedance fit or manufacturer limit is established.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,old_K,die_K,ambient_K,heat_W,sensible_increment_J,ambient_export_J,closure_J,conditional_K,temperature_residual_K\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),N(p.PreviousKelvin),N(p.Kelvin),N(p.Ambient),N(p.ReconstructedHeat),N(p.StoredIncrement),N(p.AmbientExport),N(p.Closure),N(p.ConditionalKelvin),N(p.TemperatureResidual)));
            return text.ToString();
        }
    }
}
