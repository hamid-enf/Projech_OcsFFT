using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public static class IcCandidateCatalog
    {
        public const string Resource="Enf.OcsFFT.IcCandidates.json";
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Scope { get; set; }
            public required List<Source> Sources { get; set; }
            public required List<Candidate> Candidates { get; set; }
        }
        public sealed class Source
        {
            public required string Id { get; set; }
            public required string Manufacturer { get; set; }
            public required string Url { get; set; }
            public required string Note { get; set; }
        }
        public sealed class Candidate
        {
            public required string Id { get; set; }
            public required string PartNumber { get; set; }
            public required string Manufacturer { get; set; }
            public required string Category { get; set; }
            public required string Family { get; set; }
            public required string SourceId { get; set; }
            public required string Priority { get; set; }
            public required string IntendedUse { get; set; }
            public required List<string> Notes { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {WriteIndented=true,MaxDepth=10,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
        public static IcLibrary LoadEmbedded()
        {
            using var stream=typeof(IcCandidateCatalog).Assembly.GetManifestResourceStream(Resource)??throw new ArgumentException("Missing explicit IC candidate resource; an empty library is not a successful load.");
            using var reader=new StreamReader(stream);
            return Read(reader.ReadToEnd());
        }
        public static IcLibrary Read(string json)
        {
            if(string.IsNullOrWhiteSpace(json)||json.Length>2097152) throw new ArgumentException("Bounded nonempty data-driven candidate catalog required.");
            try
            {
                using(var parsed=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=10})) Unique(parsed.RootElement);
                var r=JsonSerializer.Deserialize<Record>(json,Options)??throw new ArgumentException("Missing candidate catalog.");
                if(r.Version!=1||r.Scope!="power-management-and-general-ic-candidates") throw new ArgumentException("Unknown candidate catalog version/scope.");
                var sources=IcGuard.Inventory(r.Sources,1000,p=>p.Id);
                var candidates=IcGuard.Inventory(r.Candidates,4000,p=>p.Id);
                if(candidates.Length==0) throw new ArgumentException("Empty proposed part inventory is not this development scope.");
                foreach(var source in sources)
                {
                    IcGuard.Text(source.Note,3000,false);
                    if(!IsManufacturerHost(source.Manufacturer,source.Url)) throw new ArgumentException("Candidate sources must use retained original manufacturer hosts, not retailer images, aggregators or arbitrary cross-manufacturer substitutions.");
                }
                if(candidates.Select(c=>c.Manufacturer+"/"+c.PartNumber).Distinct(StringComparer.Ordinal).Count()!=candidates.Length) throw new ArgumentException("Duplicate manufacturer/part identities are not distinct catalog coverage; bind multiple packages to one part profile instead.");
                var documents=sources.Select(p=>new IcDocument(p.Id,p.Manufacturer,p.Url,"","","","",IcEvidenceState.Unknown)).ToArray();
                var parts=new List<IcCatalogEntry>();
                foreach(var c in candidates)
                {
                    if(!Enum.TryParse<IcCategory>(c.Category,out var category)||!Enum.IsDefined(category)||category.ToString()!=c.Category) throw new ArgumentException("Unknown exact category name.");
                    if(!new[] {"VeryHigh","High","Medium"}.Contains(c.Priority,StringComparer.Ordinal)) throw new ArgumentException("Explicit supported development priority required.");
                    var source=sources.SingleOrDefault(p=>p.Id==c.SourceId)??throw new ArgumentException("Candidate needs an explicit retained manufacturer source target.");
                    if(source.Manufacturer!=c.Manufacturer) throw new ArgumentException("Candidate manufacturer/source conflict; clones cannot share profiles by part-name similarity.");
                    var notes=c.Notes?.ToList()??throw new ArgumentException("Explicit candidate limitations required.");
                    notes.Add("Development priority: "+c.Priority+". Source is a user-provided/manufacturer-domain research target, NOT a retrieved/verified datasheet, lifecycle claim or specification.");
                    notes.Add(source.Note);
                    notes.Add("Candidate only: package-specific ordering code, document revision/pages/test conditions, lifecycle, geometry, pinout, model adapter and validation remain Unknown. Searchability does not mean circuit placement or engineering qualification.");
                    parts.Add(new IcCatalogEntry(c.Id,c.Manufacturer,c.PartNumber,category,c.Family,IcComponentType.IntegratedCircuit,c.IntendedUse,IcLifecycle.Unknown,null,new[] {source.Id},Array.Empty<string>(),Array.Empty<string>(),IcRequiredSpecifications.Unknown(category,c.Family),Array.Empty<IcCurve>(),notes));
                }
                return new IcLibrary(documents,Array.Empty<IcPackageGeometry>(),Array.Empty<IcPinout>(),Array.Empty<IcModelReference>(),parts,Array.Empty<IcValidationRecord>());
            }
            catch(JsonException ex) {throw new ArgumentException("Malformed/incomplete strict candidate catalog; no partial source/part inventory adopted.",ex);}
        }
        public static bool IsManufacturerHost(string manufacturer,string url)
        {
            IcGuard.Https(url);
            string host=new Uri(url).IdnHost;
            string expected=manufacturer switch {
                "Texas Instruments"=>"ti.com",
                "STMicroelectronics"=>"st.com",
                "Microchip Technology"=>"microchip.com",
                "Analog Devices"=>"analog.com",
                "onsemi"=>"onsemi.com",
                "Winbond"=>"winbond.com",
                "Infineon"=>"infineon.com",
                "Allegro MicroSystems"=>"allegromicro.com",
                "ISSI"=>"issi.com",
                "Alliance Memory"=>"alliancememory.com",
                "Diodes Incorporated"=>"diodes.com",
                _=>null
            };
            return expected!=null&&(host==expected||host.EndsWith("."+expected,StringComparison.OrdinalIgnoreCase));
        }
        public static string WriteTemplate(string original)
        {
            Read(original);
            var r=JsonSerializer.Deserialize<Record>(original,Options);
            return JsonSerializer.Serialize(r,Options);
        }
        internal static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name)) throw new ArgumentException("Duplicate retained field: "+property.Name);
                    Unique(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array) foreach(var child in element.EnumerateArray()) Unique(child);
        }
    }
    public static class IcRequiredSpecifications
    {
        public static IReadOnlyDictionary<string,string> Inventory(IcCategory category,string family)
        {
            IcGuard.Enum(category);
            IcGuard.Id(family);
            var values=new Dictionary<string,string>(StringComparer.Ordinal);
            void Add(string unit,params string[] keys)
            {
                foreach(string key in keys) values.Add(key,unit);
            }
            Add("V","supply-minimum","supply-maximum");
            Add("K","junction-minimum","junction-maximum");
            Add("K/W","junction-to-ambient","junction-to-case");
            Add("A","quiescent-current");
            if(category==IcCategory.LinearRegulator)
            {
                Add("V","output-voltage","dropout","line-regulation","load-regulation","output-noise");
                Add("A","output-current","ground-current","current-limit","reverse-current");
                Add("1","output-accuracy");
                Add("s","startup-time","load-transient-settling");
                Add("K","thermal-shutdown","thermal-restart");
                Add("F","output-capacitance-minimum","output-capacitance-maximum");
                Add("ohm","output-esr-minimum","output-esr-maximum");
                Add("dB","psrr-at-stated-frequency");
            }
            else if(category==IcCategory.SwitchingRegulator)
            {
                Add("V","output-minimum","output-maximum","feedback-reference","output-ripple","uvlo-on","uvlo-off","startup-voltage","diode-forward-voltage");
                Add("A","output-current","switch-current-limit","peak-switch-current","inductor-current-ripple");
                Add("Hz","switching-frequency","maximum-switching-frequency");
                Add("1","maximum-duty-cycle","efficiency-at-stated-load");
                Add("ohm","integrated-switch-on-resistance");
                Add("s","soft-start-time","rise-time","fall-time","dead-time","reverse-recovery","hiccup-retry");
                Add("W","switching-loss","conduction-loss");
                Add("K","thermal-shutdown");
            }
            else
            {
                Add("V","logic-input-low-maximum","logic-input-high-minimum","output-low-maximum","output-high-minimum","input-range-minimum","input-range-maximum");
                Add("A","output-sink-current","output-source-current","input-leakage");
                Add("s","propagation-delay","startup-time");
                Add("Hz","maximum-clock-frequency","bandwidth");
                switch(family)
                {
                    case "timer":
                        Add("V","trigger-threshold","threshold-input","reset-threshold");
                        Add("A","discharge-current");
                        Add("1","timing-accuracy","duty-cycle");
                        break;
                    case "comparator":
                        Add("V","input-offset","common-mode-minimum","common-mode-maximum","hysteresis","output-saturation");
                        Add("A","input-bias-current");
                        break;
                    case "analog-switch":
                        Add("ohm","on-resistance");
                        Add("F","channel-capacitance");
                        Add("C","charge-injection");
                        Add("dB","crosstalk");
                        break;
                    case "adc":
                    case "dac":
                        Add("bit","resolution","enob");
                        Add("LSB","inl","dnl");
                        Add("V","reference-voltage");
                        Add("s","acquisition-time","conversion-time","settling-time");
                        Add("Hz","sample-or-update-rate");
                        Add("dB","snr");
                        Add("ohm","input-impedance","output-impedance");
                        break;
                    case "motor-driver":
                        Add("V","motor-voltage-minimum","motor-voltage-maximum","output-voltage-drop");
                        Add("A","continuous-output-current","peak-output-current","current-regulation");
                        Add("ohm","bridge-on-resistance");
                        Add("1","microstepping-resolution");
                        Add("Hz","pwm-frequency");
                        break;
                    case "rs232":
                    case "rs485":
                    case "can":
                        Add("V","differential-output","receiver-threshold","bus-common-mode-minimum","bus-common-mode-maximum","esd-test-voltage");
                        Add("bit/s","data-rate");
                        Add("ohm","termination","bus-input-resistance");
                        break;
                    case "memory":
                        Add("bit","capacity","data-width","address-width");
                        Add("byte","page-size","erase-block-size");
                        Add("s","write-cycle-time","data-retention");
                        Add("cycle","endurance");
                        Add("A","read-current","write-current");
                        break;
                    case "reference":
                        Add("V","reference-voltage","output-noise");
                        Add("1","initial-accuracy");
                        Add("1/K","temperature-coefficient");
                        Add("ohm","dynamic-impedance");
                        Add("A","cathode-minimum","cathode-maximum");
                        break;
                    case "audio":
                        Add("W","output-power");
                        Add("ohm","load-impedance","input-impedance");
                        Add("1","voltage-gain","thd-plus-noise");
                        Add("dB","psrr");
                        break;
                }
            }
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(values);
        }
        public static IReadOnlyList<IcSpecification> Unknown(IcCategory category,string family)
            => Array.AsReadOnly(Inventory(category,family).Select(p=>new IcSpecification(p.Key,p.Value,null,null,null,IcEvidenceState.Unknown,"Not extracted from an exact official datasheet revision/test condition. No typical value or educational coefficient is substituted.",null)).ToArray());
    }
}
