using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Frozen whole-document precondition and candidate for a route-only edit.
    /// The source route may be electrically stale: visual repair must not
    /// silently create nets. Strict project reopening still remains mandatory.
    /// </summary>
    public sealed class WirePathDraft
    {
        public const int MaximumInstructions=256;
        private readonly ProjectPublicationPlan _publication;
        public WireRouteId Route { get; }
        public int InstructionCount { get; }
        public int ControlsBefore { get; }
        public int ControlsAfter { get; }
        public bool ChangesDocument=>_publication.ChangesDocument;
        public string Label=>_publication.Label;
        public ProjectDocumentChangeInventory Changes=>_publication.InspectChanges();
        private WirePathDraft(LabProject source,WireRouteId route,IEnumerable<WirePathEdit> edits,string label)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(edits==null) throw new ArgumentNullException(nameof(edits));
            var original=ProjectPhysicalEdits.Copy(source);
            if(route.IsEmpty||!original.WireRoutes.TryGet(route,out var before))
                throw new ArgumentException("An existing explicitly selected authored route is required.");
            Route=route;
            ControlsBefore=before.ControlPoints.Count;
            var after=before;
            int count=0;
            foreach(var edit in edits)
            {
                if(edit==null) throw new ArgumentException("A route edit batch cannot contain a missing instruction.");
                if(count==MaximumInstructions) throw new ArgumentException("Route edit instruction budget exceeded; no partial candidate was published.");
                after=edit.Apply(after);
                count++;
            }
            InstructionCount=count;
            ControlsAfter=after.ControlPoints.Count;
            if(after.Id!=before.Id||after.StartPin!=before.StartPin||after.EndPin!=before.EndPin)
                throw new InvalidOperationException("Route geometry edit cannot change endpoints or identity.");
            var candidate=ProjectPhysicalEdits.Copy(original);
            candidate.WireRoutes.Set(after);
            _publication=new ProjectPublicationPlan(label,original,candidate);
            Changes.RequireOnlySections(new[] {"wireRoutes"});
        }
        public static WirePathDraft Prepare(LabProject source,WireRouteId route,WirePathEdit edit)
        {
            if(edit==null) throw new ArgumentNullException(nameof(edit));
            return new WirePathDraft(source,route,new[] {edit},edit.Describe());
        }
        public static WirePathDraft Batch(LabProject source,WireRouteId route,IEnumerable<WirePathEdit> edits)
            =>new WirePathDraft(source,route,edits,"Edit authored wire path");
        public LabProject OriginalDocument()=>_publication.Before();
        public LabProject Candidate()=>_publication.After();
        public ProjectPublicationPlan Publication()=>new ProjectPublicationPlan(Label,_publication.Before(),_publication.After());
        public bool Matches(LabProject current)
        {
            if(current==null) throw new ArgumentNullException(nameof(current));
            try { return _publication.MatchesBefore(current); }
            catch(ArgumentException) { return false; }
        }
        public ProjectPublicationPlan Authorize(LabProject current)
        {
            if(!Matches(current)) throw new ArgumentException("Workspace changed after authored path review; reprepare rather than overwrite newer edits.");
            return Publication();
        }
        public string Describe()
        {
            return "Authored route "+Route+": "+InstructionCount+" instructions; "+ControlsBefore+" -> "+ControlsAfter+
                " controls. Pin identities, graph topology and electrical values stay unchanged. This is presentation geometry, not cable-length, bend-radius or clearance certification.";
        }
    }
}
