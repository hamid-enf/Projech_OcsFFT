using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalGeometryBoundaryTests
    {
        private static readonly ComponentInstanceId A=CircuitReviewFixture.First;
        private static readonly ComponentInstanceId B=CircuitReviewFixture.Second;
        private const string Evidence="Authored unrun independent body geometry witness";
        public static void Run()
        {
            PrimitiveBodyAuthority();
            PrimitiveBodyEvidence();
            PrimitiveBodyDimensionRefusals();
            PrimitiveBodyMaterialRefusals();
            PrimitiveBodyRefusalIsAtomic();
            PrimitiveBodyDoesNotResizePackageFamily();
            TerminalInventory();
            TerminalRotation();
            TerminalTranslation();
            PlanePlacesLowestPhysicalPoint();
            PlaneClearance();
            PlaneSelectionRefusals();
            PlaneCoordinateRefusals();
            PlaneOperationIsAtomic();
            PlanePlacementIsIdempotent();
            GeometryCsvIsInvariant();
            GeometryDescriptionShowsAuthority();
        }
        private static LabProject Project() => CircuitReviewFixture.Create(route:true);
        private static LabProject Body(LabProject source,double length=.02,double width=.006,double height=.004,string body="Explicit body",string leads="Explicit leads",string evidence=Evidence)
        {
            return ProjectPhysicalGeometryEdits.PrimitiveBody(source,A,length,width,height,body,leads,evidence);
        }
        private static void PrimitiveBodyAuthority()
        {
            var source=Project();
            string saved=source.ToJson();
            var original=source.PhysicalParts.Require(A).Construction();
            var after=Body(source);
            var changed=after.PhysicalParts.Require(A).Construction();
            SelfTestHost.Check(changed.Length==.02&&changed.Width==.006&&changed.Height==.004,"body authority: explicit three-dimensional body is retained");
            SelfTestHost.Check(changed.Primitive==original.Primitive&&changed.Value.Typ==original.Value.Typ,"body authority: geometry cannot invent a different constitutive law");
            SelfTestHost.Check(changed.SeriesOhms==original.SeriesOhms,"body authority: declared electrical series resistance is independent of body envelope");
            SelfTestHost.Check(changed.Drive.Before==original.Drive.Before&&changed.Environment.Before==original.Environment.Before,"body authority: external boundaries are preserved");
            SelfTestHost.Check(source.ToJson()==saved,"body authority: complete source document is unchanged");
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(A,"P"))==source.Graph.NetOf(PinId.Of(A,"P")),"body authority: changing physical dimensions does not rewire positive terminal");
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(A,"N"))==source.Graph.NetOf(PinId.Of(A,"N")),"body authority: changing physical dimensions does not rewire negative terminal");
        }
        private static void PrimitiveBodyEvidence()
        {
            var source=Project();
            var after=Body(source,body:"Test ceramic",leads:"Test copper alloy");
            var changed=after.PhysicalParts.Require(A).Construction();
            SelfTestHost.Check(changed.BodyMaterial=="Test ceramic"&&changed.LeadMaterial=="Test copper alloy","body evidence: explicit independent material descriptions retained");
            SelfTestHost.Check(changed.BodyEvidence.Reference==Evidence&&changed.BodyEvidence.Source==SourceKind.UserDefined,"body evidence: edited geometry is honestly user-defined");
            SelfTestHost.Check(changed.Value.Provenance.Reference==source.PhysicalParts.Require(A).Construction().Value.Provenance.Reference,"body evidence: unchanged electrical coefficient retains its own attribution");
            SelfTestHost.Check(LabProject.FromJson(after.ToJson()).Ok,"body evidence: complete edited geometry survives strict reopen");
        }
        private static void PrimitiveBodyDimensionRefusals()
        {
            var source=Project();
            string saved=source.ToJson();
            foreach(double invalid in new[] {0,-.01,.00009,.20001,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>Body(source,length:invalid),"body dimensions: unsupported length refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>Body(source,width:invalid),"body dimensions: unsupported width refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>Body(source,height:invalid),"body dimensions: unsupported height refused");
                SelfTestHost.Check(source.ToJson()==saved,"body dimensions: all rejected dimensions preserve source document");
            }
            var minimum=Body(source,.0001,.0001,.0001).PhysicalParts.Require(A).Construction();
            SelfTestHost.Check(minimum.Length==.0001&&minimum.Height==.0001,"body dimensions: exact lower physical-size support accepted");
        }
        private static void PrimitiveBodyMaterialRefusals()
        {
            var source=Project();
            foreach(string text in new[] {null,""," ",new string('x',301)})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>Body(source,body:text),"body materials: missing or oversized body description refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>Body(source,leads:text),"body materials: missing or oversized lead description refused");
            }
            foreach(string text in new[] {null,""," ",new string('x',1501)})
                SelfTestHost.CheckThrows<ArgumentException>(()=>Body(source,evidence:text),"body materials: geometry attribution must be explicit and bounded");
            var boundary=Body(source,body:new string('b',300),leads:new string('l',300),evidence:new string('e',1500));
            SelfTestHost.Check(boundary.PhysicalParts.Require(A).Construction().BodyEvidence.Reference.Length==1500,"body materials: exact evidence budget retained without truncation");
        }
        private static void PrimitiveBodyRefusalIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>Body(source,body:" "),"body refusal: invalid material blocks entire edit");
            SelfTestHost.Check(source.ToJson()==saved,"body refusal: neither dimensions nor route controls change after refusal");
            SelfTestHost.Check(source.WireRoutes.Routes.Single().ControlPoints.Count==1,"body refusal: authored bend remains available");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalGeometryEdits.PrimitiveBody(source,new ComponentInstanceId("missing"),.02,.006,.004,"body","lead",Evidence),"body refusal: missing retained owner refused");
            SelfTestHost.Check(source.ToJson()==saved,"body refusal: missing owner creates no hidden part");
        }
        private static void PrimitiveBodyDoesNotResizePackageFamily()
        {
            var source=PhysicalPersistenceFixture.Project();
            var owner=source.PhysicalParts.Ids.Single(id=>source.PhysicalParts.Require(id).Construction().Analog?.Potentiometer!=null);
            string saved=source.ToJson();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalGeometryEdits.PrimitiveBody(source,owner,.02,.006,.004,"body","lead",Evidence),"body family: canonical package cannot be replaced by arbitrary primitive envelope");
            SelfTestHost.Check(source.ToJson()==saved,"body family: refusing generic substitution preserves real package and law");
        }
        private static void TerminalInventory()
        {
            var source=Project();
            var rows=ProjectPhysicalGeometryEdits.Terminals(source,A);
            SelfTestHost.Check(rows.Count==2&&rows.Select(r=>r.Pin).Distinct().Count()==2,"terminal ledger: each actual primitive terminal appears once");
            SelfTestHost.Check(rows.Single(r=>r.Pin.PinName=="P").Net==CircuitReviewFixture.Signal,"terminal ledger: positive terminal uses actual authoritative graph assignment");
            SelfTestHost.Check(rows.Single(r=>r.Pin.PinName=="N").Net==CircuitReviewFixture.Return,"terminal ledger: negative terminal uses actual authoritative graph assignment");
            SelfTestHost.Check(rows.All(r=>r.Pin.Owner==A),"terminal ledger: encoded dotted owner roundtrips to actual component identity");
            var before=source.ToJson();
            ProjectPhysicalGeometryEdits.Terminals(source,B);
            SelfTestHost.Check(source.ToJson()==before,"terminal ledger: inspection cannot mutate project");
        }
        private static void TerminalRotation()
        {
            var source=Project();
            var pose=new Placement(.12,.08,.03,Math.PI*.5);
            var after=ProjectPhysicalEdits.Move(source,A,pose);
            foreach(var row in ProjectPhysicalGeometryEdits.Terminals(after,A))
            {
                Close(row.World.X,pose.X-row.Local.Y,"terminal transform: quarter-turn world X");
                Close(row.World.Y,pose.Y+row.Local.X,"terminal transform: quarter-turn world Y");
                Close(row.World.Z,pose.Z+row.Local.Z,"terminal transform: planar rotation leaves local Z unchanged");
                SelfTestHost.Check(row.Net==source.Graph.NetOf(row.Pin),"terminal transform: rotation cannot create graph connection");
            }
        }
        private static void TerminalTranslation()
        {
            var source=Project();
            var pose=new Placement(-.1,-.2,.04,0);
            var after=ProjectPhysicalEdits.Move(source,A,pose);
            foreach(var row in ProjectPhysicalGeometryEdits.Terminals(after,A))
            {
                Close(row.World.X,pose.X+row.Local.X,"terminal translation: actual X follows body");
                Close(row.World.Y,pose.Y+row.Local.Y,"terminal translation: actual Y follows body");
                Close(row.World.Z,pose.Z+row.Local.Z,"terminal translation: actual Z follows body");
            }
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(B,"N")).IsEmpty,"terminal translation: unrelated disconnected terminal stays disconnected");
        }
        private static void PlanePlacesLowestPhysicalPoint()
        {
            var source=Project();
            var after=ProjectPhysicalGeometryEdits.PlaceOnPlane(source,new[] {A},.02,0);
            after.Placements.TryGet(A,out var pose);
            var envelope=ProjectPhysicalEnvelope.Create(after.PhysicalParts.Require(A),pose);
            double minimum=Math.Min(envelope.MinZ,ProjectPhysicalGeometryEdits.Terminals(after,A).Min(r=>r.World.Z));
            Close(minimum,.02,"plane placement: lowest actual body/lead point lands on explicit plane");
            SelfTestHost.Check(pose.X==.12&&pose.Y==.08&&pose.RotationRadians==0,"plane placement: only height changes");
            SelfTestHost.Check(source.Placements.TryGet(A,out var original)&&original.Z==.03,"plane placement: source pose unchanged");
        }
        private static void PlaneClearance()
        {
            var source=Project();
            var after=ProjectPhysicalGeometryEdits.PlaceOnPlane(source,new[] {A,B},-.01,.003);
            foreach(var owner in new[] {A,B})
            {
                after.Placements.TryGet(owner,out var pose);
                var envelope=ProjectPhysicalEnvelope.Create(after.PhysicalParts.Require(owner),pose);
                double minimum=Math.Min(envelope.MinZ,ProjectPhysicalGeometryEdits.Terminals(after,owner).Min(r=>r.World.Z));
                Close(minimum,-.007,"plane clearance: each selected body respects declared support plus clearance");
            }
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(A,"P"))==after.Graph.NetOf(PinId.Of(B,"P")),"plane clearance: placing bodies does not sever explicit electrical connection");
        }
        private static void PlaneSelectionRefusals()
        {
            var source=Project();
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalGeometryEdits.PlaceOnPlane(source,null,0,0),"plane selection: null selection refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalGeometryEdits.PlaceOnPlane(source,Array.Empty<ComponentInstanceId>(),0,0),"plane selection: empty selection refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalGeometryEdits.PlaceOnPlane(source,new[] {A,A},0,0),"plane selection: duplicate owner refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalGeometryEdits.PlaceOnPlane(source,new[] {new ComponentInstanceId("missing")},0,0),"plane selection: missing retained owner refused");
        }
        private static void PlaneCoordinateRefusals()
        {
            var source=Project();
            foreach(double value in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,.4001,-.4001})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalGeometryEdits.PlaceOnPlane(source,new[] {A},value,0),"plane coordinates: unsupported plane height refused");
            foreach(double value in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,-.0001,.0501})
                SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalGeometryEdits.PlaceOnPlane(source,new[] {A},0,value),"plane coordinates: unsupported clearance refused");
            SelfTestHost.Check(source.Placements.TryGet(A,out var pose)&&pose.Z==.03,"plane coordinates: rejected placement leaves source unchanged");
        }
        private static void PlaneOperationIsAtomic()
        {
            var source=Project();
            string saved=source.ToJson();
            var owners=new[] {A,new ComponentInstanceId("missing")};
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalGeometryEdits.PlaceOnPlane(source,owners,0,0),"plane atomicity: later invalid owner refuses entire operation");
            SelfTestHost.Check(source.ToJson()==saved,"plane atomicity: earlier selected owner and touching routes remain unchanged");
            SelfTestHost.Check(source.WireRoutes.Routes.Single().ControlPoints.Count==1,"plane atomicity: refused multi-owner placement does not clear bends");
        }
        private static void PlanePlacementIsIdempotent()
        {
            var source=Project();
            var first=ProjectPhysicalGeometryEdits.PlaceOnPlane(source,new[] {A},0,.001);
            var second=ProjectPhysicalGeometryEdits.PlaceOnPlane(first,new[] {A},0,.001);
            first.Placements.TryGet(A,out var a);
            second.Placements.TryGet(A,out var b);
            Close(a.Z,b.Z,"plane idempotence: repeated support placement does not accumulate height drift");
            SelfTestHost.Check(a.X==b.X&&a.Y==b.Y&&a.RotationRadians==b.RotationRadians,"plane idempotence: in-plane pose remains exact");
        }
        private static void GeometryCsvIsInvariant()
        {
            var source=Project();
            string saved=source.ToJson();
            var culture=CultureInfo.CurrentCulture;
            string text;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                text=ProjectPhysicalGeometryEdits.Csv(source);
            }
            finally
            {
                CultureInfo.CurrentCulture=culture;
            }
            SelfTestHost.Check(text.StartsWith("actual_main_pin,actual_main_net,local_x_m",StringComparison.Ordinal),"geometry CSV: header identifies actual graph and SI coordinates");
            SelfTestHost.Check(text.Split('\n').Count(r=>r.Trim().Length>0)==5,"geometry CSV: exactly four real terminals plus header exported");
            SelfTestHost.Check(text.Contains("\""+PinId.Of(A,"P")+"\"",StringComparison.Ordinal),"geometry CSV: encoded actual terminal identity is quoted and retained");
            SelfTestHost.Check(text==ProjectPhysicalGeometryEdits.Csv(source),"geometry CSV: numeric columns remain invariant under comma-decimal culture");
            SelfTestHost.Check(source.ToJson()==saved,"geometry CSV: export is read-only");
        }
        private static void GeometryDescriptionShowsAuthority()
        {
            var source=Project();
            string saved=source.ToJson();
            string text=ProjectPhysicalGeometryEdits.Describe(source,A);
            SelfTestHost.Check(text.Contains(A.Value,StringComparison.Ordinal),"geometry description: actual owner shown rather than display-only reference");
            SelfTestHost.Check(text.Contains("not manufacturer CAD",StringComparison.Ordinal),"geometry description: limits of declared geometry are explicit");
            SelfTestHost.Check(text.Contains("local (m)",StringComparison.Ordinal)&&text.Contains("world (m)",StringComparison.Ordinal),"geometry description: local and workspace coordinates remain distinguishable");
            SelfTestHost.Check(source.ToJson()==saved,"geometry description: inspection does not adopt any edit");
        }
        private static void Close(double actual,double expected,string context)
        {
            SelfTestHost.Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-12,context);
        }
    }
}
