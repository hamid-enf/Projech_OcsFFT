using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.DragInputFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PointerProjectionInvariantTests
    {
        public static void Run()
        {
            PixelScaleInvariant();
            CameraTranslationInvariant();
            PlaneTranslationInvariant();
            HorizontalReflection();
            VerticalReflection();
            ScaleWithHeight();
            VerticalCameraAzimuth();
            RepeatedProjection();
            InputUsesFrozenPlane();
        }
        private static void PixelScaleInvariant()
        {
            foreach(double scale in new[] {.25,.5,1,1.5,2,3,4})
            {
                var frame=Top(800*scale,600*scale);
                foreach(var sample in new[] {(100d,100d),(200d,150d),(400d,300d),(600d,450d),(800d,600d)})
                {
                    var reference=Project(Top(),sample.Item1,sample.Item2);
                    var scaled=Project(frame,sample.Item1*scale,sample.Item2*scale);
                    Near(scaled.X,reference.X,"uniform viewport/pointer scale preserves world X");
                    Near(scaled.Y,reference.Y,"uniform viewport/pointer scale preserves world Y");
                    Near(scaled.Z,reference.Z,"uniform viewport/pointer scale preserves world plane");
                }
            }
        }
        private static void CameraTranslationInvariant()
        {
            foreach(var shift in new[] {(.3,.2),(-.4,.1),(.1,-.5),(-.2,-.3)})
            {
                Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(shift.Item1,shift.Item2,1),
                    new ExteriorPoint(0,0,-1),new ExteriorPoint(0,1,0),90,800,600,out var translated),"translated projection basis exists");
                var first=Project(translated,200,150);
                var second=Project(translated,240,180);
                var baseFirst=Project(Top(),200,150);
                var baseSecond=Project(Top(),240,180);
                Near(first.X-baseFirst.X,shift.Item1,"camera X translation adds constant world offset");
                Near(first.Y-baseFirst.Y,shift.Item2,"camera Y translation adds constant world offset");
                Near(second.X-first.X,baseSecond.X-baseFirst.X,"camera translation does not alter grab-relative X displacement");
                Near(second.Y-first.Y,baseSecond.Y-baseFirst.Y,"camera translation does not alter grab-relative Y displacement");
            }
        }
        private static void PlaneTranslationInvariant()
        {
            var reference=Project(Top(),550,240);
            foreach(double shift in new[] {-.5,0,.035,.4,2})
            {
                var translated=Project(Top(elevation:1+shift),550,240,shift);
                Near(translated.X,reference.X,"equal camera/plane Z translation preserves ray X");
                Near(translated.Y,reference.Y,"equal camera/plane Z translation preserves ray Y");
                Check(translated.Z==shift,"translated plane Z remains exact");
            }
        }
        private static void HorizontalReflection()
        {
            var frame=Top();
            foreach(double x in new[] {0d,50,200,350,400})
            {
                var first=Project(frame,x,240);
                var mirror=Project(frame,800-x,240);
                Near(mirror.X,-first.X,"screen horizontal reflection negates world X");
                Near(mirror.Y,first.Y,"screen horizontal reflection preserves world Y");
                Near(mirror.Z,first.Z,"horizontal reflection preserves plane");
            }
        }
        private static void VerticalReflection()
        {
            var frame=Top();
            foreach(double y in new[] {0d,50,150,250,300})
            {
                var first=Project(frame,500,y);
                var mirror=Project(frame,500,600-y);
                Near(mirror.X,first.X,"screen vertical reflection preserves world X");
                Near(mirror.Y,-first.Y,"screen vertical reflection negates world Y");
                Near(mirror.Z,first.Z,"vertical reflection preserves plane");
            }
        }
        private static void ScaleWithHeight()
        {
            var reference=Project(Top(),550,210);
            foreach(double height in new[] {.01,.1,.5,1,2,10,100})
            {
                var scaled=Project(Top(elevation:height),550,210);
                Near(scaled.X,reference.X*height,"camera distance scales world X linearly on parallel plane");
                Near(scaled.Y,reference.Y*height,"camera distance scales world Y linearly on parallel plane");
                Near(scaled.Z,0,"distance scaling never moves target plane");
            }
        }
        private static void VerticalCameraAzimuth()
        {
            foreach(double angle in new[] {-Math.PI,-Math.PI/2,0,Math.PI/2,Math.PI})
            {
                var up=new ExteriorPoint(-Math.Sin(angle),Math.Cos(angle),0);
                Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,1),new ExteriorPoint(0,0,-1),up,90,800,600,out var frame),"vertical camera fallback supports authored azimuth");
                var right=Project(frame,800,300);
                Near(right.X,Math.Cos(angle),"vertical camera right ray rotates with authored up X basis");
                Near(right.Y,Math.Sin(angle),"vertical camera right ray rotates with authored up Y basis");
                var top=Project(frame,400,0);
                Near(top.X,-.75*Math.Sin(angle),"vertical camera screen-up X follows azimuth");
                Near(top.Y,.75*Math.Cos(angle),"vertical camera screen-up Y follows azimuth");
            }
        }
        private static void RepeatedProjection()
        {
            var frame=Top();
            var first=Project(frame,523.125,218.75,.035);
            for(int i=0;i<256;i++)
            {
                var next=Project(frame,523.125,218.75,.035);
                Check(next.X==first.X&&next.Y==first.Y&&next.Z==first.Z,"repeated projection is bitwise deterministic within frozen frame");
            }
            Near(frame.Position.Z,1,"repeated projections never drift camera origin");
            Near(frame.Width,800,"repeated projections never drift viewport width");
        }
        private static void InputUsesFrozenPlane()
        {
            var frame=Top(elevation:1.035);
            var anchor=Project(frame,400,300,.035);
            var input=new WorkbenchDragInput(Original,400,300,800,600,anchor);
            var wrong=Project(frame,440,300,0);
            Bad(()=>input.Sample(440,300,800,600,true,wrong),"ray projected onto wrong physical plane cannot move drag");
            Check(!input.HasAcceptedSample,"wrong projection plane never starts gesture");
            var correct=Project(frame,440,300,.035);
            Check(input.Sample(440,300,800,600,true,correct)==WorkbenchDragSampleOutcome.Accepted,"same frozen plane accepts pointer motion");
            Near(input.OffsetX,.1,"correct frozen plane gives physical metre displacement");
            Near(input.OffsetY,0,"correct frozen plane does not invent vertical displacement");
            Near(input.Proposed.Z,Original.Z,"frozen input plane is independent of mechanical Z");
        }
    }
}
