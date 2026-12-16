using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeBodyBoundsTests
    {
        public static void Run()
        {
            SimpleFootprint();
            ActualPlacement();
            ProposedPlacement();
            Rotation();
            OriginalDimensionsUnchanged();
            UnknownDefinition();
            Marker();
            MissingValue();
            MissingPose();
            RetainedSubstitutionRefused();
            MissingOwner();
            MutatedPose();
            LibraryCoverageIsExplicit();
            CompoundConstructionDedicated();
            DescriptionScope();
            ReadOnlyGeometry();
            DocumentUnchanged();
        }
        private static LabProject Native(Placement? pose=null)
        {
            return AddNative(new LabProject(),Other,pose??new Placement(.1,.2,.03,0));
        }
        private static void SimpleFootprint()
        {
            var project=Native();
            var bounds=NativeBodyBounds.Inspect(project,Other);
            Check(bounds.Coverage==NativeBodyCoverage.DeclaredFootprint,"simple native footprint has explicit reserve");
            Check(bounds.Bodies!=null&&bounds.Bodies.Boxes.Count==1,"simple native package owns one conservative body reserve");
            Check(bounds.PackageId==SimpleNative().Footprint.PackageId,"reserve reports actual resolved package identity");
            Check(bounds.Bodies.Boxes[0].Role=="declared-native-package-reserve","native reserve is not mislabeled manufacturer solid");
        }
        private static void ActualPlacement()
        {
            var pose=new Placement(.12,-.09,.041,.37);
            var box=NativeBodyBounds.Inspect(Native(pose),Other).Bodies.Boxes[0];
            Near(box.X,pose.X,"native actual x");
            Near(box.Y,pose.Y,"native actual y");
            Near(box.Z,pose.Z,"native actual z");
            Near(box.Angle,pose.RotationRadians,"native actual angle");
        }
        private static void ProposedPlacement()
        {
            var project=Native();
            var proposed=new Placement(-.1,.05,.04,-.7);
            var box=NativeBodyBounds.Inspect(project,Other,proposed).Bodies.Boxes[0];
            Near(box.X,proposed.X,"native proposal x used without project edit");
            Near(box.Y,proposed.Y,"native proposal y used without project edit");
            Near(box.Z,proposed.Z,"native proposal z not replaced by footprint default");
            Near(box.Angle,proposed.RotationRadians,"native proposal angle");
            Check(project.Placements.TryGet(Other,out var actual)&&actual.X==.1,"proposal inspection leaves saved native placement intact");
        }
        private static void Rotation()
        {
            var a=NativeBodyBounds.Inspect(Native(new Placement(0,0,0,0)),Other).Bodies.Boxes[0];
            var b=NativeBodyBounds.Inspect(Native(new Placement(0,0,0,Math.PI*.5)),Other).Bodies.Boxes[0];
            Near(a.HalfLength,b.HalfLength,"orientation does not rescale native length");
            Near(a.HalfWidth,b.HalfWidth,"orientation does not rescale native width");
            Near(a.Aabb().MaxX,b.Aabb().MaxY,"quarter turn native long extent");
            Near(a.Aabb().MaxY,b.Aabb().MaxX,"quarter turn native short extent");
        }
        private static void OriginalDimensionsUnchanged()
        {
            var template=SimpleNative();
            double length=template.Footprint.BodyLengthM;
            double width=template.Footprint.BodyWidthM;
            double height=template.Footprint.BodyHeightM;
            var bounds=NativeBodyBounds.Inspect(Native(),Other);
            Check(bounds.Bodies.Boxes[0].HalfLength>length*.5,"explicit reserve includes stated finish allowance");
            Near(template.Footprint.BodyLengthM,length,"native catalog length not overwritten by reserve");
            Near(template.Footprint.BodyWidthM,width,"native catalog width not overwritten by reserve");
            Near(template.Footprint.BodyHeightM,height,"native catalog height not overwritten by reserve");
        }
        private static void UnknownDefinition()
        {
            var project=Unknown(new LabProject());
            var row=NativeBodyBounds.Inspect(project,new ComponentInstanceId("native.unknown"));
            Check(row.Coverage==NativeBodyCoverage.Unresolved,"unknown package is unresolved, not clear");
            Check(row.Bodies==null,"unknown package receives no fallback cube");
            Check(row.Reason.Contains("fallback"),"unknown package explains substitution refusal");
        }
        private static void Marker()
        {
            var project=new LabProject();
            project.Graph.AddComponent(Other,new ComponentDefinitionId("reference.voltage"),"GND");
            var row=NativeBodyBounds.Inspect(project,Other);
            Check(row.Coverage==NativeBodyCoverage.NonPhysicalMarker,"datum is an explicit nonphysical exception");
            Check(row.Bodies==null,"datum glyph not invented as a physical package");
        }
        private static void MissingValue()
        {
            var project=new LabProject();
            project.Graph.AddComponent(Other,SimpleNative().Definition,"R1");
            project.Placements.Set(Other,new Placement());
            var row=NativeBodyBounds.Inspect(project,Other);
            Check(row.Coverage==NativeBodyCoverage.Unresolved,"missing configured construction cannot claim native coverage");
            Check(row.Bodies==null,"missing value does not silently borrow unrelated default metadata");
        }
        private static void MissingPose()
        {
            var project=new LabProject();
            project.Graph.AddComponent(Other,SimpleNative().Definition,"R1");
            project.Values.Set(Other,SimpleNative().NewValue());
            Reject(()=>NativeBodyBounds.Inspect(project,Other),"native package must use actual authoritative placement");
        }
        private static void RetainedSubstitutionRefused()
        {
            Reject(()=>NativeBodyBounds.Inspect(Project(Primitive()),Owner),"retained construction cannot be replaced by a native footprint");
        }
        private static void MissingOwner()
        {
            Reject(()=>NativeBodyBounds.Inspect(new LabProject(),Other),"missing native owner");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>NativeBodyBounds.Inspect(null,Other),"null native project");
        }
        private static void MutatedPose()
        {
            var pose=new Placement();
            pose.Y=double.NaN;
            Reject(()=>NativeBodyBounds.Inspect(Native(),Other,pose),"mutated nonfinite native proposal");
        }
        private static void LibraryCoverageIsExplicit()
        {
            foreach(var template in PartLibrary.All)
            {
                var project=AddNative(new LabProject(),Other,new Placement(),template);
                var row=NativeBodyBounds.Inspect(project,Other);
                Check(!string.IsNullOrWhiteSpace(row.Reason),"every native library item states coverage reason: "+template.Definition);
                Check((row.Coverage==NativeBodyCoverage.DeclaredFootprint)==(row.Bodies!=null),"only declared reserves own geometry: "+template.Definition);
                if(row.Bodies!=null)
                    Check(row.Bodies.Boxes.All(b=>b.HalfLength>0&&b.HalfWidth>0&&b.HalfHeight>0),"native reserve dimensions positive: "+template.Definition);
            }
        }
        private static void CompoundConstructionDedicated()
        {
            var template=PartLibrary.All.First(t=>t.NewValue().Passive?.Winding!=null||
                t.NewValue().Passive?.Tuning!=null);
            var project=AddNative(new LabProject(),Other,new Placement(),template);
            var row=NativeBodyBounds.Inspect(project,Other);
            Check(row.Coverage==NativeBodyCoverage.DeclaredFootprint,"compound native geometry owns dedicated reserve");
            Check(row.Bodies!=null&&row.Bodies.Boxes.All(b=>b.Role!="declared-native-package-reserve"),
                "compound geometry cannot silently become a simple reserve");
        }
        private static void DescriptionScope()
        {
            string text=NativeBodyBounds.Inspect(Native(),Other).Describe();
            Check(text.Contains(Other.Value),"native report owner identity");
            Check(text.Contains("manufacturer CAD"),"native report excludes CAD evidence");
            Check(text.Contains("not full-scene"),"native report excludes full-scene acceptance");
            Check(text.Contains("reserve"),"native report labels inferred interaction reserve");
        }
        private static void ReadOnlyGeometry()
        {
            var boxes=(System.Collections.Generic.IList<PlanarBodyBox>)NativeBodyBounds.Inspect(Native(),Other).Bodies.Boxes;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>boxes.Clear(),"native reserve cannot be changed through returned list");
        }
        private static void DocumentUnchanged()
        {
            var project=Native();
            string before=project.ToJson();
            NativeBodyBounds.Inspect(project,Other,new Placement(.2,.3,.04,.2)).Describe();
            SameDocument(project,before,"native bounds/report query is read only");
        }
    }
}
