using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountCarrierConstructionTests
    {
        public static void Run()
        {
            CompatibleOriginal();
            NullCompatibility();
            DifferentPins();
            StalePackageLength();
            StalePackageHeight();
            RegeneratedLength();
            RegeneratedHeight();
            PreserveCustomLattice();
            PreserveNumbering();
            NullConstruction();
            ImmutableOriginal();
            BodyEditTransaction();
            BodyEditCarrierEndpoints();
            BodyEditPreservesLaw();
            CarrierDetachRestoresBody();
            HeaderCircumscribedRadius();
            PackageTipsCovered();
            CarrierScope();
        }
        private static AssemblyComponent Changed(ProjectPhysicalPart part,double length,double width,double height)
        {
            var c=part.Construction();
            return new AssemblyComponent(c.Id,c.Primitive,c.Value,c.SeriesOhms,length,width,height,
                c.Instrumented,c.Coupled,c.Drive,c.Environment,c.Pose,c.Terminals,c.BodyMaterial,c.LeadMaterial,c.BodyEvidence,c.Analog);
        }
        private static void CompatibleOriginal()
        {
            var part=Primitive().WithCarrier();
            part.Carrier.RequireCompatible(part);
            Check(part.Carrier.Terminals.Count==part.Pins.Count,"compatible original carrier retains complete device terminals");
        }
        private static void NullCompatibility()
        {
            Reject(()=>Primitive().WithCarrier().Carrier.RequireCompatible(null),"carrier cannot validate absent package");
        }
        private static void DifferentPins()
        {
            var primitive=Primitive().WithCarrier();
            Reject(()=>primitive.Carrier.RequireCompatible(Part()),"same carrier cannot be transplanted onto foreign pin inventory");
        }
        private static void StalePackageLength()
        {
            var part=Primitive().WithCarrier();
            var changed=Changed(part,.02,.005,.005);
            Reject(()=>new ProjectPhysicalPart(part.CatalogId,part.Name,changed,part.Carrier),"stale carrier package-end routing rejected after body-length change");
        }
        private static void StalePackageHeight()
        {
            var part=Primitive().WithCarrier();
            var changed=Changed(part,.012,.005,.012);
            Reject(()=>new ProjectPhysicalPart(part.CatalogId,part.Name,changed,part.Carrier),"stale original-body lift rejected after height change");
        }
        private static void RegeneratedLength()
        {
            var part=Primitive().WithCarrier();
            var next=part.WithConstruction(Changed(part,.02,.005,.005));
            Check(next.Carrier.Length>part.Carrier.Length,"explicit construction edit regenerates PCB outline around longer actual leads");
            next.Carrier.RequireCompatible(next);
        }
        private static void RegeneratedHeight()
        {
            var part=Primitive().WithCarrier();
            var next=part.WithConstruction(Changed(part,.012,.005,.012));
            Check(next.Carrier.BodyLift>part.Carrier.BodyLift,"explicit taller construction raises original body sufficiently above PCB");
            next.Carrier.RequireCompatible(next);
        }
        private static void PreserveCustomLattice()
        {
            var part=Primitive().WithCarrier(.002,.012);
            var next=part.WithConstruction(Changed(part,.02,.005,.005));
            Check(next.Carrier.Pitch==.002,"body edit retains explicitly selected header lattice");
            Check(next.Carrier.RowSpacing==.012,"body edit retains explicitly selected row spacing");
        }
        private static void PreserveNumbering()
        {
            var part=Primitive().WithCarrier();
            var next=part.WithConstruction(Changed(part,.02,.005,.005));
            Check(next.Carrier.Terminals.Select(t=>t.Pin).SequenceEqual(part.Carrier.Terminals.Select(t=>t.Pin)),"body geometry edit cannot exchange terminal-to-header identity");
            Check(next.Carrier.Terminals.Select(t=>t.Number).SequenceEqual(part.Carrier.Terminals.Select(t=>t.Number)),"body edit preserves DIP numbering");
        }
        private static void NullConstruction()
        {
            Reject(()=>Primitive().WithCarrier().WithConstruction(null),"null replacement cannot discard actual original construction");
        }
        private static void ImmutableOriginal()
        {
            var part=Primitive().WithCarrier();
            string bytes=Bytes(part);
            string mapping=part.Carrier.PinMap();
            part.WithConstruction(Changed(part,.02,.005,.005));
            Check(Bytes(part)==bytes,"constructing replacement leaves original device record unchanged");
            Check(part.Carrier.PinMap()==mapping,"constructing replacement leaves original carrier mapping unchanged");
        }
        private static void BodyEditTransaction()
        {
            var source=Free();
            string before=source.ToJson();
            var next=ProjectPhysicalGeometryEdits.PrimitiveBody(source,Owner,.02,.005,.005,
                "User body","User leads","Authored independent geometry; not manufacturer data");
            CheckNoSourceMutation(source,before,"carrier-preserving body edit");
            Check(next.PhysicalParts.Require(Owner).Carrier!=null,"body edit keeps explicit separate adapter");
            Near(next.PhysicalParts.Require(Owner).Construction().Length,.02,"body edit retains explicit new original-package length");
        }
        private static void BodyEditCarrierEndpoints()
        {
            var source=Free();
            var next=ProjectPhysicalGeometryEdits.PrimitiveBody(source,Owner,.02,.005,.005,
                "User body","User leads","Explicit authored geometry");
            foreach(string pin in source.PhysicalParts.Require(Owner).Pins)
            {
                var old=source.PhysicalParts.Require(Owner).LocalEndpoint(pin);
                var end=next.PhysicalParts.Require(Owner).LocalEndpoint(pin);
                Near(end.X,old.X,"body edit does not slide header x independently");
                Near(end.Y,old.Y,"body edit does not slide header y independently");
                Near(end.Z,old.Z,"body edit does not resize inserted header length");
            }
        }
        private static void BodyEditPreservesLaw()
        {
            var source=Free();
            var original=source.PhysicalParts.Require(Owner).Construction();
            var next=ProjectPhysicalGeometryEdits.PrimitiveBody(source,Owner,.02,.005,.005,
                "User body","User leads","Explicit authored geometry");
            var actual=next.PhysicalParts.Require(Owner).Construction();
            Check(actual.Primitive==original.Primitive,"body edit cannot create new device family");
            Check(actual.Value.Typ==original.Value.Typ,"body edit retains nominal constitutive coefficient");
            Check(actual.Value.Min==original.Value.Min,"body edit retains lower constitutive coefficient");
            Check(actual.Value.Max==original.Value.Max,"body edit retains upper constitutive coefficient");
            Check(actual.Value.Unit==original.Value.Unit,"body edit cannot change coefficient dimensions");
            Check(actual.Value.Provenance.Source==original.Value.Provenance.Source,"body edit cannot upgrade electrical evidence tier");
            Check(actual.Value.Provenance.Reference==original.Value.Provenance.Reference,"body geometry attribution cannot replace electrical evidence");
            Check(actual.SeriesOhms==original.SeriesOhms,"body edit cannot infer conductor resistance from new visual dimensions");
        }
        private static void CarrierDetachRestoresBody()
        {
            var part=Primitive().WithCarrier();
            var next=part.WithConstruction(Changed(part,.02,.005,.005)).WithoutCarrier();
            Check(next.Carrier==null,"explicit removal strips carrier only");
            Near(next.Construction().Length,.02,"removing regenerated carrier keeps independently edited original body");
        }
        private static void HeaderCircumscribedRadius()
        {
            Near(DipBreakoutCarrier.HeaderRadius,DipBreakoutCarrier.HeaderWidth/Math.Sqrt(2),"square header checks circumscribed radius instead of half-width");
        }
        private static void PackageTipsCovered()
        {
            var part=Primitive().WithCarrier();
            Check(part.Carrier.Terminals.All(t=>Math.Abs(t.PackageEnd.X)<part.Carrier.Length*.5),"PCB outline covers actual original lead ends");
            Check(part.Carrier.Terminals.All(t=>Math.Abs(t.PackageEnd.Y)<part.Carrier.Width*.5),"PCB outline covers original lead y extents");
        }
        private static void CarrierScope()
        {
            string scope=Primitive().WithCarrier().Carrier.Scope;
            Check(scope.Contains("ideal terminal routing"),"carrier declares ideal electrical routing approximation");
            Check(scope.Contains("No copper impedance"),"carrier does not fabricate copper physics from cosmetic traces");
        }
    }
}
