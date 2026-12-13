using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum BenchStaticObservationOutcome
    {
        Inconclusive,
        ObservedViolation,
        StaticPointWithinLimits
    }

    /// <summary>A user-defined bound on one explicitly pinned static DC value.
    /// There is deliberately no timestamp, cadence, transient rule or history.</summary>
    public sealed class BenchStaticObservation
    {
        public BenchElectricalVisualSelection Selection { get; }
        public BenchObservedQuantity Quantity { get; }
        public string Name { get; }
        public string Basis { get; }
        public string RequiredOrientation { get; }
        public string Unit { get { return Quantity==BenchObservedQuantity.Voltage?"V":"A"; } }
        public double LowerLimit { get; }
        public double UpperLimit { get; }
        public double? Value { get; }
        public double? LowerMargin { get; }
        public double? UpperMargin { get; }
        public BenchObservationPointState State { get; }
        public BenchStaticObservationOutcome Outcome { get; }
        public IReadOnlyList<string> Qualifications { get; }
        public string Summary { get; }

        public BenchStaticObservation(BenchElectricalVisualSelection selection,BenchObservedQuantity quantity,
            string name,string basis,string requiredOrientation,double lower,double upper)
        {
            Selection=selection??throw new ArgumentNullException(nameof(selection));
            if(!selection.Frame.IsStaticOperatingPoint)
                throw new ArgumentException("Static DC checking requires an original static operating-point selection; transient endpoints cannot be relabeled DC.");
            if(!Enum.IsDefined(typeof(BenchObservedQuantity),quantity))
                throw new ArgumentException("Choose an explicit voltage or current quantity.");
            Name=Text(name,"Name",120);
            Basis=Text(basis,"Limit basis",800);
            RequiredOrientation=Text(requiredOrientation,"Terminal orientation",500);
            if(!double.IsFinite(lower)||!double.IsFinite(upper)||lower>upper)
                throw new ArgumentException("Static limits must be explicit finite signed lower/upper values in order.");
            Quantity=quantity;
            LowerLimit=lower;
            UpperLimit=upper;
            Value=quantity==BenchObservedQuantity.Voltage?selection.Item.VoltageVolts:selection.Item.CurrentAmps;
            var qualifications=new List<string>();
            if(selection.Frame.MissingItems>0)
                qualifications.Add("Other display targets are unavailable; this check covers only the explicitly selected target.");
            if(selection.Frame.OmittedByLimit>0)
                qualifications.Add("The display frame omitted targets by its inventory bound; this is not full-circuit coverage.");
            qualifications.Add("One static selected value only; no accepted elapsed time, repeated samples, animation motion, dynamic stability or settling assertion.");
            qualifications.Add("User-provided signed limits, not verified manufacturer operating/absolute-maximum ratings or calibrated instrument uncertainty.");
            if(selection.Item.Orientation!=requiredOrientation)
            {
                State=BenchObservationPointState.OrientationMismatch;
                Outcome=BenchStaticObservationOutcome.Inconclusive;
                qualifications.Add("Required orientation differs from the pinned original orientation; no automatic sign reversal.");
            }
            else if(!Value.HasValue)
            {
                State=BenchObservationPointState.QuantityUnknown;
                Outcome=BenchStaticObservationOutcome.Inconclusive;
                qualifications.Add("The requested static quantity is unavailable; unknown does not satisfy zero-valued limits.");
            }
            else
            {
                LowerMargin=Difference(Value.Value,lower);
                UpperMargin=Difference(upper,Value.Value);
                if(Value.Value<lower)
                {
                    State=BenchObservationPointState.BelowLimit;
                    Outcome=BenchStaticObservationOutcome.ObservedViolation;
                }
                else if(Value.Value>upper)
                {
                    State=BenchObservationPointState.AboveLimit;
                    Outcome=BenchStaticObservationOutcome.ObservedViolation;
                }
                else
                {
                    State=BenchObservationPointState.WithinLimits;
                    Outcome=BenchStaticObservationOutcome.StaticPointWithinLimits;
                }
            }
            Qualifications=qualifications.AsReadOnly();
            Summary=Outcome+" · static DC · "+selection.Item.TargetKind+" "+selection.Item.Id+" · "+quantity
                +" = "+N(Value)+" "+Unit+" · no timestamp, waveform or whole-circuit pass.";
        }

        private static string Text(string value,string label,int maximum)
        {
            if(string.IsNullOrWhiteSpace(value)||value.Length>maximum)
                throw new ArgumentException(label+" must be explicit and bounded.");
            foreach(char c in value)
            {
                if(char.IsControl(c))
                    throw new ArgumentException(label+" contains a control character.");
            }
            return value;
        }

        private static double? Difference(double left,double right)
        {
            double result=left-right;
            return double.IsFinite(result)?result:null;
        }

        private static string N(double? value)
        {
            return value?.ToString("G17",CultureInfo.InvariantCulture)??"unavailable";
        }

        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(Summary);
            text.Append("Explicit check name: ").AppendLine(Name);
            text.Append("User-supplied basis: ").AppendLine(Basis);
            text.Append("Required orientation: ").AppendLine(RequiredOrientation);
            text.Append("Original orientation: ").AppendLine(Selection.Item.Orientation);
            text.Append("Inclusive lower: ").Append(N(LowerLimit)).Append(' ').AppendLine(Unit);
            text.Append("Inclusive upper: ").Append(N(UpperLimit)).Append(' ').AppendLine(Unit);
            text.Append("Signed value − lower: ").Append(N(LowerMargin)).Append(' ').AppendLine(Unit);
            text.Append("Signed upper − value: ").Append(N(UpperMargin)).Append(' ').AppendLine(Unit);
            foreach(string qualification in Qualifications)
                text.Append("QUALIFICATION: ").AppendLine(qualification);
            text.AppendLine();
            text.AppendLine("PINNED ORIGINAL VALUE AND DISPLAY QUALIFICATIONS");
            text.AppendLine(Selection.ToText());
            text.AppendLine("Checking does not rerun DC, advance the shared clock, acquire a scope record, stamp a solver element, infer a part number, change graphics preferences or modify the selected wire/circuit dock. No temperature, lifetime, transient peak or hardware verification follows from this single point.");
            return text.ToString();
        }

        public string Json()
        {
            return JsonSerializer.Serialize(new
            {
                schemaVersion=1,
                evidenceKind="one_original_static_dc_point",
                name=Name,
                basis=Basis,
                targetKind=Selection.Item.TargetKind.ToString(),
                targetId=Selection.Item.Id,
                requiredOrientation=RequiredOrientation,
                originalOrientation=Selection.Item.Orientation,
                quantity=Quantity.ToString(),
                unit=Unit,
                lowerLimit=LowerLimit,
                upperLimit=UpperLimit,
                value=Value,
                lowerMargin=LowerMargin,
                upperMargin=UpperMargin,
                state=State.ToString(),
                outcome=Outcome.ToString(),
                acceptedPhysicalSeconds=(double?)null,
                symbolicPhase=(double?)null,
                originalVoltageVolts=Selection.Item.VoltageVolts,
                originalCurrentAmps=Selection.Item.CurrentAmps,
                originalQualification=Selection.Item.Qualification,
                qualifications=Qualifications,
                fullCircuitPass=false,
                continuousSignalPass=false,
                manufacturerVerified=false,
                hardwarePass=false,
                solverOrClockModified=false
            },new JsonSerializerOptions {WriteIndented=true});
        }

        public IReadOnlyDictionary<string,string> Export()
        {
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal);
            files.Add("static-point-check.txt",ToText());
            files.Add("static-point-check.json",Json());
            foreach(var file in BenchElectricalVisualExport.Create(Selection.Frame))
                files.Add("pinned-static-frame/"+file.Key,file.Value);
            files.Add("README.txt","One pinned accepted static DC value compared to explicit user limits.\n"
                +"No timestamp, moving phase, transient samples, waveform, continuous-signal/full-circuit/hardware pass or manufacturer verification.\n"
                +"The full pinned presentation frame is included for context, not as an assertion that every target was checked. Source/probe configuration and a reproducible project fingerprint are not supplied by this single-point check.\n");
            return new ReadOnlyDictionary<string,string>(files);
        }
    }
}
