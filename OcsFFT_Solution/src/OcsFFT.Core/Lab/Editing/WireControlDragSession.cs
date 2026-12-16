using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum WireControlDragState { Active, Prepared, Cancelled, Refused }
    /// <summary>
    /// Absolute, frozen-plane movement of one authored control. Endpoints are
    /// never draggable through this API. Invalid final samples revoke release.
    /// </summary>
    public sealed class WireControlDragSession
    {
        private readonly LabProject _original;
        private readonly WorkbenchProjectionFrame _frame;
        private readonly WorkbenchDragInput _input;
        private WirePathDraft _preview;
        private bool _valid;
        public WireRouteId Route { get; }
        public int Index { get; }
        public WireControlDragState State { get; private set; }
        public string Failure { get; private set; }
        public bool HasMotion=>_input.HasAcceptedSample;
        public bool CanPrepare=>State==WireControlDragState.Active&&_input.CanComplete&&_valid;
        public WireRoutePoint Original=>new WireRoutePoint(_input.Original.X,_input.Original.Y,_input.Original.Z);
        public WireRoutePoint Proposed=>new WireRoutePoint(_input.Proposed.X,_input.Proposed.Y,_input.Proposed.Z);
        public WorkbenchDragSampleOutcome LastOutcome=>_input.LastOutcome;
        public WireControlDragSession(LabProject source,WireRouteId route,int index,WorkbenchProjectionFrame frame,double downX,double downY)
        {
            if(frame==null) throw new ArgumentNullException(nameof(frame));
            _preview=WirePathDraft.Batch(source,route,Array.Empty<WirePathEdit>());
            _original=_preview.OriginalDocument();
            _original.WireRoutes.TryGet(route,out var wire);
            if(index<0||index>=wire.ControlPoints.Count) throw new ArgumentOutOfRangeException(nameof(index),"Select an existing interior control, not a pin endpoint.");
            var point=wire.ControlPoints[index];
            WirePathEdit.RequireWorkspace(point);
            if(!frame.TryProject(downX,downY,point.Z,out var anchor))
                throw new ArgumentException("Control drag requires forward projection onto its original height plane.");
            _input=new WorkbenchDragInput(new Placement(point.X,point.Y,point.Z,0),downX,downY,frame.Width,frame.Height,anchor);
            _frame=frame;
            Route=route;
            Index=index;
            State=WireControlDragState.Active;
        }
        private void RequireActive()
        {
            if(State!=WireControlDragState.Active) throw new InvalidOperationException("Closed wire control drag cannot edit another document.");
        }
        public bool Matches(LabProject current)=>_preview.Matches(current);
        public bool Propose(WorkbenchProjectionFrame current,double x,double y)
        {
            RequireActive();
            _valid=false;
            Failure=null;
            if(!_frame.Matches(current))
            {
                Failure="Camera or viewport changed during wire control drag.";
                return false;
            }
            bool projected=_frame.TryProject(x,y,Original.Z,out var point);
            var outcome=_input.Sample(x,y,_frame.Width,_frame.Height,projected,point);
            if(outcome!=WorkbenchDragSampleOutcome.Accepted)
            {
                Failure="Wire control sample was not accepted: "+outcome;
                return false;
            }
            try
            {
                _preview=WirePathDraft.Prepare(_original,Route,WirePathEdit.Replace(Index,Proposed));
                _valid=true;
                return true;
            }
            catch(ArgumentException error)
            {
                Failure=error.Message;
                return false;
            }
        }
        public LabProject Preview()
        {
            RequireActive();
            return _preview.Candidate();
        }
        public ProjectPublicationPlan Prepare(LabProject current)
        {
            RequireActive();
            try
            {
                if(!CanPrepare) throw new ArgumentException(Failure??"No valid final wire control sample.");
                var plan=_preview.Authorize(current);
                _input.Complete();
                State=WireControlDragState.Prepared;
                return plan;
            }
            catch(ArgumentException error)
            {
                Failure=error.Message;
                State=WireControlDragState.Refused;
                throw;
            }
        }
        public void Cancel()
        {
            if(State==WireControlDragState.Cancelled) return;
            RequireActive();
            _input.Cancel();
            _valid=false;
            State=WireControlDragState.Cancelled;
        }
        public LabProject OriginalDocument()=>ProjectPhysicalEdits.Copy(_original);
    }
}
