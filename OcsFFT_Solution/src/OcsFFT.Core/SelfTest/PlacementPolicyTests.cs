using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PlacementPolicyTests
    {
        public static void Run()
        {
            DefaultPolicy();
            IsolatedAllPolicies();
            KnownConflictAllPolicies();
            UnknownKnownOnly();
            UnknownStrict();
            UnknownConservative();
            NativeConflict();
            MarkerComplete();
            ParallelBroadBounds();
            GuardMatchesPolicy();
            ReportDoesNotClaimSafety();
            CandidatePose();
            InvalidPolicy();
            InvalidMargins();
            InvalidOwner();
            SourceUnchanged();
        }
        private static PhysicalPlacementReview Review(LabProject source,PhysicalBodyPlacementPolicy policy)
        {
            return PhysicalPlacementReview.Inspect(source,Owner,Current(source),policy);
        }
        private static void DefaultPolicy()
        {
            var source=Project(Primitive());
            var review=PhysicalPlacementReview.Inspect(source,Owner,Current(source));
            Check(review.Policy==PhysicalBodyPlacementPolicy.OrientedKnownBodies,"default body permission is explicit oriented-known policy");
            Check(review.Allowed&&!review.KnownBodyConflict&&!review.MissingBodyCoverage,"isolated default result complete within body-only scope");
        }
        private static void IsolatedAllPolicies()
        {
            var source=Project(Primitive());
            foreach(PhysicalBodyPlacementPolicy policy in Enum.GetValues(typeof(PhysicalBodyPlacementPolicy)))
            {
                var review=Review(source,policy);
                Check(review.Allowed,"isolated part accepted by policy "+policy);
                review.RequireAllowed();
            }
        }
        private static void KnownConflictAllPolicies()
        {
            var source=Project(Primitive());
            source=AddRetained(source,"same.pose",Current(source));
            foreach(PhysicalBodyPlacementPolicy policy in Enum.GetValues(typeof(PhysicalBodyPlacementPolicy)))
            {
                var review=Review(source,policy);
                Check(!review.Allowed&&review.KnownBodyConflict,"actual oriented contact refused by policy "+policy);
                Reject(review.RequireAllowed,"known contact policy guard "+policy);
            }
        }
        private static void UnknownKnownOnly()
        {
            var review=Review(Unknown(Project(Primitive())),PhysicalBodyPlacementPolicy.OrientedKnownBodies);
            Check(review.Allowed&&review.MissingBodyCoverage,"known-only permission explicitly tolerates unknown geometry without claiming complete coverage");
            Check(review.Decision.Contains("incomplete"),"known-only allowed decision reports incomplete inventory");
            review.RequireAllowed();
        }
        private static void UnknownStrict()
        {
            var review=Review(Unknown(Project(Primitive())),PhysicalBodyPlacementPolicy.RequireCompleteBodyInventory);
            Check(!review.Allowed&&!review.KnownBodyConflict,"strict policy can refuse unknown inventory without inventing contact");
            Check(review.Decision.Contains("unresolved"),"strict refusal explains coverage, not collision");
            Reject(review.RequireAllowed,"strict unknown body guard");
        }
        private static void UnknownConservative()
        {
            var review=Review(Unknown(Project(Primitive())),PhysicalBodyPlacementPolicy.ConservativeRetainedBounds);
            Check(review.Allowed&&review.MissingBodyCoverage,"conservative retained bounds do not masquerade as complete native geometry review");
            Check(review.Policy==PhysicalBodyPlacementPolicy.ConservativeRetainedBounds,"selected conservative policy retained in report");
        }
        private static void NativeConflict()
        {
            foreach(PhysicalBodyPlacementPolicy policy in Enum.GetValues(typeof(PhysicalBodyPlacementPolicy)))
            {
                var review=Review(CoincidentNative(),policy);
                Check(!review.Allowed&&review.KnownBodyConflict,"native reserve overlap never bypassed by retained-only conservative policy");
                Check(review.Oriented.CheckedNativeOwners==1,"known native obstacle actually inspected");
            }
        }
        private static void MarkerComplete()
        {
            var source=Project(Primitive());
            source.Graph.AddComponent(Other,new ComponentDefinitionId("reference.voltage"),"GND");
            var review=Review(source,PhysicalBodyPlacementPolicy.RequireCompleteBodyInventory);
            Check(review.Allowed&&!review.MissingBodyCoverage,"explicit datum marker does not produce unknown solid coverage hole");
            Check(review.Oriented.IgnoredMarkers==1,"datum marker exclusion traceable");
        }
        private static LabProject Parallel()
        {
            var source=Project(Primitive());
            var pose=Current(source);
            pose.RotationRadians=Math.PI*.25;
            source.Placements.Set(Owner,pose);
            var body=PhysicalBodySet.Retained(source.PhysicalParts.Require(Owner),pose).Boxes[0];
            double separation=body.HalfWidth*2+.0002;
            var second=new Placement(pose.X-separation*Math.Sin(pose.RotationRadians),
                pose.Y+separation*Math.Cos(pose.RotationRadians),pose.Z,pose.RotationRadians);
            return ProjectPhysicalEdits.Add(source,Other,source.PhysicalParts.Require(Owner),second,"R2");
        }
        private static void ParallelBroadBounds()
        {
            var source=Parallel();
            var oriented=Review(source,PhysicalBodyPlacementPolicy.OrientedKnownBodies);
            var broad=Review(source,PhysicalBodyPlacementPolicy.ConservativeRetainedBounds);
            Check(oriented.Oriented.Clear&&!oriented.BroadBounds.Clear,"authored long parallel bodies separate along short axis while AABBs overlap");
            Check(oriented.Allowed&&oriented.BroadBoundsOnlyRefusal,"oriented policy avoids false broad-envelope contact refusal");
            Check(!broad.Allowed&&broad.BroadBoundsOnlyRefusal,"explicit conservative policy still permits broad-envelope refusal");
            Check(broad.Decision.Contains("not by oriented"),"broad-only refusal not mislabeled physical solid contact");
        }
        private static void GuardMatchesPolicy()
        {
            var source=Parallel();
            PhysicalRetainedClearance.RequireClear(source,Owner,Current(source));
            Check(Review(source,PhysicalBodyPlacementPolicy.OrientedKnownBodies).Allowed,"legacy RequireClear entry now delegates named oriented interaction policy");
            Reject(()=>Review(source,PhysicalBodyPlacementPolicy.ConservativeRetainedBounds).RequireAllowed(),"conservative behavior remains explicit opt-in diagnostic");
        }
        private static void ReportDoesNotClaimSafety()
        {
            string text=Review(Project(Primitive()),PhysicalBodyPlacementPolicy.OrientedKnownBodies).Describe();
            Check(text.Contains("body-only"),"placement report scopes permission");
            Check(text.Contains("safety remain outside"),"placement permission is not safety certificate");
            Check(text.Contains("two policies are never silently combined"),"policy report explains oriented-versus-broad distinction");
        }
        private static void CandidatePose()
        {
            var source=CoincidentNative();
            var proposal=Current(source);
            proposal.X=-.2;
            var review=PhysicalPlacementReview.Inspect(source,Owner,proposal);
            Check(review.Allowed,"review follows candidate proposal rather than saved owner centre");
            Near(review.Proposal.X,-.2,"review retains exact proposed x");
            Check(!Review(source,PhysicalBodyPlacementPolicy.OrientedKnownBodies).Allowed,"candidate query does not move authoritative source");
        }
        private static void InvalidPolicy()
        {
            var source=Project(Primitive());
            Reject(()=>PhysicalPlacementReview.Inspect(source,Owner,Current(source),(PhysicalBodyPlacementPolicy)99),"undefined policy cannot bypass contact checks");
        }
        private static void InvalidMargins()
        {
            var source=Project(Primitive());
            Reject(()=>PhysicalPlacementReview.Inspect(source,Owner,Current(source),margin:double.NaN),"nonfinite policy margin");
            Reject(()=>PhysicalPlacementReview.Inspect(source,Owner,Current(source),margin:-.001),"negative policy margin");
            Reject(()=>PhysicalPlacementReview.Inspect(source,Owner,Current(source),margin:.021),"oversize policy margin");
        }
        private static void InvalidOwner()
        {
            Reject(()=>PhysicalPlacementReview.Inspect(Project(Primitive()),Other,new Placement()),"policy requires actual retained owner");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PhysicalPlacementReview.Inspect(null,Owner,new Placement()),"null placement-policy project");
        }
        private static void SourceUnchanged()
        {
            var source=CoincidentNative();
            string before=source.ToJson();
            var review=Review(source,PhysicalBodyPlacementPolicy.OrientedKnownBodies);
            Reject(review.RequireAllowed,"policy guard refusal exercised");
            review.Describe();
            Check(source.ToJson()==before,"policy review/refusal does not change contacts, original package or body placements");
        }
    }
}
