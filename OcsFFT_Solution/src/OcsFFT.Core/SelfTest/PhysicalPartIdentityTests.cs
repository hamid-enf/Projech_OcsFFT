using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalPartIdentityTests
    {
        public static void Run()
        {
            PrimitiveUnknownEndpointsRefused();
            AnalogUnknownEndpointsRefused();
            NormalizedConstruction();
            BindUsesExplicitGraphAndPose();
            BindDoesNotMutateRetainedConstruction();
            PrimitiveValueCopyIsIndependent();
            ReplacementPreservesExternalInventory();
            MapIdentityBoundaries();
            MapCloneIsolation();
            MapCountBoundary();
            MapOrdinalIdentity();
            GraphDefinitionMismatch();
            GraphPinMismatch();
            OrphanRecordRefused();
            MissingRecordRefused();
            DefinitionRecognition();
        }
        private static ProjectPhysicalPart Part() => CircuitReviewFixture.Part();
        private static ComponentInstanceId Owner(string name="fixture.owner") => new ComponentInstanceId(name);
        private static void PrimitiveUnknownEndpointsRefused()
        {
            var part=Part();
            var c=part.Construction();
            SelfTestHost.Check(c.Primitive==AssemblyPrimitive.Resistor,"endpoint fixture: explicit independent resistor construction");
            var p=c.LocalEnd("P");
            var n=c.LocalEnd("N");
            SelfTestHost.Check(p.X<0&&n.X>0,"endpoint identity: actual P/N endpoints remain on opposite declared body sides");
            foreach(string pin in new[] {null,"","p","n","unknown","P ","N.child"})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>c.LocalEnd(pin),"endpoint identity: primitive cannot alias unknown terminal to N: "+pin);
                SelfTestHost.CheckThrows<ArgumentException>(()=>part.LocalEndpoint(pin),"endpoint identity: retained wrapper refuses unknown primitive terminal: "+pin);
            }
            SelfTestHost.Check(c.LocalEnd("N").X==n.X,"endpoint identity: invalid lookup cannot alter actual negative endpoint");
        }
        private static void AnalogUnknownEndpointsRefused()
        {
            var source=ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Potentiometer());
            var part=source.PhysicalParts.Require(source.PhysicalParts.Ids.Single(id=>source.PhysicalParts.Require(id).Construction().Analog?.Potentiometer!=null));
            var c=part.Construction();
            foreach(string pin in c.PinIds)
            {
                var a=c.LocalEnd(pin);
                var b=part.LocalEndpoint(pin);
                SelfTestHost.Check(a.X==b.X&&a.Y==b.Y&&a.Z==b.Z,"endpoint identity: all declared analog endpoints remain available");
            }
            SelfTestHost.CheckThrows<ArgumentException>(()=>c.LocalEnd("not-a-pin"),"endpoint identity: package-backed missing terminal has explicit refusal");
            SelfTestHost.CheckThrows<ArgumentException>(()=>c.LocalEnd(null),"endpoint identity: package-backed null terminal refused before lookup");
        }
        private static void NormalizedConstruction()
        {
            var recipe=AssemblyAnalogRecipes.Potentiometer();
            var original=recipe.Components.First(c=>c.Primitive.HasValue);
            var retained=new ProjectPhysicalPart("fixture.normalized","Fixture",original);
            var c=retained.Construction();
            SelfTestHost.Check(c.Id=="construction","part normalization: construction does not retain competing original component identity");
            SelfTestHost.Check(c.Pose.X==0&&c.Pose.Y==0&&c.Pose.Z==0&&c.Pose.Degrees==0,"part normalization: main placement remains sole pose authority");
            SelfTestHost.Check(c.Terminals.Values.All(n=>n=="unbound"),"part normalization: main graph remains sole terminal topology authority");
            SelfTestHost.Check(c.PinIds.SequenceEqual(original.PinIds),"part normalization: real external terminal inventory preserved");
            SelfTestHost.Check(c.Value.Typ==original.Value.Typ&&c.SeriesOhms==original.SeriesOhms,"part normalization: electrical law preserved independently of identity normalization");
            SelfTestHost.Check(c.BodyEvidence.Reference==original.BodyEvidence.Reference,"part normalization: geometry attribution retained");
        }
        private static KeyValuePair<string,string>[] Nodes(string p="signal",string n="return")
        {
            return new[] {new KeyValuePair<string,string>("P",p),new KeyValuePair<string,string>("N",n)};
        }
        private static void BindUsesExplicitGraphAndPose()
        {
            var part=Part();
            var pose=new Placement(.12,-.04,.03,Math.PI*.5);
            var c=part.Bind("actual.solver.owner",pose,Nodes());
            SelfTestHost.Check(c.Id=="actual.solver.owner","part binding: exact compiled component identity retained");
            SelfTestHost.Check(c.Node("P")=="signal"&&c.Node("N")=="return","part binding: only explicit terminal-node map is adopted");
            SelfTestHost.Check(c.Pose.X==pose.X&&c.Pose.Y==pose.Y&&c.Pose.Z==pose.Z,"part binding: explicit main translation is retained");
            SelfTestHost.Check(Math.Abs(c.Pose.Degrees-90)<1e-12,"part binding: radians converted to canonical degrees exactly once");
            SelfTestHost.Check(c.Value.Typ==part.Construction().Value.Typ,"part binding: placement cannot infer a different coefficient");
            SelfTestHost.CheckThrows<ArgumentException>(()=>part.Bind("solver",pose,new[] {new KeyValuePair<string,string>("P","signal")}),"part binding: incomplete external node inventory refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>part.Bind("solver",pose,Nodes("bad node","return")),"part binding: invalid node identity refused");
        }
        private static void BindDoesNotMutateRetainedConstruction()
        {
            var part=Part();
            string saved=PhysicalAssemblyJson.WriteComponentConstruction(part.Construction());
            var links=Nodes();
            var bound=part.Bind("bound",new Placement(.1,.2,.3,0),links);
            links[0]=new KeyValuePair<string,string>("P","changed");
            SelfTestHost.Check(bound.Node("P")=="signal","part binding isolation: supplied array cannot change bound graph mapping");
            SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(part.Construction())==saved,"part binding isolation: binding never rewrites retained law, pose or topology");
            SelfTestHost.Check(part.Construction().Node("P")=="unbound","part binding isolation: retained construction remains topology-free");
            SelfTestHost.CheckThrows<ArgumentException>(()=>part.Bind("bound",new Placement(double.MaxValue,0,0,0),Nodes()),"part binding isolation: out-of-support compiled pose refused");
            SelfTestHost.Check(PhysicalAssemblyJson.WriteComponentConstruction(part.Construction())==saved,"part binding isolation: refused bind preserves retained construction");
        }
        private static void PrimitiveValueCopyIsIndependent()
        {
            var part=Part();
            var first=part.Construction();
            var second=part.Construction();
            var original=second.Value.Validity;
            first.Value.ValidWithin(first.Value.Typ*.5,first.Value.Typ*2);
            var third=part.Construction();
            SelfTestHost.Check(!ReferenceEquals(first.Value,second.Value),"part primitive isolation: construction snapshots have independent ParameterSpec values");
            SelfTestHost.Check(third.Value.Validity?.Min==original?.Min&&third.Value.Validity?.Max==original?.Max,"part primitive isolation: caller validity mutation cannot change retained primitive value");
            SelfTestHost.Check(second.Value.Validity?.Min==original?.Min&&second.Value.Validity?.Max==original?.Max,"part primitive isolation: another existing snapshot is unchanged");
        }
        private static void ReplacementPreservesExternalInventory()
        {
            var part=Part();
            var replacement=part.WithConstruction(part.Construction());
            SelfTestHost.Check(replacement.CatalogId==part.CatalogId&&replacement.Name==part.Name,"part replacement: catalog/display identities remain stable");
            SelfTestHost.Check(replacement.Pins.SequenceEqual(part.Pins),"part replacement: exact external inventory retained");
            SelfTestHost.CheckThrows<ArgumentException>(()=>part.WithConstruction(null),"part replacement: null construction refused");
            var analog=AssemblyAnalogRecipes.Potentiometer().Components.Single(c=>c.Analog?.Potentiometer!=null);
            SelfTestHost.CheckThrows<ArgumentException>(()=>part.WithConstruction(analog),"part replacement: incompatible terminal inventory cannot replace two-terminal part");
            SelfTestHost.Check(part.Pins.Count==2,"part replacement: refused construction replacement does not mutate original");
        }
        private static void MapIdentityBoundaries()
        {
            var map=new ProjectPhysicalPartMap();
            var owner=Owner();
            var part=Part();
            SelfTestHost.CheckThrows<ArgumentException>(()=>map.Set(default(ComponentInstanceId),part),"part map identity: empty owner refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>map.Set(owner,null),"part map identity: null construction refused");
            SelfTestHost.Check(!map.TryGet(default(ComponentInstanceId),out var absent)&&absent==null,"part map identity: empty lookup returns explicit missing record");
            SelfTestHost.CheckThrows<ArgumentException>(()=>map.Require(owner),"part map identity: missing authoritative construction cannot be synthesized");
            SelfTestHost.Check(!map.Remove(owner)&&!map.Remove(default(ComponentInstanceId)),"part map identity: absent removal is harmless and does not clear map");
            map.Set(owner,part);
            SelfTestHost.Check(map.Count==1&&map.Require(owner).CatalogId==part.CatalogId,"part map identity: exact owner can retain construction");
            SelfTestHost.Check(map.Remove(owner)&&map.Count==0,"part map identity: exact removal removes one record");
        }
        private static void MapCloneIsolation()
        {
            var map=new ProjectPhysicalPartMap();
            map.Set(Owner("a"),Part());
            var clone=map.Clone();
            clone.Set(Owner("b"),Part());
            clone.Remove(Owner("a"));
            SelfTestHost.Check(map.Count==1&&map.TryGet(Owner("a"),out _),"part map clone: removing clone record does not affect source");
            SelfTestHost.Check(!map.TryGet(Owner("b"),out _),"part map clone: clone insertion does not affect source");
            SelfTestHost.Check(clone.Count==1&&clone.TryGet(Owner("b"),out _),"part map clone: clone remains independently editable");
        }
        private static void MapCountBoundary()
        {
            var map=new ProjectPhysicalPartMap();
            var part=Part();
            for(int i=0;i<40;i++) map.Set(Owner("owner"+i),part);
            SelfTestHost.Check(map.Count==40,"part map capacity: exact forty-part inventory accepted");
            map.Set(Owner("owner0"),part);
            SelfTestHost.Check(map.Count==40,"part map capacity: replacing existing owner does not consume a slot");
            SelfTestHost.CheckThrows<ArgumentException>(()=>map.Set(Owner("owner40"),part),"part map capacity: forty-first distinct owner refused");
            SelfTestHost.Check(map.Count==40&&!map.TryGet(Owner("owner40"),out _),"part map capacity: refused insertion leaves map exact");
            map.Remove(Owner("owner0"));
            map.Set(Owner("owner40"),part);
            SelfTestHost.Check(map.Count==40&&map.TryGet(Owner("owner40"),out _),"part map capacity: explicit removal frees one slot");
        }
        private static void MapOrdinalIdentity()
        {
            var map=new ProjectPhysicalPartMap();
            var part=Part();
            map.Set(Owner("a"),part);
            map.Set(Owner("A"),part);
            map.Set(Owner("a.child"),part);
            SelfTestHost.Check(map.Count==3,"part map ordinal identity: case and dotted owners remain distinct");
            SelfTestHost.Check(map.Ids.Select(i=>i.Value).SequenceEqual(new[] {"A","a","a.child"}),"part map ordinal identity: stable ordinal enumeration");
            map.Remove(Owner("a"));
            SelfTestHost.Check(map.TryGet(Owner("A"),out _)&&map.TryGet(Owner("a.child"),out _),"part map ordinal identity: exact removal does not remove case variant or child");
        }
        private static CircuitGraph Graph(ProjectPhysicalPart part)
        {
            var graph=new CircuitGraph();
            graph.AddComponent(Owner(),part.Definition,"R1");
            graph.SetPins(Owner(),part.Pins.Select((name,index)=>new PinDefinition(name,PinElectricalType.Passive,index+1)));
            return graph;
        }
        private static void GraphDefinitionMismatch()
        {
            var part=Part();
            var graph=Graph(part);
            part.Validate(graph.Component(Owner()));
            graph.Component(Owner()).Definition=new ComponentDefinitionId("different.definition");
            SelfTestHost.CheckThrows<ArgumentException>(()=>part.Validate(graph.Component(Owner())),"part graph authority: definition mismatch refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>part.Validate(null),"part graph authority: missing owner refused");
        }
        private static void GraphPinMismatch()
        {
            var part=Part();
            var graph=Graph(part);
            graph.SetPins(Owner(),new[] {new PinDefinition("P",PinElectricalType.Passive,1)});
            SelfTestHost.CheckThrows<ArgumentException>(()=>part.Validate(graph.Component(Owner())),"part graph authority: missing external terminal refused");
            graph.SetPins(Owner(),new[] {new PinDefinition("P",PinElectricalType.Passive,1),new PinDefinition("wrong",PinElectricalType.Passive,2)});
            SelfTestHost.CheckThrows<ArgumentException>(()=>part.Validate(graph.Component(Owner())),"part graph authority: same-count substituted terminal refused");
        }
        private static void OrphanRecordRefused()
        {
            var map=new ProjectPhysicalPartMap();
            map.Set(Owner(),Part());
            SelfTestHost.CheckThrows<ArgumentException>(()=>map.Validate(new CircuitGraph(),new ValueMap()),"part map validation: orphan retained law refused");
            SelfTestHost.Check(map.Count==1,"part map validation: validation reports orphan instead of silently deleting it");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>map.Validate(null,null),"part map validation: null graph refused");
        }
        private static void MissingRecordRefused()
        {
            var part=Part();
            var graph=Graph(part);
            var map=new ProjectPhysicalPartMap();
            SelfTestHost.CheckThrows<ArgumentException>(()=>map.Validate(graph,new ValueMap()),"part map validation: physical graph definition requires actual retained law record");
            map.Set(Owner(),part);
            map.Validate(graph,new ValueMap());
            SelfTestHost.Check(map.Count==1,"part map validation: matching inventory validates without mutation");
        }
        private static void DefinitionRecognition()
        {
            SelfTestHost.Check(ProjectPhysicalPart.IsDefinition(Part().Definition),"physical definition: actual retained prefix recognized");
            SelfTestHost.Check(!ProjectPhysicalPart.IsDefinition(default(ComponentDefinitionId)),"physical definition: empty definition is not a retained law");
            SelfTestHost.Check(!ProjectPhysicalPart.IsDefinition(new ComponentDefinitionId("resistor")),"physical definition: legacy part is not silently promoted");
            SelfTestHost.Check(!ProjectPhysicalPart.IsDefinition(new ComponentDefinitionId("Physical.part.example")),"physical definition: prefix identity remains ordinal");
        }
    }
}
