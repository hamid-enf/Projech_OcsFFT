using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.DragInputFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchProjectionTests
    {
        public static void Run()
        {
            TopDownCentre();
            HorizontalFieldOfView();
            AspectRatio();
            DifferentPlanes();
            TranslatedCamera();
            ObliqueCamera();
            LookingUp();
            FovChangesScale();
            GrabOffset();
        }
        private static void TopDownCentre()
        {
            var frame=Top();
            var point=Project(frame,400,300);
            Near(point.X,0,"central top-down ray X");
            Near(point.Y,0,"central top-down ray Y");
            Near(point.Z,0,"central top-down ray exact plane Z");
            Near(frame.Position.Z,1,"projection does not move camera");
            Near(frame.LookDirection.Z,-1,"projection does not normalize stored look vector in place");
            Near(frame.FieldOfViewDegrees,90,"frame retains authored FOV");
            Check(frame.Matches(Top()),"independently captured identical camera frames match");
            Check(!frame.Matches(null),"missing camera frame never matches frozen camera");
        }
        private static void HorizontalFieldOfView()
        {
            var frame=Top();
            var left=Project(frame,0,300);
            var right=Project(frame,800,300);
            Near(left.X,-1,"90-degree horizontal FOV left extent at unit distance");
            Near(right.X,1,"90-degree horizontal FOV right extent at unit distance");
            Near(left.Y,0,"left horizontal ray Y");
            Near(right.Y,0,"right horizontal ray Y");
            var top=Project(frame,400,0);
            var bottom=Project(frame,400,600);
            Near(top.Y,.75,"horizontal FOV gives vertical extent through aspect ratio");
            Near(bottom.Y,-.75,"screen Y increases downward");
            Near(top.X,0,"vertical centre line X");
            Near(bottom.X,0,"vertical centre line bottom X");
        }
        private static void AspectRatio()
        {
            foreach(var viewport in new[] {(800d,600d),(600d,800d),(512d,512d),(1920d,1080d),(1080d,1920d)})
            {
                var frame=Top(viewport.Item1,viewport.Item2);
                var right=Project(frame,viewport.Item1,viewport.Item2/2);
                var top=Project(frame,viewport.Item1/2,0);
                Near(right.X,1,"horizontal half extent is independent of viewport aspect");
                Near(top.Y,viewport.Item2/viewport.Item1,"vertical half extent follows inverse aspect");
                var diagonal=Project(frame,viewport.Item1,0);
                Near(diagonal.X,right.X,"diagonal corner retains horizontal extent");
                Near(diagonal.Y,top.Y,"diagonal corner retains vertical extent");
                Near(diagonal.Z,0,"all aspect ratios intersect exact same plane");
            }
        }
        private static void DifferentPlanes()
        {
            var frame=Top();
            foreach(double plane in new[] {-.5,0,.035,.25,.9})
            {
                var right=Project(frame,800,300,plane);
                Near(right.X,1-plane,"parallel plane distance scales projected X");
                Near(right.Y,0,"parallel plane does not invent Y displacement");
                Check(right.Z==plane,"requested horizontal plane Z is exact");
            }
            Check(!frame.TryProject(400,300,1,out _),"camera-position plane is not a forward intersection");
            Check(!frame.TryProject(400,300,2,out _),"plane behind camera is refused");
            var elevated=Top(elevation:2);
            Near(Project(elevated,800,300).X,2,"camera height scales top-down extent");
        }
        private static void TranslatedCamera()
        {
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(.3,-.2,2),
                new ExteriorPoint(0,0,-4),new ExteriorPoint(0,1,0),90,800,600,out var frame),"translated camera frame exists");
            var centre=Project(frame,400,300);
            Near(centre.X,.3,"camera translation preserved in centre X");
            Near(centre.Y,-.2,"camera translation preserved in centre Y");
            var right=Project(frame,800,300);
            Near(right.X,2.3,"camera translation added after ray-plane intersection");
            Near(right.Y,-.2,"horizontal ray retains camera Y");
            Near(frame.LookDirection.Z,-4,"frame retains unnormalized authored direction for stale-camera matching");
        }
        private static void ObliqueCamera()
        {
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,-1,1),
                new ExteriorPoint(0,1,-1),new ExteriorPoint(0,0,1),60,800,600,out var frame),"oblique camera frame exists");
            var centre=Project(frame,400,300);
            Near(centre.X,0,"oblique centre ray X");
            Near(centre.Y,0,"oblique centre ray hits authored target");
            var right=Project(frame,600,300);
            Check(right.X>0,"oblique right screen sample moves right in upright world basis");
            Near(right.Y,0,"oblique horizontal screen line passes through target Y");
            var lower=Project(frame,400,450);
            Check(lower.Y<0,"lower screen point intersects nearer bench area");
            Near(lower.X,0,"oblique vertical screen line remains camera centre X");
        }
        private static void LookingUp()
        {
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,-1),
                new ExteriorPoint(0,0,1),new ExteriorPoint(0,1,0),90,800,600,out var frame),"upward camera frame exists");
            var centre=Project(frame,400,300);
            Near(centre.X,0,"upward camera centre X");
            Near(centre.Y,0,"upward camera centre Y");
            Check(Project(frame,800,300).X<0,"upward camera right basis follows actual handedness");
            Check(!frame.TryProject(400,300,-2,out _),"upward camera rejects plane behind it");
        }
        private static void FovChangesScale()
        {
            foreach(double fov in new[] {15d,30d,45d,60d,90d,120d,150d})
            {
                var frame=Top(fov:fov);
                var right=Project(frame,800,300);
                Near(right.X,Math.Tan(fov*Math.PI/360),"horizontal projection matches half-FOV tangent");
                var left=Project(frame,0,300);
                Near(left.X,-right.X,"FOV preserves horizontal symmetry");
                Check(!frame.Matches(Top(fov:fov==90?60:90)),"FOV difference invalidates frozen frame");
            }
        }
        private static void GrabOffset()
        {
            var frame=Top();
            var anchor=Project(frame,470,320);
            var input=new WorkbenchDragInput(Original,470,320,800,600,anchor);
            var next=Project(frame,510,300);
            input.Sample(510,300,800,600,true,next);
            Near(input.OffsetX,.1,"drag displacement comes from ray delta, not absolute ray X");
            Near(input.OffsetY,.05,"drag displacement comes from ray delta, not absolute ray Y");
            Near(input.Proposed.X,Original.X+.1,"off-centre grab preserves pointer-to-body X offset");
            Near(input.Proposed.Y,Original.Y+.05,"off-centre grab preserves pointer-to-body Y offset");
            Near(input.Proposed.Z,Original.Z,"grab projection plane does not replace component Z");
            Near(input.Proposed.RotationRadians,Original.RotationRadians,"grab offset does not rotate package");
        }
    }
}
