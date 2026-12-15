using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalReviewMarginCardinalityTests
    {
        public static void Run()
        {
            EmptyNegativeInfinity();
            SinglePositiveInfinity();
            SingleNegativeInfinity();
            EmptyNegativeSubnormal();
            SingleNegativeSubnormal();
            ZeroMarginAllCardinalities();
            FiniteMarginAllCardinalities();
            FailedReviewRecovery();
        }
        private static LabProject Single()
        {
            return ProjectPhysicalEdits.Add(new LabProject(),CircuitReviewFixture.First,CircuitReviewFixture.Part(),new Placement(.1,.1,.03,0),"R1");
        }
        private static void EmptyNegativeInfinity()
        {
            var source=new LabProject();
            string before=source.ToJson();
            Reject(()=>ProjectPhysicalEnvelope.Inspect(source,double.NegativeInfinity),"empty review rejects negative infinity without entering pair loop");
            Check(source.ToJson()==before,"empty invalid margin cannot alter document");
            Check(source.PhysicalParts.Count==0,"empty invalid margin cannot invent part");
        }
        private static void SinglePositiveInfinity()
        {
            var source=Single();
            string before=source.ToJson();
            Reject(()=>ProjectPhysicalEnvelope.Inspect(source,double.PositiveInfinity),"singleton review rejects positive infinity without pair loop");
            Check(source.ToJson()==before,"singleton infinite margin leaves document intact");
            Check(source.PhysicalParts.Count==1,"singleton refusal keeps actual cardinality");
        }
        private static void SingleNegativeInfinity()
        {
            var source=Single();
            Reject(()=>ProjectPhysicalEnvelope.Inspect(source,double.NegativeInfinity),"singleton review rejects negative infinity before geometry inventory");
            Check(source.Placements.TryGet(CircuitReviewFixture.First,out var pose),"singleton refusal retains authoritative placement");
            Check(pose.X==.1&&pose.Y==.1,"singleton refusal cannot move retained owner");
        }
        private static void EmptyNegativeSubnormal()
        {
            var source=new LabProject();
            Reject(()=>ProjectPhysicalEnvelope.Inspect(source,-double.Epsilon),"negative subnormal review margin cannot bypass eager validation");
            Check(ProjectPhysicalEnvelope.Inspect(source,0).Contains("Conservative pair findings: 0"),"zero margin still valid after tiny negative refusal");
        }
        private static void SingleNegativeSubnormal()
        {
            var source=Single();
            Reject(()=>ProjectPhysicalEnvelope.Inspect(source,-double.Epsilon),"singleton negative subnormal margin refused");
            Check(ProjectPhysicalEnvelope.Inspect(source,0).Contains("Conservative pair findings: 0"),"singleton valid zero review remains available");
        }
        private static void ZeroMarginAllCardinalities()
        {
            foreach(var source in new[] {new LabProject(),Single(),CircuitReviewFixture.Create()})
            {
                string before=source.ToJson();
                string report=ProjectPhysicalEnvelope.Inspect(source,0);
                Check(report.Contains("Conservative pair findings:"),"zero margin valid independently of inventory cardinality");
                Check(report.Contains("not a physical safety certificate"),"zero margin cannot promote review qualification");
                Check(source.ToJson()==before,"zero margin review cannot alter topology at any cardinality");
            }
        }
        private static void FiniteMarginAllCardinalities()
        {
            foreach(var source in new[] {new LabProject(),Single(),CircuitReviewFixture.Create()})
            {
                string before=source.ToJson();
                string report=ProjectPhysicalEnvelope.Inspect(source,.001);
                Check(report.Contains("Main-project physical envelope review"),"finite supported review has same report contract at every cardinality");
                Check(source.ToJson()==before,"finite supported review remains read-only at every cardinality");
                Check(report.Contains("Electrical topology is unchanged"),"finite margin report does not imply connectivity edits");
            }
        }
        private static void FailedReviewRecovery()
        {
            var source=Single();
            string valid=ProjectPhysicalEnvelope.Inspect(source,.001);
            Reject(()=>ProjectPhysicalEnvelope.Inspect(source,double.NaN),"invalid intermediate margin refused");
            Reject(()=>ProjectPhysicalEnvelope.Inspect(source,-1),"negative intermediate margin refused");
            Check(ProjectPhysicalEnvelope.Inspect(source,.001)==valid,"invalid review cannot poison later deterministic valid report");
            Check(source.PhysicalParts.Count==1,"review recovery retains exact physical inventory");
            Check(source.Graph.ComponentCount==1,"review recovery cannot duplicate graph owner");
        }
    }
}
