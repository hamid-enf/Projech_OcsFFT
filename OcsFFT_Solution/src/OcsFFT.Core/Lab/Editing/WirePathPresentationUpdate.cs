using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Permission to replace only authored visual routes on a live workbench.
    /// No graph, instrument instance, protection latch or live scope frame is
    /// reconstructed. Serialized readback is still required by the publisher.
    /// </summary>
    public sealed class WirePathPresentationUpdate
    {
        private readonly ProjectPublicationPlan _plan;
        public bool ChangesRoutes=>_plan.ChangesDocument;
        private WirePathPresentationUpdate(ProjectPublicationPlan plan)=>_plan=plan;
        public static bool TryPrepare(LabProject current,LabProject candidate,out WirePathPresentationUpdate update)
        {
            if(current==null) throw new ArgumentNullException(nameof(current));
            if(candidate==null) throw new ArgumentNullException(nameof(candidate));
            update=null;
            var plan=new ProjectPublicationPlan("Authored wire presentation update",current,candidate);
            foreach(var section in plan.InspectChanges().Sections)
                if(section.Name!="wireRoutes") return false;
            update=new WirePathPresentationUpdate(plan);
            return true;
        }
        public WireRouteMap Routes(LabProject current)
        {
            if(!_plan.MatchesBefore(current)) throw new ArgumentException("Workspace changed before route-only presentation replacement.");
            return _plan.After().WireRoutes.Clone();
        }
        public bool MatchesAfter(LabProject current)=>_plan.MatchesAfter(current);
    }
}
