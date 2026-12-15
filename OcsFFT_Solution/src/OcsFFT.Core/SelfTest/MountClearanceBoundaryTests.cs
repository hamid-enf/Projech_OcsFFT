using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountClearanceBoundaryTests
    {
        public static void Run()
        {
            IsolatedBody();
            SelfIgnored();
            CoincidentBodies();
            SeparatedBodies();
            HeightSeparation();
            RotatedConflict();
            PositiveMargin();
            NegativeMargin();
            ExcessMargin();
            NonfiniteMargin();
            UnknownOwner();
            MissingOtherPose();
            SourceImmutable();
            ReadOnlyFindings();
            ReportBoundary();
            FreeMoveRefusal();
            DetachRefusal();
            AttachConflict();
            StableOrdering();
            ReportNoCertification();
        }
        private static LabProject WithOther(double x,double y,double z)
        {
            return ProjectPhysicalEdits.Add(Free(),Other,Primitive().WithCarrier(),new Placement(x,y,z,0),"R2");
        }
        private static void IsolatedBody()
        {
            var source=Free();
            var review=PhysicalRetainedClearance.Inspect(source,Owner,Current(source));
            Check(review.Clear,"isolated retained assembly has no pair conflict");
            Check(review.Conflicts.Count==0,"no fabricated self collision");
            Check(review.Margin==0,"default margin explicit zero");
        }
        private static void SelfIgnored()
        {
            var source=Free();
            PhysicalRetainedClearance.RequireClear(source,Owner,Current(source));
            Check(PhysicalRetainedClearance.Inspect(source,Owner,Current(source)).Clear,"candidate owner excluded from obstacle inventory");
        }
        private static void CoincidentBodies()
        {
            var source=WithOther(.2,.1,.03);
            var review=PhysicalRetainedClearance.Inspect(source,Owner,Current(source));
            Check(!review.Clear&&review.Conflicts.Count==1,"coincident separate retained bodies conflict");
            Check(review.Conflicts[0].Owner==Other,"conflict identifies actual other owner");
            Near(review.Conflicts[0].Separation,0,"overlapping AABBs have zero separation");
        }
        private static void SeparatedBodies()
        {
            var source=WithOther(.3,.2,.03);
            Check(PhysicalRetainedClearance.Inspect(source,Owner,Current(source)).Clear,"well-separated retained bodies clear conservative check");
        }
        private static void HeightSeparation()
        {
            var source=WithOther(.2,.1,.12);
            Check(PhysicalRetainedClearance.Inspect(source,Owner,Current(source)).Clear,"nonintersecting z ranges are not planar-only collisions");
        }
        private static void RotatedConflict()
        {
            var source=WithOther(.2,.1,.03);
            var pose=Current(source);
            pose.RotationRadians=Math.PI*.5;
            Check(!PhysicalRetainedClearance.Inspect(source,Owner,pose).Clear,"rotated candidate envelope still tested against actual other body");
        }
        private static void PositiveMargin()
        {
            var source=Free();
            var part=source.PhysicalParts.Require(Owner);
            var box=ProjectPhysicalEnvelope.Create(part,Current(source));
            double half=(box.MaxX-box.MinX)*.5;
            source=ProjectPhysicalEdits.Add(source,Other,part,new Placement(.2+2*half+.0005,.1,.03,0),"R2");
            Check(PhysicalRetainedClearance.Inspect(source,Owner,Current(source)).Clear,"positive geometric gap clear at zero margin");
            Check(!PhysicalRetainedClearance.Inspect(source,Owner,Current(source),.001).Clear,"explicit margin detects insufficient gap");
        }
        private static void NegativeMargin()
        {
            var source=Free();
            Reject(()=>PhysicalRetainedClearance.Inspect(source,Owner,Current(source),-.001),"negative margin cannot hide overlaps");
        }
        private static void ExcessMargin()
        {
            var source=Free();
            Reject(()=>PhysicalRetainedClearance.Inspect(source,Owner,Current(source),.0201),"unbounded margin refused");
        }
        private static void NonfiniteMargin()
        {
            var source=Free();
            Reject(()=>PhysicalRetainedClearance.Inspect(source,Owner,Current(source),double.NaN),"NaN margin refused");
            Reject(()=>PhysicalRetainedClearance.Inspect(source,Owner,Current(source),double.PositiveInfinity),"infinite margin refused");
        }
        private static void UnknownOwner()
        {
            var source=Free();
            Reject(()=>PhysicalRetainedClearance.Inspect(source,Other,Current(source)),"unknown candidate owner cannot receive clear report");
            Reject(()=>PhysicalRetainedClearance.Inspect(null,Owner,new Placement()),"null candidate document cannot receive clear report");
        }
        private static void MissingOtherPose()
        {
            var source=WithOther(.3,.2,.03);
            source.Placements.Remove(Other);
            Reject(()=>PhysicalRetainedClearance.Inspect(source,Owner,Current(source)),"unplaced retained obstacle cannot silently disappear");
        }
        private static void SourceImmutable()
        {
            var source=WithOther(.2,.1,.03);
            string before=source.ToJson();
            PhysicalRetainedClearance.Inspect(source,Owner,Current(source));
            CheckNoSourceMutation(source,before,"body conflict inventory");
        }
        private static void ReadOnlyFindings()
        {
            var source=WithOther(.2,.1,.03);
            var review=PhysicalRetainedClearance.Inspect(source,Owner,Current(source));
            Check(review.Conflicts is System.Collections.ObjectModel.ReadOnlyCollection<PhysicalRetainedBodyConflict>,"clearance findings cannot mutate obstacle inventory");
        }
        private static void ReportBoundary()
        {
            var source=Free();
            string report=PhysicalRetainedClearance.Inspect(source,Owner,Current(source)).Describe();
            Check(report.Contains("AABBs"),"report declares conservative approximation");
            Check(report.Contains("checked separately"),"body report cannot certify actual lead-tip insertion");
        }
        private static void FreeMoveRefusal()
        {
            var source=WithOther(.3,.2,.03);
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.PlaceFree(source,Owner,new Placement(.3,.2,.03,0)),"free movement collision refusal");
        }
        private static void DetachRefusal()
        {
            var source=SeatedPrimitive();
            source=ProjectPhysicalEdits.Add(source,Other,Primitive().WithCarrier(),new Placement(.3,.2,.04,0),"R2");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.DetachTo(source,Owner,new Placement(.3,.2,.04,0)),"failed bench detach cannot lose original occupied contacts");
        }
        private static void AttachConflict()
        {
            var source=Project(Primitive());
            source=ProjectPhysicalEdits.Add(source,Other,Primitive(),Current(source),"R2");
            RefuseUnchanged(source,()=>PhysicalCarrierPlacement.Attach(source,Owner),"manual carrier attachment cannot grow PCB through another retained body");
        }
        private static void StableOrdering()
        {
            var source=WithOther(.2,.1,.03);
            var review=PhysicalRetainedClearance.Inspect(source,Owner,Current(source));
            Check(review.Conflicts.Select(c=>c.Owner.Value).SequenceEqual(review.Conflicts.Select(c=>c.Owner.Value).OrderBy(v=>v,StringComparer.Ordinal)),"conflict report deterministic by exact owner identity");
        }
        private static void ReportNoCertification()
        {
            var source=Free();
            string report=PhysicalRetainedClearance.Inspect(source,Owner,Current(source)).Describe();
            Check(report.Contains("unreviewed native bodies"),"clear retained report does not certify mixed native scene");
            Check(report.Contains("not manufacturer CAD"),"clear report does not claim mechanical CAD certification");
        }
    }
}
