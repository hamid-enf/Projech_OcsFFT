using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalSceneBodyReviewTests
    {
        public static void Run()
        {
            Empty();
            SingleRetained();
            SingleNative();
            MarkerInventory();
            UnknownInventory();
            MissingRetainedPlacement();
            MissingNativePlacement();
            MismatchedRetainedDefinition();
            KnownConflict();
            NoDuplicatePair();
            SeparatedPair();
            MixedPair();
            AllPairs();
            PairBudget();
            ExactPairBudget();
            OwnerBudget();
            ExactOwnerBudget();
            StableOwnerOrder();
            StableConflictOrder();
            InvalidBudgets();
            InvalidMargins();
            ReadOnlyInventory();
            SourceUnchanged();
            Scope();
        }
        private static LabProject Three()
        {
            var source=Project(Primitive());
            source=AddRetained(source,"z.owner",Current(source));
            return AddRetained(source,"a.owner",Current(source));
        }
        private static void Empty()
        {
            var review=PhysicalSceneBodyReview.Inspect(new LabProject());
            Check(review.Rows.Count==0&&review.Conflicts.Count==0,"empty scene no fabricated bodies or pairs");
            Check(review.ProjectOwnerCount==0&&review.TestedPairs==0,"empty inventory and pair count zero");
            Check(review.ReviewComplete&&review.NoKnownConflict,"empty scene review complete only within declared body scope");
            review.RequireCompleteKnownBodyReview();
        }
        private static void SingleRetained()
        {
            var review=PhysicalSceneBodyReview.Inspect(Free());
            Check(review.Rows.Count==1,"actual retained owner inventoried once");
            Check(review.Rows[0].Disposition==SceneBodyDisposition.RetainedConstruction,"retained inventory classification");
            Check(review.Rows[0].Bodies.Boxes.Count==2,"inventory preserves separate original device and PCB solids");
            Check(review.TestedPairs==0,"no self pair in singleton inventory");
            Check(review.ReviewComplete,"single supported retained owner reviewed completely within scope");
        }
        private static void SingleNative()
        {
            var source=AddNative(new LabProject(),Other,new Placement());
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.Rows[0].Disposition==SceneBodyDisposition.NativeReserve,"native reserve not called retained or CAD");
            Check(review.Rows[0].Bodies!=null,"native supported reserve present");
            Check(review.ReviewComplete,"simple native coverage within stated reserve scope");
        }
        private static void MarkerInventory()
        {
            var source=new LabProject();
            source.Graph.AddComponent(Other,new ComponentDefinitionId("reference.voltage"),"GND");
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.Rows.Count==1,"nonphysical marker remains visible in owner inventory");
            Check(review.Rows[0].Disposition==SceneBodyDisposition.NonPhysicalMarker,"datum marker explicitly classified");
            Check(review.Rows[0].Bodies==null,"marker has no mechanical solid");
            Check(review.PossibleKnownPairs==0&&review.ReviewComplete,"marker creates no fabricated pair review work");
        }
        private static void UnknownInventory()
        {
            var review=PhysicalSceneBodyReview.Inspect(Unknown(new LabProject()));
            Check(review.NoKnownConflict,"unknown owner not fabricated as a collision");
            Check(!review.CoverageComplete&&!review.ReviewComplete,"unknown owner prevents complete review");
            Check(review.Rows.Single().Disposition==SceneBodyDisposition.Unresolved,"unknown inventory classification");
            Reject(()=>review.RequireCompleteKnownBodyReview(),"unresolved scene cannot pass complete guard");
        }
        private static void MissingRetainedPlacement()
        {
            var source=Free();
            source.Placements=new PlacementMap();
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.Rows[0].Disposition==SceneBodyDisposition.Unresolved,"invalid retained placement recorded as coverage hole");
            Check(review.Rows[0].Detail.Contains("placement"),"invalid retained row carries actual failure detail");
            Check(!review.ReviewComplete,"missing retained pose not silently skipped");
        }
        private static void MissingNativePlacement()
        {
            var source=AddNative(new LabProject(),Other,new Placement());
            source.Placements=new PlacementMap();
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.Rows[0].Disposition==SceneBodyDisposition.Unresolved,"missing native placement becomes visible coverage hole");
            Check(!review.ReviewComplete,"native missing pose not assumed at origin");
        }
        private static void MismatchedRetainedDefinition()
        {
            var source=Free();
            source.Graph.RemoveComponent(Owner);
            source.Graph.AddComponent(Owner,SimpleNative().Definition,"R1");
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.Rows[0].Disposition==SceneBodyDisposition.Unresolved,"mismatched physical metadata cannot replace actual definition");
            Check(review.Rows[0].Bodies==null,"mismatched owner not inspected under obsolete retained geometry");
        }
        private static void KnownConflict()
        {
            var source=Project(Primitive());
            source=AddRetained(source,"other",Current(source));
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.ReviewComplete&&!review.NoKnownConflict,"complete coverage is independent of collision outcome");
            Check(review.Conflicts.Count==1,"one overlapping owner pair");
            Check(review.TestedPairs==1&&review.PossibleKnownPairs==1,"one pair tested completely");
            Reject(()=>review.RequireCompleteKnownBodyReview(),"complete collision review cannot become clear pass");
        }
        private static void NoDuplicatePair()
        {
            var review=PhysicalSceneBodyReview.Inspect(Three());
            Check(review.Conflicts.Count==3,"three overlapping owners produce three unordered pairs");
            Check(review.Conflicts.Select(p=>p.First.Value+":"+p.Second.Value).Distinct().Count()==3,"no repeated owner pair");
            Check(review.Conflicts.All(p=>p.First!=p.Second),"no owner self conflict");
            Check(review.Conflicts.All(p=>StringComparer.Ordinal.Compare(p.First.Value,p.Second.Value)<0),"each pair in canonical ordinal order");
        }
        private static void SeparatedPair()
        {
            var source=AddRetained(Project(Primitive()),"other",new Placement(-.2,-.2,.03,0));
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.ReviewComplete&&review.NoKnownConflict,"separated bodies inspected completely");
            Check(review.TestedPairs==1,"clear pair still counted as reviewed");
            review.RequireCompleteKnownBodyReview();
        }
        private static void MixedPair()
        {
            var review=PhysicalSceneBodyReview.Inspect(CoincidentNative());
            Check(review.Rows.Count(r=>r.Disposition==SceneBodyDisposition.RetainedConstruction)==1,"mixed inventory retained count");
            Check(review.Rows.Count(r=>r.Disposition==SceneBodyDisposition.NativeReserve)==1,"mixed inventory native count");
            Check(review.Conflicts.Count==1,"mixed owner collision included");
            Check(review.Conflicts[0].Contacts.Count>0,"mixed pair retains solid-role evidence");
        }
        private static void AllPairs()
        {
            var source=Three();
            source=AddRetained(source,"fourth",new Placement(-.2,-.2,.03,0));
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.TestedPairs==6&&review.PossibleKnownPairs==6,"four known owners require n(n-1)/2 pairs");
            Check(!review.PairBudgetReached,"default budget covers authored small scene");
            Check(review.Conflicts.Count==3,"separated fourth owner adds reviewed clear pairs but no conflicts");
        }
        private static void PairBudget()
        {
            var review=PhysicalSceneBodyReview.Inspect(Three(),pairBudget:1);
            Check(review.TestedPairs==1&&review.PossibleKnownPairs==3,"pair budget actual and possible counts explicit");
            Check(review.PairBudgetReached,"pair exhaustion visible");
            Check(review.CoverageComplete&&!review.ReviewComplete,"owner coverage does not conceal omitted pair review");
            Check(review.Conflicts.Count==1,"findings from reviewed prefix preserved");
            Reject(()=>review.RequireCompleteKnownBodyReview(),"bounded pair prefix cannot pass complete guard");
        }
        private static void ExactPairBudget()
        {
            var review=PhysicalSceneBodyReview.Inspect(Three(),pairBudget:3);
            Check(review.TestedPairs==3&&!review.PairBudgetReached,"exact pair capacity is not falsely reported truncated");
            Check(review.ReviewComplete,"exact-capacity pair review complete");
        }
        private static void OwnerBudget()
        {
            var review=PhysicalSceneBodyReview.Inspect(Three(),ownerBudget:2);
            Check(review.ProjectOwnerCount==3&&review.Rows.Count==2,"actual and inventoried owner counts separate");
            Check(review.OmittedOwners==1,"owner truncation count explicit");
            Check(!review.CoverageComplete&&!review.ReviewComplete,"budget omission prevents complete review");
            Check(review.TestedPairs==1,"pairs only among inventoried known bodies");
        }
        private static void ExactOwnerBudget()
        {
            var review=PhysicalSceneBodyReview.Inspect(Three(),ownerBudget:3);
            Check(review.Rows.Count==3&&review.OmittedOwners==0,"exact owner capacity no false omission");
            Check(review.ReviewComplete,"all owners and pairs reviewed at exact owner capacity");
        }
        private static void StableOwnerOrder()
        {
            var review=PhysicalSceneBodyReview.Inspect(Three());
            Check(review.Rows.Select(r=>r.Owner.Value).SequenceEqual(new[] {"a.owner",Owner.Value,"z.owner"}),"scene inventory stable ordinal owner order");
            var limited=PhysicalSceneBodyReview.Inspect(Three(),ownerBudget:1);
            Check(limited.Rows[0].Owner.Value=="a.owner","budget prefix stable independent of insertion order");
        }
        private static void StableConflictOrder()
        {
            var review=PhysicalSceneBodyReview.Inspect(Three());
            var pairs=review.Conflicts.Select(p=>p.First.Value+"/"+p.Second.Value).ToArray();
            Check(pairs.SequenceEqual(new[] {"a.owner/"+Owner.Value,"a.owner/z.owner",Owner.Value+"/z.owner"}),"pair report deterministic nested ordinal traversal");
        }
        private static void InvalidBudgets()
        {
            var source=new LabProject();
            Reject(()=>PhysicalSceneBodyReview.Inspect(source,ownerBudget:0),"zero owner budget");
            Reject(()=>PhysicalSceneBodyReview.Inspect(source,ownerBudget:4097),"excess owner budget");
            Reject(()=>PhysicalSceneBodyReview.Inspect(source,pairBudget:0),"zero pair budget");
            Reject(()=>PhysicalSceneBodyReview.Inspect(source,pairBudget:1048577),"excess pair budget");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PhysicalSceneBodyReview.Inspect(null),"null scene inventory source");
        }
        private static void InvalidMargins()
        {
            var source=new LabProject();
            Reject(()=>PhysicalSceneBodyReview.Inspect(source,margin:-.001),"negative scene margin");
            Reject(()=>PhysicalSceneBodyReview.Inspect(source,margin:.021),"oversize scene margin");
            Reject(()=>PhysicalSceneBodyReview.Inspect(source,margin:double.PositiveInfinity),"infinite scene margin");
        }
        private static void ReadOnlyInventory()
        {
            var review=PhysicalSceneBodyReview.Inspect(Three());
            var rows=(System.Collections.Generic.IList<SceneBodyRow>)review.Rows;
            var pairs=(System.Collections.Generic.IList<SceneBodyPair>)review.Conflicts;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>rows.Clear(),"scene inventory rows immutable");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>pairs.Clear(),"scene inventory findings immutable");
        }
        private static void SourceUnchanged()
        {
            var source=Three();
            string before=source.ToJson();
            var review=PhysicalSceneBodyReview.Inspect(source,ownerBudget:2,pairBudget:1);
            review.Describe();
            review.ToCsv();
            review.ConflictCsv();
            SameDocument(source,before,"bounded review and exports do not alter project, contacts or original package");
        }
        private static void Scope()
        {
            string text=PhysicalSceneBodyReview.Inspect(Unknown(new LabProject())).Describe();
            Check(text.Contains("not a pass"),"incomplete report cannot be read as an absence-of-conflict pass");
            Check(text.Contains("manufacturer"),"scene inventory no manufacturer geometry claim");
            Check(text.Contains("safety"),"scene inventory no mechanical safety certification");
            Check(text.Contains("native.unknown"),"scene inventory identifies unresolved owner");
        }
    }
}
