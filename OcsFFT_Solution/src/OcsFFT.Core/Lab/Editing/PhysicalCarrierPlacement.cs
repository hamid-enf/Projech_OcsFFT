using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class PhysicalMountResult
    {
        public LabProject Project { get; }
        public bool Seated { get; }
        public bool UsesCarrier { get; }
        public string Notice { get; }
        internal PhysicalMountResult(LabProject project,bool seated,bool carrier,string notice)
        {
            Project=project;
            Seated=seated;
            UsesCarrier=carrier;
            Notice=notice;
        }
    }

    public static class PhysicalCarrierPlacement
    {
        public static LabProject Attach(LabProject source,ComponentInstanceId owner,double pitch=DipBreakoutCarrier.StandardPitch,double rowSpacing=4*DipBreakoutCarrier.StandardPitch)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            var part=source.PhysicalParts.Require(owner);
            if(source.BreadboardSeats.ContainsOwner(owner))
                throw new ArgumentException("Detach actual seated contacts before changing the carrier.");
            var next=ProjectPhysicalEdits.Replace(source,owner,part.WithCarrier(pitch,rowSpacing));
            PhysicalRetainedClearance.RequireClear(next,owner,PhysicalRetainedMotion.Pose(next,owner));
            return next;
        }
        public static LabProject Remove(LabProject source,ComponentInstanceId owner)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            var part=source.PhysicalParts.Require(owner);
            if(part.Carrier==null) throw new ArgumentException("The selected part has no breakout carrier.");
            if(source.BreadboardSeats.ContainsOwner(owner))
                throw new ArgumentException("Detach every header contact before removing its carrier.");
            var next=ProjectPhysicalEdits.Replace(source,owner,part.WithoutCarrier());
            PhysicalRetainedClearance.RequireClear(next,owner,PhysicalRetainedMotion.Pose(next,owner));
            return next;
        }
        public static PhysicalMountResult TrySeat(LabProject source,ComponentInstanceId owner,BoardId board,bool allowCarrier=true,PhysicalMountSearchLimits limits=null)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            source.PhysicalParts.Require(owner);
            if(!source.Breadboards.TryGet(board,out var actual))
                throw new ArgumentException("An existing board is required for package insertion.");
            if(source.BreadboardSeats.ContainsOwner(owner))
                throw new ArgumentException("Detach previous contacts before planning a new mount.");
            // Orthogonal lattice law (report continuation-20): a legacy
            // diagonal board squares up as part of this mount so the seated
            // body lands on the 90° hole lattice — the reported "MOSFET/IGBT
            // comes onto the board at 45°" defect. Seated terminals keep
            // their holes; the board transform carries every mounted pose
            // with it, in the same transaction. A refused square-up keeps
            // the authored diagonal and never fails the mount itself.
            string squareNotice="";
            try
            {
                Placement pose=actual.Placement;
                double squared=Math.Round(pose.RotationRadians/(Math.PI/2),MidpointRounding.AwayFromZero)*(Math.PI/2);
                if(Math.Abs(PhysicalMountGeometry.AngleDifference(pose.RotationRadians,squared))>1e-9)
                {
                    var draft=BoardMotionDraft.Prepare(source,board,new Placement(pose.X,pose.Y,pose.Z,squared));
                    var plan=draft.Authorize(source);
                    if(plan.ChangesDocument)
                    {
                        source=plan.After();
                        squareNotice=" Board squared to the 90° hole lattice.";
                        source.Breadboards.TryGet(board,out actual);
                    }
                }
            }
            catch(Exception error)
            {
                if(!(error is ArgumentException||error is InvalidOperationException)) throw;
                // Keep the authored diagonal; the mount proceeds exactly as
                // before this law existed.
            }
            var result=TrySeatCore(source,owner,board,allowCarrier,limits);
            return squareNotice.Length==0?result
                :new PhysicalMountResult(result.Project,result.Seated,result.UsesCarrier,result.Notice+squareNotice);
        }
        private static PhysicalMountResult TrySeatCore(LabProject source,ComponentInstanceId owner,BoardId board,bool allowCarrier,PhysicalMountSearchLimits limits)
        {
            var part=source.PhysicalParts.Require(owner);
            if(!source.Breadboards.TryGet(board,out var actual))
                throw new ArgumentException("An existing board is required for package insertion.");
            string directFailure="No exact free fixed-lead pattern found.";
            var direct=Find(source,owner,board,out directFailure,limits);
            if(direct!=null)
                return new PhysicalMountResult(direct,true,part.Carrier!=null,
                    part.Carrier==null?"Original package seated in exact free holes.":"Retained DIP carrier seated; every device terminal keeps its explicit header mapping.");
            if(!allowCarrier||part.Carrier!=null)
                return new PhysicalMountResult(source,false,part.Carrier!=null,directFailure);
            try
            {
                double pitch=actual.Definition.PitchM;
                // An intermediate carrier at the old bench pose is not adopted.
                // Validate clearance at each actual fitted destination, not at a transient pose.
                var adaptedPart=part.WithCarrier(pitch,Math.Ceiling(2*actual.Definition.TerminalFirstRowYM/pitch-1e-9)*pitch);
                var adapted=ProjectPhysicalEdits.Replace(source,owner,adaptedPart);
                var seated=Find(adapted,owner,board,out string carrierFailure,limits);
                if(seated!=null)
                    return new PhysicalMountResult(seated,true,true,
                        "Mounted on a separate DIP breakout board. Device body and original package leads are unchanged; header numbers map one-to-one to named device terminals. "+adapted.PhysicalParts.Require(owner).Carrier.Scope);
                return new PhysicalMountResult(source,false,false,
                    directFailure+" Carrier also needs a larger/free compatible board: "+carrierFailure+" No carrier or contacts were adopted.");
            }
            catch(ArgumentException error)
            {
                return new PhysicalMountResult(source,false,false,
                    directFailure+" Automatic breakout unavailable: "+error.Message+" Original package remains on the bench with named wire terminals.");
            }
        }
        private static LabProject Find(LabProject source,ComponentInstanceId owner,BoardId board,out string failure,PhysicalMountSearchLimits limits)
        {
            failure="No exact free pattern with independent copper strips for every terminal.";
            try
            {
                var candidates=PhysicalSeatCandidateSearch.Find(source,owner,board,maximumCandidates:64,independentStrips:true,limits:limits);
                if(candidates.BudgetExhausted)
                    failure="Bounded anchor-pair budget exhausted; no-fit is not established. Use explicit named-hole assignments or a larger bounded discovery budget.";
                else if(candidates.Candidates.Count==0)
                    failure="No candidate met the explicit geometry, orientation, snap-distance and clearance filters in the explored search. This is not an all-orientations packing proof.";
                foreach(var candidate in candidates.Candidates)
                {
                    if(candidate.Targets.Values.Select(p=>(p.BoardId,p.StripId)).Distinct().Count()!=candidate.Targets.Count)
                        continue;
                    try
                    {
                        return ProjectPhysicalSeating.Seat(source,owner,candidate.Targets,candidate.Insertion);
                    }
                    catch(ArgumentException error)
                    {
                        failure=error.Message;
                    }
                }
            }
            catch(ArgumentException error)
            {
                failure=error.Message;
            }
            return null;
        }
        public static PhysicalMountResult Drop(LabProject source,ComponentInstanceId owner,Placement proposed,BoardId board,bool allowCarrier=true)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            PhysicalRetainedMotion.Pose(source,owner);
            PhysicalMountGeometry.RequireWorkspace(source.PhysicalParts.Require(owner),proposed);
            var destination=PhysicalMountGeometry.Destination(source,proposed,board);
            if(destination==null)
            {
                var free=PhysicalRetainedMotion.DetachTo(source,owner,proposed);
                return new PhysicalMountResult(free,false,free.PhysicalParts.Require(owner).Carrier!=null,
                    "Moved to bench; actual seats detached explicitly. Named graph nets retained; board copper paths are not retained.");
            }
            var detached=source.BreadboardSeats.ContainsOwner(owner)
                ?ProjectPhysicalSeating.Detach(source,owner):ProjectPhysicalEdits.Copy(source);
            var moved=ProjectPhysicalEdits.Move(detached,owner,proposed);
            var result=TrySeat(moved,owner,destination.Id,allowCarrier,PhysicalMountSearchLimits.Pointer(destination));
            if(result.Seated) return result;
            return new PhysicalMountResult(source,false,source.PhysicalParts.Require(owner).Carrier!=null,
                "Drop refused; original placement and contacts retained. "+result.Notice);
        }
    }
}
