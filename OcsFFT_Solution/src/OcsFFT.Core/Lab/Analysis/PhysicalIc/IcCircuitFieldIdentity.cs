using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitFieldRow
    {
        public string Pin { get; }
        public double CurrentVolts { get; }
        public double PreviousVolts { get; }
        public double ChargeIncrement { get; }
        public double FieldIncrement { get; }
        public double RightEndpointWork { get; }
        public double Defect { get; }
        public double IdentityResidual => RightEndpointWork-FieldIncrement-Defect;
        internal IcCircuitFieldRow(string pin,double c,double voltage,double previous)
        {
            Pin=pin;
            CurrentVolts=voltage;
            PreviousVolts=previous;
            ChargeIncrement=c*(voltage-previous);
            FieldIncrement=.5*c*(voltage*voltage-previous*previous);
            RightEndpointWork=voltage*ChargeIncrement;
            Defect=.5*c*(voltage-previous)*(voltage-previous);
        }
    }
    public sealed class IcCircuitFieldIdentity
    {
        public IReadOnlyList<IcCircuitFieldRow> Rows { get; }
        public double RetainedIncrementDifference { get; }
        public double RetainedDefectDifference { get; }
        public IcCircuitFieldIdentity(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial accepted IC field interval required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.GeneralIc??throw new ArgumentException("Actual general IC required.");
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            Rows=Array.AsReadOnly(m.Pins.Where(p=>p!="VDD"&&p!="VSS").Select(pin=>new IcCircuitFieldRow(pin,m.V("pinCapacitance"),
                point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")],previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")])).ToArray());
            RetainedIncrementDifference=Rows.Sum(p=>p.FieldIncrement)-(point.Observation(component,"general-ic.pin-capacitor-stored")-point.Observation(component,"general-ic.pin-capacitor-previous"));
            RetainedDefectDifference=Rows.Sum(p=>p.Defect)-point.Observation(component,"general-ic.pin-capacitor-defect");
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual pin capacitor finite-increment identities\n");
            foreach(var row in Rows) text.AppendLine(row.Pin+" | old/new "+N(row.PreviousVolts)+" / "+N(row.CurrentVolts)+" V | delta Q "+N(row.ChargeIncrement)+" C | field/BE "+N(row.FieldIncrement)+" / "+N(row.Defect)+" J | endpoint work "+N(row.RightEndpointWork)+" J | identity "+N(row.IdentityResidual)+" J");
            text.AppendLine("Independent minus retained increment/defect "+N(RetainedIncrementDifference)+" / "+N(RetainedDefectDifference)+" J");
            text.AppendLine("This calculation reads actual pin voltages and the declared C directly; it does not call GeneralIcInterval or stamp reconstruction. The algebra identity holds for any two finite voltages and therefore is not solver-convergence proof. BE defect is numerical field dissipation, not physical junction heat. VDD storage is absent from this declared law; omitted real parasitics are not inferred from the graphic body.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,previous_V,current_V,charge_increment_C,field_increment_J,right_endpoint_J,BE_defect_J,identity_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Pin,N(p.PreviousVolts),N(p.CurrentVolts),N(p.ChargeIncrement),N(p.FieldIncrement),N(p.RightEndpointWork),N(p.Defect),N(p.IdentityResidual)));
            return text.ToString();
        }
    }
}
