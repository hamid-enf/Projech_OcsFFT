using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalEnvelopeClearanceBoundaryTests
    {
        public static void Run()
        {
            Coincident();
            FaceTouch();
            EdgeTouch();
            CornerTouch();
            XGap();
            YGap();
            ZGap();
            DiagonalGap();
            Containment();
            ZeroVolume();
            MarginClosesGap();
            MarginBelowGap();
            NegativeMargin();
            NonfiniteMargin();
            NullEnvelope();
            CoordinateLimits();
            ReversedBounds();
            NonfiniteBounds();
            CableProjection();
            CableSnapshot();
            ReviewEmpty();
            ReviewPair();
            ReviewInvalidEmpty();
            ReviewInvalidPopulated();
            ReviewNull();
            ReviewNonmutating();
        }
        private static ProjectPhysicalEnvelope Box() => new ProjectPhysicalEnvelope(0,.01,0,.02,0,.03);
        private static void Coincident()
        {
            var a=Box();
            var b=Box();
            Check(a.Intersects(b),"coincident body envelopes intersect");
            Check(b.Intersects(a),"coincident intersection symmetric");
            Near(a.Separation(b),0,"coincident body separation zero");
            Check(!ReferenceEquals(a,b),"independent equal envelopes remain independent instances");
        }
        private static void FaceTouch()
        {
            var a=Box();
            var b=new ProjectPhysicalEnvelope(.01,.02,0,.02,0,.03);
            Check(a.Intersects(b),"touching face treated conservatively as overlap");
            Check(b.Intersects(a),"face contact symmetric");
            Near(a.Separation(b),0,"face contact separation zero");
        }
        private static void EdgeTouch()
        {
            var a=Box();
            var b=new ProjectPhysicalEnvelope(.01,.02,.02,.03,0,.03);
            Check(a.Intersects(b),"touching edge treated conservatively as overlap");
            Check(b.Intersects(a),"edge contact symmetric");
            Near(a.Separation(b),0,"edge contact separation zero");
        }
        private static void CornerTouch()
        {
            var a=Box();
            var b=new ProjectPhysicalEnvelope(.01,.02,.02,.03,.03,.04);
            Check(a.Intersects(b),"touching corner treated conservatively as overlap");
            Check(b.Intersects(a),"corner contact symmetric");
            Near(a.Separation(b),0,"corner contact separation zero");
        }
        private static void XGap()
        {
            var a=Box();
            var b=new ProjectPhysicalEnvelope(.014,.024,0,.02,0,.03);
            Check(!a.Intersects(b),"positive X clearance not reported as intersection");
            Check(!b.Intersects(a),"X clearance rejection symmetric");
            Near(a.Separation(b),.004,"X separation measured between nearest faces");
            Near(b.Separation(a),.004,"X separation symmetric");
        }
        private static void YGap()
        {
            var a=Box();
            var b=new ProjectPhysicalEnvelope(0,.01,.024,.034,0,.03);
            Check(!a.Intersects(b),"positive Y clearance not reported as intersection");
            Near(a.Separation(b),.004,"Y separation measured between nearest faces");
            Near(b.Separation(a),.004,"Y separation symmetric");
        }
        private static void ZGap()
        {
            var a=Box();
            var b=new ProjectPhysicalEnvelope(0,.01,0,.02,.034,.044);
            Check(!a.Intersects(b),"positive Z clearance not reported as intersection");
            Near(a.Separation(b),.004,"Z separation measured between nearest faces");
            Near(b.Separation(a),.004,"Z separation symmetric");
        }
        private static void DiagonalGap()
        {
            var a=Box();
            var b=new ProjectPhysicalEnvelope(.013,.02,.024,.03,0,.03);
            Check(!a.Intersects(b),"diagonal clearance not an overlap");
            Near(a.Separation(b),.005,"diagonal nearest distance uses Euclidean three-four-five relation");
            Near(b.Separation(a),.005,"diagonal nearest distance symmetric");
        }
        private static void Containment()
        {
            var outer=Box();
            var inner=new ProjectPhysicalEnvelope(.001,.002,.001,.002,.001,.002);
            Check(outer.Intersects(inner),"contained body intersects containing body");
            Check(inner.Intersects(outer),"containment overlap symmetric");
            Near(outer.Separation(inner),0,"contained envelope separation zero");
        }
        private static void ZeroVolume()
        {
            var point=new ProjectPhysicalEnvelope(.005,.005,.005,.005,.005,.005);
            Check(point.Intersects(Box()),"zero-volume envelope inside body remains conservative overlap");
            Near(point.Separation(Box()),0,"interior point has zero body clearance");
            Check(point.MinX==point.MaxX,"zero thickness not silently expanded");
        }
        private static void MarginClosesGap()
        {
            var a=Box();
            var b=new ProjectPhysicalEnvelope(.011,.02,0,.02,0,.03);
            Check(a.Intersects(b,.0011),"explicit clearance margin closes submargin X gap");
            Check(b.Intersects(a,.0011),"margin closure symmetric");
            Near(a.Separation(b),.001,"margin query cannot alter geometric separation");
        }
        private static void MarginBelowGap()
        {
            var a=Box();
            var b=new ProjectPhysicalEnvelope(.012,.02,0,.02,0,.03);
            Check(!a.Intersects(b,.001),"margin below gap does not report contact");
            Check(!b.Intersects(a,.001),"subgap margin symmetric");
            Near(a.Separation(b),.002,"subgap margin does not change source geometry");
        }
        private static void NegativeMargin()
        {
            var a=Box();
            Reject(()=>a.Intersects(Box(),-.001),"negative margin cannot shrink body silently");
            Reject(()=>a.Intersects(a,-double.Epsilon),"even subnormal negative margin refused");
            Check(a.Intersects(Box(),0),"zero margin remains supported");
        }
        private static void NonfiniteMargin()
        {
            var a=Box();
            Reject(()=>a.Intersects(Box(),double.NaN),"NaN margin cannot suppress pair findings");
            Reject(()=>a.Intersects(Box(),double.PositiveInfinity),"infinite margin cannot mark every pair");
            Reject(()=>a.Intersects(Box(),double.NegativeInfinity),"negative infinite margin refused");
        }
        private static void NullEnvelope()
        {
            var a=Box();
            Reject(()=>a.Intersects(null),"null intersection operand refused");
            Reject(()=>a.Separation(null),"null separation operand refused");
            Near(a.MaxX,.01,"null query cannot modify valid body bound");
        }
        private static void CoordinateLimits()
        {
            var a=new ProjectPhysicalEnvelope(-2,2,-2,2,-2,2);
            Check(a.MinX== -2&&a.MaxX==2,"explicit coordinate limits retained");
            Reject(()=>new ProjectPhysicalEnvelope(-2.0001,0,0,0,0,0),"out-of-support minimum bound refused");
            Reject(()=>new ProjectPhysicalEnvelope(0,2.0001,0,0,0,0),"out-of-support maximum bound refused");
        }
        private static void ReversedBounds()
        {
            Reject(()=>new ProjectPhysicalEnvelope(1,0,0,1,0,1),"reversed X body bounds refused");
            Reject(()=>new ProjectPhysicalEnvelope(0,1,1,0,0,1),"reversed Y body bounds refused");
            Reject(()=>new ProjectPhysicalEnvelope(0,1,0,1,1,0),"reversed Z body bounds refused");
        }
        private static void NonfiniteBounds()
        {
            Reject(()=>new ProjectPhysicalEnvelope(double.NaN,0,0,1,0,1),"NaN bound refused");
            Reject(()=>new ProjectPhysicalEnvelope(0,1,0,double.PositiveInfinity,0,1),"infinite Y bound refused");
            Reject(()=>new ProjectPhysicalEnvelope(0,1,0,1,double.NegativeInfinity,0),"infinite Z bound refused");
        }
        private static void CableProjection()
        {
            var a=Box();
            var obstacle=a.CableObstacle();
            Check(obstacle.Left==a.MinX&&obstacle.Right==a.MaxX,"cable obstacle carries body X projection");
            Check(obstacle.Bottom==a.MinY&&obstacle.Top==a.MaxY,"cable obstacle carries body Y projection");
            Check(obstacle.Height==a.MaxZ,"cable obstacle carries absolute body ceiling");
            Check(!obstacle.Block,"body envelope does not invent cable electrical block");
        }
        private static void CableSnapshot()
        {
            var a=Box();
            var first=a.CableObstacle();
            first.Left=-1;
            first.Height=1;
            var second=a.CableObstacle();
            Check(second.Left==0,"mutable cable obstacle cannot change source envelope");
            Check(second.Height==.03,"mutable cable ceiling cannot change future snapshot");
            Check(!ReferenceEquals(first,second),"each cable obstacle independently owned");
        }
        private static void ReviewEmpty()
        {
            var project=new LabProject();
            string report=ProjectPhysicalEnvelope.Inspect(project,0);
            Check(report.Contains("Conservative pair findings: 0"),"empty project review has explicit zero pair findings");
            Check(report.Contains("not a physical safety certificate"),"empty review cannot imply mechanical qualification");
            Check(project.PhysicalParts.Count==0,"empty review cannot synthesize physical parts");
        }
        private static void ReviewPair()
        {
            var project=CircuitReviewFixture.Create();
            string report=ProjectPhysicalEnvelope.Inspect(project);
            Check(report.Contains(CircuitReviewFixture.First.Value),"pair review identifies first retained owner");
            Check(report.Contains(CircuitReviewFixture.Second.Value),"pair review identifies second retained owner");
            Check(report.Contains("Electrical topology is unchanged"),"pair report states topology separation");
            Check(report.Contains("not manufacturer CAD"),"pair report retains conservative geometry limitation");
        }
        private static void ReviewInvalidEmpty()
        {
            var project=new LabProject();
            Reject(()=>ProjectPhysicalEnvelope.Inspect(project,-.001),"empty inventory cannot bypass negative margin validation");
            Reject(()=>ProjectPhysicalEnvelope.Inspect(project,double.NaN),"empty inventory cannot bypass NaN margin validation");
            Reject(()=>ProjectPhysicalEnvelope.Inspect(project,double.PositiveInfinity),"empty inventory cannot bypass infinity margin validation");
            Check(project.PhysicalParts.Count==0,"invalid empty review does not create parts");
        }
        private static void ReviewInvalidPopulated()
        {
            var project=CircuitReviewFixture.Create();
            string original=project.ToJson();
            Reject(()=>ProjectPhysicalEnvelope.Inspect(project,-1),"populated review refuses invalid margin");
            Reject(()=>ProjectPhysicalEnvelope.Inspect(project,double.NaN),"populated review refuses NaN margin");
            Check(project.ToJson()==original,"failed review cannot mutate populated project");
        }
        private static void ReviewNull()
        {
            Reject(()=>ProjectPhysicalEnvelope.Inspect(null),"review requires explicit project");
            Reject(()=>ProjectPhysicalEnvelope.Create(null,default(Placement)),"body creation requires explicit retained definition");
        }
        private static void ReviewNonmutating()
        {
            var project=CircuitReviewFixture.Create(route:true);
            string original=project.ToJson();
            string first=ProjectPhysicalEnvelope.Inspect(project,0);
            string second=ProjectPhysicalEnvelope.Inspect(project,0);
            Check(first==second,"repeated body review deterministic at fixed input");
            Check(project.ToJson()==original,"body review cannot edit graph/routes/placements/retained values");
            Check(first.Contains("wire-to-wire"),"body review keeps conductor clearance out of its qualification claim");
        }
    }
}
