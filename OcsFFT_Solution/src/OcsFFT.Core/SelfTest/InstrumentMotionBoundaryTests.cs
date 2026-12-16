using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.InstrumentMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentMotionBoundaryTests
    {
        public static void Run()
        {
            InvalidIds();
            InvalidCoordinates();
            InvalidAngles();
            CollisionDestinations();
            DeskExtents();
            RotationCollision();
            RotationDeskBoundary();
            InvalidSource();
            RejectWithoutSourceMutation();
        }
        private static void InvalidIds()
        {
            foreach(string id in new[] {null,"","scope","$Scope","$scope ","$unknown","$supply/1"})
            {
                var source=Source();
                Bad(()=>BenchInstrumentMotion.RequireId(id),"unknown instrument identifier refused");
                Bad(()=>BenchInstrumentMotion.MoveTo(source,id,0,.4),"unknown move owner refused");
                Bad(()=>BenchInstrumentMotion.Nudge(source,id,.01,0),"unknown nudge owner refused");
                Bad(()=>BenchInstrumentMotion.Rotate(source,id,90),"unknown rotation owner refused");
                Near(source.InstrumentLayout.Y(Scope),.132,"invalid owner never modifies real scope");
            }
        }
        private static void InvalidCoordinates()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,double.MaxValue,-double.MaxValue})
            foreach(string id in Instruments)
            {
                var source=Source();
                var saved=ProjectPhysicalEdits.Copy(source);
                Bad(()=>BenchInstrumentMotion.MoveTo(source,id,bad,.4),"invalid body X refused");
                Bad(()=>BenchInstrumentMotion.MoveTo(source,id,0,bad),"invalid body Y refused");
                Bad(()=>BenchInstrumentMotion.Nudge(source,id,bad,0),"invalid displacement X refused");
                Bad(()=>BenchInstrumentMotion.Nudge(source,id,0,bad),"invalid displacement Y refused");
                Same(source,saved,"invalid numeric movement preserves source");
            }
        }
        private static void InvalidAngles()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,-450,-360.001,-91,-89.999,-1,.001,22.5,89.999,90.001,361,720})
            foreach(string id in Instruments)
            {
                var source=Source();
                var saved=ProjectPhysicalEdits.Copy(source);
                Bad(()=>BenchInstrumentMotion.Rotate(source,id,bad),"unsupported rotation is not silently snapped");
                Same(source,saved,"invalid rotation preserves complete source");
                Near(source.InstrumentLayout.Angle(id),0,"invalid angle never persists intermediate turn");
            }
        }
        private static void CollisionDestinations()
        {
            foreach(string moving in Instruments)
            foreach(string obstacle in Instruments)
            {
                if(moving==obstacle) continue;
                var source=Source();
                var saved=ProjectPhysicalEdits.Copy(source);
                double x=source.InstrumentLayout.X(obstacle);
                double y=source.InstrumentLayout.Y(obstacle);
                Bad(()=>BenchInstrumentMotion.MoveTo(source,moving,x,y),"instrument body cannot occupy another body's centre");
                Bad(()=>BenchInstrumentMotion.Nudge(source,moving,x-source.InstrumentLayout.X(moving),0),"relative movement uses same body collision guard");
                Same(source,saved,"collision refusal preserves all three body poses");
            }
        }
        private static void DeskExtents()
        {
            foreach(string id in Instruments)
            {
                var source=Source();
                double halfX=source.InstrumentLayout.HalfX(id);
                double halfY=source.InstrumentLayout.HalfY(id);
                var right=BenchInstrumentMotion.MoveTo(source,id,.98-halfX,.4).After();
                Near(right.InstrumentLayout.X(id),.98-halfX,"complete body fits at right desk boundary");
                Bad(()=>BenchInstrumentMotion.MoveTo(source,id,.98-halfX+1e-6,.4),"right desk boundary checks body, not centre");
                var left=BenchInstrumentMotion.MoveTo(source,id,-(.98-halfX),.4).After();
                Near(left.InstrumentLayout.X(id),-(.98-halfX),"complete body fits at left desk boundary");
                Bad(()=>BenchInstrumentMotion.MoveTo(source,id,-(.98-halfX)-1e-6,.4),"left desk boundary checks body extent");
                Bad(()=>BenchInstrumentMotion.MoveTo(source,id,0,.67-halfY+1e-6),"upper desk boundary checks body extent");
                Bad(()=>BenchInstrumentMotion.MoveTo(source,id,0,-(.67-halfY)-1e-6),"lower desk boundary checks body extent");
                var upper=BenchInstrumentMotion.MoveTo(source,id,0,.67-halfY).After();
                Near(upper.InstrumentLayout.Y(id),.67-halfY,"upper boundary accepts exact complete fit");
                var lower=BenchInstrumentMotion.MoveTo(source,id,0,-(.67-halfY)).After();
                Near(lower.InstrumentLayout.Y(id),-(.67-halfY),"lower boundary accepts exact complete fit");
            }
        }
        private static void RotationCollision()
        {
            var source=Source();
            // A horizontal scope is shallow enough to sit .15 m above the
            // supply. Turning it increases its Y half-extent and collides.
            Check(source.InstrumentLayout.TryPlace(Scope,.125,.282),"rotation collision source layout valid");
            var saved=ProjectPhysicalEdits.Copy(source);
            Bad(()=>BenchInstrumentMotion.Rotate(source,Scope,90),"turning body cannot pass through nearby supply");
            Same(source,saved,"failed rotation keeps original centre, heading and other bodies");
            Near(source.InstrumentLayout.Angle(Scope),0,"rotation collision does not leave intermediate angle");
        }
        private static void RotationDeskBoundary()
        {
            var source=Source();
            Check(source.InstrumentLayout.TryPlace(Scope,-.145,.60),"shallow scope fits near upper desk edge");
            var saved=ProjectPhysicalEdits.Copy(source);
            Bad(()=>BenchInstrumentMotion.Rotate(source,Scope,90),"rotated deep body cannot cross desk edge");
            Same(source,saved,"desk-boundary rotation refusal leaves source intact");
            var half=BenchInstrumentMotion.Rotate(source,Scope,180).After();
            Near(half.InstrumentLayout.Angle(Scope),180,"half turn keeps shallow footprint and remains allowed");
            Near(half.InstrumentLayout.Y(Scope),.60,"valid boundary rotation never translates centre to make room");
        }
        private static void InvalidSource()
        {
            Bad(()=>BenchInstrumentMotion.MoveTo(null,Scope,0,.4),"null movement document refused");
            Bad(()=>BenchInstrumentMotion.Nudge(null,Scope,.01,0),"null nudge document refused");
            Bad(()=>BenchInstrumentMotion.Rotate(null,Scope,90),"null rotation document refused");
        }
        private static void RejectWithoutSourceMutation()
        {
            var source=Source();
            var accepted=BenchInstrumentMotion.MoveTo(source,Scope,-.145,.4).After();
            var saved=ProjectPhysicalEdits.Copy(accepted);
            Bad(()=>BenchInstrumentMotion.MoveTo(accepted,Scope,2,2),"invalid follow-up move refused");
            Same(accepted,saved,"invalid follow-up cannot roll back a previous accepted document");
            Near(source.InstrumentLayout.Y(Scope),.132,"independent original remains unchanged across accepted and refused plans");
            Near(accepted.InstrumentLayout.Y(Scope),.4,"accepted result remains stable after refusal");
        }
    }
}
