using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed partial class ExpandedComponentCatalog
    {
        public string ToJson()
        {
            using(var stream=new MemoryStream())
            {
                using(var writer=new Utf8JsonWriter(stream,new JsonWriterOptions {Indented=true}))
                {
                    writer.WriteStartObject(); writer.WriteNumber("schemaVersion",SchemaVersion);
                    writer.WriteStartArray("types");
                    foreach(var type in Types)
                    {
                        writer.WriteStartObject(); writer.WriteString("id",type.Id); writer.WriteString("family",type.Family.ToString());
                        writer.WriteString("title",type.Title); writer.WriteNumber("priority",type.Priority);
                        Strings(writer,"requiredQuantities",type.RequiredQuantities); writer.WriteString("requiredBehavior",type.RequiredBehavior); writer.WriteEndObject();
                    }
                    writer.WriteEndArray(); writer.WriteStartArray("documents");
                    foreach(var doc in Documents)
                    {
                        writer.WriteStartObject(); writer.WriteString("id",doc.Id); writer.WriteString("manufacturer",doc.Manufacturer);
                        writer.WriteString("title",doc.Title); writer.WriteString("url",doc.Url); writer.WriteString("revision",doc.Revision);
                        writer.WriteString("documentDate",doc.DocumentDate); writer.WriteString("retrievedDate",doc.RetrievedDate); writer.WriteEndObject();
                    }
                    writer.WriteEndArray(); writer.WriteStartArray("packages");
                    foreach(var package in Packages)
                    {
                        writer.WriteStartObject(); writer.WriteString("id",package.Id); writer.WriteString("name",package.Name);
                        writer.WriteString("geometryKind",package.GeometryKind); writer.WriteString("mounting",package.Mounting); writer.WriteString("material",package.Material);
                        writer.WriteString("cadUrl",package.ManufacturerCadUrl); writer.WriteString("availability",package.Availability.ToString());
                        Quantities(writer,"dimensions",package.Dimensions); writer.WriteString("boundary",package.Boundary); writer.WriteEndObject();
                    }
                    writer.WriteEndArray(); writer.WriteStartArray("behaviors");
                    foreach(var behavior in Behaviors)
                    {
                        writer.WriteStartObject(); writer.WriteString("id",behavior.Id); writer.WriteString("law",behavior.Law);
                        writer.WriteString("availability",behavior.Availability.ToString()); Strings(writer,"inputs",behavior.Inputs);
                        Strings(writer,"supported",behavior.Supported); Strings(writer,"unsupported",behavior.Unsupported);
                        writer.WriteString("boundary",behavior.Boundary); writer.WriteEndObject();
                    }
                    writer.WriteEndArray(); writer.WriteStartArray("parts");
                    foreach(var part in Parts)
                    {
                        writer.WriteStartObject(); writer.WriteString("id",part.Id); writer.WriteString("family",part.Family.ToString());
                        writer.WriteString("typeId",part.TypeId); writer.WriteString("manufacturer",part.Manufacturer); writer.WriteString("partNumber",part.PartNumber);
                        writer.WriteString("packageId",part.PackageId); writer.WriteString("behaviorId",part.BehaviorId); writer.WriteString("revision",part.Revision); Evidence(writer,part.OrderingEvidence,"orderingEvidence");
                        if(part.PinCount.HasValue) writer.WriteNumber("pinCount",part.PinCount.Value); else writer.WriteNull("pinCount");
                        writer.WriteString("pinCountUnknownReason",part.PinCountUnknownReason); writer.WriteStartArray("pins");
                        foreach(var pin in part.Pins)
                        {
                            writer.WriteStartObject(); writer.WriteString("number",pin.Number); writer.WriteString("function",pin.Function);
                            writer.WriteString("electricalRole",pin.ElectricalRole); writer.WriteString("view",pin.View); Evidence(writer,pin.Evidence); writer.WriteEndObject();
                        }
                        writer.WriteEndArray(); Quantities(writer,"quantities",part.Quantities); writer.WriteString("boundary",part.Boundary); writer.WriteEndObject();
                    }
                    writer.WriteEndArray(); writer.WriteEndObject();
                }
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
        private static void Strings(Utf8JsonWriter writer,string name,IEnumerable<string> values)
        {
            writer.WriteStartArray(name); foreach(string value in values) writer.WriteStringValue(value); writer.WriteEndArray();
        }
        private static void Quantities(Utf8JsonWriter writer,string name,IEnumerable<ExtractedQuantity> quantities)
        {
            writer.WriteStartArray(name);
            foreach(var q in quantities)
            {
                writer.WriteStartObject(); writer.WriteString("id",q.Id); writer.WriteString("name",q.Name); writer.WriteString("unit",q.Unit);
                writer.WriteString("class",q.Class.ToString()); writer.WriteString("status",q.Status.ToString());
                Number(writer,"minimum",q.Minimum); Number(writer,"typical",q.Typical); Number(writer,"maximum",q.Maximum);
                writer.WriteString("conditions",q.Conditions); writer.WriteString("unknownReason",q.UnknownReason); Evidence(writer,q.Evidence); writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        private static void Number(Utf8JsonWriter writer,string name,double? value)
        {
            if(value.HasValue) writer.WriteNumber(name,value.Value); else writer.WriteNull(name);
        }
        private static void Evidence(Utf8JsonWriter writer,ComponentEvidence evidence,string name="evidence")
        {
            if(evidence==null) { writer.WriteNull(name); return; }
            writer.WriteStartObject(name); writer.WriteString("documentId",evidence.DocumentId); writer.WriteNumber("page",evidence.Page);
            writer.WriteString("tableOrFigure",evidence.TableOrFigure); writer.WriteString("row",evidence.Row); writer.WriteEndObject();
        }
        public static ExpandedComponentCatalog FromJson(string json)
        {
            if(json==null||json.Length>8*1024*1024) throw new ArgumentException("Catalog JSON exceeds bounded 8 MiB character budget or is null.");
            using(var document=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=24,AllowTrailingCommas=false,CommentHandling=JsonCommentHandling.Disallow}))
            {
                var root=document.RootElement;
                Fields(root,"schemaVersion","types","documents","packages","behaviors","parts");
                if(root.GetProperty("schemaVersion").GetInt32()!=SchemaVersion) throw new ArgumentException("Unknown expanded catalog schema; no implicit migration or default fitting.");
                var types=new List<ExpandedComponentType>();
                foreach(var item in Array(root,"types",500))
                {
                    Fields(item,"id","family","title","priority","requiredQuantities","requiredBehavior");
                    types.Add(new ExpandedComponentType(Text(item,"id"),Enumeration<ExpandedFamily>(item,"family"),Text(item,"title"),item.GetProperty("priority").GetInt32(),StringArray(item,"requiredQuantities"),Text(item,"requiredBehavior")));
                }
                var docs=new List<ComponentDocument>();
                foreach(var item in Array(root,"documents",5000))
                {
                    Fields(item,"id","manufacturer","title","url","revision","documentDate","retrievedDate");
                    docs.Add(new ComponentDocument(Text(item,"id"),Text(item,"manufacturer"),Text(item,"title"),Text(item,"url"),NullableText(item,"revision"),NullableText(item,"documentDate"),Text(item,"retrievedDate")));
                }
                var packages=new List<ComponentPackageRecord>();
                foreach(var item in Array(root,"packages",5000))
                {
                    Fields(item,"id","name","geometryKind","mounting","material","cadUrl","availability","dimensions","boundary");
                    packages.Add(new ComponentPackageRecord(Text(item,"id"),Text(item,"name"),Text(item,"geometryKind"),Text(item,"mounting"),NullableText(item,"material"),NullableText(item,"cadUrl"),Enumeration<ModelAvailability>(item,"availability"),ReadQuantities(item,"dimensions"),Text(item,"boundary")));
                }
                var behaviors=new List<ComponentBehaviorRecord>();
                foreach(var item in Array(root,"behaviors",5000))
                {
                    Fields(item,"id","law","availability","inputs","supported","unsupported","boundary");
                    behaviors.Add(new ComponentBehaviorRecord(Text(item,"id"),Text(item,"law"),Enumeration<ModelAvailability>(item,"availability"),StringArray(item,"inputs"),StringArray(item,"supported"),StringArray(item,"unsupported"),Text(item,"boundary")));
                }
                var parts=new List<ExpandedComponentPart>();
                foreach(var item in Array(root,"parts",10000))
                {
                    Fields(item,"id","family","typeId","manufacturer","partNumber","packageId","behaviorId","revision","pinCount","pinCountUnknownReason","pins","quantities","boundary","orderingEvidence");
                    var pins=new List<ComponentPin>();
                    foreach(var pin in Array(item,"pins",512))
                    {
                        Fields(pin,"number","function","electricalRole","view","evidence");
                        pins.Add(new ComponentPin(Text(pin,"number"),Text(pin,"function"),Text(pin,"electricalRole"),Text(pin,"view"),ReadEvidence(pin)));
                    }
                    var count=item.GetProperty("pinCount");
                    parts.Add(new ExpandedComponentPart(Text(item,"id"),Enumeration<ExpandedFamily>(item,"family"),Text(item,"typeId"),Text(item,"manufacturer"),Text(item,"partNumber"),NullableText(item,"packageId"),NullableText(item,"behaviorId"),Text(item,"revision"),count.ValueKind==JsonValueKind.Null?(int?)null:count.GetInt32(),NullableText(item,"pinCountUnknownReason"),pins,ReadQuantities(item,"quantities"),Text(item,"boundary"),ReadEvidence(item,"orderingEvidence")));
                }
                return new ExpandedComponentCatalog(types,docs,packages,behaviors,parts);
            }
        }
        private static List<ExtractedQuantity> ReadQuantities(JsonElement parent,string name)
        {
            var result=new List<ExtractedQuantity>();
            foreach(var item in Array(parent,name,1000))
            {
                Fields(item,"id","name","unit","class","status","minimum","typical","maximum","conditions","unknownReason","evidence");
                result.Add(new ExtractedQuantity(Text(item,"id"),Text(item,"name"),Text(item,"unit"),Enumeration<DatasheetQuantityClass>(item,"class"),Enumeration<ExtractionStatus>(item,"status"),ReadNumber(item,"minimum"),ReadNumber(item,"typical"),ReadNumber(item,"maximum"),Text(item,"conditions"),ReadEvidence(item),NullableText(item,"unknownReason")));
            }
            return result;
        }
        private static ComponentEvidence ReadEvidence(JsonElement parent,string name="evidence")
        {
            var item=parent.GetProperty(name); if(item.ValueKind==JsonValueKind.Null) return null;
            Fields(item,"documentId","page","tableOrFigure","row");
            return new ComponentEvidence(Text(item,"documentId"),item.GetProperty("page").GetInt32(),Text(item,"tableOrFigure"),Text(item,"row"));
        }
        private static double? ReadNumber(JsonElement item,string name)
        {
            var value=item.GetProperty(name); return value.ValueKind==JsonValueKind.Null?(double?)null:value.GetDouble();
        }
        private static string Text(JsonElement item,string name)
        {
            var value=item.GetProperty(name);
            if(value.ValueKind!=JsonValueKind.String) throw new ArgumentException("Required string: "+name);
            return value.GetString();
        }
        private static string NullableText(JsonElement item,string name)
        {
            return item.GetProperty(name).ValueKind==JsonValueKind.Null?null:Text(item,name);
        }
        private static T Enumeration<T>(JsonElement item,string name) where T:struct,Enum
        {
            string text=Text(item,name);
            if(!Enum.TryParse<T>(text,false,out var result)||result.ToString()!=text||!Enum.IsDefined(typeof(T),result)) throw new ArgumentException("Unknown named enum: "+name);
            return result;
        }
        private static IReadOnlyList<string> StringArray(JsonElement parent,string name)
        {
            var values=new List<string>();
            foreach(var item in Array(parent,name,100))
            {
                if(item.ValueKind!=JsonValueKind.String) throw new ArgumentException("String list required: "+name);
                values.Add(item.GetString());
            }
            return values.AsReadOnly();
        }
        private static IEnumerable<JsonElement> Array(JsonElement parent,string name,int max)
        {
            var array=parent.GetProperty(name);
            if(array.ValueKind!=JsonValueKind.Array||array.GetArrayLength()>max) throw new ArgumentException("Bounded record array required: "+name);
            return array.EnumerateArray();
        }
        private static void Fields(JsonElement record,params string[] names)
        {
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Explicit catalog object required.");
            var remaining=new HashSet<string>(names,StringComparer.Ordinal);
            foreach(var property in record.EnumerateObject()) if(!remaining.Remove(property.Name)) throw new ArgumentException("Unknown/duplicate catalog field: "+property.Name);
            if(remaining.Count!=0) throw new ArgumentException("Missing catalog fields: "+string.Join(", ",remaining.OrderBy(x=>x,StringComparer.Ordinal)));
        }
    }
}
