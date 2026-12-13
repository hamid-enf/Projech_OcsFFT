using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Owner-reviewed per-number extraction, never an independently
    /// authenticated manufacturer record. Carries actual supported coefficients
    /// and mechanical geometry together; no family-name substitution.</summary>
    public sealed partial class DiscreteSourceDefinition
    {
        public const int MaximumCharacters=65536;
        public string Json { get; }
        public string Sha256 { get; }
        public string Manufacturer { get; }
        public string PartNumber { get; }
        public string Identity { get { return Manufacturer+"|"+PartNumber; } }
        public string BaseDefinition { get; }
        public string Technology { get; }
        public string Conditions { get; }
        public string Limitations { get; }
        public DiscreteFamily Family { get; }
        public PartFootprint Footprint { get; }
        public string ElectricalUrl { get; }
        public string ElectricalSha256 { get; }
        public string ElectricalLocator { get; }
        public string MechanicalUrl { get; }
        public string MechanicalSha256 { get; }
        public string MechanicalLocator { get; }
        public string Permission { get; }
        public string Revision { get; }
        public bool ManufacturerAuthenticated { get { return false; } }
        private readonly double _minimum,_nominal,_maximum;
        private readonly double _emission,_seriesResistance;
        private readonly double[] _coefficients;
        private readonly bool _innerLeakage;

        private DiscreteSourceDefinition(string json,JsonElement root)
        {
            Json=json;
            Sha256=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
            Manufacturer=Text(root,"manufacturer",160);
            PartNumber=Text(root,"partNumber",120);
            if(Manufacturer.Contains('|')||PartNumber.Contains('|')) throw new ArgumentException("Reserved exact-identity separator is not allowed.");
            BaseDefinition=Text(root,"baseDefinition",120);
            var template=PartLibrary.Find(new ComponentDefinitionId(BaseDefinition));
            if(template==null||template.IsSource) throw new ArgumentException("Source part must name an existing supported discrete solver definition.");
            if(DiscreteJunctionDefaults.For(BaseDefinition)!=null)
                throw new ArgumentException("Source-definition schema 1 cannot encode an extended junction law. A forward-only extraction must not masquerade as a sourced Zener/TVS/photodiode.");
            Family=DiscretePartSelection.FamilyOf(template);
            Technology=Text(root,"technology",160);
            Conditions=Text(root,"conditions",1000);
            Limitations=Text(root,"limitations",1600);
            Revision=Text(root,"revision",120);
            Permission=Text(root,"permission",500);
            ReadSource(root.GetProperty("electricalSource"),out string eu,out string eh,out string el);
            ElectricalUrl=eu; ElectricalSha256=eh; ElectricalLocator=el;
            ReadSource(root.GetProperty("mechanicalSource"),out string mu,out string mh,out string ml);
            MechanicalUrl=mu; MechanicalSha256=mh; MechanicalLocator=ml;
            var geometry=root.GetProperty("geometry");
            Exact(geometry,"package","style","bodyLengthMm","bodyWidthMm","bodyHeightMm","placementPitchMm","leadDiameterMm");
            string styleName=Text(geometry,"style",60);
            if(!Enum.TryParse(styleName,false,out FootprintStyle style)||!Enum.IsDefined(typeof(FootprintStyle),style)||style.ToString()!=styleName)
                throw new ArgumentException("Choose an explicitly supported physical package style.");
            if(style!=template.Footprint.Style)
                throw new ArgumentException("Source package style must match the selected supported base renderer; no arbitrary renderer substitution.");
            Footprint=new PartFootprint(Text(geometry,"package",120),style,Dimension(geometry,"bodyLengthMm"),Dimension(geometry,"bodyWidthMm"),
                Dimension(geometry,"bodyHeightMm"),Dimension(geometry,"placementPitchMm"),Dimension(geometry,"leadDiameterMm"));
            if(style==FootprintStyle.Axial&&Footprint.BodyWidthM!=Footprint.BodyHeightM)
                throw new ArgumentException("Supported axial round-body renderer requires equal declared width and height.");
            if(Footprint.LeadDiameterM>=Math.Min(Footprint.BodyWidthM,Footprint.BodyHeightM))
                throw new ArgumentException("Declared leads must fit within the supported nominal body cross-section.");
            if(Footprint.IsSmdCarrier)
                throw new ArgumentException("Source-definition schema 1 cannot conflate a bare commercial SMD package with an educational carrier assembly.");
            if(style==FootprintStyle.Module)
                throw new ArgumentException("Equipment/module geometry is not a supported discrete source package.");
            if((style==FootprintStyle.RadialDisc||style==FootprintStyle.RadialCan||style==FootprintStyle.LedRadial||style==FootprintStyle.RadialDrum||style==FootprintStyle.Toroid)
                &&Footprint.BodyLengthM!=Footprint.BodyWidthM&&style!=FootprintStyle.RadialDisc)
                throw new ArgumentException("Supported rotational body renderer requires equal declared body length/width; ellipsoidal replacement is not inferred.");
            if(style==FootprintStyle.RadialDisc&&Footprint.BodyHeightM!=Footprint.BodyLengthM)
                throw new ArgumentException("A supported upright disc requires diameter = body length = body height.");
            if(!Footprint.AxialLeads&&Footprint.PinPitchM>Footprint.BodyLengthM)
                throw new ArgumentException("This radial renderer does not implement bent/formed leads outside the body envelope. Choose a supported package, not a fabricated pitch.");
            var electrical=root.GetProperty("electrical");
            Exact(electrical,"minimum","nominal","maximum","unit","emission","seriesResistance","passiveCoefficients","leakageAcrossPrimary");
            _minimum=Number(electrical,"minimum");
            _nominal=Number(electrical,"nominal");
            _maximum=Number(electrical,"maximum");
            string unit=Text(electrical,"unit",20);
            if(unit!=template.Unit||_minimum<=0||_minimum>_nominal||_nominal>_maximum)
                throw new ArgumentException("Explicit positive primary min/nominal/max in the supported base SI unit are required; no tolerance or unit conversion is inferred.");
            _emission=Number(electrical,"emission");
            _seriesResistance=Number(electrical,"seriesResistance");
            var leakage=electrical.GetProperty("leakageAcrossPrimary");
            if(leakage.ValueKind!=JsonValueKind.True&&leakage.ValueKind!=JsonValueKind.False)
                throw new ArgumentException("Leakage topology requires an explicit boolean.");
            _innerLeakage=leakage.GetBoolean();
            var coefficients=electrical.GetProperty("passiveCoefficients");
            Exact(coefficients,new List<string>(PassiveModel.Keys).ToArray());
            _coefficients=new double[PassiveModel.Keys.Count];
            for(int i=0;i<_coefficients.Length;i++) _coefficients[i]=Number(coefficients,PassiveModel.Keys[i]);
            if(template.IsDiode)
            {
                if(_emission<=0||_emission>10||_seriesResistance<0||_innerLeakage)
                    throw new ArgumentException("Supported diode model requires positive emission, nonnegative Rs and no passive inner leakage.");
                foreach(double coefficient in _coefficients) if(coefficient!=0) throw new ArgumentException("Diode source cannot silently discard passive coefficients.");
            }
            else if(_emission!=0||_seriesResistance!=0)
                throw new ArgumentException("R/C/L source must set unused forward-junction fields explicitly to zero.");
            ReadNetwork(root,template);
            // Validate the complete declared equivalent before staging it.
            CreateValue();
        }

        public static DiscreteSourceDefinition Parse(string json)
        {
            if(string.IsNullOrWhiteSpace(json)||json.Length>MaximumCharacters)
                throw new ArgumentException("Discrete source definition must be explicit bounded JSON (64 Ki characters).");
            try
            {
                using(var document=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=12}))
                {
                    var root=document.RootElement;
                    int schema=root.GetProperty("schemaVersion").GetInt32();
                    var fields=new List<string> {"schemaVersion","manufacturer","partNumber","baseDefinition","technology","conditions","limitations","revision","permission",
                        "electricalSource","mechanicalSource","geometry","electrical"};
                    if(schema==2) fields.Add("network");
                    else if(schema!=1) throw new ArgumentException("Unsupported source-definition schema; no inferred migration.");
                    Exact(root,fields.ToArray());
                    return new DiscreteSourceDefinition(JsonSerializer.Serialize(root),root);
                }
            }
            catch(Exception ex) when(ex is JsonException||ex is KeyNotFoundException||ex is InvalidOperationException||ex is FormatException||ex is OverflowException)
            {
                throw new ArgumentException("Invalid discrete source definition: "+ex.Message,ex);
            }
        }

        private static double Dimension(JsonElement row,string key)
        {
            double millimetres=Number(row,key);
            if(millimetres<=0||millimetres>500) throw new ArgumentException("Mechanical dimensions must be finite positive declared millimetres within the 500 mm budget.");
            return millimetres*.001;
        }
        private static void ReadSource(JsonElement source,out string url,out string hash,out string locator)
        {
            Exact(source,"url","sha256","locator");
            url=Text(source,"url",1000);
            if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo.Length!=0)
                throw new ArgumentException("Source URL must be explicit credential-free HTTPS metadata; it is not fetched.");
            hash=Text(source,"sha256",64).ToLowerInvariant();
            if(hash.Length!=64) throw new ArgumentException("Source requires an exact SHA-256 of original document bytes.");
            foreach(char c in hash) if(!Uri.IsHexDigit(c)) throw new ArgumentException("Source document digest must be hexadecimal.");
            locator=Text(source,"locator",400);
        }
        private static void Exact(JsonElement row,params string[] fields)
        {
            if(row.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Source definition requires JSON objects.");
            var allowed=new HashSet<string>(fields,StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var property in row.EnumerateObject())
                if(!allowed.Contains(property.Name)||!seen.Add(property.Name)) throw new ArgumentException("Unknown/duplicate source-definition field: "+property.Name);
            if(seen.Count!=allowed.Count) throw new ArgumentException("All source-definition fields must be explicit; no estimated defaults.");
        }
        private static string Text(JsonElement row,string key,int maximum)
        {
            var field=row.GetProperty(key);
            if(field.ValueKind!=JsonValueKind.String) throw new ArgumentException("Source text required: "+key);
            string text=field.GetString();
            if(string.IsNullOrWhiteSpace(text)||text.Length>maximum) throw new ArgumentException("Source text missing or unbounded: "+key);
            foreach(char c in text) if(char.IsControl(c)) throw new ArgumentException("Source text contains control characters: "+key);
            return text;
        }
        private static double Number(JsonElement row,string key)
        {
            var field=row.GetProperty(key);
            if(field.ValueKind!=JsonValueKind.Number) throw new ArgumentException("Literal finite SI number required: "+key);
            double value=field.GetDouble();
            if(!double.IsFinite(value)||Math.Abs(value)>1e18) throw new ArgumentException("Source number outside finite numeric budget: "+key);
            return value;
        }
    }
}
