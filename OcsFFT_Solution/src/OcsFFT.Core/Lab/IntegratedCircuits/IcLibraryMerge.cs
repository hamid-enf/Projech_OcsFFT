using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class IcLibraryMerge
    {
        public IcLibrary Before { get; }
        public IcLibrary Addition { get; }
        public IcLibrary Result { get; }
        public IReadOnlyList<string> AddedPartIds { get; }
        public IReadOnlyList<string> AddedModelIds { get; }
        public IReadOnlyList<string> AddedPackageIds { get; }
        public IcLibraryMerge(IcLibrary before,IcLibrary addition)
        {
            Before=before??throw new ArgumentNullException(nameof(before));
            Addition=addition??throw new ArgumentNullException(nameof(addition));
            var documents=Join(before.Documents,addition.Documents,p=>p.Id,"document");
            var packages=Join(before.Packages,addition.Packages,p=>p.Id,"geometry");
            var pinouts=Join(before.Pinouts,addition.Pinouts,p=>p.Id,"pinout");
            var models=Join(before.Models,addition.Models,p=>p.Id,"model");
            var parts=Join(before.Parts,addition.Parts,p=>p.Id,"part");
            var validation=Join(before.Validation,addition.Validation,p=>p.Id,"validation");
            Result=new IcLibrary(documents,packages,pinouts,models,parts,validation);
            AddedPartIds=Array.AsReadOnly(addition.Parts.Select(p=>p.Id).ToArray());
            AddedModelIds=Array.AsReadOnly(addition.Models.Select(p=>p.Id).ToArray());
            AddedPackageIds=Array.AsReadOnly(addition.Packages.Select(p=>p.Id).ToArray());
        }
        private static T[] Join<T>(IReadOnlyList<T> before,IReadOnlyList<T> addition,Func<T,string> id,string inventory)
        {
            var keys=new HashSet<string>(before.Select(id),StringComparer.Ordinal);
            foreach(var value in addition)
                if(!keys.Add(id(value))) throw new ArgumentException("Additive library import refuses replacement of existing "+inventory+" identity "+id(value)+". Regression-free overwrite, even with similar names or geometry, is not permitted.");
            return before.Concat(addition).ToArray();
        }
        public string Describe()
        {
            var text=new StringBuilder("Atomic additive independent IC library merge\n");
            text.AppendLine("Existing identities are retained by reference; overlapping documents/packages/pinouts/models/parts/validation are refused, not overwritten or guessed equivalent.");
            foreach(string id in AddedPartIds) text.AppendLine("New part candidate: "+id);
            foreach(string id in AddedModelIds) text.AppendLine("New independent model: "+id);
            foreach(string id in AddedPackageIds) text.AppendLine("New independent geometry: "+id);
            text.AppendLine("All cross-inventory relationships were inspected by the strict domain constructor before Result became available. No actual source fetch, model execution, numerical regression or circuit placement was performed.");
            return text.ToString();
        }
    }
    public sealed class IcLibraryEditSession
    {
        private readonly List<IcLibrary> _snapshots=new List<IcLibrary>();
        private int _position;
        public IcLibrary Current => _snapshots[_position];
        public bool CanUndo => _position>0;
        public bool CanRedo => _position<_snapshots.Count-1;
        public int Revision => _position;
        public IcLibraryEditSession(IcLibrary initial)
        {
            _snapshots.Add(initial??throw new ArgumentNullException(nameof(initial)));
        }
        public void AdoptSnapshot(IcLibrary candidate)
        {
            if(candidate==null) throw new ArgumentNullException(nameof(candidate));
            if(_snapshots.Count>=32) throw new ArgumentException("Bounded local IC evidence history capacity reached; save a record and start a new inspection session rather than silently dropping undo history.");
            if(CanRedo) _snapshots.RemoveRange(_position+1,_snapshots.Count-_position-1);
            _snapshots.Add(candidate);
            _position++;
        }
        public IcLibraryMerge Add(IcLibrary addition)
        {
            var merge=new IcLibraryMerge(Current,addition);
            AdoptSnapshot(merge.Result);
            return merge;
        }
        public IcLibrary Undo()
        {
            if(!CanUndo) throw new ArgumentException("No prior retained IC evidence snapshot.");
            return _snapshots[--_position];
        }
        public IcLibrary Redo()
        {
            if(!CanRedo) throw new ArgumentException("No retained next IC evidence snapshot.");
            return _snapshots[++_position];
        }
    }
}
