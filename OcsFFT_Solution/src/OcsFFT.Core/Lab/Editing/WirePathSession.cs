using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum WirePathSessionState { Active, Prepared, Cancelled, Refused }

    /// <summary>
    /// Private multi-step route editor. Its local undo/redo never publishes a
    /// project and never consumes document history. A rejected instruction
    /// revokes release permission until an explicit successful edit or review.
    /// </summary>
    public sealed class WirePathSession
    {
        private readonly LabProject _original;
        private readonly List<WirePathEdit> _edits=new List<WirePathEdit>();
        private WirePathDraft _preview;
        private int _cursor;
        private bool _valid;
        public WireRouteId Route { get; }
        public WirePathSessionState State { get; private set; }
        public string Failure { get; private set; }
        public int UndoCount=>_cursor;
        public int RedoCount=>_edits.Count-_cursor;
        public bool CanPrepare=>State==WirePathSessionState.Active&&_valid;
        public bool ChangesDocument=>_preview.ChangesDocument;
        public WirePathSession(LabProject source,WireRouteId route)
        {
            _preview=WirePathDraft.Batch(source,route,Array.Empty<WirePathEdit>());
            _original=_preview.OriginalDocument();
            Route=route;
            State=WirePathSessionState.Active;
            _valid=true;
        }
        private void RequireActive()
        {
            if(State!=WirePathSessionState.Active) throw new InvalidOperationException("Closed wire path editor cannot edit another document.");
        }
        private WirePathDraft Replay(int count,WirePathEdit extra=null)
        {
            var list=new List<WirePathEdit>();
            for(int i=0;i<count;i++) list.Add(_edits[i]);
            if(extra!=null) list.Add(extra);
            return WirePathDraft.Batch(_original,Route,list);
        }
        public bool TryEdit(WirePathEdit edit)
        {
            RequireActive();
            _valid=false;
            Failure=null;
            try
            {
                if(edit==null) throw new ArgumentNullException(nameof(edit));
                var candidate=Replay(_cursor,edit);
                if(_cursor<_edits.Count) _edits.RemoveRange(_cursor,_edits.Count-_cursor);
                _edits.Add(edit);
                _cursor++;
                _preview=candidate;
                _valid=true;
                return true;
            }
            catch(ArgumentException error)
            {
                Failure=error.Message;
                return false;
            }
        }
        public bool Undo()
        {
            RequireActive();
            if(_cursor==0) return false;
            var candidate=Replay(_cursor-1);
            _cursor--;
            _preview=candidate;
            _valid=true;
            Failure=null;
            return true;
        }
        public bool Redo()
        {
            RequireActive();
            if(_cursor==_edits.Count) return false;
            var candidate=Replay(_cursor+1);
            _cursor++;
            _preview=candidate;
            _valid=true;
            Failure=null;
            return true;
        }
        public void ReviewCurrent()
        {
            RequireActive();
            _preview=Replay(_cursor);
            _valid=true;
            Failure=null;
        }
        public LabProject Preview()
        {
            RequireActive();
            return _preview.Candidate();
        }
        public bool Matches(LabProject current)=>_preview.Matches(current);
        public ProjectPublicationPlan Prepare(LabProject current)
        {
            RequireActive();
            try
            {
                if(!CanPrepare) throw new ArgumentException(Failure??"Latest authored route instruction was refused.");
                var plan=_preview.Authorize(current);
                State=WirePathSessionState.Prepared;
                return plan;
            }
            catch(ArgumentException error)
            {
                Failure=error.Message;
                State=WirePathSessionState.Refused;
                throw;
            }
        }
        public void Cancel()
        {
            if(State==WirePathSessionState.Cancelled) return;
            RequireActive();
            State=WirePathSessionState.Cancelled;
            _valid=false;
        }
        public LabProject OriginalDocument()=>ProjectPhysicalEdits.Copy(_original);
    }
}
