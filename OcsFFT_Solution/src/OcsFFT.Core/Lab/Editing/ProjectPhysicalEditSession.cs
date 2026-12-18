using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// BUG-11 architecture rule (report.txt §5): exactly ONE
    /// <see cref="ProjectPhysicalEditSession"/> may be live at a time.
    /// CircuitLabWindow always <c>Dispose()</c>s its session before constructing
    /// the next one, so undo history never leaks across edit contexts. Any new
    /// host must uphold that invariant - this type does not enforce it itself.
    /// </summary>
    public sealed class ProjectPhysicalEditSession
    {
        private sealed class Receipt
        {
            public string Before;
            public string After;
            public string Label;
        }
        private readonly List<Receipt> _history=new List<Receipt>();
        private string _current;
        private int _cursor;
        private bool _applying;
        public int Revision { get; private set; }
        public bool CanUndo => _cursor>0;
        public bool CanRedo => _cursor<_history.Count;
        public string UndoLabel => CanUndo?_history[_cursor-1].Label:"";
        public string RedoLabel => CanRedo?_history[_cursor].Label:"";
        public ProjectPhysicalEditSession(LabProject project)
        {
            _current=Encode(project);
        }
        public LabProject Snapshot() => Decode(_current);
        public bool Apply(string label,Func<LabProject,LabProject> edit)
        {
            if(string.IsNullOrWhiteSpace(label)||label.Length>300||edit==null) throw new ArgumentException("Named atomic main-project edit required.");
            RequireIdle();
            _applying=true;
            try
            {
                var isolated=Decode(_current);
                var proposed=edit(isolated)??throw new ArgumentException("Edit returned no complete project.");
                string encoded=Encode(proposed);
                if(encoded==_current) return false;
                var next=new List<Receipt>(_history.GetRange(0,_cursor));
                next.Add(new Receipt {Before=_current,After=encoded,Label=label});
                long budget=0;
                foreach(var receipt in next) budget+=(long)receipt.Before.Length+receipt.After.Length;
                while(next.Count>1&&(next.Count>48||budget>8388608))
                {
                    budget-=(long)next[0].Before.Length+next[0].After.Length;
                    next.RemoveAt(0);
                }
                if(budget>8388608) throw new ArgumentException("Atomic edit exceeds bounded main-project undo memory; no partial change was retained.");
                int revision=checked(Revision+1);
                _history.Clear();
                _history.AddRange(next);
                _cursor=_history.Count;
                _current=encoded;
                Revision=revision;
                return true;
            }
            finally
            {
                _applying=false;
            }
        }
        private void RequireIdle()
        {
            if(_applying) throw new InvalidOperationException("A staged main-project edit cannot recursively change its own undo history.");
        }

        public LabProject Undo()
        {
            RequireIdle();
            if(!CanUndo) throw new InvalidOperationException("No staged main-project edit to undo.");
            string restored=_history[_cursor-1].Before;
            var result=Decode(restored);
            int revision=checked(Revision+1);
            _current=restored;
            _cursor--;
            Revision=revision;
            return result;
        }
        public LabProject Redo()
        {
            RequireIdle();
            if(!CanRedo) throw new InvalidOperationException("No staged main-project edit to redo.");
            string restored=_history[_cursor].After;
            var result=Decode(restored);
            int revision=checked(Revision+1);
            _current=restored;
            _cursor++;
            Revision=revision;
            return result;
        }
        private static string Encode(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            project.PhysicalParts.Validate(project.Graph,project.Values);
            project.PhysicalSettings.Validate(project.Graph);
            string text=project.ToJson();
            if(text.Length>4194304) throw new ArgumentException("Staged main project exceeds four-megacharacter edit budget.");
            Decode(text);
            return text;
        }
        private static LabProject Decode(string text)
        {
            var read=LabProject.FromJson(text);
            if(!read.Ok) throw new ArgumentException("Staged main-project edit failed strict reopen: "+read.Detail);
            return read.Project;
        }
    }
}
