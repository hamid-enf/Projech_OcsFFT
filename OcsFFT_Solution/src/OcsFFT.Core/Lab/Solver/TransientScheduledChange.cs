using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>A predetermined constitutive change, not a UI timer callback.
    /// Storage elements cannot be replaced. Finite resistor replacements model
    /// switch on/off resistance; this is not an ideal topology-changing switch.
    /// The boundary sample is left-sided; the new law applies to the interval
    /// immediately after it, preserving capacitor voltage and inductor current.</summary>
    public sealed class TransientScheduledChange
    {
        private readonly LabElement _replacement;
        public string Id { get; }
        public double TimeSeconds { get; }
        public ComponentInstanceId Owner { get { return _replacement.Owner; } }
        public ElementKind Kind { get { return _replacement.Kind; } }
        public string Description { get; }
        public TransientScheduledChange(string id,double timeSeconds,LabElement replacement,string description="")
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>160) throw new ArgumentException("A scheduled change needs a nonempty ID of at most 160 characters.");
            if(!double.IsFinite(timeSeconds)||timeSeconds<0) throw new ArgumentException("Event time must be finite nonnegative physical seconds.");
            if(replacement==null) throw new ArgumentNullException(nameof(replacement));
            if(replacement.Kind!=ElementKind.Resistor&&replacement.Kind!=ElementKind.VoltageSource&&replacement.Kind!=ElementKind.CurrentSource)
                throw new ArgumentException("Only finite resistor and independent source laws may change; storage replacement would destroy state.");
            if(replacement.Kind==ElementKind.Resistor&&replacement.Primary.Typ<=0)
                throw new ArgumentException("Scheduled switch resistance must be finite and strictly positive; no hidden ideal short/open topology conversion.");
            if(description!=null&&description.Length>4096) throw new ArgumentException("Event description exceeds 4096 characters.");
            Id=id; TimeSeconds=timeSeconds; Description=description??""; _replacement=Copy(replacement);
        }
        internal LabElement Replacement() { return Copy(_replacement); }
        internal static LabElement Copy(LabElement source)
        { return new LabElement(source.Owner,source.Kind,source.NetA,source.NetB,CopyParameter(source.Primary),CopyParameter(source.Source),CopyParameter(source.SeriesResistance)); }
        private static ParameterSpec CopyParameter(ParameterSpec source)
        {
            if(source==null) return null;
            var copy=new ParameterSpec(source.Name,source.Unit,source.Min,source.Typ,source.Max,source.Provenance);
            if(source.Validity!=null) copy.ValidWithin(source.Validity.Min,source.Validity.Max);
            if(source.FrequencyValidity!=null) copy.ValidWithinFrequency(source.FrequencyValidity.Min.Value,source.FrequencyValidity.Max.Value);
            return copy;
        }
    }
    /// <summary>Immutable acknowledgement. Boundary time differs from the first
    /// accepted sample using the new law; neither implies a DC reinitialization.</summary>
    public sealed class TransientEventReceipt
    {
        public string Id { get; }
        public double BoundarySeconds { get; }
        public double FirstAcceptedSampleSeconds { get; }
        public ComponentInstanceId Owner { get; }
        public ElementKind Kind { get; }
        public string Description { get; }
        public TransientScheduleEntry AppliedLaw { get; }
        internal TransientEventReceipt(TransientScheduledChange change,double acceptedTime)
        {
            if(change==null||!double.IsFinite(acceptedTime)||acceptedTime<=change.TimeSeconds)
                throw new ArgumentException("An applied-law receipt requires a later accepted sample than its left-sided boundary.");
            AppliedLaw=TransientScheduleEntry.FromChange(change);
            Id=change.Id; BoundarySeconds=change.TimeSeconds; FirstAcceptedSampleSeconds=acceptedTime;
            Owner=change.Owner; Kind=change.Kind; Description=change.Description;
        }
    }
}
