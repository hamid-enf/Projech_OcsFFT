using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Semiconductors;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class AssemblyAnalogVariant
    {
        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        private readonly Func<AssemblyAnalogConstruction> _construction;
        public AssemblyAnalogVariant(string id,string name,string description,Func<AssemblyAnalogConstruction> construction)
        {
            PhysicalAssemblyDocument.Identifier(id,"analog variant");
            if(string.IsNullOrWhiteSpace(name)||string.IsNullOrWhiteSpace(description)) throw new ArgumentException("Searchable physical variant metadata required.");
            Id=id;
            Name=name;
            Description=description;
            _construction=construction??throw new ArgumentNullException(nameof(construction));
        }
        public AssemblyAnalogConstruction Create() => _construction();
        public override string ToString() => Name;
    }
    public static class AssemblyAnalogVariantLibrary
    {
        private static readonly IReadOnlyList<AssemblyAnalogVariant> _all=Build();
        public static IReadOnlyList<AssemblyAnalogVariant> All => _all;
        public static IReadOnlyList<AssemblyAnalogVariant> Search(string query)
        {
            string[] words=(query??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            return _all.Where(v=>words.All(w=>(v.Id+" "+v.Name+" "+v.Description).Contains(w,StringComparison.OrdinalIgnoreCase))).ToArray();
        }
        public static AssemblyAnalogVariant Find(string id)
        {
            return _all.SingleOrDefault(v=>v.Id==id)??throw new ArgumentException("Unknown stable physical analog variant identity.");
        }
        private static IReadOnlyList<AssemblyAnalogVariant> Build()
        {
            var result=new List<AssemblyAnalogVariant>();
            foreach(var family in Enum.GetValues<AssemblyAnalogFamily>())
            {
                var captured=family;
                result.Add(new AssemblyAnalogVariant("analog."+family.ToString().ToLowerInvariant(),family.ToString(),"Educational arbitrary-node constitutive construction with independently retained physical package",()=>AssemblyAnalogConstruction.Educational(captured)));
            }
            foreach(var mode in Enum.GetValues<Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpMode>())
            {
                var captured=mode;
                result.Add(new AssemblyAnalogVariant("autonomous-pump."+mode.ToString().ToLowerInvariant(),"Educational autonomous charge pump · "+mode,
                    "Separate switched-capacitor IC law: actual external CP/CN flying field, four finite internal paths, startup/UVLO/EN/nonoverlap/thermal state. NOT LM2662/LTC3260 or a commercial module.",
                    ()=>ChargePumpRecipes.Construction(ChargePumpDesign.Educational(captured))));
            }
            foreach(var polarity in Enum.GetValues<Enf.OcsFFT.Core.Lab.IntegratedCircuits.LinearPassPolarity>())
                foreach(bool adjustable in new[] {false,true})
                {
                    var capturedPolarity=polarity;
                    bool capturedAdjustable=adjustable;
                    string identity="linear-pass."+polarity.ToString().ToLowerInvariant()+"."+(adjustable?"adjustable":"fixed");
                    string name="Educational "+polarity+" "+(adjustable?"adjustable feedback regulator":"fixed linear regulator");
                    string description="Independent signed finite-pass macro, startup/current-limit/foldback and solved junction thermal state; NOT a manufacturer PN or three-pin adjustable package";
                    result.Add(new AssemblyAnalogVariant(identity,name,description,()=>LinearPassRecipes.Construction(capturedPolarity,capturedAdjustable)));
                }
            foreach(var function in Enum.GetValues<Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction>())
            {
                var captured=function;
                string description=Enf.OcsFFT.Core.Lab.IntegratedCircuits.PeripheralIcDefinition.IsPeripheral(function)
                    ?Enf.OcsFFT.Core.Lab.IntegratedCircuits.PeripheralIcDefinition.Scope(function)
                    :"Actual finite-pin hybrid/thermal macro; not a manufacturer-numbered commercial package or calibrated timing profile";
                result.Add(new AssemblyAnalogVariant("general-ic."+function.ToString().ToLowerInvariant(),"Educational IC · "+function,description,()=>GeneralIcRecipes.Construction(captured)));
            }
            foreach(var style in Enum.GetValues<SwitchPackageStyle>())
            {
                var captured=style;
                result.Add(new AssemblyAnalogVariant("switch-body."+style.ToString().ToLowerInvariant(),"Switch · "+style,"Prescribed independent actuator, explicit contact routes, bounce, finite open leakage and package pins",()=>Switch(captured)));
            }
            foreach(string id in new[] {"potentiometer.rotary.educational","potentiometer.slide.educational","potentiometer.trimmer.educational"})
            {
                string captured=id;
                result.Add(new AssemblyAnalogVariant(id,id,"Manual three-terminal track/contact; separate rotary, slide or screw actuator; never a digital IC",()=>ManualPot(captured)));
            }
            foreach(string id in new[] {"transformer.power.educational","transformer.flyback.educational","transformer.audio.educational"})
            {
                string captured=id;
                result.Add(new AssemblyAnalogVariant(id,id,"Two/three explicit windings; independent core/copper geometry, turns/dots/DCR/leakage and terminal capacitance",()=>AssemblyAnalogConstruction.FromTransformer(TransformerPresets.Create(captured))));
            }
            foreach(var family in new[] {DeviceFamily.Bipolar,DeviceFamily.Mosfet,DeviceFamily.Igbt})
                foreach(var style in Enum.GetValues<DeviceBodyStyle>())
                {
                    var capturedFamily=family;
                    var capturedStyle=style;
                    result.Add(new AssemblyAnalogVariant("device-body."+family.ToString().ToLowerInvariant()+"."+style.ToString().ToLowerInvariant(),family+" · "+style,
                        "N-polarity educational model in a separately specified body; package sharing does not share coefficients or a die model",()=> {
                            var model=EducationalDevices.Create(capturedFamily,DevicePolarity.N);
                            return AssemblyAnalogConstruction.FromDevice(new DeviceExperiment(model,DevicePhysicalPackage.Educational(capturedStyle),DeviceFixtureSettings.Educational(capturedFamily)));
                        }));
                }
            if(result.Select(v=>v.Id).Distinct(StringComparer.Ordinal).Count()!=result.Count) throw new InvalidOperationException("Duplicate stable analog variant identity.");
            return result.AsReadOnly();
        }
        private static AssemblyAnalogConstruction Switch(SwitchPackageStyle style)
        {
            var assembly=SwitchEducationalFactory.Create(style,style==SwitchPackageStyle.DipBank?4:1);
            var plan=new SwitchActuationPlan(assembly.Electrical,assembly.Bounce,SwitchEducationalFactory.ExampleCommands(assembly.Electrical));
            var settings=new SwitchExperimentSettings(SwitchExperimentLoad.ResistorCapacitor,5,1,1000,1e-6,1e8,25,.0001,.3,IntegrationMethod.BackwardEuler);
            return AssemblyAnalogConstruction.FromSwitch(new SwitchExperimentDocument(assembly,plan,settings));
        }
        private static AssemblyAnalogConstruction ManualPot(string id)
        {
            var body=PotentiometerPackage.ForDefinition(id);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.ManualPotentiometer,AssemblyAnalogGeometry.ManualPotentiometer(body),potentiometer:PotentiometerModel.Educational(id),potentiometerBody:body);
        }
        public static PhysicalAssemblyDocument SwitchGraph(AssemblyAnalogVariant variant)
        {
            var a=variant?.Create()??throw new ArgumentNullException(nameof(variant));
            if(a.Switch==null) throw new ArgumentException("Actual switch construction required.");
            var b=new AssemblyRecipeBuilder("wired."+variant.Id);
            b.Node("supply",5);
            b.Source("source","supply",5,-.10,0,1);
            var links=new Dictionary<string,string>(StringComparer.Ordinal);
            var model=a.Switch.Assembly.Electrical;
            foreach(string pin in model.TerminalIds)
            {
                bool common=model.Routes.Any(r=>r.CommonPin==pin);
                if(common) links.Add(pin,"supply");
                else
                {
                    string node="contact."+pin;
                    b.Node(node);
                    links.Add(pin,node);
                    int index=links.Count;
                    b.Primitive("load."+pin,AssemblyPrimitive.Resistor,node,"0",1000,.045+(index%3)*.025,-.06+(index/3)*.025);
                    b.Primitive("cap."+pin,AssemblyPrimitive.Capacitor,node,"0",1e-7,.045+(index%3)*.025,-.05+(index/3)*.025);
                }
            }
            b.Analog("switch",a,-.025,0,links);
            return b.Build(.0001,.3);
        }
        public static PhysicalAssemblyDocument TransformerGraph(AssemblyAnalogVariant variant)
        {
            var a=variant?.Create()??throw new ArgumentNullException(nameof(variant));
            var m=a.Transformer??throw new ArgumentException("Actual transformer construction required.");
            var b=new AssemblyRecipeBuilder("wired."+variant.Id);
            b.Node("primary");
            b.Source("source","primary",0,-.06,0,10,AssemblyRecipeBuilder.Pulse(0,.1,.0005,.0015,.0001));
            var links=AssemblyRecipeBuilder.Links("W1D","primary","W1E","0");
            for(int winding=1;winding<m.WindingCount;winding++)
            {
                string dot="secondary."+winding,end="return."+winding;
                b.Node(dot).Node(end);
                links.Add("W"+(winding+1)+"D",dot);
                links.Add("W"+(winding+1)+"E",end);
                b.Primitive("load."+winding,AssemblyPrimitive.Resistor,dot,end,1000,.06,(winding-1)*.04);
                b.Primitive("reference."+winding,AssemblyPrimitive.Resistor,end,"0",1e8,.095,(winding-1)*.04);
            }
            b.Analog("transformer",a,0,0,links);
            return b.Build(.00001,.004);
        }
    }
}
