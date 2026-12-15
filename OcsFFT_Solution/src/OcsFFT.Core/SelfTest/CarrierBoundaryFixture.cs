using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class CarrierBoundaryFixture
    {
        internal static readonly ComponentInstanceId Owner=new ComponentInstanceId("carrier.part");
        internal static readonly ComponentInstanceId Other=new ComponentInstanceId("carrier.other");
        internal static void Check(bool condition,string detail)
        {
            SelfTestHost.Check(condition,"carrier: "+detail);
        }
        internal static void Reject(Action action,string detail)
        {
            SelfTestHost.CheckThrows<ArgumentException>(action,"carrier refusal: "+detail);
        }
        internal static void Near(double actual,double expected,string detail)
        {
            Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-10,detail);
        }
        internal static ProjectPhysicalPart Part(GeneralIcFunction function=GeneralIcFunction.TimerLatch)
        {
            string id="general-ic."+function.ToString().ToLowerInvariant();
            return new ProjectPhysicalCatalog().Entries.Single(e=>e.Id==id).Create();
        }
        internal static ProjectPhysicalPart Primitive()
        {
            return CircuitReviewFixture.Part();
        }
        internal static LabProject Project(ProjectPhysicalPart part=null)
        {
            return ProjectPhysicalEdits.Add(new LabProject(),Owner,part??Part(),new Placement(.2,.1,.03,0),"U1");
        }
        internal static ProjectPhysicalPart Adapted(GeneralIcFunction function=GeneralIcFunction.TimerLatch)
        {
            return Part(function).WithCarrier();
        }
        internal static BreadboardInstance Board(LabProject project)
        {
            if(!project.Breadboards.TryGet(BreadboardWorkspace.MainBoardId,out var board))
                throw new ArgumentException("Authored fixture requires its explicit main board identity.");
            return board;
        }
        internal static string Bytes(ProjectPhysicalPart part)
        {
            return PhysicalAssemblyJson.WriteComponentConstruction(part.Construction());
        }
        internal static IReadOnlyDictionary<string,BreadboardContactLocation> Targets(LabProject project)
        {
            var part=project.PhysicalParts.Require(Owner);
            var board=Board(project);
            var found=PhysicalSeatCandidateSearch.Find(project,Owner,board.Id,maximumCandidates:64);
            var candidate=found.Candidates.FirstOrDefault(c=>c.Targets.Values.Select(v=>v.StripId).Distinct().Count()==part.Pins.Count);
            if(candidate==null) throw new ArgumentException("Authored fixture needs compatible independent carrier holes.");
            return candidate.Targets;
        }
        internal static void CheckPins(ProjectPhysicalPart bare,ProjectPhysicalPart adapted)
        {
            Check(bare.Pins.SequenceEqual(adapted.Pins),"carrier preserves original ordered named terminals");
            Check(adapted.Carrier.Terminals.Select(t=>t.Pin).SequenceEqual(bare.Pins),"every named terminal mapped exactly once");
            Check(adapted.Carrier.Terminals.Select(t=>t.Number).SequenceEqual(Enumerable.Range(1,bare.Pins.Count)),"carrier numbering contiguous from one");
            Check(adapted.Carrier.Terminals.Select(t=>(t.HeaderEnd.X,t.HeaderEnd.Y,t.HeaderEnd.Z)).Distinct().Count()==bare.Pins.Count,"headers have distinct actual endpoints");
        }
        internal static void CheckNoSourceMutation(LabProject source,string before,string detail)
        {
            Check(source.ToJson()==before,detail+" leaves source document unchanged");
        }
        internal static void CheckOriginalPackage(ProjectPhysicalPart source,ProjectPhysicalPart adapted)
        {
            Check(Bytes(source)==Bytes(adapted),"original package and constitutive record unchanged");
            Check(source.CatalogId==adapted.CatalogId,"carrier does not invent another catalog identity");
            Check(source.Definition==adapted.Definition,"carrier does not change graph definition");
            Check(source.Name==adapted.Name,"carrier does not relabel device evidence");
        }
        internal static void CheckFit(LabProject seated)
        {
            var part=seated.PhysicalParts.Require(Owner);
            foreach(var pin in part.Pins)
            {
                var seat=seated.BreadboardSeats.Seats.Single(s=>s.Pin==PinId.Of(Owner,pin));
                Check(ProjectPhysicalSeating.Failure(seated.Graph,seated.Placements,seated.Breadboards,seated.PhysicalParts,seat)==null,"saved header contact passes actual hole/depth geometry");
            }
        }
        internal static LabProject Seated()
        {
            var source=Project(Adapted());
            return ProjectPhysicalSeating.Seat(source,Owner,Targets(source));
        }
    }
}
