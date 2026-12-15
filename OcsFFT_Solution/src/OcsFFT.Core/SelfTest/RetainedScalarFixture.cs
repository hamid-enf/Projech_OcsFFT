using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class RetainedScalarFixture
    {
        internal static readonly Provenance Source=new Provenance(SourceKind.UserDefined,"Unrun retained scalar boundary fixture","source page",12,"fixture revision");
        internal static readonly Provenance Changed=new Provenance(SourceKind.UserDefined,"Explicit replacement assumption","replacement page",8,"replacement revision");
        internal static ParameterSpec P(double value=10) => ParameterSpec.Exact("coefficient","ohm",value,Source);
        internal static readonly JsonSerializerOptions Options=new JsonSerializerOptions {PropertyNamingPolicy=JsonNamingPolicy.CamelCase};
        internal static void Check(bool value,string name) => SelfTestHost.Check(value,"retained scalar: "+name);
        internal static void Reject(Action action,string name) => SelfTestHost.CheckThrows<ArgumentException>(action,"retained scalar refusal: "+name);
        internal static void Same(ParameterSpec a,ParameterSpec b,string name) => Check(JumperEditValue.Same(a,b),name);
        internal static void Range(ValidityRange a,ValidityRange b,string name)
        {
            Check(a!=null&&b!=null,name+" present");
            Check(a.Quantity==b.Quantity,name+" quantity");
            Check(a.Unit==b.Unit,name+" unit");
            Check(a.Min==b.Min,name+" lower");
            Check(a.Max==b.Max,name+" upper");
        }
        internal static AssemblyComponent Primitive(AssemblyPrimitive kind=AssemblyPrimitive.Resistor,ParameterSpec parameter=null,
            IEnumerable<KeyValuePair<string,string>> terminals=null)
        {
            string unit=kind==AssemblyPrimitive.Resistor?"ohm":kind==AssemblyPrimitive.Capacitor?"F":kind==AssemblyPrimitive.Inductor?"H":"V";
            double value=kind==AssemblyPrimitive.Resistor?10:kind==AssemblyPrimitive.Capacitor?1e-6:kind==AssemblyPrimitive.Inductor?.001:10;
            return new AssemblyComponent("fixture.part",kind,parameter??ParameterSpec.Exact("coefficient",unit,value,Source),.1,.01,.004,.003,
                null,null,AssemblyDrive.Constant(1),AssemblyDrive.Constant(25),new AssemblyPose(.01,.02,.03,15),
                terminals??new Dictionary<string,string> {{"P","positive"},{"N","negative"}},"explicit body","explicit lead",Source);
        }
        internal static InstrumentedRule Rule(string key="coefficient") => new InstrumentedRule(key,"ohm",0,100,10,"Original retained dimensional coefficient");
        internal static InstrumentedInputs Inputs(ParameterSpec parameter=null)
        {
            return new InstrumentedInputs("fixture.inputs",new[] {Rule()},new[] {parameter??P()});
        }
        internal static string Text(AssemblyComponent component) => PhysicalAssemblyJson.WriteComponentConstruction(component);
        internal static AssemblyComponent Reopen(AssemblyComponent component) => PhysicalAssemblyJson.ReadComponentConstruction(Text(component));
        internal static JsonObject Object(string text) => JsonNode.Parse(text).AsObject();
        internal static InstrumentedExperiment Experiment(ParameterSpec replacement=null)
        {
            var original=InstrumentedExperiment.Educational(InstrumentedFamily.NtcThermistor);
            if(replacement==null) return original;
            var values=original.Model.Export().Select(p=>p.Name==replacement.Name?replacement:p).ToArray();
            return new InstrumentedExperiment(original.Id,original.Family,values,original.Fixture.Export(),original.Package,original.Connector?.Paths);
        }
        internal static ParameterSpec Selected(InstrumentedExperiment experiment) => experiment.Model.Export().First();
        internal static RetainedParameterField Field(AssemblyComponent component) => RetainedParameterEditor.Fields(component).First(f=>f.Key==component.Value.Name);
        internal static RetainedParameterChange Change(AssemblyComponent component,double value) => new RetainedParameterChange(Field(component).Path,value);
    }
}
