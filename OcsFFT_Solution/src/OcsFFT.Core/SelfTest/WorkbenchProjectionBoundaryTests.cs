using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.DragInputFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchProjectionBoundaryTests
    {
        private static readonly ExteriorPoint Position=new ExteriorPoint(0,0,1);
        private static readonly ExteriorPoint Look=new ExteriorPoint(0,0,-1);
        private static readonly ExteriorPoint Up=new ExteriorPoint(0,1,0);
        public static void Run()
        {
            InvalidViewport();
            InvalidFov();
            DegenerateBasis();
            NonFinitePointer();
            ParallelRay();
            HugeAndTinyDirections();
            FrameIdentity();
            OutsideRayIsNotClamped();
            OverflowedIntersection();
        }
        private static void InvalidViewport()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,-1,0,1,1000001})
            {
                Check(!WorkbenchProjectionFrame.TryCreate(Position,Look,Up,60,bad,600,out var widthFrame),"invalid projection width "+bad);
                Check(widthFrame==null,"invalid width leaves no partly initialized frame");
                Check(!WorkbenchProjectionFrame.TryCreate(Position,Look,Up,60,800,bad,out var heightFrame),"invalid projection height "+bad);
                Check(heightFrame==null,"invalid height leaves no partly initialized frame");
            }
            Check(WorkbenchProjectionFrame.TryCreate(Position,Look,Up,60,1.001,1.001,out _),"viewport just above one DIP can project");
            Check(WorkbenchProjectionFrame.TryCreate(Position,Look,Up,60,1000000,1000000,out _),"maximum projection viewport supported");
        }
        private static void InvalidFov()
        {
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,-60,0,180,360})
            {
                Check(!WorkbenchProjectionFrame.TryCreate(Position,Look,Up,bad,800,600,out var frame),"invalid horizontal FOV "+bad);
                Check(frame==null,"bad FOV cannot expose frame");
            }
            Check(WorkbenchProjectionFrame.TryCreate(Position,Look,Up,.001,800,600,out _),"narrow finite positive FOV accepted");
            Check(WorkbenchProjectionFrame.TryCreate(Position,Look,Up,179.999,800,600,out _),"wide FOV below straight angle accepted");
        }
        private static void DegenerateBasis()
        {
            Check(!WorkbenchProjectionFrame.TryCreate(Position,default(ExteriorPoint),Up,60,800,600,out _),"zero look direction has no ray");
            Check(!WorkbenchProjectionFrame.TryCreate(Position,Look,default(ExteriorPoint),60,800,600,out _),"vertical look needs usable camera up");
            Check(!WorkbenchProjectionFrame.TryCreate(Position,Look,Look,60,800,600,out _),"parallel up and vertical look refused");
            Check(!WorkbenchProjectionFrame.TryCreate(Position,Look,new ExteriorPoint(0,0,1),60,800,600,out _),"antiparallel up and vertical look refused");
            Check(WorkbenchProjectionFrame.TryCreate(Position,new ExteriorPoint(0,1,-1),default(ExteriorPoint),60,800,600,out _),"nonvertical world-upright basis does not require fallback up");
        }
        private static void NonFinitePointer()
        {
            var frame=Top();
            foreach(double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            {
                Check(!frame.TryProject(bad,300,0,out var x),"nonfinite pointer X refused");
                Check(x.X==0&&x.Y==0&&x.Z==0,"failed X projection initializes output");
                Check(!frame.TryProject(400,bad,0,out var y),"nonfinite pointer Y refused");
                Check(y.X==0&&y.Y==0&&y.Z==0,"failed Y projection initializes output");
                Check(!frame.TryProject(400,300,bad,out var z),"nonfinite plane Z refused");
                Check(z.X==0&&z.Y==0&&z.Z==0,"failed plane projection initializes output");
            }
        }
        private static void ParallelRay()
        {
            Check(WorkbenchProjectionFrame.TryCreate(Position,new ExteriorPoint(0,1,0),new ExteriorPoint(0,0,1),90,800,600,out var frame),"horizontal camera still has valid projection basis");
            Check(!frame.TryProject(400,300,0,out _),"horizontal centre ray cannot intersect horizontal plane");
            Check(!frame.TryProject(800,300,0,out _),"horizontal off-centre ray remains parallel");
            Check(frame.TryProject(400,450,0,out var lower),"lower ray from horizontal camera can hit bench");
            Check(lower.Y>0,"front lower ray intersects ahead of camera");
            Check(!frame.TryProject(400,150,0,out _),"upper ray points away from lower plane");
        }
        private static void HugeAndTinyDirections()
        {
            foreach(double scale in new[] {double.Epsilon,1e-200,1e-50,1d,1e50,1e200,double.MaxValue})
            {
                Check(WorkbenchProjectionFrame.TryCreate(Position,new ExteriorPoint(0,0,-scale),new ExteriorPoint(0,scale,0),90,800,600,out var frame),"scaled camera direction normalizes safely "+scale);
                var right=Project(frame,800,300);
                Near(right.X,1,"direction magnitude does not change projection");
                Near(right.Y,0,"scaled direction does not skew basis");
                Near(right.Z,0,"scaled direction keeps exact requested plane");
            }
            Check(WorkbenchProjectionFrame.TryCreate(Position,new ExteriorPoint(1e200,1e200,-1e200),Up,60,800,600,out var huge),"large three-axis look vector avoids normalization overflow");
            Check(huge.TryProject(400,300,0,out var centre),"large three-axis vector has finite centre intersection");
            Near(centre.X,1,"large look centre X");
            Near(centre.Y,1,"large look centre Y");
        }
        private static void FrameIdentity()
        {
            var original=Top();
            Check(!original.Matches(Top(801,600)),"width change invalidates frame identity");
            Check(!original.Matches(Top(800,601)),"height change invalidates frame identity");
            Check(!original.Matches(Top(fov:60)),"FOV change invalidates frame identity");
            Check(!original.Matches(Top(elevation:1.0000001)),"small camera movement invalidates frame identity");
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(.000001,0,1),Look,Up,90,800,600,out var shifted),"shifted frame exists");
            Check(!original.Matches(shifted),"camera XY shift invalidates identity");
            Check(WorkbenchProjectionFrame.TryCreate(Position,new ExteriorPoint(0,0,-2),Up,90,800,600,out var retargeted),"scaled look frame exists");
            Check(!original.Matches(retargeted),"authored look direction change invalidates identity even with equal normalized ray");
            Check(WorkbenchProjectionFrame.TryCreate(Position,Look,new ExteriorPoint(1,0,0),90,800,600,out var rolled),"rolled pole frame exists");
            Check(!original.Matches(rolled),"camera up change invalidates identity");
        }
        private static void OutsideRayIsNotClamped()
        {
            var frame=Top();
            Near(Project(frame,-400,300).X,-2,"projection itself does not clamp left rays");
            Near(Project(frame,1200,300).X,2,"projection itself does not clamp right rays");
            Near(Project(frame,400,-300).Y,1.5,"projection itself does not clamp upper rays");
            Near(Project(frame,400,900).Y,-1.5,"projection itself does not clamp lower rays");
            // Captured drag input owns the viewport-release policy; other
            // tools may legitimately use off-screen rays for their own review.
            var input=Input();
            var world=Project(frame,-400,300);
            Check(input.Sample(-400,300,800,600,true,world)==WorkbenchDragSampleOutcome.OutsideViewport,"input layer rejects outside release even when ray exists");
            Check(!input.CanComplete,"offscreen projection does not grant motion permission");
        }
        private static void OverflowedIntersection()
        {
            var frame=Top();
            Check(!frame.TryProject(double.MaxValue,300,0,out _),"overflowed horizontal ray rejected");
            Check(!frame.TryProject(400,-double.MaxValue,0,out _),"overflowed vertical ray rejected");
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,double.MaxValue),Look,Up,90,800,600,out var huge),"finite huge camera origin can form basis");
            Check(!huge.TryProject(400,300,-double.MaxValue,out _),"overflowed camera-plane distance refused");
        }
    }
}
