using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalTranslationReviewTests
    {
        public static void Run()
        {
            Isolated();
            Tunnelling();
            NativeObstacle();
            HeightSeparated();
            StartsInContact();
            EndsInContact();
            RotatedRigidTranslation();
            RotationRefused();
            UnknownCoverage();
            OwnerBudget();
            MarkerExcluded();
            SourcePreserved();
            ContactOrdering();
            ReadOnlyResults();
            InvalidInputs();
            Scope();
        }
        private static LabProject PathSource()
        {
            var source=ProjectPhysicalEdits.Move(Project(Primitive()),Owner,new Placement(-.1,.1,.03,0));
            return AddRetained(source,"path.obstacle",new Placement(0,.1,.03,0));
        }
        private static Placement Finish(double z=.03)
        {
            return new Placement(.1,.1,z,0);
        }
        private static void Isolated()
        {
            var source=Project(Primitive());
            var review=PhysicalTranslationReview.Inspect(source,Owner,new Placement(.25,.1,.03,0));
            Check(review.Clear&&review.Complete,"isolated retained translation clear within stated scope");
            Check(review.CheckedOwners==0&&review.Contacts.Count==0,"candidate not counted as obstacle");
            review.RequireCompleteClear();
        }
        private static void Tunnelling()
        {
            var source=PathSource();
            Check(MixedBodyClearance.Inspect(source,Owner,Current(source)).Clear,"translation starts clear");
            Check(MixedBodyClearance.Inspect(source,Owner,Finish()).Clear,"translation finishes clear");
            var review=PhysicalTranslationReview.Inspect(source,Owner,Finish());
            Check(!review.Clear&&review.Complete,"continuous path catches retained obstacle between clear endpoints");
            Check(review.Contacts.All(c=>!c.Sweep.StartsInContact&&!c.Sweep.EndsInContact),"path collision not fabricated from endpoint contact");
            Reject(()=>review.RequireCompleteClear(),"continuous collision refuses path clearance");
        }
        private static void NativeObstacle()
        {
            var source=ProjectPhysicalEdits.Move(Project(Primitive()),Owner,new Placement(-.1,.1,.03,0));
            source=AddNative(source,Other,new Placement(0,.1,.03,0));
            var review=PhysicalTranslationReview.Inspect(source,Owner,Finish());
            Check(!review.Clear&&review.CheckedOwners==1,"continuous retained motion checks native footprint reserve");
            Check(review.Contacts.All(c=>c.Obstacle==Other),"mixed path contact actual native owner");
        }
        private static void HeightSeparated()
        {
            var source=ProjectPhysicalEdits.Move(Project(Primitive()),Owner,new Placement(-.1,.1,.15,0));
            source=AddRetained(source,"low.obstacle",new Placement(0,.1,.03,0));
            var review=PhysicalTranslationReview.Inspect(source,Owner,Finish(.15));
            Check(review.Clear&&review.Complete,"linear path above separate height range clear");
            Check(review.CheckedOwners==1,"vertically separated obstacle still reviewed");
        }
        private static void StartsInContact()
        {
            var source=Project(Primitive());
            source=AddRetained(source,"start.obstacle",Current(source));
            var review=PhysicalTranslationReview.Inspect(source,Owner,new Placement(.3,.1,.03,0));
            Check(!review.Clear,"moving away from initial overlap remains a contact path");
            Check(review.Contacts.Any(c=>c.Sweep.StartsInContact),"initial overlap recorded");
        }
        private static void EndsInContact()
        {
            var source=PathSource();
            var review=PhysicalTranslationReview.Inspect(source,Owner,new Placement(0,.1,.03,0));
            Check(!review.Clear,"ending in obstacle collides");
            Check(review.Contacts.Any(c=>c.Sweep.EndsInContact),"finish overlap recorded");
        }
        private static void RotatedRigidTranslation()
        {
            var source=ProjectPhysicalEdits.Move(Project(Primitive()),Owner,new Placement(-.1,.1,.03,.4));
            source=AddRetained(source,"path.obstacle",new Placement(0,.1,.03,-.3));
            var review=PhysicalTranslationReview.Inspect(source,Owner,new Placement(.1,.1,.03,.4));
            Check(!review.Clear,"constant rotated body checked continuously against separately rotated obstacle");
            Check(review.Contacts.All(c=>c.Sweep.Start.Angle==.4),"actual constant body angle retained");
        }
        private static void RotationRefused()
        {
            Reject(()=>PhysicalTranslationReview.Inspect(PathSource(),Owner,new Placement(.1,.1,.03,.1)),"changing angle needs rotational path review, not sampled translation claim");
        }
        private static void UnknownCoverage()
        {
            var source=Unknown(Project(Primitive()));
            var review=PhysicalTranslationReview.Inspect(source,Owner,new Placement(.25,.1,.03,0));
            Check(review.Clear&&!review.Complete,"unknown native geometry prevents complete path pass");
            Check(review.Unresolved.Count==1,"unknown obstacle owner not discarded");
            Reject(()=>review.RequireCompleteClear(),"clear known paths plus unresolved owner cannot pass");
        }
        private static void OwnerBudget()
        {
            var source=AddRetained(Project(Primitive()),"a.first",new Placement(-.2,-.2,.03,0));
            var review=PhysicalTranslationReview.Inspect(source,Owner,new Placement(.25,.1,.03,0),ownerBudget:1);
            Check(!review.Complete,"owner truncation prevents path completeness even if candidate omitted");
            Check(review.CheckedOwners==1,"included obstacle still inspected when candidate outside inventory prefix");
        }
        private static void MarkerExcluded()
        {
            var source=Project(Primitive());
            source.Graph.AddComponent(Other,new ComponentDefinitionId("reference.voltage"),"GND");
            var review=PhysicalTranslationReview.Inspect(source,Owner,new Placement(.25,.1,.03,0));
            Check(review.Clear&&review.Complete,"nonphysical datum does not block physical path");
            Check(review.CheckedOwners==0,"nonphysical marker not counted as solid obstacle");
        }
        private static void SourcePreserved()
        {
            var source=PathSource();
            string before=source.ToJson();
            var review=PhysicalTranslationReview.Inspect(source,Owner,Finish());
            Reject(()=>review.RequireCompleteClear(),"path refusal exercised");
            review.Describe();
            SameDocument(source,before,"continuous review/refusal does not move or detach actual component");
        }
        private static void ContactOrdering()
        {
            var source=PathSource();
            source=AddRetained(source,"earlier.obstacle",new Placement(-.05,.1,.03,0));
            var review=PhysicalTranslationReview.Inspect(source,Owner,Finish());
            Check(review.Contacts.Count>=2,"authored two path obstacles found");
            Check(review.Contacts[0].Obstacle.Value=="earlier.obstacle","contact order starts at earliest actual path fraction");
            Check(review.Contacts.Select(c=>c.Sweep.EntryFraction.Value).SequenceEqual(review.Contacts.Select(c=>c.Sweep.EntryFraction.Value).OrderBy(v=>v)),"all contact fractions monotone in diagnostic report");
        }
        private static void ReadOnlyResults()
        {
            var review=PhysicalTranslationReview.Inspect(PathSource(),Owner,Finish());
            var contacts=(System.Collections.Generic.IList<PhysicalTranslationContact>)review.Contacts;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>contacts.Clear(),"path contacts immutable");
            var unresolved=(System.Collections.Generic.IList<SceneBodyRow>)review.Unresolved;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>unresolved.Clear(),"path coverage holes immutable");
        }
        private static void InvalidInputs()
        {
            Reject(()=>PhysicalTranslationReview.Inspect(PathSource(),Owner,Finish(),ownerBudget:0),"path owner budget bounded");
            Reject(()=>PhysicalTranslationReview.Inspect(PathSource(),Owner,Finish(),margin:-.001),"path margin nonnegative");
            Reject(()=>PhysicalTranslationReview.Inspect(PathSource(),Other,Finish()),"path moving owner must exist as retained construction");
            Reject(()=>PhysicalTranslationReview.Inspect(PathSource(),Owner,new Placement(.6,0,0,0)),"path finish bounded by workspace");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PhysicalTranslationReview.Inspect(null,Owner,Finish()),"null path source");
        }
        private static void Scope()
        {
            string text=PhysicalTranslationReview.Inspect(PathSource(),Owner,Finish()).Describe();
            Check(text.Contains("Optional"),"continuous path diagnostic not an implicit drag commit rule");
            Check(text.Contains("pointer trace"),"pointer motion is not a measured physical trajectory");
            Check(text.Contains("No lead flexibility"),"path body review does not claim conductor mechanics");
            Check(text.Contains("rotation"),"fixed-orientation scope explicit");
        }
    }
}
