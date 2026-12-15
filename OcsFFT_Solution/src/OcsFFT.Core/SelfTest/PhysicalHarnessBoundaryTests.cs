using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalHarnessBoundaryTests
    {
        private static readonly ComponentInstanceId A=CircuitReviewFixture.First;
        private static readonly ComponentInstanceId B=CircuitReviewFixture.Second;
        private static readonly NetId Signal=CircuitReviewFixture.Signal;
        private static readonly NetId Return=CircuitReviewFixture.Return;
        public static void Run()
        {
            ParserLineEndings();
            ParserComments();
            ParserSplitIdentity();
            ParserRefusals();
            ParserExplicitCreation();
            ParserDoesNotMutateSource();
            ParserExactCase();
            PlanInventoryRefusals();
            PlanCopiesCallerInventories();
            ApplyIsAtomicAcrossAssignments();
            ApplyRefusesExistingCreatedNet();
            ApplyRefusesUnbackedRoute();
            ApplyRetainsDeclaredRoute();
            ApplyDuplicateRouteIsAtomic();
            ExportReimport();
            DescriptionIsReadOnly();
        }
        private static PinId Pin(ComponentInstanceId owner,string name="P") => PinId.Of(owner,name);
        private static LabProject Project() => CircuitReviewFixture.Create(route:true);
        private static void ParserLineEndings()
        {
            var source=Project();
            string first=Pin(A)+" = "+Signal;
            string second=Pin(B)+" = "+Return;
            foreach(string newline in new[] {"\n","\r\n","\r"})
            {
                var plan=ProjectPhysicalHarness.Parse(source,first+newline+second+newline);
                SelfTestHost.Check(plan.Connections.Count==2,"harness lines: conventional newline dialects retain both assignments");
                SelfTestHost.Check(plan.Connections[0].Pin==Pin(A)&&plan.Connections[0].Net==Signal,"harness lines: first row identity and destination remain exact");
                SelfTestHost.Check(plan.Connections[1].Pin==Pin(B)&&plan.Connections[1].Net==Return,"harness lines: second row identity and destination remain exact");
                SelfTestHost.Check(plan.CreateNets.Count==0,"harness lines: existing destinations do not invent created nets");
            }
        }
        private static void ParserComments()
        {
            var source=Project();
            string row=Pin(A)+" = "+Signal;
            var plan=ProjectPhysicalHarness.Parse(source,"# comment\r"+row+"\r# tail");
            SelfTestHost.Check(plan.Connections.Count==1,"harness comments: carriage return ends comment before explicit assignment");
            SelfTestHost.Check(plan.Connections[0].Pin==Pin(A),"harness comments: row after CR comment is not swallowed");
            var spaced=ProjectPhysicalHarness.Parse(source," \n  # header\n  "+Pin(A)+"  =  "+Signal+"  \n");
            SelfTestHost.Check(spaced.Connections.Single().Net==Signal,"harness comments: surrounding whitespace is not part of net identity");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Parse(source,row+" # inline"),"harness comments: inline annotation cannot masquerade as destination identity");
        }
        private static void ParserSplitIdentity()
        {
            var source=Project();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Parse(source,Pin(A)+" = student.\rsignal"),"harness tokens: CR cannot join destination identity fragments");
            string encoded=Pin(A).ToString();
            int middle=encoded.Length/2;
            string split=encoded.Substring(0,middle)+"\r"+encoded.Substring(middle)+" = "+Signal;
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Parse(source,split),"harness tokens: CR cannot join encoded terminal identity fragments");
            SelfTestHost.Check(source.Graph.NetOf(Pin(A))==Signal,"harness tokens: rejected split identity never changes graph");
        }
        private static void ParserRefusals()
        {
            var source=Project();
            foreach(string text in new[] {
                "", "# only comments", "= "+Signal, Pin(A)+" =", Pin(A)+" = = "+Signal,
                Pin(A)+" : "+Signal, Pin(A)+" = "+Signal+" = "+Return,
                "unknown.P = "+Signal, Pin(A)+" = missing", Pin(A)+" = "+Signal+"\n"+Pin(A)+" = "+Return
            })
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Parse(source,text),"harness grammar: malformed/ambiguous assignment refused: "+text);
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Parse(source,null),"harness grammar: null input refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Parse(source,new string(' ',65537)),"harness grammar: over-budget input refused");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalHarness.Parse(null,"a.P = n"),"harness grammar: missing authoritative source refused");
        }
        private static void ParserExplicitCreation()
        {
            var source=Project();
            var created=new NetId("created.destination");
            string text=Pin(A)+" = "+created+"\n"+Pin(B)+" = "+created;
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Parse(source,text),"harness create: unknown destinations require explicit creation policy");
            var plan=ProjectPhysicalHarness.Parse(source,text,true);
            SelfTestHost.Check(plan.CreateNets.Count==1&&plan.CreateNets[0]==created,"harness create: shared missing destination is declared once");
            SelfTestHost.Check(plan.Connections.Count==2,"harness create: shared destination does not collapse terminal assignments");
            var after=ProjectPhysicalHarness.Apply(source,plan);
            SelfTestHost.Check(after.Graph.Net(created)!=null&&!after.Graph.Net(created).IsGround,"harness create: created main net is explicit and non-datum");
            SelfTestHost.Check(after.Graph.NetOf(Pin(A))==created&&after.Graph.NetOf(Pin(B))==created,"harness create: both requested terminals move to declared net");
            SelfTestHost.Check(source.Graph.Net(created)==null,"harness create: application does not leak created net into source");
        }
        private static void ParserDoesNotMutateSource()
        {
            var source=Project();
            string saved=source.ToJson();
            var plan=ProjectPhysicalHarness.Parse(source,Pin(A)+" = staged.only",true);
            SelfTestHost.Check(source.ToJson()==saved,"harness preview: parser does not adopt pending creation or reassignment");
            SelfTestHost.Check(plan.CreateNets.Count==1,"harness preview: pending creation remains in returned plan");
            string description=plan.Describe(source);
            SelfTestHost.Check(description.Contains("CREATE non-datum net staged.only",StringComparison.Ordinal),"harness preview: pending creation is explicitly described");
            SelfTestHost.Check(source.ToJson()==saved,"harness preview: description does not mutate source either");
        }
        private static void ParserExactCase()
        {
            var source=Project();
            string pin=Pin(A).ToString();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Parse(source,pin.ToUpperInvariant()+" = "+Signal),"harness case: terminal identity is ordinal rather than case-folded");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Parse(source,pin+" = "+Signal.Value.ToUpperInvariant()),"harness case: existing destination identity is ordinal");
            var created=ProjectPhysicalHarness.Parse(source,pin+" = "+Signal.Value.ToUpperInvariant(),true);
            SelfTestHost.Check(created.CreateNets.Single().Value==Signal.Value.ToUpperInvariant(),"harness case: explicit differently-cased net remains a distinct declared identity");
            SelfTestHost.Check(created.Connections.Single().Net!=Signal,"harness case: parser does not silently redirect to case-insensitive match");
        }
        private static void PlanInventoryRefusals()
        {
            var assignment=new ProjectPhysicalConnection(Pin(A),Signal);
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new ProjectPhysicalHarnessPlan(null),"harness plan: null assignment inventory refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(Array.Empty<ProjectPhysicalConnection>()),"harness plan: empty assignment inventory refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(new ProjectPhysicalConnection[] {null}),"harness plan: null assignment record refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(new[] {assignment,assignment}),"harness plan: duplicate terminal assignment refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(new[] {assignment},new[] {Signal,Signal}),"harness plan: duplicate created net identity refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(new[] {assignment},new[] {default(NetId)}),"harness plan: empty created net identity refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(new[] {assignment},routes:new WireRoute[] {null}),"harness plan: null declared route refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalConnection(default(PinId),Signal),"harness plan: empty terminal identity refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalConnection(Pin(A),default(NetId)),"harness plan: empty destination identity refused");
        }
        private static void PlanCopiesCallerInventories()
        {
            var assignments=new[] {new ProjectPhysicalConnection(Pin(A),Signal)};
            var nets=new[] {new NetId("created.one")};
            var routes=new[] {Route("declared.one")};
            var plan=new ProjectPhysicalHarnessPlan(assignments,nets,routes);
            assignments[0]=new ProjectPhysicalConnection(Pin(B),Return);
            nets[0]=new NetId("created.two");
            routes[0]=Route("declared.two");
            SelfTestHost.Check(plan.Connections.Single().Pin==Pin(A)&&plan.Connections.Single().Net==Signal,"harness plan isolation: caller array cannot replace terminal assignment");
            SelfTestHost.Check(plan.CreateNets.Single()==new NetId("created.one"),"harness plan isolation: caller array cannot replace declared net");
            SelfTestHost.Check(plan.Routes.Single().Id==new WireRouteId("declared.one"),"harness plan isolation: caller array cannot replace declared route");
        }
        private static WireRoute Route(string id)
        {
            return new WireRoute(new WireRouteId(id),Pin(A),Pin(B),new[] {new WireRoutePoint(.15,.1,.04)},WireRoutingMode.Pcb45,0xFF102030,.0005);
        }
        private static void ApplyIsAtomicAcrossAssignments()
        {
            var source=Project();
            string saved=source.ToJson();
            var created=new NetId("atomic.created");
            var plan=new ProjectPhysicalHarnessPlan(new[] {
                new ProjectPhysicalConnection(Pin(A),created),
                new ProjectPhysicalConnection(PinId.Of(new ComponentInstanceId("missing.owner"),"P"),created)
            },new[] {created});
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Apply(source,plan),"harness atomic: later missing owner refuses entire plan");
            SelfTestHost.Check(source.ToJson()==saved,"harness atomic: no earlier assignment, route removal or created net leaks");
            SelfTestHost.Check(source.Graph.Net(created)==null,"harness atomic: failed plan leaves no new destination");
            SelfTestHost.Check(source.WireRoutes.Count==1,"harness atomic: source route survives refusal");
        }
        private static void ApplyRefusesExistingCreatedNet()
        {
            var source=Project();
            string saved=source.ToJson();
            var plan=new ProjectPhysicalHarnessPlan(new[] {new ProjectPhysicalConnection(Pin(A),Signal)},new[] {Signal});
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Apply(source,plan),"harness created net: existing identity cannot be overwritten");
            SelfTestHost.Check(source.ToJson()==saved,"harness created net: refusal preserves existing name, datum and terminal inventory");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalHarness.Apply(source,(ProjectPhysicalHarnessPlan)null),"harness apply: null plan refused");
        }
        private static void ApplyRefusesUnbackedRoute()
        {
            var source=Project();
            string saved=source.ToJson();
            var plan=new ProjectPhysicalHarnessPlan(new[] {new ProjectPhysicalConnection(Pin(B),Return)},routes:new[] {Route("must.not.connect")});
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Apply(source,plan),"harness route: visual route cannot create absent graph connectivity");
            SelfTestHost.Check(source.ToJson()==saved,"harness route: refusal rolls back terminal rehome and old route removal");
            SelfTestHost.Check(source.Graph.NetOf(Pin(B))==Signal,"harness route: original terminal remains on original net");
        }
        private static void ApplyRetainsDeclaredRoute()
        {
            var source=Project();
            var declared=Route("explicit.additional");
            var plan=new ProjectPhysicalHarnessPlan(new[] {new ProjectPhysicalConnection(Pin(A),Signal)},routes:new[] {declared});
            var after=ProjectPhysicalHarness.Apply(source,plan);
            SelfTestHost.Check(after.WireRoutes.Count==2,"harness route: explicit route can be added without changing same-net assignment");
            SelfTestHost.Check(after.WireRoutes.TryGet(declared.Id,out var retained),"harness route: declared stable route identity retained");
            SelfTestHost.Check(retained.ControlPoints.SequenceEqual(declared.ControlPoints),"harness route: explicit control points retained");
            SelfTestHost.Check(retained.Mode==declared.Mode&&retained.ColorArgb==declared.ColorArgb&&retained.RadiusMetres==declared.RadiusMetres,"harness route: all appearance fields retained");
            SelfTestHost.Check(source.WireRoutes.Count==1,"harness route: source route inventory remains unchanged");
            SelfTestHost.Check(after.WireRoutes.Validate(after.Graph).Count==0,"harness route: declared route is graph-backed");
        }
        private static void ApplyDuplicateRouteIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            var plan=new ProjectPhysicalHarnessPlan(new[] {new ProjectPhysicalConnection(Pin(A),Signal)},routes:new[] {Route(CircuitReviewFixture.Route.Value)});
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalHarness.Apply(source,plan),"harness route collision: existing route identity cannot be overwritten by Add");
            SelfTestHost.Check(source.ToJson()==saved,"harness route collision: refusal leaves original route and graph exact");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalHarnessPlan(new[] {new ProjectPhysicalConnection(Pin(A),Signal)},routes:new[] {Route("same"),Route("same")}),"harness route collision: duplicate IDs inside one plan refused");
        }
        private static void ExportReimport()
        {
            var source=Project();
            string text=ProjectPhysicalHarness.Export(source);
            var plan=ProjectPhysicalHarness.Parse(source,text);
            var after=ProjectPhysicalHarness.Apply(source,plan);
            SelfTestHost.Check(ProjectPhysicalHarness.Export(after)==text,"harness roundtrip: actual encoded terminal assignments survive export/parser/apply");
            SelfTestHost.Check(after.Graph.NetOf(Pin(B,"N")).IsEmpty,"harness roundtrip: export does not invent assignment for disconnected terminal");
            SelfTestHost.Check(after.WireRoutes.Count==source.WireRoutes.Count,"harness roundtrip: unchanged assignments retain existing authored route");
            SelfTestHost.Check(after.PhysicalParts.Count==source.PhysicalParts.Count,"harness roundtrip: no hidden components introduced");
        }
        private static void DescriptionIsReadOnly()
        {
            var source=Project();
            string saved=source.ToJson();
            var plan=ProjectPhysicalHarness.Parse(source,Pin(B)+" = "+Return);
            string description=plan.Describe(source);
            SelfTestHost.Check(description.Contains(Pin(B).ToString(),StringComparison.Ordinal),"harness review: exact actual terminal is displayed");
            SelfTestHost.Check(description.Contains(Signal.Value,StringComparison.Ordinal)&&description.Contains(Return.Value,StringComparison.Ordinal),"harness review: previous and requested destinations are displayed");
            SelfTestHost.Check(source.ToJson()==saved,"harness review: describing reassignment does not adopt it");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>plan.Describe(null),"harness review: missing authoritative source refused");
        }
    }
}
