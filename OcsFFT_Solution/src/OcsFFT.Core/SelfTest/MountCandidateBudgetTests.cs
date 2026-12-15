using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountCandidateBudgetTests
    {
        public static void Run()
        {
            DefaultBudget();
            SmallBudget();
            BudgetZero();
            NegativeBudget();
            ExcessBudget();
            MaximumBudget();
            BudgetReported();
            TruncatedMeansUnknown();
            CandidateCap();
            CandidateCapRefusals();
            InsertionRefusals();
            UnknownBoard();
            UnknownOwner();
            NullSearch();
            SourceImmutable();
            OrientationFiltered();
            DistanceFiltered();
            IndependentStrips();
            StableSearch();
            FitEveryCandidate();
        }
        private static PhysicalSeatCandidateSearch Search(LabProject source,PhysicalMountSearchLimits limits,int count=24)
        {
            return PhysicalSeatCandidateSearch.Find(source,Owner,Board(source).Id,maximumCandidates:count,independentStrips:true,limits:limits);
        }
        private static void DefaultBudget()
        {
            Check(PhysicalMountSearchLimits.Discovery.AnchorPairBudget==250000,"default discovery has explicit finite pair work budget");
        }
        private static void SmallBudget()
        {
            var source=SeatedPrimitive();
            var limits=new PhysicalMountSearchLimits(1,Math.PI,true,1);
            var result=Search(source,limits);
            Check(result.VisitedAnchorPairs==1,"pair visitation cannot exceed requested one-pair work budget");
            Check(result.BudgetExhausted,"search distinguishes pair-budget exhaustion from geometric exhaustion");
        }
        private static void BudgetZero()
        {
            Reject(()=>new PhysicalMountSearchLimits(1,Math.PI,true,0),"zero pair budget cannot pretend exhaustive no-fit");
        }
        private static void NegativeBudget()
        {
            Reject(()=>new PhysicalMountSearchLimits(1,Math.PI,true,-1),"negative pair budget");
        }
        private static void ExcessBudget()
        {
            Reject(()=>new PhysicalMountSearchLimits(1,Math.PI,true,5000001),"pair budget exceeds bounded discovery support");
        }
        private static void MaximumBudget()
        {
            var limits=new PhysicalMountSearchLimits(1,Math.PI,true,5000000);
            Check(limits.AnchorPairBudget==5000000,"explicit largest supported pair budget retained");
        }
        private static void BudgetReported()
        {
            var source=SeatedPrimitive();
            var result=Search(source,new PhysicalMountSearchLimits(1,Math.PI,true,1));
            Check(result.Describe().Contains("anchor pairs visited"),"discovery report includes actual bounded work metric");
            Check(result.Describe().Contains("Work budget exhausted"),"discovery report exposes work truncation");
        }
        private static void TruncatedMeansUnknown()
        {
            var source=SeatedPrimitive();
            var result=Search(source,new PhysicalMountSearchLimits(1,Math.PI,true,1));
            Check(result.Truncated,"work-budget exhaustion also marks discovery incomplete");
            Check(result.Describe().Contains("no-fit is NOT established"),"empty truncated discovery cannot be sold as impossible package fit");
        }
        private static void CandidateCap()
        {
            var source=SeatedPrimitive();
            var result=Search(source,PhysicalMountSearchLimits.Discovery,1);
            Check(result.Candidates.Count<=1,"candidate result cap respected separately from work budget");
            Check(result.VisitedAnchorPairs<=PhysicalMountSearchLimits.Discovery.AnchorPairBudget,"result cap search remains work-bounded");
        }
        private static void CandidateCapRefusals()
        {
            var source=SeatedPrimitive();
            Reject(()=>Search(source,PhysicalMountSearchLimits.Discovery,0),"zero candidate limit");
            Reject(()=>Search(source,PhysicalMountSearchLimits.Discovery,129),"candidate limit above bounded result support");
        }
        private static void InsertionRefusals()
        {
            var source=SeatedPrimitive();
            Reject(()=>PhysicalSeatCandidateSearch.Find(source,Owner,Board(source).Id,insertion:double.NaN),"NaN discovery insertion");
            Reject(()=>PhysicalSeatCandidateSearch.Find(source,Owner,Board(source).Id,insertion:0),"zero discovery insertion");
            Reject(()=>PhysicalSeatCandidateSearch.Find(source,Owner,Board(source).Id,insertion:.0041),"excessive discovery insertion");
        }
        private static void UnknownBoard()
        {
            var source=Free();
            Reject(()=>PhysicalSeatCandidateSearch.Find(source,Owner,new BoardId("missing")),"search cannot choose another board for absent explicit identity");
        }
        private static void UnknownOwner()
        {
            var source=Free();
            Reject(()=>PhysicalSeatCandidateSearch.Find(source,Other,Board(source).Id),"search needs existing retained terminal inventory");
        }
        private static void NullSearch()
        {
            Reject(()=>PhysicalSeatCandidateSearch.Find(null,Owner,default(BoardId)),"null discovery source");
        }
        private static void SourceImmutable()
        {
            var source=SeatedPrimitive();
            string before=source.ToJson();
            Search(source,new PhysicalMountSearchLimits(.002,1e-6,true,10000));
            CheckNoSourceMutation(source,before,"bounded candidate search");
        }
        private static void OrientationFiltered()
        {
            var source=SeatedPrimitive();
            var limits=PhysicalMountSearchLimits.Pointer(Board(source));
            var result=Search(source,limits);
            foreach(var candidate in result.Candidates)
                Check(Math.Abs(PhysicalMountGeometry.AngleDifference(candidate.Pose.RotationRadians,Current(source).RotationRadians))<=limits.MaximumAngleChange+1e-10,"every retained pointer candidate obeys angle bound before cap");
        }
        private static void DistanceFiltered()
        {
            var source=SeatedPrimitive();
            var limits=PhysicalMountSearchLimits.Pointer(Board(source));
            var result=Search(source,limits);
            foreach(var candidate in result.Candidates)
                Check(PhysicalMountGeometry.PlanarDistance(candidate.Pose,Current(source))<=limits.MaximumPlanarSnap+1e-10,"every retained pointer candidate obeys snap radius before cap");
        }
        private static void IndependentStrips()
        {
            var source=SeatedIc();
            foreach(var candidate in Search(source,PhysicalMountSearchLimits.Pointer(Board(source))).Candidates)
                Check(candidate.Targets.Values.Select(t=>t.StripId).Distinct().Count()==candidate.Targets.Count,"candidate cap cannot fill with electrically shunting header assignments");
        }
        private static void StableSearch()
        {
            var source=SeatedPrimitive();
            var limits=new PhysicalMountSearchLimits(.002,1e-6,true,10000);
            var first=Search(source,limits);
            var second=Search(source,limits);
            Check(first.Describe()==second.Describe(),"bounded discovery deterministic for same actual snapshot and limits");
        }
        private static void FitEveryCandidate()
        {
            var source=SeatedIc();
            var result=Search(source,PhysicalMountSearchLimits.Pointer(Board(source)));
            foreach(var candidate in result.Candidates)
            {
                var pose=ProjectPhysicalSeating.Fit(source,Owner,candidate.Targets,candidate.Insertion);
                SamePose(pose,candidate.Pose,"candidate uses the same exact rigid fitter as explicit adoption");
            }
        }
    }
}
