using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum BoardDragState { Active, Prepared, Cancelled, Refused }

    /// <summary>
    /// A visual board/assembly gesture with an immutable authoritative origin.
    /// Invalid samples revoke release permission, never publish the last valid
    /// position, and leave the last preview available only for drawing.
    /// </summary>
    public sealed class BoardDragSession
    {
        private readonly LabProject _original;
        private readonly string _encoded;
        private readonly WorkbenchProjectionFrame _frame;
        private readonly WorkbenchDragInput _input;
        private BoardMotionDraft _preview;
        private bool _validDestination;
        public BoardId Board { get; }
        public BoardDragState State { get; private set; }
        public string Failure { get; private set; }
        public bool HasMotion=>_input.HasAcceptedSample;
        public bool CanPrepare=>State==BoardDragState.Active&&_input.CanComplete&&_validDestination;
        public Placement Original=>_input.Original;
        public Placement Proposed=>_input.Proposed;
        public WorkbenchDragSampleOutcome LastOutcome=>_input.LastOutcome;
        public BoardDragSession(LabProject source,BoardId boardId,WorkbenchProjectionFrame frame,
            double downX,double downY)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(frame==null) throw new ArgumentNullException(nameof(frame));
            _preview=BoardMotionDraft.Nudge(source,boardId,0,0);
            _original=_preview.OriginalDocument();
            _encoded=ProjectPublicationPlan.Encode(_original);
            if(!frame.TryProject(downX,downY,_preview.Original.Z,out var anchor))
                throw new ArgumentException("Board drag requires a forward ray on the original support plane.");
            _input=new WorkbenchDragInput(_preview.Original,downX,downY,frame.Width,frame.Height,anchor);
            _frame=frame;
            Board=boardId;
            State=BoardDragState.Active;
        }
        private void RequireActive()
        {
            if(State!=BoardDragState.Active)
                throw new InvalidOperationException("Closed board drag cannot edit another document.");
        }
        public bool Matches(LabProject authoritative)
        {
            if(authoritative==null) throw new ArgumentNullException(nameof(authoritative));
            try { return string.Equals(_encoded,ProjectPublicationPlan.Encode(authoritative),StringComparison.Ordinal); }
            catch(ArgumentException) { return false; }
        }
        public bool Propose(WorkbenchProjectionFrame currentFrame,double x,double y)
        {
            RequireActive();
            _validDestination=false;
            Failure=null;
            if(!_frame.Matches(currentFrame))
            {
                Failure="Camera or viewport changed during board drag; restart from the new view.";
                return false;
            }
            bool projected=_frame.TryProject(x,y,Original.Z,out var point);
            var outcome=_input.Sample(x,y,_frame.Width,_frame.Height,projected,point);
            if(outcome!=WorkbenchDragSampleOutcome.Accepted)
            {
                if(outcome!=WorkbenchDragSampleOutcome.BelowThreshold)
                    Failure="Release requires a projected point inside the original viewport.";
                return false;
            }
            try
            {
                var draft=BoardMotionDraft.Prepare(_original,Board,_input.Proposed);
                _preview=draft;
                _validDestination=true;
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
        public BoardMotionDraft Review()
        {
            RequireActive();
            if(!CanPrepare) throw new InvalidOperationException(Failure??"No accepted board motion sample.");
            return BoardMotionDraft.Prepare(_original,Board,_input.Proposed);
        }
        public ProjectPublicationPlan Prepare(LabProject authoritative)
        {
            RequireActive();
            try
            {
                if(!Matches(authoritative))
                    throw new ArgumentException("Workspace changed during board drag; no older assembly was published.");
                if(!CanPrepare) throw new ArgumentException(Failure??"No valid board release destination.");
                var plan=_preview.Publication();
                _input.Complete();
                State=BoardDragState.Prepared;
                return plan;
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                Failure=error.Message;
                State=BoardDragState.Refused;
                throw;
            }
        }
        public void Cancel()
        {
            if(State==BoardDragState.Cancelled) return;
            RequireActive();
            _input.Cancel();
            _validDestination=false;
            State=BoardDragState.Cancelled;
        }
        public LabProject OriginalDocument()=>ProjectPhysicalEdits.Copy(_original);
    }
}
