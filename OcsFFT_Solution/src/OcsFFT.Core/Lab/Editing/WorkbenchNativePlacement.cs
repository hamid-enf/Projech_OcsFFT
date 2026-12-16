using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Stage a library addition on a private main document. Failed discovery
    /// never leaves a graph owner without a matching value or placement.
    /// </summary>
    public sealed class WorkbenchNativePlacement
    {
        private readonly LabProject _candidate;
        public const int MaximumClearanceReviews=4096;
        public int ClearanceReviews { get; private set; }
        public int BodyRefusals { get; private set; }
        public bool SearchBudgetExhausted { get; private set; }
        public string LastBodyRefusal { get; private set; }
        public ComponentInstanceId Owner { get; }
        public EditResult Result { get; }
        public bool Ready => _candidate != null && Result.Ok;
        public Placement Placement { get; }
        public NativeBodyCoverage BodyCoverage { get; private set; } = NativeBodyCoverage.Unresolved;
        public string BodyNotice { get; private set; } = "No mixed-body review was performed.";

        private WorkbenchNativePlacement(LabProject source, PartTemplate template,
            PartValue value, BoardId board, ComponentInstanceId owner, string reference)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            if(template == null) throw new ArgumentNullException(nameof(template));
            if(value == null) throw new ArgumentNullException(nameof(value));
            Owner = owner;
            var next = ProjectPhysicalEdits.Copy(source);
            var editor = new LabEditor(next.Graph);
            var placed = editor.Place(owner, template.Definition, reference, template.Pins);
            if(!placed.Ok)
            {
                Result = placed;
                return;
            }
            next.Values.Set(owner, value);
            var placements = new Dictionary<ComponentInstanceId, Placement>();
            foreach(var id in next.Placements.Ids)
                if(next.Placements.TryGet(id, out var pose)) placements.Add(id, pose);
            bool AcceptPose(Placement pose)
            {
                if(ClearanceReviews>=MaximumClearanceReviews)
                {
                    SearchBudgetExhausted=true;
                    return false;
                }
                ClearanceReviews++;
                next.Placements.Set(owner,pose);
                try
                {
                    var native=NativeBodyBounds.Inspect(next,owner,pose);
                    if(native.Bodies!=null)
                        MixedBodyClearance.Inspect(next,owner,pose).RequireKnownClear();
                    return true;
                }
                catch(ArgumentException error)
                {
                    BodyRefusals++;
                    LastBodyRefusal=error.Message;
                    return false;
                }
            }
            if(!BreadboardInsertion.FindFreePlacement(next.Graph, placements,
                next.Breadboards, next.BreadboardSeats, owner, board, out var free,
                next.DcSupply, next.Generator, next.Scope, next.Values,AcceptPose))
            {
                Result = EditResult.Refused(SearchBudgetExhausted
                    ?"Native placement clearance budget exhausted; no-fit is not established."
                    :"No free compatible native footprint with acceptable known-body clearance was found on the selected board.",
                    "Choose another board or free actual holes; original document unchanged. "+LastBodyRefusal);
                return;
            }
            placements[owner] = free.Placement;
            var inserted = BreadboardInsertion.Insert(next.Graph, placements,
                next.Breadboards, next.BreadboardSeats, owner, free.Placement, false,
                out var insertion, next.DcSupply, next.Generator, next.Scope, next.Values);
            if(!inserted.Ok)
            {
                Result = inserted;
                return;
            }
            foreach(var pair in placements) next.Placements.Set(pair.Key, pair.Value);
            // Include retained objects in clearance, not just the native
            // footprint list used during free-hole discovery.
            try
            {
                var native=NativeBodyBounds.Inspect(next,owner,insertion.Placement);
                BodyCoverage=native.Coverage;
                BodyNotice=native.Reason;
                if(native.Bodies!=null)
                    MixedBodyClearance.Inspect(next, owner, insertion.Placement).RequireKnownClear();
                // Preserve the pre-existing library authoring path for compound
                // families whose complete solids are not implemented. Their
                // original footprint/actual-hole checks above still apply;
                // this is explicitly NOT a complete mixed-body clearance claim.
                next.State=null;
                next.Scope.Invalidate();
                next.DcSupply.InvalidateReadbacks();
                _candidate = ProjectPhysicalEdits.Copy(next);
                Placement = insertion.Placement;
                Result = native.Bodies!=null?inserted:EditResult.Done(inserted.Detail
                    + " Complete native construction reserve remains unresolved: " + BodyNotice);
            }
            catch(ArgumentException error)
            {
                Result = EditResult.Refused("Native addition failed mixed-package clearance review.", error.Message);
            }
        }

        public static WorkbenchNativePlacement Prepare(LabProject source,
            PartTemplate template, PartValue value, BoardId board,
            ComponentInstanceId owner, string reference)
        {
            return new WorkbenchNativePlacement(source, template, value, board, owner, reference);
        }

        public LabProject Candidate()
        {
            if(!Ready) throw new InvalidOperationException("A refused native placement has no candidate document.");
            return ProjectPhysicalEdits.Copy(_candidate);
        }
    }
}
