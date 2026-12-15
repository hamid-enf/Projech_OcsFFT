using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class JumperEditChange
    {
        private readonly BreadboardWorkspace _workspace;
        private readonly BreadboardJumper _before;
        private readonly BreadboardJumper _after;
        private readonly IReadOnlyList<JumperBoardGuard> _guards;
        public string Id => _before.Id;
        public string Reason { get; }
        public bool Applied { get; private set; }
        public bool ChangesEndpoints => !_before.Start.Equals(_after.Start) || !_before.End.Equals(_after.End);
        public bool ChangesElectricalModel => ChangesEndpoints || !JumperEditValue.Same(_before.Resistance, _after.Resistance) ||
            !JumperEditValue.Same(_before.Conductor, _after.Conductor);
        public BreadboardJumper Before => JumperEditValue.Copy(_before);
        public BreadboardJumper After => JumperEditValue.Copy(_after);
        public JumperEditChange(JumperEditContext context, BreadboardJumper before, BreadboardJumper after, string reason)
        {
            if (context == null || before == null || after == null || before.Id != after.Id ||
                string.IsNullOrWhiteSpace(reason) || reason.Length > 512)
                throw new ArgumentException("Jumper edit requires matching immutable before/after identity and bounded reason.");
            if (JumperEditValue.Same(before, after))
                throw new ArgumentException("Jumper edit is a no-op.");
            var current = JumperEditValue.Find(context.Workspace, before.Id);
            if (!JumperEditValue.Same(current, before))
                throw new InvalidOperationException("Jumper changed before edit preparation.");
            _before = JumperEditValue.Copy(before);
            _after = JumperEditValue.Copy(after);
            _guards = JumperBoardGuard.Capture(context.Workspace, _before, _after);
            context.ValidateCandidate(_after, before.Id);
            foreach (var guard in _guards)
                guard.Validate(context.Workspace);
            if (!JumperEditValue.Same(JumperEditValue.Find(context.Workspace, before.Id), _before))
                throw new InvalidOperationException("Jumper changed during edit preparation.");
            _workspace = context.Workspace;
            Reason = reason.Trim();
        }
        private void Validate(JumperEditContext context, BreadboardJumper expected, BreadboardJumper replacement)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));
            if (!ReferenceEquals(context.Workspace, _workspace))
                throw new InvalidOperationException("Jumper edit/history belongs to another workspace instance.");
            foreach (var guard in _guards)
                guard.Validate(context.Workspace);
            if (!JumperEditValue.Same(JumperEditValue.Find(context.Workspace, Id), expected))
                throw new InvalidOperationException("Jumper deleted or changed after preparation; refusing to overwrite intervening work.");
            context.ValidateCandidate(replacement, Id);
            // Occupancy providers are callbacks. Never overwrite a source or
            // board that they changed while answering the validation query.
            foreach(var guard in _guards) guard.Validate(context.Workspace);
            if(!JumperEditValue.Same(JumperEditValue.Find(_workspace,Id),expected))
                throw new InvalidOperationException("Jumper changed during occupancy validation; reprepare before replay.");
        }
        public void Apply(JumperEditContext context, bool acknowledgeElectricalChange)
        {
            if (Applied)
                throw new InvalidOperationException("Jumper edit has already been applied.");
            if (ChangesElectricalModel && !acknowledgeElectricalChange)
                throw new InvalidOperationException("Explicitly acknowledge changed contacts/topology or electrical model before applying.");
            Validate(context, _before, _after);
            context.Workspace.ReplaceJumper(JumperEditValue.Copy(_after));
            Applied = true;
        }
        public void Undo(JumperEditContext context, bool acknowledgeElectricalChange)
        {
            if (!Applied)
                throw new InvalidOperationException("Jumper edit has not been applied.");
            if (ChangesElectricalModel && !acknowledgeElectricalChange)
                throw new InvalidOperationException("Undo also changes electrical contacts/model and requires acknowledgement.");
            Validate(context, _after, _before);
            context.Workspace.ReplaceJumper(JumperEditValue.Copy(_before));
            Applied = false;
        }
    }
    public sealed class JumperEditHistory
    {
        private readonly AtomicEditHistory<JumperEditChange> _history;
        public int UndoCount => _history.UndoCount;
        public int RedoCount => _history.RedoCount;
        public JumperEditChange NextUndo => _history.NextUndo;
        public JumperEditChange NextRedo => _history.NextRedo;
        public JumperEditHistory(int capacity = 64)
        {
            _history = new AtomicEditHistory<JumperEditChange>(capacity);
        }
        public void Commit(JumperEditChange change, JumperEditContext context, bool electricalAcknowledgement)
        {
            _history.Commit(change, item => item.Apply(context, electricalAcknowledgement));
        }
        public JumperEditChange Undo(JumperEditContext context, bool electricalAcknowledgement)
        {
            return _history.Replay(false, item => item.Undo(context, electricalAcknowledgement));
        }
        public JumperEditChange Redo(JumperEditContext context, bool electricalAcknowledgement)
        {
            return _history.Replay(true, item => item.Apply(context, electricalAcknowledgement));
        }
        public void Clear()
        {
            _history.Clear();
        }
    }
}
