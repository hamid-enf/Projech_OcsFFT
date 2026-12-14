using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacFieldRow
    {
        public string Field { get; }
        public double Farads { get; }
        public double Volts { get; }
        public double Charge => Farads*Volts;
        public double Joules => .5*Farads*Volts*Volts;
        internal WeightedDacFieldRow(string field,double farads,double volts)
        {
            Field=field;
            Farads=farads;
            Volts=volts;
        }
    }
    public sealed class WeightedDacFieldInventory
    {
        public IReadOnlyList<WeightedDacFieldRow> Fields { get; }
        public double Seconds { get; }
        public int Endpoint { get; }
        public double Kelvin { get; }
        public double ThermalJoulesAboveReference { get; }
        public double Joules => Fields.Sum(p=>p.Joules);
        public WeightedDacFieldInventory(PhysicalAssemblyRun run,string component,int endpoint=0)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained field-inventory endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.WeightedDac??throw new ArgumentException("Independent gate-charge weighted-dac required.");
            var point=run.Samples[endpoint];
            Endpoint=endpoint;
            Seconds=point.Seconds;
            Kelvin=point.State(run.Layout,part,WeightedDacModel.Temperature);
            ThermalJoulesAboveReference=m.V("thermalCapacity")*(Kelvin-m.V("referenceKelvin"));
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            var fields=new List<WeightedDacFieldRow>();
            for(int channel=0;channel<5;channel++)
            {
                double gate=point.State(run.Layout,part,WeightedDacModel.Gate(channel));
                fields.Add(new WeightedDacFieldRow("gate."+channel+".base",m.V("gateFarads"),gate));
                fields.Add(new WeightedDacFieldRow("gate."+channel+".common",m.V("feedthroughFarads"),gate-V("OUT")));
                fields.Add(new WeightedDacFieldRow("gate."+channel+".signal",m.V("feedthroughFarads"),gate-V("VREF")));
            }
            foreach(string pin in WeightedDacModel.Pins.Where(p=>p!="VDD"&&p!="VSS")) fields.Add(new WeightedDacFieldRow("pin."+pin,m.V("pinFarads"),V(pin)));
            Fields=fields.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independently enumerated actual weighted-dac field inventory at #"+Endpoint+" / "+N(Seconds)+" s\n");
            foreach(var field in Fields) text.AppendLine(field.Field+" | "+N(field.Farads)+" F | "+N(field.Volts)+" V | signed charge "+N(field.Charge)+" C | field "+N(field.Joules)+" J");
            text.AppendLine("Total explicit electrical field "+N(Joules)+" J; die "+N(Kelvin)+" K; sensible energy above declared reference "+N(ThermalJoulesAboveReference)+" J");
            text.AppendLine("This enumerator does not call the stamping evaluator. At initialization these are declared stored fields, not source work/current receipts. Thermal reference energy may be signed; only its increment enters interval conservation. Gate-to-VREF and gate-to-OUT charge signs refer to their internal gate plate. Their external plate charges are opposite. There is no separate ideal charge-injection store. This inventory excludes source/load/reservoir fields elsewhere in the actual circuit graph.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,field,farads,volts,signed_charge_C,field_J\n");
            foreach(var field in Fields) text.AppendLine(string.Join(",",Endpoint,N(Seconds),field.Field,N(field.Farads),N(field.Volts),N(field.Charge),N(field.Joules)));
            return text.ToString();
        }
    }
    public sealed class WeightedDacFieldStep
    {
        public string Field { get; }
        public double Increment { get; }
        public double BackwardEulerDefect { get; }
        public double RightEndpointWork { get; }
        public double IdentityResidual => RightEndpointWork-Increment-BackwardEulerDefect;
        internal WeightedDacFieldStep(WeightedDacFieldRow previous,WeightedDacFieldRow current)
        {
            if(previous.Field!=current.Field||previous.Farads!=current.Farads) throw new ArgumentException("Exact unchanged capacitor identity required.");
            Field=current.Field;
            Increment=current.Joules-previous.Joules;
            double difference=current.Volts-previous.Volts;
            BackwardEulerDefect=.5*current.Farads*difference*difference;
            RightEndpointWork=current.Volts*current.Farads*difference;
        }
    }
    public sealed class WeightedDacFieldReview
    {
        public IReadOnlyList<WeightedDacFieldStep> Fields { get; }
        public double EndpointObservationDifference { get; }
        public double IncrementObservationDifference { get; }
        public double DefectObservationDifference { get; }
        public WeightedDacFieldReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(endpoint<1) throw new ArgumentException("Actual noninitial capacitor interval required.");
            var before=new WeightedDacFieldInventory(run,component,endpoint-1);
            var after=new WeightedDacFieldInventory(run,component,endpoint);
            Fields=Array.AsReadOnly(after.Fields.Select((field,index)=>new WeightedDacFieldStep(before.Fields[index],field)).ToArray());
            var actual=run.Samples[endpoint];
            EndpointObservationDifference=after.Joules-actual.Observation(component,"weighted-dac.field-energy");
            IncrementObservationDifference=Fields.Sum(p=>p.Increment)-actual.Observation(component,"weighted-dac.field-increment");
            DefectObservationDifference=Fields.Sum(p=>p.BackwardEulerDefect)-actual.Observation(component,"weighted-dac.field-defect");
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent capacitor finite-increment identity review\n");
            foreach(var row in Fields) text.AppendLine(row.Field+" | field increment "+N(row.Increment)+" J | BE defect "+N(row.BackwardEulerDefect)+" J | right-endpoint work "+N(row.RightEndpointWork)+" J | algebra residual "+N(row.IdentityResidual)+" J");
            text.AppendLine("Independent inventory minus retained endpoint energy/increment/defect "+N(EndpointObservationDifference)+" / "+N(IncrementObservationDifference)+" / "+N(DefectObservationDifference)+" J");
            text.AppendLine("Every row is reconstructed without the constitutive evaluator from its two actual capacitor plate voltages and fixed C. The BE defect is nonnegative numerical field dissipation, not extra die heat or physical dielectric loss. This identity can hold even when the device equations have not converged; use actual gate residual, pin balance and solver acceptance separately.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("field,increment_J,BE_defect_J,right_endpoint_work_J,identity_residual_J\n");
            foreach(var row in Fields) text.AppendLine(string.Join(",",row.Field,N(row.Increment),N(row.BackwardEulerDefect),N(row.RightEndpointWork),N(row.IdentityResidual)));
            return text.ToString();
        }
    }
}
