using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum BenchInstrumentDragState { Active, Prepared, Cancelled, Refused }

    /// <summary>
    /// Owns a complete immutable document and a private instrument preview.
    /// A rejected destination never changes the source or authorizes the last
    /// valid position as a substitute for the actual release coordinate.
    /// </summary>
    public sealed class BenchInstrumentDragSession
    {
        private readonly LabProject _baseline;
        private readonly string _encoded;
        private readonly WorkbenchProjectionFrame _frame;
        private readonly WorkbenchDragInput _input;
        private BenchInstrumentLayout _preview;
        private bool _destinationAccepted;
        public const double PlaneZ = .035;
        public string Instrument { get; }
        public BenchInstrumentDragState State { get; private set; }
        public string Failure { get; private set; }
        public bool HasMotion => _input.HasAcceptedSample;
        public bool CanPrepare => State==BenchInstrumentDragState.Active
            && _input.CanComplete && _destinationAccepted;
        public WorkbenchDragSampleOutcome LastOutcome => _input.LastOutcome;
        public double ProposedX => _input.Proposed.X;
        public double ProposedY => _input.Proposed.Y;

        public BenchInstrumentDragSession(LabProject source, string instrument,
            WorkbenchProjectionFrame frame, double downX, double downY)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(frame==null) throw new ArgumentNullException(nameof(frame));
            BenchInstrumentMotion.RequireId(instrument);
            _baseline=ProjectPhysicalEdits.Copy(source);
            _encoded=ProjectPublicationPlan.Encode(_baseline);
            if(!frame.TryProject(downX,downY,PlaneZ,out var anchor))
                throw new ArgumentException("Instrument drag requires a front-facing projected anchor.");
            _frame=frame;
            Instrument=instrument;
            _preview=_baseline.InstrumentLayout.Clone();
            var original=new Placement(_preview.X(instrument),_preview.Y(instrument),PlaneZ,0);
            _input=new WorkbenchDragInput(original,downX,downY,frame.Width,frame.Height,anchor,4);
            State=BenchInstrumentDragState.Active;
        }

        private void RequireActive()
        {
            if(State!=BenchInstrumentDragState.Active)
                throw new InvalidOperationException("Closed instrument gesture cannot edit another document.");
        }

        public bool Matches(LabProject authoritative)
        {
            if(authoritative==null) throw new ArgumentNullException(nameof(authoritative));
            try { return string.Equals(_encoded,ProjectPublicationPlan.Encode(authoritative),StringComparison.Ordinal); }
            catch(ArgumentException) { return false; }
        }

        public bool Propose(WorkbenchProjectionFrame currentFrame, double pointerX, double pointerY)
        {
            RequireActive();
            _destinationAccepted=false;
            Failure=null;
            if(!_frame.Matches(currentFrame))
            {
                Failure="Camera or viewport changed during instrument drag; cancel and restart.";
                return false;
            }
            bool projected=_frame.TryProject(pointerX,pointerY,PlaneZ,out var world);
            var outcome=_input.Sample(pointerX,pointerY,_frame.Width,_frame.Height,projected,world);
            if(outcome!=WorkbenchDragSampleOutcome.Accepted)
            {
                if(outcome!=WorkbenchDragSampleOutcome.BelowThreshold)
                    Failure="Instrument release requires a projected point inside the original viewport.";
                return false;
            }
            var next=_baseline.InstrumentLayout.Clone();
            if(!next.TryPlace(Instrument,_input.Proposed.X,_input.Proposed.Y))
            {
                Failure="Instrument body overlaps another instrument or crosses the desk boundary.";
                return false;
            }
            _preview=next;
            _destinationAccepted=true;
            return true;
        }

        public BenchInstrumentLayout PreviewLayout()
        {
            RequireActive();
            return _preview.Clone();
        }

        public BenchInstrumentLayout OriginalLayout()
        {
            return _baseline.InstrumentLayout.Clone();
        }

        public ProjectPublicationPlan Prepare(LabProject authoritative)
        {
            RequireActive();
            try
            {
                if(!Matches(authoritative))
                    throw new ArgumentException("Workspace changed during instrument drag; no older layout was published.");
                if(!CanPrepare)
                    throw new ArgumentException(Failure??"No valid instrument motion sample at release.");
                var plan=BenchInstrumentMotion.MoveTo(_baseline,Instrument,_input.Proposed.X,_input.Proposed.Y);
                _input.Complete();
                State=BenchInstrumentDragState.Prepared;
                return plan;
            }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            {
                Failure=error.Message;
                State=BenchInstrumentDragState.Refused;
                throw;
            }
        }

        public void Cancel()
        {
            if(State==BenchInstrumentDragState.Cancelled) return;
            RequireActive();
            _input.Cancel();
            _preview=_baseline.InstrumentLayout.Clone();
            _destinationAccepted=false;
            State=BenchInstrumentDragState.Cancelled;
        }
    }
}
