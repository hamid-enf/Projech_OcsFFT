using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class SwitchExperimentDocument
    {
        public const int Version=1;
        public SwitchEducationalAssembly Assembly { get; }
        public SwitchActuationPlan Plan { get; }
        public SwitchExperimentSettings Settings { get; }
        public SwitchExperimentDocument(SwitchEducationalAssembly assembly,SwitchActuationPlan plan,SwitchExperimentSettings settings)
        {
            Assembly=assembly??throw new ArgumentNullException(nameof(assembly));
            Plan=plan??throw new ArgumentNullException(nameof(plan));
            Settings=settings??throw new ArgumentNullException(nameof(settings));
            if(!ReferenceEquals(assembly.Electrical,plan.Model)||!ReferenceEquals(assembly.Bounce,plan.Bounce))
                throw new ArgumentException("Portable experiment must reference its actual retained electrical and bounce definitions.");
            assembly.Physical.RequireBinding(plan.Model);
            if(plan.EndSeconds>=settings.DurationSeconds) throw new ArgumentException("Experiment duration must exceed its complete plan.");
        }
        public string ToJson()
        {
            using(var memory=new MemoryStream())
            {
                using(var w=new Utf8JsonWriter(memory,new JsonWriterOptions {Indented=true}))
                {
                    var m=Assembly.Electrical;
                    var p=Assembly.Physical;
                    w.WriteStartObject();
                    w.WriteNumber("schemaVersion",Version);
                    w.WriteString("law","finite-contact-explicit-actuation-v1");
                    w.WriteStartObject("electrical");
                    w.WriteString("id",m.Id);
                    w.WriteString("action",m.Action.ToString());
                    w.WriteString("transfer",m.Transfer.ToString());
                    w.WriteNumber("poles",m.PoleCount);
                    w.WriteNumber("positions",m.PositionCount);
                    w.WriteNumber("rest",m.RestPosition);
                    w.WriteStartObject("settings");
                    foreach(string key in ContactSwitchModel.Keys)
                    {
                        w.WriteStartObject(key);
                        w.WriteNumber("value",m[key].Typ);
                        w.WriteString("unit",m[key].Unit);
                        WriteProvenance(w,m[key].Provenance);
                        WriteSupport(w,m[key]);
                        w.WriteEndObject();
                    }
                    w.WriteEndObject();
                    w.WriteStartArray("routes");
                    foreach(var route in m.Routes)
                    {
                        w.WriteStartObject();
                        w.WriteString("id",route.Id);
                        w.WriteNumber("pole",route.Pole);
                        w.WriteNumber("throw",route.Throw);
                        w.WriteString("commonPin",route.CommonPin);
                        w.WriteString("throwPin",route.ThrowPin);
                        w.WriteStartArray("closedPositions");
                        foreach(int position in route.ClosedPositions) w.WriteNumberValue(position);
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();
                    w.WriteStartObject("physical");
                    w.WriteString("id",p.Id);
                    w.WriteString("style",p.Style.ToString());
                    w.WriteString("bodyMaterial",p.BodyMaterial.ToString());
                    w.WriteNumber("length",p.Length);
                    w.WriteNumber("width",p.Width);
                    w.WriteNumber("height",p.Height);
                    w.WriteNumber("actuatorLength",p.ActuatorLength);
                    w.WriteNumber("actuatorWidth",p.ActuatorWidth);
                    w.WriteNumber("actuatorHeight",p.ActuatorHeight);
                    w.WriteNumber("actuatorAngle",p.ActuatorAngleRadians);
                    WriteProvenance(w,p.Provenance);
                    w.WriteStartArray("pins");
                    foreach(var pin in p.Pins)
                    {
                        w.WriteStartObject();
                        w.WriteString("id",pin.Id);
                        w.WriteNumber("diameter",pin.Diameter);
                        WritePoint(w,"anchor",pin.BodyAnchor);
                        WritePoint(w,"end",pin.TerminalEnd);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();
                    w.WriteStartArray("bounce");
                    foreach(double toggle in Assembly.Bounce.NormalizedToggleTimes) w.WriteNumberValue(toggle);
                    w.WriteEndArray();
                    w.WriteStartArray("commands");
                    foreach(var command in Plan.Commands)
                    {
                        w.WriteStartObject();
                        w.WriteString("id",command.Id);
                        w.WriteString("kind",command.Kind.ToString());
                        w.WriteNumber("seconds",command.Seconds);
                        w.WriteNumber("position",command.Position);
                        if(command.Pole.HasValue) w.WriteNumber("pole",command.Pole.Value); else w.WriteNull("pole");
                        w.WriteNumber("fieldTesla",command.FieldTesla);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteStartObject("experiment");
                    w.WriteString("load",Settings.Load.ToString());
                    w.WriteNumber("supplyVolts",Settings.SupplyVolts);
                    w.WriteNumber("sourceResistance",Settings.SourceResistance);
                    w.WriteNumber("loadResistance",Settings.LoadResistance);
                    w.WriteNumber("storageValue",Settings.StorageValue);
                    w.WriteNumber("bleederResistance",Settings.BleederResistance);
                    w.WriteNumber("ambientCelsius",Settings.AmbientCelsius);
                    w.WriteNumber("stepSeconds",Settings.StepSeconds);
                    w.WriteNumber("durationSeconds",Settings.DurationSeconds);
                    w.WriteString("method",Settings.Method.ToString());
                    w.WriteEndObject();
                    w.WriteEndObject();
                }
                return Encoding.UTF8.GetString(memory.ToArray());
            }
        }
        private static void WritePoint(Utf8JsonWriter w,string name,SwitchPoint point)
        {
            w.WriteStartObject(name);
            w.WriteNumber("x",point.X);
            w.WriteNumber("y",point.Y);
            w.WriteNumber("z",point.Z);
            w.WriteEndObject();
        }
        private static void WriteSupport(Utf8JsonWriter writer,ParameterSpec parameter)
        {
            var support=ScalarValidityJson.Capture(parameter);
            if(support==null) return;
            writer.WriteStartObject("validitySupport");
            writer.WriteString("quantity",support.Quantity);
            writer.WriteString("unit",support.Unit);
            if(support.Minimum.HasValue) writer.WriteNumber("minimum",support.Minimum.Value); else writer.WriteNull("minimum");
            if(support.Maximum.HasValue) writer.WriteNumber("maximum",support.Maximum.Value); else writer.WriteNull("maximum");
            writer.WriteEndObject();
        }
        private static void ReadSupport(JsonElement support,ParameterSpec parameter)
        {
            Fields(support,"quantity","unit","minimum","maximum");
            string Label(string name,int budget)
            {
                var value=support.GetProperty(name);
                if(value.ValueKind!=JsonValueKind.String) throw new ArgumentException("Explicit support label required.");
                string label=value.GetString();
                if(label.Length>budget) throw new ArgumentException("Switch support label exceeds portable budget.");
                return label;
            }
            double? Bound(string name) => support.GetProperty(name).ValueKind==JsonValueKind.Null?null:Number(support,name);
            parameter.Validity=new ValidityRange(Label("quantity",100),Label("unit",40),Bound("minimum"),Bound("maximum"));
        }
        private static void WriteProvenance(Utf8JsonWriter w,Provenance provenance)
        {
            if(provenance==null||!Enum.IsDefined(typeof(SourceKind),provenance.Source)||string.IsNullOrWhiteSpace(provenance.Reference)||provenance.Reference.Length>4096
                ||provenance.PageOrFigure?.Length>4096||provenance.Revision?.Length>4096
                ||provenance.UncertaintyPct.HasValue&&(!double.IsFinite(provenance.UncertaintyPct.Value)||provenance.UncertaintyPct.Value<0))
                throw new ArgumentException("Bounded attributed switch provenance required for portable records.");
            w.WriteStartObject("provenance");
            w.WriteString("source",provenance.Source.ToString());
            w.WriteString("reference",provenance.Reference);
            w.WriteString("pageOrFigure",provenance.PageOrFigure);
            w.WriteString("revision",provenance.Revision);
            if(provenance.UncertaintyPct.HasValue) w.WriteNumber("uncertaintyPct",provenance.UncertaintyPct.Value); else w.WriteNull("uncertaintyPct");
            w.WriteEndObject();
        }
        public static SwitchExperimentDocument FromJson(string json)
        {
            try { return ReadCore(json); }
            catch(Exception error) when(error is JsonException||error is InvalidOperationException||error is FormatException||error is OverflowException)
            {
                throw new ArgumentException("Malformed complete switch document; no partial adoption.",nameof(json),error);
            }
        }
        private static SwitchExperimentDocument ReadCore(string json)
        {
            if(json==null||json.Length>1024*1024) throw new ArgumentException("Switch document exceeds bounded 1 MiB character budget.");
            using(var doc=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=20}))
            {
                var root=doc.RootElement;
                Fields(root,"schemaVersion","law","electrical","physical","bounce","commands","experiment");
                if(root.GetProperty("schemaVersion").GetInt32()!=Version||Text(root,"law")!="finite-contact-explicit-actuation-v1")
                    throw new ArgumentException("Unknown switch document schema or constitutive law.");
                var electrical=root.GetProperty("electrical");
                Fields(electrical,"id","action","transfer","poles","positions","rest","settings","routes");
                var inputs=electrical.GetProperty("settings");
                Fields(inputs,ContactSwitchModel.Keys.ToArray());
                var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in ContactSwitchModel.Keys)
                {
                    var input=inputs.GetProperty(key);
                    bool hasSupport=input.ValueKind==JsonValueKind.Object&&input.TryGetProperty("validitySupport",out _);
                    if(hasSupport) Fields(input,"value","unit","provenance","validitySupport");
                    else Fields(input,"value","unit","provenance");
                    var parameter=ParameterSpec.Exact(key,Text(input,"unit"),Number(input,"value"),ReadProvenance(input));
                    if(hasSupport) ReadSupport(input.GetProperty("validitySupport"),parameter);
                    parameters.Add(key,parameter);
                }
                var routes=new List<SwitchContactRoute>();
                foreach(var route in Array(electrical,"routes",128))
                {
                    Fields(route,"id","pole","throw","commonPin","throwPin","closedPositions");
                    var closed=Array(route,"closedPositions",16).Select(x=>x.GetInt32()).ToList();
                    routes.Add(new SwitchContactRoute(Text(route,"id"),route.GetProperty("pole").GetInt32(),route.GetProperty("throw").GetInt32(),Text(route,"commonPin"),Text(route,"throwPin"),closed));
                }
                var model=new ContactSwitchModel(Text(electrical,"id"),Named<ContactSwitchAction>(electrical,"action"),Named<ContactTransfer>(electrical,"transfer"),
                    electrical.GetProperty("poles").GetInt32(),electrical.GetProperty("positions").GetInt32(),electrical.GetProperty("rest").GetInt32(),routes,parameters);
                var physical=root.GetProperty("physical");
                Fields(physical,"id","style","bodyMaterial","length","width","height","actuatorLength","actuatorWidth","actuatorHeight","actuatorAngle","provenance","pins");
                var pins=new List<SwitchPackagePin>();
                foreach(var pin in Array(physical,"pins",136))
                {
                    Fields(pin,"id","diameter","anchor","end");
                    pins.Add(new SwitchPackagePin(Text(pin,"id"),ReadPoint(pin,"anchor"),ReadPoint(pin,"end"),Number(pin,"diameter")));
                }
                var package=new SwitchPackageModel(Text(physical,"id"),Named<SwitchPackageStyle>(physical,"style"),Named<SwitchBodyMaterial>(physical,"bodyMaterial"),
                    Number(physical,"length"),Number(physical,"width"),Number(physical,"height"),Number(physical,"actuatorLength"),Number(physical,"actuatorWidth"),Number(physical,"actuatorHeight"),Number(physical,"actuatorAngle"),pins,ReadProvenance(physical));
                var bounce=new SwitchBouncePattern(Array(root,"bounce",32).Select(x=>x.GetDouble()));
                var assembly=new SwitchEducationalAssembly(model,package,bounce);
                var commands=new List<SwitchActuationCommand>();
                foreach(var command in Array(root,"commands",256))
                {
                    Fields(command,"id","kind","seconds","position","pole","fieldTesla");
                    var pole=command.GetProperty("pole");
                    commands.Add(new SwitchActuationCommand(Text(command,"id"),Number(command,"seconds"),Named<SwitchCommandKind>(command,"kind"),
                        command.GetProperty("position").GetInt32(),pole.ValueKind==JsonValueKind.Null?(int?)null:pole.GetInt32(),Number(command,"fieldTesla")));
                }
                var plan=new SwitchActuationPlan(model,bounce,commands);
                var e=root.GetProperty("experiment");
                Fields(e,"load","supplyVolts","sourceResistance","loadResistance","storageValue","bleederResistance","ambientCelsius","stepSeconds","durationSeconds","method");
                var settings=new SwitchExperimentSettings(Named<SwitchExperimentLoad>(e,"load"),Number(e,"supplyVolts"),Number(e,"sourceResistance"),Number(e,"loadResistance"),
                    Number(e,"storageValue"),Number(e,"bleederResistance"),Number(e,"ambientCelsius"),Number(e,"stepSeconds"),Number(e,"durationSeconds"),Named<IntegrationMethod>(e,"method"));
                return new SwitchExperimentDocument(assembly,plan,settings);
            }
        }
        private static SwitchPoint ReadPoint(JsonElement parent,string name)
        {
            var p=parent.GetProperty(name);
            Fields(p,"x","y","z");
            return new SwitchPoint(Number(p,"x"),Number(p,"y"),Number(p,"z"));
        }
        private static Provenance ReadProvenance(JsonElement parent)
        {
            var p=parent.GetProperty("provenance");
            Fields(p,"source","reference","pageOrFigure","revision","uncertaintyPct");
            var uncertainty=p.GetProperty("uncertaintyPct");
            double? percentage=uncertainty.ValueKind==JsonValueKind.Null?(double?)null:Number(p,"uncertaintyPct");
            if(percentage.HasValue&&percentage.Value<0) throw new ArgumentException("Nonnegative switch evidence uncertainty required.");
            return new Provenance(Named<SourceKind>(p,"source"),Text(p,"reference"),Optional(p,"pageOrFigure"),percentage,Optional(p,"revision"));
        }
        private static string Text(JsonElement p,string name)
        {
            var value=p.GetProperty(name);
            if(value.ValueKind!=JsonValueKind.String) throw new ArgumentException("Explicit string required: "+name);
            string text=value.GetString();
            if(string.IsNullOrWhiteSpace(text)||text.Length>4096) throw new ArgumentException("Nonblank bounded string required: "+name);
            return text;
        }
        private static string Optional(JsonElement p,string name)
        {
            var value=p.GetProperty(name);
            if(value.ValueKind==JsonValueKind.Null) return null;
            if(value.ValueKind!=JsonValueKind.String) throw new ArgumentException("Optional string required: "+name);
            string text=value.GetString();
            if(text.Length>4096) throw new ArgumentException("Optional switch text exceeds budget: "+name);
            return text;
        }
        private static double Number(JsonElement p,string name)
        {
            double value=p.GetProperty(name).GetDouble();
            if(!double.IsFinite(value)) throw new ArgumentException("Finite numeric input required: "+name);
            return value;
        }
        private static T Named<T>(JsonElement p,string name) where T:struct,Enum
        {
            string value=Text(p,name);
            if(!System.Enum.TryParse<T>(value,false,out var result)||result.ToString()!=value||!System.Enum.IsDefined(typeof(T),result))
                throw new ArgumentException("Unknown named enum: "+name);
            return result;
        }
        private static IEnumerable<JsonElement> Array(JsonElement parent,string name,int maximum)
        {
            var array=parent.GetProperty(name);
            if(array.ValueKind!=JsonValueKind.Array||array.GetArrayLength()>maximum) throw new ArgumentException("Bounded explicit array required: "+name);
            return array.EnumerateArray();
        }
        private static void Fields(JsonElement value,params string[] fields)
        {
            if(value.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Explicit switch object required.");
            var remaining=new HashSet<string>(fields,StringComparer.Ordinal);
            foreach(var field in value.EnumerateObject())
                if(!remaining.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate switch field: "+field.Name);
            if(remaining.Count!=0) throw new ArgumentException("Incomplete switch document; no missing physical/electrical values are invented.");
        }
    }
}
