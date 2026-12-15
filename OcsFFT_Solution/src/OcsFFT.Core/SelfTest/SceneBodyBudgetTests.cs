using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MixedBodyFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SceneBodyBudgetTests
    {
        public static void Run()
        {
            DefaultLimits();
            MaximumLimits();
            MinimumLimits();
            NegativeOwnerLimit();
            NegativePairLimit();
            IntegerExtremes();
            KnownPairFormula();
            UnknownDoesNotAddKnownPair();
            MarkerDoesNotAddKnownPair();
            CarrierSolidsDoNotAddOwnerPairs();
            TruncationIsDeterministic();
            PairPrefixesAreStable();
            ClearPrefixNotAcceptance();
            UnresolvedPrefixNotAcceptance();
            CompleteAtExactCapacity();
            LargerBudgetMonotonic();
            ExactMarginBoundaries();
            InvalidMarginExtremes();
            MissingPoseDoesNotAbortOtherRows();
            FindingsSurviveAnotherInvalidOwner();
        }
        private static LabProject Four(bool overlapping=true)
        {
            var source=Project(Primitive());
            for(int index=0;index<3;index++)
                source=AddRetained(source,"budget."+index,new Placement(overlapping?.2:-.2+index*.05,.1,.03,0));
            return source;
        }
        private static void DefaultLimits()
        {
            var review=PhysicalSceneBodyReview.Inspect(new LabProject());
            Check(review.OwnerBudget==512,"default owner budget documented and finite");
            Check(review.PairBudget==32768,"default pair budget documented and finite");
            Near(review.Margin,0,"default scene review adds no hidden margin");
        }
        private static void MaximumLimits()
        {
            var review=PhysicalSceneBodyReview.Inspect(new LabProject(),4096,1048576);
            Check(review.OwnerBudget==PhysicalSceneBodyReview.MaximumOwnerBudget,"explicit maximum owner budget accepted");
            Check(review.PairBudget==PhysicalSceneBodyReview.MaximumPairBudget,"explicit maximum pair budget accepted");
            Check(review.ReviewComplete,"empty scene at maximum capacity still complete");
        }
        private static void MinimumLimits()
        {
            var review=PhysicalSceneBodyReview.Inspect(Project(Primitive()),1,1);
            Check(review.ReviewComplete,"one owner fits minimum budgets");
            Check(review.TestedPairs==0&&!review.PairBudgetReached,"no unnecessary pair work for singleton");
        }
        private static void NegativeOwnerLimit()
        {
            Reject(()=>PhysicalSceneBodyReview.Inspect(new LabProject(),ownerBudget:-1),"negative owner limit");
            Reject(()=>PhysicalSceneBodyReview.Inspect(new LabProject(),ownerBudget:int.MinValue),"minimum integer owner limit");
        }
        private static void NegativePairLimit()
        {
            Reject(()=>PhysicalSceneBodyReview.Inspect(new LabProject(),pairBudget:-1),"negative pair limit");
            Reject(()=>PhysicalSceneBodyReview.Inspect(new LabProject(),pairBudget:int.MinValue),"minimum integer pair limit");
        }
        private static void IntegerExtremes()
        {
            Reject(()=>PhysicalSceneBodyReview.Inspect(new LabProject(),ownerBudget:int.MaxValue),"owner budget cannot overflow allocation planning");
            Reject(()=>PhysicalSceneBodyReview.Inspect(new LabProject(),pairBudget:int.MaxValue),"pair budget cannot bypass bounded review policy");
        }
        private static void KnownPairFormula()
        {
            var review=PhysicalSceneBodyReview.Inspect(Four());
            Check(review.ProjectOwnerCount==4,"authored four owner inventory");
            Check(review.PossibleKnownPairs==6&&review.TestedPairs==6,"known owner count determines unordered pair formula");
            Check(review.Conflicts.Count==6,"all overlapping owner pairs retained");
        }
        private static void UnknownDoesNotAddKnownPair()
        {
            var review=PhysicalSceneBodyReview.Inspect(Unknown(Four()));
            Check(review.ProjectOwnerCount==5,"unknown owner included in total owner count");
            Check(review.PossibleKnownPairs==6,"unknown geometry does not add fabricated testable pairs");
            Check(!review.CoverageComplete,"unknown owner still invalidates complete coverage");
        }
        private static void MarkerDoesNotAddKnownPair()
        {
            var source=Four();
            source.Graph.AddComponent(Other,new ComponentDefinitionId("reference.voltage"),"GND");
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.ProjectOwnerCount==5&&review.Rows.Count==5,"marker inventoried with all physical owners");
            Check(review.PossibleKnownPairs==6&&review.CoverageComplete,"nonphysical marker adds neither unknown geometry nor solid pair");
        }
        private static void CarrierSolidsDoNotAddOwnerPairs()
        {
            var source=Project(Primitive().WithCarrier());
            source=ProjectPhysicalEdits.Add(source,Other,Primitive().WithCarrier(),MountMotionFixture.Current(source),"R2");
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.PossibleKnownPairs==1&&review.TestedPairs==1,"two multi-solid owners remain one owner pair");
            Check(review.Conflicts.Count==1&&review.Conflicts[0].Contacts.Count>=2,"individual device/PCB contacts grouped under actual owner pair");
        }
        private static void TruncationIsDeterministic()
        {
            var source=Four();
            var review=PhysicalSceneBodyReview.Inspect(source,ownerBudget:2);
            Check(review.OmittedOwners==2,"exact omitted owner count at limited capacity");
            Check(review.Rows.Select(r=>r.Owner.Value).SequenceEqual(new[] {"budget.0","budget.1"}),"limited inventory canonical ordinal prefix");
            Check(review.PossibleKnownPairs==1,"limited known pair count reported for included prefix only");
        }
        private static void PairPrefixesAreStable()
        {
            var source=Four();
            var one=PhysicalSceneBodyReview.Inspect(source,pairBudget:1);
            var three=PhysicalSceneBodyReview.Inspect(source,pairBudget:3);
            Check(one.Conflicts[0].First==three.Conflicts[0].First&&one.Conflicts[0].Second==three.Conflicts[0].Second,"increasing budget preserves first deterministic pair");
            Check(three.TestedPairs==3&&three.Conflicts.Count==3,"larger budget adds exactly reviewed overlapping pairs");
        }
        private static void ClearPrefixNotAcceptance()
        {
            var review=PhysicalSceneBodyReview.Inspect(Four(false),pairBudget:1);
            Check(review.NoKnownConflict,"authored separated first pair clear");
            Check(review.PairBudgetReached&&!review.ReviewComplete,"clear reviewed prefix not a whole-scene result");
            Reject(()=>review.RequireCompleteKnownBodyReview(),"clear but truncated pair prefix refused as acceptance");
        }
        private static void UnresolvedPrefixNotAcceptance()
        {
            var review=PhysicalSceneBodyReview.Inspect(Unknown(Four(),"a.unknown"),ownerBudget:1);
            Check(review.Rows[0].Disposition==SceneBodyDisposition.Unresolved,"unknown first owner retained as unresolved prefix");
            Check(review.OmittedOwners==4&&!review.ReviewComplete,"unknown prefix and omissions both prevent acceptance");
        }
        private static void CompleteAtExactCapacity()
        {
            var review=PhysicalSceneBodyReview.Inspect(Four(),4,6);
            Check(review.OmittedOwners==0&&!review.PairBudgetReached,"exact owner and pair capacities cover all work");
            Check(review.ReviewComplete,"exact capacity means complete review, not clear bodies");
            Check(!review.NoKnownConflict,"capacity does not hide actual contacts");
        }
        private static void LargerBudgetMonotonic()
        {
            var source=Four();
            int previous=0;
            for(int budget=1;budget<=6;budget++)
            {
                var review=PhysicalSceneBodyReview.Inspect(source,pairBudget:budget);
                Check(review.TestedPairs==budget,"review work bounded exactly by authored pair budget");
                Check(review.Conflicts.Count>=previous,"larger pair prefix does not erase prior contacts");
                previous=review.Conflicts.Count;
            }
        }
        private static void ExactMarginBoundaries()
        {
            var zero=PhysicalSceneBodyReview.Inspect(new LabProject(),margin:0);
            var maximum=PhysicalSceneBodyReview.Inspect(new LabProject(),margin:.02);
            Near(zero.Margin,0,"zero margin accepted");
            Near(maximum.Margin,.02,"20 mm margin accepted exactly");
        }
        private static void InvalidMarginExtremes()
        {
            Reject(()=>PhysicalSceneBodyReview.Inspect(new LabProject(),margin:double.NaN),"NaN scene margin");
            Reject(()=>PhysicalSceneBodyReview.Inspect(new LabProject(),margin:double.NegativeInfinity),"negative infinite scene margin");
            Reject(()=>PhysicalSceneBodyReview.Inspect(new LabProject(),margin:double.MaxValue),"extreme finite scene margin");
        }
        private static void MissingPoseDoesNotAbortOtherRows()
        {
            var source=Four();
            source.Placements.Remove(new ComponentInstanceId("budget.1"));
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.Rows.Count==4,"invalid row does not abort following owner inspection");
            Check(review.Rows.Count(r=>r.Disposition==SceneBodyDisposition.Unresolved)==1,"exact invalid owner count");
            Check(review.TestedPairs==3,"remaining three valid owners still reviewed pairwise");
        }
        private static void FindingsSurviveAnotherInvalidOwner()
        {
            var source=Four();
            source.Placements.Remove(new ComponentInstanceId("budget.1"));
            var review=PhysicalSceneBodyReview.Inspect(source);
            Check(review.Conflicts.Count==3,"valid owner collision evidence survives unrelated invalid placement");
            Check(!review.ReviewComplete&&!review.NoKnownConflict,"invalid owner and actual collisions both visible");
        }
    }
}
