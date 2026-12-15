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
            return ProjectPhysicalEdits.Replace(source,owner,part.WithCarrier(pitch,rowSpacing));
        }
        public static LabProject Remove(LabProject source,ComponentInstanceId owner)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            var part=source.PhysicalParts.Require(owner);
            if(part.Carrier==null) throw new ArgumentException("The selected part has no breakout carrier.");
            if(source.BreadboardSeats.ContainsOwner(owner))
                throw new ArgumentException("Detach every header contact before removing its carrier.");
            return ProjectPhysicalEdits.Replace(source,owner,part.WithoutCarrier());
        }
        public static PhysicalMountResult TrySeat(LabProject source,ComponentInstanceId owner,BoardId board,bool allowCarrier=true)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            var part=source.PhysicalParts.Require(owner);
            if(!source.Breadboards.TryGet(board,out var actual))
                throw new ArgumentException("An existing board is required for package insertion.");
            if(source.BreadboardSeats.ContainsOwner(owner))
                throw new ArgumentException("Detach previous contacts before planning a new mount.");
            string directFailure="No exact free fixed-lead pattern found.";
            var direct=Find(source,owner,board,out directFailure);
            if(direct!=null)
                return new PhysicalMountResult(direct,true,part.Carrier!=null,
                    part.Carrier==null?"Original package seated in exact free holes.":"Retained DIP carrier seated; every device terminal keeps its explicit header mapping.");
            if(!allowCarrier||part.Carrier!=null)
                return new PhysicalMountResult(source,false,part.Carrier!=null,directFailure);
            try
            {
                double pitch=actual.Definition.PitchM;
                var adapted=Attach(source,owner,pitch,Math.Ceiling(2*actual.Definition.TerminalFirstRowYM/pitch-1e-9)*pitch);
                var seated=Find(adapted,owner,board,out string carrierFailure);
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
        private static LabProject Find(LabProject source,ComponentInstanceId owner,BoardId board,out string failure)
        {
            failure="No exact free pattern with independent copper strips for every terminal.";
            try
            {
                var candidates=PhysicalSeatCandidateSearch.Find(source,owner,board,maximumCandidates:64,independentStrips:true);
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
            var next=source.BreadboardSeats.ContainsOwner(owner)?ProjectPhysicalSeating.Detach(source,owner):ProjectPhysicalEdits.Copy(source);
            next=ProjectPhysicalEdits.Move(next,owner,proposed);
            if(next.Breadboards.TryGet(board,out var actual))
            {
                actual.WorldToLocal(proposed.X,proposed.Y,proposed.Z,out double x,out double y,out _);
                if(Math.Abs(x)<=actual.Definition.WidthM*.5&&Math.Abs(y)<=actual.Definition.DepthM*.5)
                {
                    var result=TrySeat(next,owner,board,allowCarrier);
                    return result.Seated?result:new PhysicalMountResult(source,false,
                        source.PhysicalParts.Require(owner).Carrier!=null,
                        "Drop refused; original placement and contacts retained. "+result.Notice);
                }
            }
            return new PhysicalMountResult(next,false,next.PhysicalParts.Require(owner).Carrier!=null,
                "Moved to the bench; previous seating was explicitly detached. Named graph nets remain, board contact paths do not. Drop near a board to seek exact holes.");
        }
    }
}
