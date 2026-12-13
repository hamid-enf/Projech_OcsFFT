using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum BenchObservedQuantity
    {
        Voltage,
        Current
    }

    /// <summary>Explicit user limits on original display publications only.
    /// This is never a continuous-signal, solver-step or manufacturer test.</summary>
    public sealed class BenchObservationRule
    {
        public const int MaximumJsonCharacters=32768;
        public string Name { get; }
        public string Basis { get; }
        public BenchVisualTargetKind TargetKind { get; }
        public string TargetId { get; }
        public string Orientation { get; }
        public BenchObservedQuantity Quantity { get; }
        public string Unit { get { return Quantity==BenchObservedQuantity.Voltage?"V":"A"; } }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double LowerLimit { get; }
        public double UpperLimit { get; }
        public int MinimumKnownSamples { get; }
        public double MaximumPublicationGapSeconds { get; }
        public string Json { get; }
        public string Sha256 { get; }

        public BenchObservationRule(string name,string basis,BenchVisualTargetKind kind,string id,string orientation,
            BenchObservedQuantity quantity,double start,double end,double lower,double upper,int minimumKnown,double maximumGap)
        {
            Name=RequiredText(name,"Rule name",120);
            Basis=RequiredText(basis,"Explicit limit basis",800);
            TargetId=RequiredText(id,"Target identity",200);
            Orientation=RequiredText(orientation,"Terminal orientation",500);
            if(!Enum.IsDefined(typeof(BenchVisualTargetKind),kind))
                throw new ArgumentException("Unknown target kind; no component/lead guess is made.");
            if(!Enum.IsDefined(typeof(BenchObservedQuantity),quantity))
                throw new ArgumentException("Observation quantity must be voltage or current.");
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<0||end<=start)
                throw new ArgumentException("Choose an explicit finite nonnegative accepted-time interval with end greater than start.");
            if(!double.IsFinite(lower)||!double.IsFinite(upper)||lower>upper)
                throw new ArgumentException("Explicit signed lower/upper limits must be finite and ordered.");
            if(minimumKnown<2||minimumKnown>BenchElectricalVisualHistory.Capacity)
                throw new ArgumentException("Minimum original known publications must be between 2 and the history capacity (128).");
            if(!double.IsFinite(maximumGap)||maximumGap<=0)
                throw new ArgumentException("Maximum display-publication gap must be explicit, finite and positive.");
            TargetKind=kind;
            Quantity=quantity;
            StartSeconds=start;
            EndSeconds=end;
            LowerLimit=lower;
            UpperLimit=upper;
            MinimumKnownSamples=minimumKnown;
            MaximumPublicationGapSeconds=maximumGap;
            Json=JsonSerializer.Serialize(new
            {
                schemaVersion=1,
                name=Name,
                basis=Basis,
                targetKind=TargetKind.ToString(),
                targetId=TargetId,
                orientation=Orientation,
                quantity=Quantity.ToString(),
                unit=Unit,
                startSeconds=StartSeconds,
                endSeconds=EndSeconds,
                lowerLimit=LowerLimit,
                upperLimit=UpperLimit,
                minimumKnownSamples=MinimumKnownSamples,
                maximumPublicationGapSeconds=MaximumPublicationGapSeconds
            },new JsonSerializerOptions {WriteIndented=true});
            Sha256=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Json))).ToLowerInvariant();
        }

        public static BenchObservationRule Parse(string json)
        {
            if(string.IsNullOrWhiteSpace(json)||json.Length>MaximumJsonCharacters)
                throw new ArgumentException("Observation rule JSON must be nonempty and at most 32 Ki characters.");
            using(var document=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=8}))
            {
                var root=document.RootElement;
                ExactFields(root,"schemaVersion","name","basis","targetKind","targetId","orientation","quantity","unit",
                    "startSeconds","endSeconds","lowerLimit","upperLimit","minimumKnownSamples","maximumPublicationGapSeconds");
                if(root.GetProperty("schemaVersion").GetInt32()!=1)
                    throw new ArgumentException("Unsupported observation rule schema; no migration or inferred defaults.");
                string kindName=Text(root,"targetKind");
                string quantityName=Text(root,"quantity");
                if(!Enum.TryParse(kindName,false,out BenchVisualTargetKind kind)||kind.ToString()!=kindName)
                    throw new ArgumentException("Observation rule target kind must be an explicit named value.");
                if(!Enum.TryParse(quantityName,false,out BenchObservedQuantity quantity)||quantity.ToString()!=quantityName)
                    throw new ArgumentException("Observation rule quantity must be an explicit named value.");
                string expectedUnit=quantity==BenchObservedQuantity.Voltage?"V":"A";
                if(Text(root,"unit")!=expectedUnit)
                    throw new ArgumentException("Observation rule requires V for voltage or A for current; no automatic unit conversion.");
                return new BenchObservationRule(Text(root,"name"),Text(root,"basis"),kind,Text(root,"targetId"),Text(root,"orientation"),quantity,
                    Number(root,"startSeconds"),Number(root,"endSeconds"),Number(root,"lowerLimit"),Number(root,"upperLimit"),
                    root.GetProperty("minimumKnownSamples").GetInt32(),Number(root,"maximumPublicationGapSeconds"));
            }
        }

        public void RequireTarget(BenchElectricalTargetHistory history)
        {
            if(history==null) throw new ArgumentNullException(nameof(history));
            if(history.Kind!=TargetKind||history.Id!=TargetId)
                throw new ArgumentException("Rule target does not exactly match this pinned history. No selected-target substitution.");
        }

        private static void ExactFields(JsonElement root,params string[] names)
        {
            if(root.ValueKind!=JsonValueKind.Object)
                throw new ArgumentException("Observation rule must be a JSON object.");
            var allowed=new HashSet<string>(names,StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var property in root.EnumerateObject())
            {
                if(!allowed.Contains(property.Name)||!seen.Add(property.Name))
                    throw new ArgumentException("Unknown or duplicate observation rule field: "+property.Name);
            }
            if(seen.Count!=allowed.Count)
                throw new ArgumentException("All observation rule fields are required, including explicit units and coverage policy.");
        }

        private static string Text(JsonElement root,string name)
        {
            var value=root.GetProperty(name);
            if(value.ValueKind!=JsonValueKind.String)
                throw new ArgumentException("Observation rule text field required: "+name);
            return value.GetString();
        }

        private static double Number(JsonElement root,string name)
        {
            var value=root.GetProperty(name);
            if(value.ValueKind!=JsonValueKind.Number)
                throw new ArgumentException("Observation rule numeric field required: "+name);
            double number=value.GetDouble();
            if(!double.IsFinite(number))
                throw new ArgumentException("Observation rule number must be finite: "+name);
            return number;
        }

        private static string RequiredText(string value,string label,int maximum)
        {
            if(string.IsNullOrWhiteSpace(value)||value.Length>maximum)
                throw new ArgumentException(label+" must be explicit and within its length budget.");
            foreach(char c in value)
            {
                if(char.IsControl(c))
                    throw new ArgumentException(label+" must not contain control characters.");
            }
            return value;
        }

        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine("USER-DEFINED ORIGINAL PUBLICATION LIMITS — NOT A HARDWARE TEST");
            text.Append("Rule: ").AppendLine(Name);
            text.Append("Basis supplied by owner: ").AppendLine(Basis);
            text.Append("Exact target: ").Append(TargetKind).Append(" / ").AppendLine(TargetId);
            text.Append("Required orientation: ").AppendLine(Orientation);
            text.Append("Quantity: ").Append(Quantity).Append(" [").Append(Unit).AppendLine("]");
            text.Append("Inclusive accepted interval: ").Append(N(StartSeconds)).Append(" … ").Append(N(EndSeconds)).AppendLine(" s");
            text.Append("Inclusive signed limits: ").Append(N(LowerLimit)).Append(" … ").Append(N(UpperLimit)).Append(' ').AppendLine(Unit);
            text.Append("Minimum original known points: ").AppendLine(MinimumKnownSamples.ToString(CultureInfo.InvariantCulture));
            text.Append("Maximum permitted publication separation: ").Append(N(MaximumPublicationGapSeconds)).AppendLine(" s");
            text.Append("Normalized rule SHA-256: ").AppendLine(Sha256);
            text.AppendLine("No implicit tolerance, deadband, absolute-value transform, manufacturer specification, probe correction or interpolation is applied. An inclusive limit comparison is on the original signed numeric value, not color/arrow size or symbolic animation phase.");
            return text.ToString();
        }

        private static string N(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
