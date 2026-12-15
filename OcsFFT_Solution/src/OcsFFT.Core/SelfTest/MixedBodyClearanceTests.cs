using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MixedBodyClearanceTests
    {
        public static void Run()
        {
            IsolatedRetained();
            RetainedVsNative();
            NativeVsRetained();
            SeparateNative();
            VerticalNative();
            RetainedVsRetained();
            UnknownDoesNotMeanClear();
            CompleteGuard();
            MarkerExcluded();
            CandidatePoseUsed();
            OwnerNotObstacle();
            SourceUnchanged();
            RetainedMoveGuard();
            ReadOnlyFindings();
            StableOrder();
            InvalidInputs();
            UnknownCandidate();
            ReportBoundaries();
        }
        private static void IsolatedRetained()
        {
            var source=Free();
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            Check(review.Clear&&review.Complete,"isolated owner complete within declared body scope");
            Check(review.CheckedNativeOwners==0&&review.CheckedRetainedOwners==0,"candidate not counted as another checked owner");
            review.RequireCompleteClear();
        }
        private static void RetainedVsNative()
        {
            var source=CoincidentNative();
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            Check(!review.Clear,"retained body detects coincident native reserve");
            Check(review.CheckedNativeOwners==1,"native obstacle counted once");
            Check(review.Conflicts.Count==1&&review.Conflicts[0].Owner==Other,"mixed conflict identifies native obstacle owner");
            Check(!review.Conflicts[0].IsRetained,"native obstacle not mislabeled retained");
            Check(review.Conflicts[0].Contacts.Count>0,"mixed conflict preserves solid-role contacts");
            Reject(()=>review.RequireKnownClear(),"known mixed collision refuses clear requirement");
        }
        private static void NativeVsRetained()
        {
            var source=CoincidentNative();
            var review=MixedBodyClearance.Inspect(source,Other,Current(source));
            Check(!review.Clear,"native candidate detects retained obstacle");
            Check(review.CheckedRetainedOwners==1,"retained obstacle counted once");
            Check(review.Conflicts.Count==1&&review.Conflicts[0].Owner==Owner,"reverse mixed conflict owner");
            Check(review.Conflicts[0].IsRetained,"reverse obstacle type retained");
        }
        private static void SeparateNative()
        {
            var source=AddNative(Project(Primitive()),Other,new Placement(-.2,-.1,.03,0));
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            Check(review.Clear,"well separated native reserve does not block retained owner");
            Check(review.Complete,"resolved native reserve not marked unknown");
            Check(review.CheckedNativeOwners==1,"separated native still inspected");
        }
        private static void VerticalNative()
        {
            var source=AddNative(Project(Primitive()),Other,new Placement(.2,.1,.12,0));
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            Check(review.Clear,"mixed bodies separated in height not rejected by planar-only test");
            Check(review.CheckedNativeOwners==1,"height-separated native still within coverage inventory");
        }
        private static void RetainedVsRetained()
        {
            var source=Project(Primitive());
            source=ProjectPhysicalEdits.Add(source,Other,Primitive(),Current(source),"R2");
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            Check(!review.Clear&&review.CheckedRetainedOwners==1,"retained pair remains supported by mixed checker");
            Check(review.Conflicts[0].IsRetained,"retained pair type recorded");
            Check(review.CheckedNativeOwners==0,"retained body not double counted as native");
        }
        private static void UnknownDoesNotMeanClear()
        {
            var source=Unknown(Project(Primitive()));
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            Check(review.Clear,"no invented collision for geometry with no body record");
            Check(!review.Complete,"unknown native owner makes coverage incomplete");
            Check(review.Unresolved.Count==1,"unknown owner retained in coverage report");
            review.RequireKnownClear();
            Reject(()=>review.RequireCompleteClear(),"no known collision is not a complete pass with unknown owner");
        }
        private static void CompleteGuard()
        {
            var source=Unknown(CoincidentNative());
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            Check(!review.Clear&&!review.Complete,"known collision and unresolved coverage independently visible");
            Check(review.Conflicts.Count==1&&review.Unresolved.Count==1,"neither failure category suppresses the other");
            Reject(()=>review.RequireCompleteClear(),"known conflict plus incomplete coverage fails complete guard");
        }
        private static void MarkerExcluded()
        {
            var source=Project(Primitive());
            source.Graph.AddComponent(Other,new ComponentDefinitionId("reference.voltage"),"GND");
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            Check(review.Clear&&review.Complete,"explicit datum marker has no physical obstacle solid");
            Check(review.IgnoredMarkers==1,"ignored datum marker counted rather than silently discarded");
            Check(review.CheckedNativeOwners==0,"marker not counted as reviewed physical package");
        }
        private static void CandidatePoseUsed()
        {
            var source=CoincidentNative();
            var pose=Current(source);
            pose.X=-.2;
            var review=MixedBodyClearance.Inspect(source,Owner,pose);
            Check(review.Clear,"candidate world proposal used instead of saved owner placement");
            Near(review.Candidate.Boxes[0].X,-.2,"candidate body follows proposed position");
            Check(!MixedBodyClearance.Inspect(source,Owner,Current(source)).Clear,"query did not move saved candidate away from obstacle");
        }
        private static void OwnerNotObstacle()
        {
            var source=AddNative(new LabProject(),Other,new Placement());
            var review=MixedBodyClearance.Inspect(source,Other,new Placement());
            Check(review.Clear,"native candidate does not collide with its saved self");
            Check(review.CheckedNativeOwners==0,"native candidate excluded from obstacle count");
        }
        private static void SourceUnchanged()
        {
            var source=CoincidentNative();
            string before=source.ToJson();
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            review.Describe();
            Reject(()=>review.RequireKnownClear(),"guard refusal exercised without edit");
            SameDocument(source,before,"mixed inspection and refusal preserve source package, placement and contacts");
        }
        private static void RetainedMoveGuard()
        {
            var source=AddNative(Project(Primitive()),Other,new Placement(.25,.1,.03,0));
            string before=source.ToJson();
            var pose=Current(source);
            pose.X=.25;
            Reject(()=>PhysicalRetainedMotion.PlaceFree(source,Owner,pose),"retained free motion refuses supported native obstacle");
            SameDocument(source,before,"mixed move refusal is not a detached or translated partial edit");
        }
        private static void ReadOnlyFindings()
        {
            var source=Unknown(CoincidentNative());
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            var conflicts=(System.Collections.Generic.IList<MixedBodyConflict>)review.Conflicts;
            var unresolved=(System.Collections.Generic.IList<NativeBodyBounds>)review.Unresolved;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>conflicts.Clear(),"mixed conflict findings immutable");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>unresolved.Clear(),"mixed unresolved findings immutable");
        }
        private static void StableOrder()
        {
            var source=Project(Primitive());
            source=AddRetained(source,"z.obstacle",Current(source));
            source=AddRetained(source,"a.obstacle",Current(source));
            var review=MixedBodyClearance.Inspect(source,Owner,Current(source));
            Check(review.Conflicts.Select(c=>c.Owner.Value).SequenceEqual(new[] {"a.obstacle","z.obstacle"}),"conflict owners use stable ordinal order");
        }
        private static void InvalidInputs()
        {
            var source=Free();
            Reject(()=>MixedBodyClearance.Inspect(source,Owner,Current(source),-.001),"negative mixed margin");
            Reject(()=>MixedBodyClearance.Inspect(source,Owner,Current(source),.021),"oversize mixed margin");
            Reject(()=>MixedBodyClearance.Inspect(source,Owner,Current(source),double.NaN),"nonfinite mixed margin");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>MixedBodyClearance.Inspect(null,Owner,new Placement()),"null mixed project");
        }
        private static void UnknownCandidate()
        {
            var source=Unknown(new LabProject());
            Reject(()=>MixedBodyClearance.Inspect(source,new ComponentInstanceId("native.unknown"),new Placement()),"unknown candidate cannot use fallback dimensions");
            Reject(()=>MixedBodyClearance.Inspect(new LabProject(),Owner,new Placement()),"missing candidate owner");
        }
        private static void ReportBoundaries()
        {
            var source=Unknown(Project(Primitive()));
            string text=MixedBodyClearance.Inspect(source,Owner,Current(source)).Describe();
            Check(text.Contains("NOT a complete-scene pass"),"partial coverage reported explicitly");
            Check(text.Contains("manufacturer CAD"),"mixed body report excludes CAD qualification");
            Check(text.Contains("conductors"),"mixed body report does not absorb conductor review");
            Check(text.Contains("native.unknown"),"coverage hole owner appears in report");
        }
    }
}
