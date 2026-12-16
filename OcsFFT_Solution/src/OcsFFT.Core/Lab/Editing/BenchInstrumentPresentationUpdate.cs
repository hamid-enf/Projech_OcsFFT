using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Narrow permission to replace only a live presentation layout. Unlike
    /// generic project adoption this never asks a host to clone oscilloscope
    /// frames, clear protection latches or recreate runtime instrument objects.
    /// The host still verifies complete serialized readback after replacement.
    /// </summary>
    public sealed class BenchInstrumentPresentationUpdate
    {
        private readonly ProjectPublicationPlan _plan;
        public bool ChangesLayout => _plan.ChangesDocument;
        private BenchInstrumentPresentationUpdate(ProjectPublicationPlan plan)
        {
            _plan=plan;
        }
        public static bool TryPrepare(LabProject current,LabProject candidate,
            out BenchInstrumentPresentationUpdate update)
        {
            if(current==null) throw new ArgumentNullException(nameof(current));
            if(candidate==null) throw new ArgumentNullException(nameof(candidate));
            update=null;
            var plan=new ProjectPublicationPlan("Instrument presentation update",current,candidate);
            foreach(var section in plan.InspectChanges().Sections)
                if(section.Name!="instrumentLayout") return false;
            update=new BenchInstrumentPresentationUpdate(plan);
            return true;
        }
        public BenchInstrumentLayout Layout(LabProject authoritative)
        {
            if(!_plan.MatchesBefore(authoritative))
                throw new ArgumentException("Workspace changed before presentation-only instrument replacement.");
            return _plan.After().InstrumentLayout.Clone();
        }
        public bool MatchesAfter(LabProject authoritative)
        {
            return _plan.MatchesAfter(authoritative);
        }
    }
}
