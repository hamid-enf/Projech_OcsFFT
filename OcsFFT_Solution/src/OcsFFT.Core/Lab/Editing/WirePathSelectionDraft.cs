using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Bounded route selection edits share one document precondition and one
    /// endpoint. No route is published if any selected identity is stale or an
    /// instruction fails on one member. Enumeration order cannot change output.
    /// </summary>
    public sealed class WirePathSelectionDraft
    {
        public const int MaximumRoutes=128;
        private readonly ProjectPublicationPlan _publication;
        public IReadOnlyList<WireRouteId> Routes { get; }
        public int ChangedRouteCount { get; }
        public bool ChangesDocument=>_publication.ChangesDocument;
        public ProjectDocumentChangeInventory Changes=>_publication.InspectChanges();
        private WirePathSelectionDraft(LabProject source,IEnumerable<WireRouteId> routes,IEnumerable<WirePathEdit> edits)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(routes==null) throw new ArgumentNullException(nameof(routes));
            if(edits==null) throw new ArgumentNullException(nameof(edits));
            var original=ProjectPhysicalEdits.Copy(source);
            var ids=new HashSet<WireRouteId>();
            foreach(var id in routes)
            {
                if(id.IsEmpty||!original.WireRoutes.TryGet(id,out _)) throw new ArgumentException("Every selected route must exist explicitly.");
                if(!ids.Add(id)) throw new ArgumentException("Duplicate selected route identity is not a second instruction target.");
                if(ids.Count>MaximumRoutes) throw new ArgumentException("Route selection exceeds bounded edit budget.");
            }
            if(ids.Count==0) throw new ArgumentException("Select at least one authored route.");
            Routes=Array.AsReadOnly(ids.OrderBy(id=>id.Value,StringComparer.Ordinal).ToArray());
            var instructions=new List<WirePathEdit>();
            foreach(var edit in edits)
            {
                if(edit==null) throw new ArgumentException("Selected route batch contains a missing instruction.");
                if(instructions.Count==WirePathDraft.MaximumInstructions) throw new ArgumentException("Selected route instruction budget exceeded.");
                instructions.Add(edit);
            }
            var candidate=ProjectPhysicalEdits.Copy(original);
            int changed=0;
            foreach(var id in Routes)
            {
                var draft=WirePathDraft.Batch(original,id,instructions);
                draft.Candidate().WireRoutes.TryGet(id,out var route);
                candidate.WireRoutes.Set(route);
                if(draft.ChangesDocument) changed++;
            }
            ChangedRouteCount=changed;
            _publication=new ProjectPublicationPlan("Edit selected authored wire paths",original,candidate);
            Changes.RequireOnlySections(new[] {"wireRoutes"});
        }
        public static WirePathSelectionDraft Prepare(LabProject source,IEnumerable<WireRouteId> routes,IEnumerable<WirePathEdit> edits)
            =>new WirePathSelectionDraft(source,routes,edits);
        public LabProject Candidate()=>_publication.After();
        public LabProject OriginalDocument()=>_publication.Before();
        public ProjectPublicationPlan Authorize(LabProject current)
        {
            if(current==null) throw new ArgumentNullException(nameof(current));
            if(!_publication.MatchesBefore(current)) throw new ArgumentException("Workspace changed after selected-route review.");
            return new ProjectPublicationPlan(_publication.Label,_publication.Before(),_publication.After());
        }
        public string Describe()
        {
            return Routes.Count+" selected authored routes; "+ChangedRouteCount+" changed. One document history operation; graph and endpoint identities unchanged. No physical clearance or cable certification.";
        }
    }
}
