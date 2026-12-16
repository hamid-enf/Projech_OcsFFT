using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Document-level instrument body movement. Cables remain attached to their
    /// actual board contacts; a new body pose changes only instrumentLayout.
    /// Plans must be adopted through ordinary verified publication and history.
    /// </summary>
    public static class BenchInstrumentMotion
    {
        public static void RequireId(string id)
        {
            BenchInstrumentLayout.Index(id);
        }
        private static LabProject Original(LabProject source, string id)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            RequireId(id);
            return ProjectPhysicalEdits.Copy(source);
        }
        private static ProjectPublicationPlan Finish(string label, LabProject before, LabProject after)
        {
            ProjectDocumentChangeInventory.Inspect(before,after)
                .RequireOnlySections(new[] {"instrumentLayout"});
            return new ProjectPublicationPlan(label,before,after);
        }
        public static ProjectPublicationPlan MoveTo(LabProject source, string id, double x, double y)
        {
            if(!double.IsFinite(x)||!double.IsFinite(y))
                throw new ArgumentException("Finite instrument body coordinates required.");
            var original=Original(source,id);
            var next=ProjectPhysicalEdits.Copy(original);
            if(!next.InstrumentLayout.TryPlace(id,x,y))
                throw new ArgumentException("Instrument destination overlaps another body or crosses the desk boundary.");
            return Finish("Move bench instrument",original,next);
        }
        public static ProjectPublicationPlan Nudge(LabProject source, string id, double dx, double dy)
        {
            if(!double.IsFinite(dx)||!double.IsFinite(dy))
                throw new ArgumentException("Finite instrument displacement required.");
            var original=Original(source,id);
            return MoveTo(original,id,original.InstrumentLayout.X(id)+dx,original.InstrumentLayout.Y(id)+dy);
        }
        public static ProjectPublicationPlan Rotate(LabProject source, string id, double degrees)
        {
            if(!double.IsFinite(degrees)||Math.Abs(degrees)>360||degrees%45!=0)
                throw new ArgumentException("One instrument rotation must be a bounded exact 45-degree step multiple.");
            var original=Original(source,id);
            var next=ProjectPhysicalEdits.Copy(original);
            if(!next.InstrumentLayout.TryRotate(id,degrees))
                throw new ArgumentException("Instrument rotation overlaps another body or crosses the desk boundary.");
            return Finish("Rotate bench instrument",original,next);
        }
    }
}
