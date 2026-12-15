using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalEnvelopeBoundaryTests
    {
        public static void Run()
        {
            OrderedBounds();
            NonfiniteBounds();
            SupportedBounds();
            IdentityPose();
            Translation();
            QuarterTurn();
            HalfTurn();
            ArbitraryRotation();
            HeightIsNotPlanarWidth();
            TouchingBoxesIntersect();
            SeparatedBoxesDoNotIntersect();
            MarginIsExplicit();
            SeparationAlongAxes();
            SeparationIsEuclidean();
            SeparationIsSymmetric();
            ContainmentHasZeroSeparation();
            NullArguments();
        }
        private static ProjectPhysicalEnvelope Box(double x=0,double y=0,double z=0)
        {
            return new ProjectPhysicalEnvelope(x,x+.01,y,y+.02,z,z+.03);
        }
        private static void OrderedBounds()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(1,0,0,1,0,1),"envelope bounds: reversed X refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(0,1,1,0,0,1),"envelope bounds: reversed Y refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(0,1,0,1,1,0),"envelope bounds: reversed Z refused");
            var point=new ProjectPhysicalEnvelope(0,0,0,0,0,0);
            SelfTestHost.Check(point.MinX==point.MaxX&&point.MinY==point.MaxY&&point.MinZ==point.MaxZ,"envelope bounds: degenerate finite bounds remain representable");
        }
        private static void NonfiniteBounds()
        {
            foreach(double v in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(v,1,0,1,0,1),"envelope bounds: nonfinite minimum X refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(0,v,0,1,0,1),"envelope bounds: nonfinite maximum X refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(0,1,v,1,0,1),"envelope bounds: nonfinite minimum Y refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(0,1,0,v,0,1),"envelope bounds: nonfinite maximum Y refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(0,1,0,1,v,1),"envelope bounds: nonfinite minimum Z refused");
                SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(0,1,0,1,0,v),"envelope bounds: nonfinite maximum Z refused");
            }
        }
        private static void SupportedBounds()
        {
            var box=new ProjectPhysicalEnvelope(-2,2,-2,2,-2,2);
            SelfTestHost.Check(box.MinX==-2&&box.MaxZ==2,"envelope support: exact declared workspace support accepted");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(-2.01,2,0,1,0,1),"envelope support: unsupported negative extent refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>new ProjectPhysicalEnvelope(-2,2.01,0,1,0,1),"envelope support: unsupported positive extent refused");
        }
        private static void IdentityPose()
        {
            var part=CircuitReviewFixture.Part();
            var c=part.Construction();
            var envelope=ProjectPhysicalEnvelope.Create(part,new Placement(0,0,0,0));
            Close(envelope.MinX,-c.Length*.5,"envelope identity: independent primitive length sets minimum X");
            Close(envelope.MaxX,c.Length*.5,"envelope identity: independent primitive length sets maximum X");
            Close(envelope.MinY,-c.Width*.5,"envelope identity: independent primitive width sets minimum Y");
            Close(envelope.MaxY,c.Width*.5,"envelope identity: independent primitive width sets maximum Y");
            Close(envelope.MinZ,-c.Height*.5,"envelope identity: independent primitive height sets minimum Z");
            Close(envelope.MaxZ,c.Height*.5,"envelope identity: independent primitive height sets maximum Z");
        }
        private static void Translation()
        {
            var part=CircuitReviewFixture.Part();
            var a=ProjectPhysicalEnvelope.Create(part,new Placement(0,0,0,0));
            var b=ProjectPhysicalEnvelope.Create(part,new Placement(.1,-.2,.3,0));
            Close(b.MinX-a.MinX,.1,"envelope translation: lower X follows explicit placement");
            Close(b.MaxX-a.MaxX,.1,"envelope translation: upper X follows explicit placement");
            Close(b.MinY-a.MinY,-.2,"envelope translation: lower Y follows explicit placement");
            Close(b.MaxY-a.MaxY,-.2,"envelope translation: upper Y follows explicit placement");
            Close(b.MinZ-a.MinZ,.3,"envelope translation: lower Z follows explicit placement");
            Close(b.MaxZ-a.MaxZ,.3,"envelope translation: upper Z follows explicit placement");
        }
        private static void QuarterTurn()
        {
            var part=CircuitReviewFixture.Part();
            var c=part.Construction();
            var envelope=ProjectPhysicalEnvelope.Create(part,new Placement(.1,.2,.3,Math.PI*.5));
            Close(envelope.MaxX-envelope.MinX,c.Width,"envelope quarter turn: width becomes workspace X span");
            Close(envelope.MaxY-envelope.MinY,c.Length,"envelope quarter turn: length becomes workspace Y span");
            Close(envelope.MaxZ-envelope.MinZ,c.Height,"envelope quarter turn: height remains vertical");
            Close((envelope.MinX+envelope.MaxX)*.5,.1,"envelope quarter turn: center X stays at body pose");
            Close((envelope.MinY+envelope.MaxY)*.5,.2,"envelope quarter turn: center Y stays at body pose");
        }
        private static void HalfTurn()
        {
            var part=CircuitReviewFixture.Part();
            var a=ProjectPhysicalEnvelope.Create(part,new Placement(.1,.2,.3,0));
            var b=ProjectPhysicalEnvelope.Create(part,new Placement(.1,.2,.3,Math.PI));
            Close(a.MinX,b.MinX,"envelope half turn: symmetric primitive lower X unchanged");
            Close(a.MaxX,b.MaxX,"envelope half turn: symmetric primitive upper X unchanged");
            Close(a.MinY,b.MinY,"envelope half turn: symmetric primitive lower Y unchanged");
            Close(a.MaxY,b.MaxY,"envelope half turn: symmetric primitive upper Y unchanged");
        }
        private static void ArbitraryRotation()
        {
            var part=CircuitReviewFixture.Part();
            var c=part.Construction();
            const double angle=.37;
            var envelope=ProjectPhysicalEnvelope.Create(part,new Placement(0,0,0,angle));
            double x=c.Length*Math.Abs(Math.Cos(angle))+c.Width*Math.Abs(Math.Sin(angle));
            double y=c.Length*Math.Abs(Math.Sin(angle))+c.Width*Math.Abs(Math.Cos(angle));
            Close(envelope.MaxX-envelope.MinX,x,"envelope arbitrary rotation: analytic projected rectangular X span");
            Close(envelope.MaxY-envelope.MinY,y,"envelope arbitrary rotation: analytic projected rectangular Y span");
            Close(envelope.MinZ,-c.Height*.5,"envelope arbitrary rotation: no planar rotation changes vertical body extent");
        }
        private static void HeightIsNotPlanarWidth()
        {
            var part=CircuitReviewFixture.Part();
            var c=part.Construction();
            var taller=new AssemblyComponent(c.Id,c.Primitive,c.Value,c.SeriesOhms,c.Length,c.Width,.1,null,null,c.Drive,c.Environment,c.Pose,c.Terminals,c.BodyMaterial,c.LeadMaterial,c.BodyEvidence);
            var tall=part.WithConstruction(taller);
            var a=ProjectPhysicalEnvelope.Create(part,new Placement(0,0,.2,.37));
            var b=ProjectPhysicalEnvelope.Create(tall,new Placement(0,0,.2,.37));
            Close(a.MinX,b.MinX,"envelope tall body: height cannot inflate planar minimum X");
            Close(a.MaxX,b.MaxX,"envelope tall body: height cannot inflate planar maximum X");
            Close(a.MinY,b.MinY,"envelope tall body: height cannot inflate planar minimum Y");
            Close(a.MaxY,b.MaxY,"envelope tall body: height cannot inflate planar maximum Y");
            Close(b.MaxZ-b.MinZ,.1,"envelope tall body: actual height remains in vertical extent");
        }
        private static void TouchingBoxesIntersect()
        {
            var a=Box();
            SelfTestHost.Check(a.Intersects(Box(.01,0,0)),"envelope contact: touching X faces count as intersection");
            SelfTestHost.Check(a.Intersects(Box(0,.02,0)),"envelope contact: touching Y faces count as intersection");
            SelfTestHost.Check(a.Intersects(Box(0,0,.03)),"envelope contact: touching Z faces count as intersection");
            SelfTestHost.Check(a.Intersects(Box(.01,.02,.03)),"envelope contact: touching corner counts as intersection");
            SelfTestHost.Check(a.Separation(Box(.01,.02,.03))==0,"envelope contact: touching corner has zero surface separation");
        }
        private static void SeparatedBoxesDoNotIntersect()
        {
            var a=Box();
            SelfTestHost.Check(!a.Intersects(Box(.011,0,0)),"envelope gap: separated X intervals do not intersect");
            SelfTestHost.Check(!a.Intersects(Box(0,.021,0)),"envelope gap: separated Y intervals do not intersect");
            SelfTestHost.Check(!a.Intersects(Box(0,0,.031)),"envelope gap: separated Z intervals do not intersect");
            SelfTestHost.Check(!a.Intersects(Box(.02,.03,.04)),"envelope gap: diagonal gap does not count as overlap");
        }
        private static void MarginIsExplicit()
        {
            var a=Box();
            var b=Box(.012,0,0);
            SelfTestHost.Check(!a.Intersects(b,.001),"envelope margin: insufficient declared clearance does not create overlap");
            SelfTestHost.Check(a.Intersects(b,.003),"envelope margin: expanded conservative envelope identifies nearby obstacle");
            SelfTestHost.Check(!a.Intersects(b),"envelope margin: margin argument does not mutate original envelope");
            foreach(double value in new[] {-.001,double.NaN,double.PositiveInfinity})
                SelfTestHost.CheckThrows<ArgumentException>(()=>a.Intersects(b,value),"envelope margin: negative or nonfinite margin refused");
        }
        private static void SeparationAlongAxes()
        {
            var a=Box();
            Close(a.Separation(Box(.02,0,0)),.01,"envelope separation: positive X surface gap");
            Close(a.Separation(Box(-.02,0,0)),.01,"envelope separation: negative X surface gap");
            Close(a.Separation(Box(0,.04,0)),.02,"envelope separation: positive Y surface gap");
            Close(a.Separation(Box(0,-.04,0)),.02,"envelope separation: negative Y surface gap");
            Close(a.Separation(Box(0,0,.06)),.03,"envelope separation: positive Z surface gap");
            Close(a.Separation(Box(0,0,-.06)),.03,"envelope separation: negative Z surface gap");
        }
        private static void SeparationIsEuclidean()
        {
            var a=Box();
            var b=Box(.04,.06,.03);
            Close(a.Separation(b),.05,"envelope diagonal separation: independent 30mm and 40mm gaps have 50mm Euclidean distance");
            var c=Box(.02,.04,.05);
            Close(a.Separation(c),.03,"envelope spatial separation: 10mm/20mm/20mm independent gaps have 30mm distance");
        }
        private static void SeparationIsSymmetric()
        {
            var a=Box(-.1,.1,.2);
            var b=Box(.2,-.1,.1);
            Close(a.Separation(b),b.Separation(a),"envelope symmetry: separation does not depend on argument order");
            SelfTestHost.Check(a.Intersects(b)==b.Intersects(a),"envelope symmetry: overlap does not depend on argument order");
            SelfTestHost.Check(a.Intersects(b,.3)==b.Intersects(a,.3),"envelope symmetry: same explicit conservative margin gives symmetric overlap");
        }
        private static void ContainmentHasZeroSeparation()
        {
            var outer=new ProjectPhysicalEnvelope(-1,1,-1,1,-1,1);
            var inner=Box();
            SelfTestHost.Check(outer.Intersects(inner)&&inner.Intersects(outer),"envelope containment: contained body intersects enclosing body");
            SelfTestHost.Check(outer.Separation(inner)==0&&inner.Separation(outer)==0,"envelope containment: no artificial center-distance clearance");
            SelfTestHost.Check(inner.Separation(inner)==0,"envelope containment: self-separation is exactly zero");
        }
        private static void NullArguments()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectPhysicalEnvelope.Create(null,new Placement(0,0,0,0)),"envelope null: missing retained construction refused");
            SelfTestHost.CheckThrows<ArgumentException>(()=>Box().Intersects(null),"envelope null: missing obstacle refused");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>Box().Separation(null),"envelope null: missing distance target refused");
        }
        private static void Close(double actual,double expected,string context)
        {
            SelfTestHost.Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-12,context);
        }
    }
}
