using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldFieldRow
    {
        public string Field { get; }
        public double Farads { get; }
        public double Volts { get; }
        public double Charge => Farads*Volts;
        public double Joules => .5*Farads*Volts*Volts;
        internal TrackHoldFieldRow(string field,double farads,double volts)
        {
            Field=field;
            Farads=farads;
            Volts=volts;
        }
    }
    public sealed class TrackHoldFieldInventory
    {
        public IReadOnlyList<TrackHoldFieldRow> Fields { get; }
        public double Seconds { get; }
        public int Endpoint { get; }
        public double Joules => Fields.Sum(p=>p.Joules);
        public TrackHoldFieldInventory(PhysicalAssemblyRun run,string component,int endpoint=0)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained field-inventory endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.TrackHold??throw new ArgumentException("Independent dielectric track/hold required.");
            var point=run.Samples[endpoint];
            Endpoint=endpoint;
            Seconds=point.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double gate=point.State(run.Layout,part,TrackHoldModel.Gate),absorption=point.State(run.Layout,part,TrackHoldModel.Absorption);
            var fields=new List<TrackHoldFieldRow> {
                new TrackHoldFieldRow("gate.base",m.V("gateFarads"),gate),
                new TrackHoldFieldRow("gate.hold",m.V("feedthroughFarads"),gate-V("H")),
                new TrackHoldFieldRow("gate.input",m.V("feedthroughFarads"),gate-V("IN")),
                new TrackHoldFieldRow("hold",m.V("holdFarads"),V("H")),
                new TrackHoldFieldRow("absorption",m.V("absorptionFarads"),absorption)
            };
            foreach(string pin in TrackHoldModel.Pins.Where(p=>p!="VDD"&&p!="VSS")) fields.Add(new TrackHoldFieldRow("pin."+pin,m.V("pinFarads"),V(pin)));
            Fields=fields.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent track/hold capacitor inventory at #"+Endpoint+" / "+N(Seconds)+" s\n");
            foreach(var f in Fields) text.AppendLine(f.Field+" | "+N(f.Farads)+" F | "+N(f.Volts)+" V | signed plate "+N(f.Charge)+" C | stored "+N(f.Joules)+" J");
            text.AppendLine("Total electrical field "+N(Joules)+" J. The H hold C and its declared pin C are distinct parallel fields and both appear exactly once. Absorption C is behind a finite resistor and can retain a different voltage. This inventory reads states directly, not the stamping evaluator. Initialization is stored inventory, never accepted source work. Geometry is explanatory, not capacitance extraction.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,field,farads,volts,plate_C,field_J\n");
            foreach(var f in Fields) text.AppendLine(string.Join(",",Endpoint,N(Seconds),f.Field,N(f.Farads),N(f.Volts),N(f.Charge),N(f.Joules)));
            return text.ToString();
        }
    }
    public sealed class TrackHoldFieldStep
    {
        public string Field { get; }
        public double Increment { get; }
        public double Defect { get; }
        public double Work { get; }
        public double Identity => Work-Increment-Defect;
        internal TrackHoldFieldStep(TrackHoldFieldRow before,TrackHoldFieldRow after)
        {
            if(before.Field!=after.Field||before.Farads!=after.Farads) throw new ArgumentException("Exact unchanged capacitor identity required.");
            Field=after.Field;
            Increment=after.Joules-before.Joules;
            Defect=.5*after.Farads*(after.Volts-before.Volts)*(after.Volts-before.Volts);
            Work=after.Volts*after.Farads*(after.Volts-before.Volts);
        }
    }
    public sealed class TrackHoldFieldReview
    {
        public IReadOnlyList<TrackHoldFieldStep> Fields { get; }
        public double RetainedEnergyDifference { get; }
        public double RetainedIncrementDifference { get; }
        public double RetainedDefectDifference { get; }
        public TrackHoldFieldReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(endpoint<1) throw new ArgumentException("Accepted noninitial capacitor interval required.");
            var before=new TrackHoldFieldInventory(run,component,endpoint-1);
            var after=new TrackHoldFieldInventory(run,component,endpoint);
            Fields=Array.AsReadOnly(after.Fields.Select((f,i)=>new TrackHoldFieldStep(before.Fields[i],f)).ToArray());
            var point=run.Samples[endpoint];
            RetainedEnergyDifference=after.Joules-point.Observation(component,"track-hold.field-energy");
            RetainedIncrementDifference=Fields.Sum(p=>p.Increment)-point.Observation(component,"track-hold.field-increment");
            RetainedDefectDifference=Fields.Sum(p=>p.Defect)-point.Observation(component,"track-hold.field-defect");
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent finite-increment field identities\n");
            foreach(var f in Fields) text.AppendLine(f.Field+" | field/BE "+N(f.Increment)+" / "+N(f.Defect)+" J | endpoint work "+N(f.Work)+" J | identity "+N(f.Identity)+" J");
            text.AppendLine("Direct minus retained energy/increment/defect "+N(RetainedEnergyDifference)+" / "+N(RetainedIncrementDifference)+" / "+N(RetainedDefectDifference)+" J");
            text.AppendLine("Two-plate endpoint voltages are reconstructed independently without the constitutive evaluator. The capacitor identity can hold even with unconverged device KCL; consult accepted solver and internal gate/dielectric residuals separately. Positive numerical BE defect is not extra dielectric loss or die heat; the explicit absorption resistor already accounts its physical dissipation.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("field,increment_J,BE_defect_J,endpoint_work_J,identity_J\n");
            foreach(var f in Fields) text.AppendLine(string.Join(",",f.Field,N(f.Increment),N(f.Defect),N(f.Work),N(f.Identity)));
            return text.ToString();
        }
    }
}
