using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeBodyCoverageMatrixTests
    {
        public static void Run()
        {
            UniqueLibraryDefinitions();
            EveryStyleExplicit();
            EveryKnownReserveRigidCentre();
            EveryKnownReserveOrientation();
            EveryKnownReserveFinite();
            EveryKnownReserveEnclosesDeclaredDimensions();
            ReserveDoesNotUsePinPitchAsOriginalBody();
            EveryUnknownExplainsReason();
            EveryCompoundDedicated();
            MovingStylesDedicated();
            NativeReportIsStable();
            KnownSceneClassificationAgrees();
            UnknownSceneClassificationAgrees();
            AllLibraryInspectionReadOnly();
            ProposedAngleDoesNotResize();
            CandidateOwnerMissingStillRefused();
        }
        private static bool Compound(PartValue value)
        {
            var p=value.Passive;
            return value.Magnetic!=null||p?.Tuning!=null||
                p?.Winding!=null||p?.Construction!=null||p?.FilmRoll!=null||
                p?.Oxide!=null||p?.DoubleLayer!=null;
        }
        private static void UniqueLibraryDefinitions()
        {
            Check(PartLibrary.All.Select(t=>t.Definition).Distinct().Count()==PartLibrary.All.Length,"native inventory matrix uses unique actual library definitions");
            Check(PartLibrary.All.Length>0,"native inventory matrix not vacuous");
        }
        private static void EveryStyleExplicit()
        {
            foreach(var group in PartLibrary.All.Where(t=>t.Footprint!=null).GroupBy(t=>t.Footprint.Style))
            {
                Check(Enum.IsDefined(typeof(FootprintStyle),group.Key),"library footprint style has explicit enum identity");
                foreach(var template in group)
                {
                    var row=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,new Placement(),template),Other);
                    Check(row.Coverage==NativeBodyCoverage.DeclaredFootprint||row.Coverage==NativeBodyCoverage.Unresolved,
                        "physical native style has explicit supported-or-unresolved policy: "+template.Definition);
                }
            }
        }
        private static void EveryKnownReserveRigidCentre()
        {
            var pose=new Placement(.12,-.09,.041,.71);
            foreach(var template in PartLibrary.All)
            {
                var row=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,pose,template),Other);
                if(row.Bodies==null) continue;
                var box=row.Bodies.Boxes[0];
                var local=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,new Placement(),template),Other).Bodies.Boxes[0];
                double c=Math.Cos(pose.RotationRadians),sn=Math.Sin(pose.RotationRadians);
                // Carrier tops and actuator travel may make a correct local
                // reserve asymmetric. Transform its actual centre rather than
                // forcing every construction to be centred at the package datum.
                Near(box.X,pose.X+local.X*c-local.Y*sn,"configured reserve rigid world centre x: "+template.Definition);
                Near(box.Y,pose.Y+local.X*sn+local.Y*c,"configured reserve rigid world centre y: "+template.Definition);
                Near(box.Z,pose.Z+local.Z,"configured reserve rigid world centre z: "+template.Definition);
            }
        }
        private static void EveryKnownReserveOrientation()
        {
            foreach(var template in PartLibrary.All)
            {
                var row=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,new Placement(0,0,0,-.91),template),Other);
                if(row.Bodies==null) continue;
                Near(row.Bodies.Boxes[0].Angle,-.91,"native style reserve actual authoritative angle: "+template.Definition);
                Check(row.Bodies.Boxes[0].Intersects(row.Bodies.Boxes[0]),"every supported native style nonempty self solid");
            }
        }
        private static void EveryKnownReserveFinite()
        {
            foreach(var template in PartLibrary.All)
            {
                var row=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,new Placement(),template),Other);
                if(row.Bodies==null) continue;
                var envelope=row.Bodies.Envelope;
                Check(double.IsFinite(envelope.MinX)&&double.IsFinite(envelope.MaxX),"native finite x bounds: "+template.Definition);
                Check(double.IsFinite(envelope.MinY)&&double.IsFinite(envelope.MaxY),"native finite y bounds: "+template.Definition);
                Check(double.IsFinite(envelope.MinZ)&&double.IsFinite(envelope.MaxZ),"native finite z bounds: "+template.Definition);
                Check(envelope.MinX<envelope.MaxX&&envelope.MinY<envelope.MaxY&&envelope.MinZ<envelope.MaxZ,"native positive reserve volume: "+template.Definition);
            }
        }
        private static void EveryKnownReserveEnclosesDeclaredDimensions()
        {
            foreach(var template in PartLibrary.All)
            {
                var row=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,new Placement(),template),Other);
                if(row.Bodies==null) continue;
                var box=row.Bodies.Boxes[0];
                var f=template.Footprint;
                Check(box.HalfLength*2>=f.BodyLengthM,"reserve never shrinks declared native package length: "+template.Definition);
                Check(box.HalfWidth*2>=f.BodyWidthM,"reserve never shrinks declared native package width: "+template.Definition);
                Check(box.HalfHeight*2>=f.BodyHeightM,"reserve never shrinks declared native package height: "+template.Definition);
            }
        }
        private static void ReserveDoesNotUsePinPitchAsOriginalBody()
        {
            var template=SimpleNative();
            var row=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,new Placement(),template),Other);
            var f=template.Footprint;
            double allowance=.0003+.05*Math.Max(f.BodyLengthM,Math.Max(f.BodyWidthM,Math.Max(f.BodyHeightM,f.BodyWidthM)));
            Near(row.Bodies.Boxes[0].HalfLength,f.BodyLengthM*.5+allowance,"axial original body reserve follows declared body, not lead endpoint pitch");
            Check(row.Reason.Contains("conductor"),"lead conductors explicitly outside native body-only reserve claim");
        }
        private static void EveryUnknownExplainsReason()
        {
            foreach(var template in PartLibrary.All)
            {
                var row=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,new Placement(),template),Other);
                if(row.Coverage!=NativeBodyCoverage.Unresolved) continue;
                Check(!string.IsNullOrWhiteSpace(row.Reason),"unsupported native geometry has actionable scope reason: "+template.Definition);
                Check(row.Bodies==null,"unsupported native row cannot carry misleading substitute solid: "+template.Definition);
            }
        }
        private static void EveryCompoundDedicated()
        {
            int inspected=0;
            foreach(var template in PartLibrary.All.Where(t=>Compound(t.NewValue())))
            {
                var row=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,new Placement(),template),Other);
                Check(row.Coverage==NativeBodyCoverage.DeclaredFootprint&&row.Bodies!=null
                    &&row.Bodies.Boxes.All(b=>b.Role!="declared-native-package-reserve"),
                    "configured compound geometry owns dedicated construction reserve: "+template.Definition);
                inspected++;
            }
            Check(inspected>0,"dedicated compound matrix has actual authored library coverage");
        }
        private static void MovingStylesDedicated()
        {
            foreach(var template in PartLibrary.All.Where(t=>t.Footprint!=null&&
                (t.Footprint.Style==FootprintStyle.MagneticAssembly||
                 t.Footprint.Style==FootprintStyle.AirVariable||t.Footprint.Style==FootprintStyle.CeramicTrimmer)))
            {
                var row=NativeBodyBounds.Inspect(AddNative(new LabProject(),Other,new Placement(),template),Other);
                Check(row.Coverage==NativeBodyCoverage.DeclaredFootprint&&row.Bodies!=null
                    &&row.Bodies.Boxes.All(b=>b.Role!="declared-native-package-reserve"),
                    "moving native geometry has dedicated actuator or winding bounds: "+template.Definition);
            }
        }
        private static void NativeReportIsStable()
        {
            var source=AddNative(new LabProject(),Other,new Placement());
            string first=NativeBodyBounds.Inspect(source,Other).Describe();
            string second=NativeBodyBounds.Inspect(ProjectPhysicalEdits.Copy(source),Other).Describe();
            Check(first==second,"same native document produces same coverage description");
            Check(first.Contains(SimpleNative().Footprint.PackageId),"stable report includes actual package identity");
        }
        private static void KnownSceneClassificationAgrees()
        {
            var source=AddNative(new LabProject(),Other,new Placement());
            var native=NativeBodyBounds.Inspect(source,Other);
            var scene=PhysicalSceneBodyReview.Inspect(source);
            Check(native.Coverage==NativeBodyCoverage.DeclaredFootprint&&scene.Rows[0].Disposition==SceneBodyDisposition.NativeReserve,"scene and native support classifications agree");
            Near(native.Bodies.Envelope.MaxX,scene.Rows[0].Bodies.Envelope.MaxX,"scene reuses same native body geometry contract");
        }
        private static void UnknownSceneClassificationAgrees()
        {
            var source=Unknown(new LabProject());
            var owner=new ComponentInstanceId("native.unknown");
            Check(NativeBodyBounds.Inspect(source,owner).Coverage==NativeBodyCoverage.Unresolved,"native unknown policy");
            Check(PhysicalSceneBodyReview.Inspect(source).Rows[0].Disposition==SceneBodyDisposition.Unresolved,"scene unknown policy agrees");
        }
        private static void AllLibraryInspectionReadOnly()
        {
            foreach(var template in PartLibrary.All)
            {
                var source=AddNative(new LabProject(),Other,new Placement(),template);
                string before=source.ToJson();
                NativeBodyBounds.Inspect(source,Other).Describe();
                SameDocument(source,before,"library matrix inspection never mutates configured original model: "+template.Definition);
            }
        }
        private static void ProposedAngleDoesNotResize()
        {
            var source=AddNative(new LabProject(),Other,new Placement());
            var first=NativeBodyBounds.Inspect(source,Other).Bodies.Boxes[0];
            var second=NativeBodyBounds.Inspect(source,Other,new Placement(0,0,0,.731)).Bodies.Boxes[0];
            Near(first.HalfLength,second.HalfLength,"native proposed rotation preserves actual length");
            Near(first.HalfWidth,second.HalfWidth,"native proposed rotation preserves actual width");
            Near(first.HalfHeight,second.HalfHeight,"native proposed rotation preserves actual height");
        }
        private static void CandidateOwnerMissingStillRefused()
        {
            var source=AddNative(new LabProject(),Other,new Placement());
            source.Graph.RemoveComponent(Other);
            Reject(()=>NativeBodyBounds.Inspect(source,Other,new Placement()),"proposal cannot create missing native owner from orphan value metadata");
        }
    }
}
