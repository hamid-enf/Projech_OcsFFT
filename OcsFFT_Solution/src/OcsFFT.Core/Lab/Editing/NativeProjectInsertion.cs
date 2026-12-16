using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum NativeInsertionBodyPolicy
    {
        KnownBodies,
        CompleteInventory
    }
    /// <summary>Native insertion preparation owns a private project, never the live window maps.</summary>
    public sealed class NativeProjectInsertion
    {
        private readonly LabProject _candidate;
        private readonly LabProject _original;
        public ComponentInstanceId Owner { get; }
        public NativeInsertionBodyPolicy BodyPolicy { get; }
        private EditResult _result;
        private BreadboardInsertionPlan _plan;
        public NativeInsertionEvidence Evidence { get; private set; }
        public EditResult Result
        {
            get => CopyResult(_result);
            private set => _result=CopyResult(value);
        }
        public BreadboardInsertionPlan Plan
        {
            get => CopyPlan(_plan);
            private set => _plan=CopyPlan(value);
        }
        private static EditResult CopyResult(EditResult result)
        {
            if(result==null) return null;
            return new EditResult { Ok=result.Ok,Detail=result.Detail??"",Remedy=result.Remedy??"" };
        }
        private static BreadboardInsertionPlan CopyPlan(BreadboardInsertionPlan plan)
        {
            if(plan==null) return null;
            return new BreadboardInsertionPlan
            {
                Component=plan.Component,
                Board=plan.Board,
                Placement=plan.Placement,
                First=plan.First,
                Second=plan.Second,
                ShuntsComponent=plan.ShuntsComponent,
                LeadContacts=plan.LeadContacts==null?null:
                    (BreadboardContactLocation[])plan.LeadContacts.Clone()
            };
        }
        public MixedBodyClearance BodyReview { get; }
        public ProjectDocumentChangeInventory Changes { get; }
        public bool Ready => _result!=null&&_result.Ok&&_candidate!=null;
        private NativeProjectInsertion(LabProject source,ComponentInstanceId owner,Placement proposed,bool allowShunt,NativeInsertionBodyPolicy bodyPolicy)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(!Enum.IsDefined(typeof(NativeInsertionBodyPolicy),bodyPolicy))
                throw new ArgumentException("Explicit supported native insertion body policy required.");
            BodyPolicy=bodyPolicy;
            PhysicalMountGeometry.RequirePose(proposed);
            Owner=owner;
            if(source.PhysicalParts.TryGet(owner,out _))
                throw new ArgumentException("Retained packages must use original-package/carrier insertion, not native footprint substitution.");
            var next=ProjectPhysicalEdits.Copy(source);
            _original=ProjectPhysicalEdits.Copy(next);
            if(next.Graph.Component(owner)==null)
                throw new ArgumentException("Native insertion owner does not exist.");
            var placements=new Dictionary<ComponentInstanceId,Placement>();
            foreach(var id in next.Placements.Ids)
                if(next.Placements.TryGet(id,out var pose)) placements.Add(id,pose);
            var result=BreadboardInsertion.Plan(next.Graph,placements,next.Breadboards,
                next.BreadboardSeats,owner,proposed,out var plan,next.DcSupply,next.Generator,next.Scope,next.Values);
            Plan=plan;
            if(!result.Ok)
            {
                Result=result;
                return;
            }
            if(plan.ShuntsComponent&&!allowShunt)
            {
                Result=EditResult.Refused("Both leads would share continuous copper and shunt the component.",
                    "Confirm that intentional short-circuit experiment before preparing insertion.");
                return;
            }
            try
            {
                BodyReview=MixedBodyClearance.Inspect(next,owner,plan.Placement);
                if(bodyPolicy==NativeInsertionBodyPolicy.CompleteInventory)
                    BodyReview.RequireCompleteClear();
                else BodyReview.RequireKnownClear();
            }
            catch(ArgumentException error)
            {
                Result=EditResult.Refused("Mixed-package body review refused native insertion.",error.Message);
                return;
            }
            Result=BreadboardInsertion.Insert(next.Graph,placements,next.Breadboards,
                next.BreadboardSeats,owner,proposed,allowShunt,out plan,next.DcSupply,next.Generator,next.Scope,next.Values);
            Plan=plan;
            if(!Result.Ok) return;
            foreach(var pair in placements) next.Placements.Set(pair.Key,pair.Value);
            // Seating changes copper connectivity. A saved solver snapshot from
            // the unseated topology must not travel with the accepted document.
            // Keep this on the private candidate: refusal and stale publication
            // must leave the authoritative snapshot available for recovery/Undo.
            next.State=null;
            next.Scope.Invalidate();
            next.DcSupply.InvalidateReadbacks();
            // Strict reopening occurs before this candidate can reach a renderer.
            // Failure here leaves the input source and all actual seats untouched.
            _candidate=ProjectPhysicalEdits.Copy(next);
            Changes=ProjectDocumentChangeInventory.Inspect(_original,_candidate);
            Changes.RequireOnlySections(new[] {"nets","placements","boardMounts","breadboardSeats","state","modelVersions","scope","dcSupply"});
        }
        public static NativeProjectInsertion Prepare(LabProject source,ComponentInstanceId owner,
            Placement proposed,bool allowShunt=false,NativeInsertionBodyPolicy bodyPolicy=NativeInsertionBodyPolicy.KnownBodies)
        {
            var prepared=new NativeProjectInsertion(source,owner,proposed,allowShunt,bodyPolicy);
            var publication=prepared.Ready?prepared.Publication():null;
            prepared.Evidence=new NativeInsertionEvidence(owner,prepared.Ready,allowShunt,
                prepared._result,prepared._plan,prepared.BodyReview,publication,bodyPolicy);
            return prepared;
        }
        public LabProject Candidate()
        {
            if(!Ready) throw new InvalidOperationException("No complete accepted insertion candidate: "+Result);
            return ProjectPhysicalEdits.Copy(_candidate);
        }
        public ProjectPublicationPlan Publication(string label="Seat native package")
        {
            return new ProjectPublicationPlan(label,_original,Candidate());
        }
        public string Describe()
        {
            return "Native insertion preparation for "+Owner+"\n"+Result+
                "\nReady for external publication: "+Ready+
                "\nPreparation does not mutate the authoritative graph, placements, contacts or instruments. " +
                "A complete candidate must still pass external scene publication and authoritative readback. " +
                "Body reserves are not lead/equipment/safety certification.";
        }
    }
}
