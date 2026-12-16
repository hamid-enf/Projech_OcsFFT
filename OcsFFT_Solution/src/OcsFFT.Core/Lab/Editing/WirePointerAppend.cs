using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>One click, one captured frame, one explicit authored height.</summary>
    public static class WirePointerAppend
    {
        public static WirePathDraft Prepare(LabProject source,WireRouteId route,WorkbenchProjectionFrame frame,
            double pointerX,double pointerY,double planeZ)
        {
            if(frame==null) throw new ArgumentNullException(nameof(frame));
            if(!double.IsFinite(pointerX)||!double.IsFinite(pointerY)||pointerX<0||pointerY<0
                ||pointerX>frame.Width||pointerY>frame.Height)
                throw new ArgumentException("Authored bend click must be inside the captured viewport.");
            if(!double.IsFinite(planeZ)||Math.Abs(planeZ)>PhysicalMountGeometry.WorkspaceHalfSize)
                throw new ArgumentException("Authored bend height must be a supported finite workspace plane.");
            if(!frame.TryProject(pointerX,pointerY,planeZ,out var world))
                throw new ArgumentException("No forward ray intersects the authored bend plane.");
            return WirePathDraft.Prepare(source,route,WirePathEdit.Append(new WireRoutePoint(world.X,world.Y,world.Z)));
        }
    }
}
