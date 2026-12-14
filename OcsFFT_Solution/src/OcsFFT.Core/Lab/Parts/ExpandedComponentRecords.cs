using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public enum ExpandedFamily { PassiveComponents, Switches, Bjt, Mosfet, Igbt, Transformers, Amplifiers, Potentiometers, Lamps, ThyristorsAndAcSwitches, Relays, Protection, Optocouplers, Sensors, PowerManagement, Connectors }
    public enum DatasheetQuantityClass { AbsoluteMaximum, RecommendedOperating, ElectricalCharacteristic, ThermalCharacteristic, MechanicalDimension }
    public enum ExtractionStatus { Unknown, ManufacturerTable, ManufacturerDrawing, ManufacturerCurve }
    public enum ModelAvailability { NotImplemented, InspectionOnly, Executable }
    public sealed class ComponentDocument
    {
        public string Id { get; }
        public string Manufacturer { get; }
        public string Title { get; }
        public string Url { get; }
        public string Revision { get; }
        public string DocumentDate { get; }
        public string RetrievedDate { get; }
        public ComponentDocument(string id,string manufacturer,string title,string url,string revision,string documentDate,string retrievedDate)
        {
            Id=ExpandedRecordRules.Id(id); Manufacturer=ExpandedRecordRules.Text(manufacturer,160);
            Title=ExpandedRecordRules.Text(title,400); Url=ExpandedRecordRules.Https(url);
            Revision=ExpandedRecordRules.Optional(revision,160); DocumentDate=ExpandedRecordRules.Optional(documentDate,80);
            RetrievedDate=ExpandedRecordRules.Text(retrievedDate,40);
            if(!DateTime.TryParseExact(retrievedDate,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _))
                throw new ArgumentException("Document retrieval date must be explicit ISO date.");
        }
    }
    public sealed class ComponentEvidence
    {
        public string DocumentId { get; }
        public int Page { get; }
        public string TableOrFigure { get; }
        public string Row { get; }
        public ComponentEvidence(string documentId,int page,string tableOrFigure,string row)
        {
            DocumentId=ExpandedRecordRules.Id(documentId);
            if(page<1||page>10000) throw new ArgumentException("Positive explicit datasheet page required.");
            Page=page; TableOrFigure=ExpandedRecordRules.Text(tableOrFigure,300); Row=ExpandedRecordRules.Text(row,300);
        }
    }
    public sealed class ExtractedQuantity
    {
        public string Id { get; }
        public string Name { get; }
        public string Unit { get; }
        public DatasheetQuantityClass Class { get; }
        public ExtractionStatus Status { get; }
        public double? Minimum { get; }
        public double? Typical { get; }
        public double? Maximum { get; }
        public string Conditions { get; }
        public string UnknownReason { get; }
        public ComponentEvidence Evidence { get; }
        public bool IsKnown => Status!=ExtractionStatus.Unknown;
        public ExtractedQuantity(string id,string name,string unit,DatasheetQuantityClass quantityClass,ExtractionStatus status,
            double? minimum,double? typical,double? maximum,string conditions,ComponentEvidence evidence,string unknownReason=null)
        {
            Id=ExpandedRecordRules.Id(id); Name=ExpandedRecordRules.Text(name,240); Unit=ExpandedRecordRules.Text(unit,40);
            ExpandedRecordRules.EnumValue(quantityClass); ExpandedRecordRules.EnumValue(status);
            Class=quantityClass; Status=status; Minimum=minimum; Typical=typical; Maximum=maximum;
            Conditions=ExpandedRecordRules.Text(conditions,2000); Evidence=evidence; UnknownReason=ExpandedRecordRules.Optional(unknownReason,1000);
            foreach(var value in new[] {minimum,typical,maximum})
                if(value.HasValue&&!double.IsFinite(value.Value)) throw new ArgumentException("Extracted quantities must be finite or null/Unknown, never NaN sentinels.");
            if(minimum.HasValue&&maximum.HasValue&&minimum>maximum||minimum.HasValue&&typical.HasValue&&minimum>typical||typical.HasValue&&maximum.HasValue&&typical>maximum)
                throw new ArgumentException("Minimum/typical/maximum ordering is inconsistent.");
            if(status==ExtractionStatus.Unknown)
            {
                if(minimum.HasValue||typical.HasValue||maximum.HasValue||evidence!=null||UnknownReason==null)
                    throw new ArgumentException("Unknown quantity must retain a reason and no invented value/evidence.");
            }
            else
            {
                if(!minimum.HasValue&&!typical.HasValue&&!maximum.HasValue||evidence==null||UnknownReason!=null)
                    throw new ArgumentException("Known extraction needs an actual value slot and page/table/row evidence.");
                if(quantityClass==DatasheetQuantityClass.AbsoluteMaximum&&typical.HasValue)
                    throw new ArgumentException("Absolute maximum ratings cannot be recorded as typical operating values.");
                if(status==ExtractionStatus.ManufacturerCurve&&quantityClass==DatasheetQuantityClass.AbsoluteMaximum)
                    throw new ArgumentException("A typical curve cannot be upgraded to an absolute maximum rating.");
            }
        }
    }
    public sealed class ComponentPin
    {
        public string Number { get; }
        public string Function { get; }
        public string ElectricalRole { get; }
        public string View { get; }
        public ComponentEvidence Evidence { get; }
        public ComponentPin(string number,string function,string electricalRole,string view,ComponentEvidence evidence)
        {
            Number=ExpandedRecordRules.Text(number,40); Function=ExpandedRecordRules.Text(function,160);
            ElectricalRole=ExpandedRecordRules.Text(electricalRole,120); View=ExpandedRecordRules.Text(view,300);
            Evidence=evidence??throw new ArgumentNullException(nameof(evidence));
        }
    }
    public sealed class ComponentPackageRecord
    {
        public string Id { get; }
        public string Name { get; }
        public string GeometryKind { get; }
        public string Mounting { get; }
        public string Material { get; }
        public string ManufacturerCadUrl { get; }
        public ModelAvailability Availability { get; }
        public IReadOnlyList<ExtractedQuantity> Dimensions { get; }
        public string Boundary { get; }
        public ComponentPackageRecord(string id,string name,string geometryKind,string mounting,string material,string cadUrl,
            ModelAvailability availability,IEnumerable<ExtractedQuantity> dimensions,string boundary)
        {
            Id=ExpandedRecordRules.Id(id); Name=ExpandedRecordRules.Text(name,160); GeometryKind=ExpandedRecordRules.Id(geometryKind);
            Mounting=ExpandedRecordRules.Text(mounting,160); Material=ExpandedRecordRules.Optional(material,300);
            ManufacturerCadUrl=cadUrl==null?null:ExpandedRecordRules.Https(cadUrl);
            ExpandedRecordRules.EnumValue(availability); Availability=availability;
            // An imported file cannot register executable geometry in Core.
            if(availability==ModelAvailability.Executable) throw new ArgumentException("Executable geometry requires an explicit application adapter; JSON cannot claim one.");
            var items=ExpandedRecordRules.List(dimensions,100);
            if(items.Any(q=>q.Class!=DatasheetQuantityClass.MechanicalDimension)) throw new ArgumentException("Package dimensions cannot contain electrical ratings.");
            ExpandedRecordRules.Unique(items.Select(q=>q.Id)); Dimensions=items.AsReadOnly(); Boundary=ExpandedRecordRules.Text(boundary,3000);
        }
    }
    public sealed class ComponentBehaviorRecord
    {
        public string Id { get; }
        public string Law { get; }
        public ModelAvailability Availability { get; }
        public IReadOnlyList<string> Inputs { get; }
        public IReadOnlyList<string> Supported { get; }
        public IReadOnlyList<string> Unsupported { get; }
        public string Boundary { get; }
        public ComponentBehaviorRecord(string id,string law,ModelAvailability availability,IEnumerable<string> inputs,IEnumerable<string> supported,IEnumerable<string> unsupported,string boundary)
        {
            Id=ExpandedRecordRules.Id(id); Law=ExpandedRecordRules.Text(law,300); ExpandedRecordRules.EnumValue(availability); Availability=availability;
            if(availability==ModelAvailability.Executable) throw new ArgumentException("A declarative record cannot enable an unregistered simulation law.");
            Inputs=ExpandedRecordRules.Strings(inputs,100); Supported=ExpandedRecordRules.Strings(supported,100); Unsupported=ExpandedRecordRules.Strings(unsupported,100);
            Boundary=ExpandedRecordRules.Text(boundary,3000);
            if(availability==ModelAvailability.NotImplemented&&Supported.Count!=0) throw new ArgumentException("An unimplemented model cannot claim implemented behaviors.");
        }
    }
    public sealed class ExpandedComponentPart
    {
        public string Id { get; }
        public ExpandedFamily Family { get; }
        public string TypeId { get; }
        public string Manufacturer { get; }
        public string PartNumber { get; }
        public string PackageId { get; }
        public string BehaviorId { get; }
        public string Revision { get; }
        public ComponentEvidence OrderingEvidence { get; }
        public string PinCountUnknownReason { get; }
        public int? PinCount { get; }
        public IReadOnlyList<ComponentPin> Pins { get; }
        public IReadOnlyList<ExtractedQuantity> Quantities { get; }
        public string Boundary { get; }
        public ExpandedComponentPart(string id,ExpandedFamily family,string typeId,string manufacturer,string partNumber,string packageId,string behaviorId,
            string revision,int? pinCount,string pinCountUnknownReason,IEnumerable<ComponentPin> pins,IEnumerable<ExtractedQuantity> quantities,string boundary,ComponentEvidence orderingEvidence=null)
        {
            OrderingEvidence=orderingEvidence??throw new ArgumentException("Exact ordering identity needs manufacturer page/table evidence.");
            Id=ExpandedRecordRules.Id(id); ExpandedRecordRules.EnumValue(family); Family=family; TypeId=ExpandedRecordRules.Id(typeId);
            Manufacturer=ExpandedRecordRules.Text(manufacturer,160); PartNumber=ExpandedRecordRules.Text(partNumber,160);
            PackageId=packageId==null?null:ExpandedRecordRules.Id(packageId); BehaviorId=behaviorId==null?null:ExpandedRecordRules.Id(behaviorId);
            Revision=ExpandedRecordRules.Text(revision,160); PinCount=pinCount; PinCountUnknownReason=ExpandedRecordRules.Optional(pinCountUnknownReason,1000);
            var pinList=ExpandedRecordRules.List(pins,512); var quantityList=ExpandedRecordRules.List(quantities,1000);
            if(pinCount.HasValue&&(pinCount<1||pinCount>512||PinCountUnknownReason!=null)||!pinCount.HasValue&&(PinCountUnknownReason==null||pinList.Count!=0))
                throw new ArgumentException("Pin count must be explicit or Unknown with a reason; unknown pinouts cannot invent pins.");
            if(pinCount.HasValue&&pinList.Count!=pinCount.Value) throw new ArgumentException("Known pin count requires complete explicit pin inventory.");
            ExpandedRecordRules.Unique(pinList.Select(p=>p.Number)); ExpandedRecordRules.Unique(quantityList.Select(q=>q.Id));
            Pins=pinList.AsReadOnly(); Quantities=quantityList.AsReadOnly(); Boundary=ExpandedRecordRules.Text(boundary,4000);
        }
    }
    internal static class ExpandedRecordRules
    {
        internal static string Text(string value,int max)
        {
            if(string.IsNullOrWhiteSpace(value)||value.Length>max||value.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t'))
                throw new ArgumentException("Nonblank bounded plain text required.");
            return value;
        }
        internal static string Optional(string value,int max) => value==null?null:Text(value,max);
        internal static string Id(string id)
        {
            Text(id,180);
            if(id.Any(c=>!(c>='a'&&c<='z'||c>='0'&&c<='9'||c=='.'||c=='-'||c=='_'))) throw new ArgumentException("Stable lowercase ASCII identifier required.");
            return id;
        }
        internal static string Https(string url)
        {
            Text(url,2000);
            if(!Uri.TryCreate(url,UriKind.Absolute,out var parsed)||parsed.Scheme!="https"||!string.IsNullOrEmpty(parsed.UserInfo)) throw new ArgumentException("Absolute HTTPS source URL without credentials required.");
            return url;
        }
        internal static void EnumValue<T>(T value) where T:struct,Enum
        {
            if(!Enum.IsDefined(typeof(T),value)) throw new ArgumentException("Unknown record enumeration value.");
        }
        internal static List<T> List<T>(IEnumerable<T> items,int maximum) where T:class
        {
            if(items==null) throw new ArgumentNullException(nameof(items));
            var result=items.Take(maximum+1).ToList();
            if(result.Count>maximum||result.Any(x=>x==null)) throw new ArgumentException("Bounded nonnull record list required.");
            return result;
        }
        internal static IReadOnlyList<string> Strings(IEnumerable<string> items,int maximum)
        {
            var result=List(items,maximum); foreach(string item in result) Text(item,1000);
            Unique(result); return result.AsReadOnly();
        }
        internal static void Unique(IEnumerable<string> keys)
        {
            var used=new HashSet<string>(StringComparer.Ordinal);
            foreach(string key in keys) if(!used.Add(key)) throw new ArgumentException("Duplicate stable record key: "+key);
        }
    }
}
