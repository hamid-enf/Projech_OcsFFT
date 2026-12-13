using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Immutable authoring view of an existing compiled primitive.
    /// Changes preserve both terminals and source impedance. This is not a
    /// component replacement API and cannot bypass a thermal material binding.</summary>
    public sealed class TransientScheduleTarget
    {
        private readonly LabElement _original;
        public ComponentInstanceId Owner { get; }
        public ElementKind Kind { get; }
        public NetId TerminalA { get; }
        public NetId TerminalB { get; }
        public string Unit { get; }
        public double CurrentValue { get; }
        public double? SeriesResistanceOhms { get; }
        public string RefusalReason { get; }
        public bool CanSchedule { get { return RefusalReason.Length==0; } }
        public string DisplayName
        {
            get { return Owner+" · "+Kind+" · "+CurrentValue.ToString("G7",CultureInfo.InvariantCulture)+" "+Unit+(CanSchedule?"":" · locked"); }
        }

        internal TransientScheduleTarget(LabElement original,string refusalReason)
        {
            _original=TransientScheduledChange.Copy(original??throw new ArgumentNullException(nameof(original)));
            Owner=original.Owner;
            Kind=original.Kind;
            TerminalA=original.NetA;
            TerminalB=original.NetB;
            Unit=Kind==ElementKind.Resistor?"ohm":Kind==ElementKind.VoltageSource?"V":"A";
            CurrentValue=Kind==ElementKind.Resistor?original.Primary.Typ:original.Source.Typ;
            SeriesResistanceOhms=original.SeriesResistance?.Typ;
            RefusalReason=refusalReason??"";
        }

        public TransientScheduledChange CreateChange(string id,double physicalSeconds,double value,string description="")
        {
            if(!CanSchedule) throw new ArgumentException(RefusalReason);
            if(!double.IsFinite(value)||(Kind==ElementKind.Resistor&&value<=0))
                throw new ArgumentException("Event value must be finite; switch resistance must be strictly positive.");
            var original=TransientScheduledChange.Copy(_original);
            var prior=Kind==ElementKind.Resistor?original.Primary:original.Source;
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit scheduled constitutive law; not a manufacturer-calibrated switching model");
            var parameter=ParameterSpec.Exact(prior.Name,prior.Unit,value,provenance);
            if(prior.Validity!=null) parameter.ValidWithin(prior.Validity.Min,prior.Validity.Max);
            if(prior.FrequencyValidity!=null)
                parameter.ValidWithinFrequency(prior.FrequencyValidity.Min.Value,prior.FrequencyValidity.Max.Value);
            var replacement=new LabElement(Owner,Kind,TerminalA,TerminalB,
                Kind==ElementKind.Resistor?parameter:null,Kind==ElementKind.Resistor?null:parameter,original.SeriesResistance);
            return new TransientScheduledChange(id,physicalSeconds,replacement,description);
        }

        public override string ToString() { return DisplayName; }
    }
}
