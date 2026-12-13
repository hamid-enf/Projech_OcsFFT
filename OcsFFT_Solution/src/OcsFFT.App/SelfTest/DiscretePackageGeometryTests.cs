using System;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App
{
    internal static class DiscretePackageGeometryTests
    {
        public static void Run()
        {
            foreach(var profile in DiscreteLibraryProfiles.All)
            {
                var footprint=profile.Footprint;
                if(footprint.Style!=FootprintStyle.AxialBox&&footprint.Style!=FootprintStyle.RadialBox) continue;
                for(int index=0;index<4;index++)
                {
                    double angle=index*Math.PI/2;
                    var pose=new Placement(.02,-.03,.01,angle);
                    var mesh=LabScene3D.OrientedPackageBox(pose,footprint);
                    SelfTestHost.Check(!mesh.IsFrozen,"oriented box edits a mutable clone, not the frozen primitive");
                    SelfTestHost.Check(mesh.Positions.Count==8&&mesh.TriangleIndices.Count==36,"box package retains the primitive topology");
                    var bounds=mesh.Bounds;
                    double expectedX=index%2==0?footprint.BodyLengthM:footprint.BodyWidthM;
                    double expectedY=index%2==0?footprint.BodyWidthM:footprint.BodyLengthM;
                    SelfTestHost.Check(Math.Abs(bounds.SizeX-expectedX)<1e-12&&Math.Abs(bounds.SizeY-expectedY)<1e-12,"box rotation preserves exact nominal envelope");
                    SelfTestHost.Check(Math.Abs(bounds.SizeZ-footprint.BodyHeightM)<1e-12,"box rotation never changes declared body height");
                    mesh.Freeze();
                    var next=LabScene3D.OrientedPackageBox(pose,footprint);
                    SelfTestHost.Check(!next.IsFrozen,"freezing one published mesh does not poison the next package instance");
                }
            }
        }
    }
}
