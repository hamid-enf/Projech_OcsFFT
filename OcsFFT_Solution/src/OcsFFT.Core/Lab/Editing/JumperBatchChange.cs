using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class JumperBatchChange
    {
        private readonly BreadboardWorkspace _workspace;
        private readonly List<BreadboardJumper> _before = new List<BreadboardJumper>();
        private readonly List<BreadboardJumper> _after = new List<BreadboardJumper>();
        private readonly List<JumperBoardGuard> _guards = new List<JumperBoardGuard>();
        public string Reason { get; }
        public bool Applied { get; private set; }
        public bool ChangesElectricalModel { get; }
        public int ContactChanges { get; }
        public int Count => _before.Count;
        public IReadOnlyList<BreadboardJumper> Before => Copies(_before);
        public IReadOnlyList<BreadboardJumper> After => Copies(_after);
        private static IReadOnlyList<BreadboardJumper> Copies(IReadOnlyList<BreadboardJumper> source)
        {
            var copies = new List<BreadboardJumper>();
            foreach (var wire in source)
                copies.Add(JumperEditValue.Copy(wire));
            return copies.AsReadOnly();
        }
        public JumperBatchChange(JumperEditContext context, IReadOnlyList<BreadboardJumper> replacements, string reason)
        {
            if (context == null || string.IsNullOrWhiteSpace(reason) || reason.Length > 512)
                throw new ArgumentException("Batch edit needs context and bounded reason.");
            if (replacements == null || replacements.Count < 1 || replacements.Count > 64)
                throw new ArgumentException("Batch edit supports 1..64 replacements.");
            var stable = new List<BreadboardJumper>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var replacement in replacements)
            {
                if (replacement == null || !ids.Add(replacement.Id) ||
                    JumperEditValue.Find(context.Workspace, replacement.Id) == null)
                    throw new ArgumentException("Batch contains a null, duplicate or absent identity.");
                stable.Add(JumperEditValue.Copy(replacement));
            }
            _workspace = context.Workspace;
            Reason = reason.Trim();
            bool changed = false, electrical = false;
            int contacts = 0;
            foreach (var replacement in stable)
            {
                var old = JumperEditValue.Find(_workspace, replacement.Id);
                var before = JumperEditValue.Copy(old);
                var after = JumperEditValue.Copy(replacement);
                _before.Add(before);
                _after.Add(after);
                _guards.AddRange(JumperBoardGuard.Capture(_workspace, before, after));
                changed |= !JumperEditValue.Same(before, after);
                bool endpoint = !before.Start.Equals(after.Start) || !before.End.Equals(after.End);
                if (endpoint)
                    contacts++;
                electrical |= endpoint || !JumperEditValue.Same(before.Resistance, after.Resistance) ||
                    !JumperEditValue.Same(before.Conductor, after.Conductor);
            }
            if (!changed)
                throw new ArgumentException("Batch edit contains no actual change.");
            context.ValidateBatchCandidates(_after.AsReadOnly());
            foreach (var guard in _guards)
                guard.Validate(_workspace);
            foreach (var wire in _before)
                if (!JumperEditValue.Same(JumperEditValue.Find(_workspace, wire.Id), wire))
                    throw new InvalidOperationException("Batch source changed during preparation.");
            ChangesElectricalModel = electrical;
            ContactChanges = contacts;
        }
        private void Validate(JumperEditContext context, IReadOnlyList<BreadboardJumper> expected, IReadOnlyList<BreadboardJumper> replacement)
        {
            if (context == null || !ReferenceEquals(context.Workspace, _workspace))
                throw new InvalidOperationException("Jumper batch belongs to another workspace instance.");
            foreach (var guard in _guards)
                guard.Validate(_workspace);
            foreach (var wire in expected)
                if (!JumperEditValue.Same(JumperEditValue.Find(_workspace, wire.Id), wire))
                    throw new InvalidOperationException("One or more batch source jumpers changed or were deleted; no partial replay.");
            context.ValidateBatchCandidates(replacement);
            foreach(var guard in _guards) guard.Validate(_workspace);
            foreach(var wire in expected)
                if(!JumperEditValue.Same(JumperEditValue.Find(_workspace,wire.Id),wire))
                    throw new InvalidOperationException("Batch source changed during occupancy validation; no replacement was applied.");
        }
        public void Apply(JumperEditContext context, bool acknowledgeElectricalChange)
        {
            if (Applied)
                throw new InvalidOperationException("Jumper batch already applied.");
            if (ChangesElectricalModel && !acknowledgeElectricalChange)
                throw new InvalidOperationException("Explicitly acknowledge batch physical-contact/electrical-model changes.");
            Validate(context, _before, _after);
            context.Workspace.ReplaceJumpersAtomically(Copies(_after));
            Applied = true;
        }
        public void Undo(JumperEditContext context, bool acknowledgeElectricalChange)
        {
            if (!Applied)
                throw new InvalidOperationException("Jumper batch has not been applied.");
            if (ChangesElectricalModel && !acknowledgeElectricalChange)
                throw new InvalidOperationException("Batch undo also changes contacts/model and needs acknowledgement.");
            Validate(context, _after, _before);
            context.Workspace.ReplaceJumpersAtomically(Copies(_before));
            Applied = false;
        }
    }
    public sealed class JumperBatchHistory
    {
        private readonly AtomicEditHistory<JumperBatchChange> _history;
        public int UndoCount => _history.UndoCount;
        public int RedoCount => _history.RedoCount;
        public JumperBatchChange NextUndo => _history.NextUndo;
        public JumperBatchChange NextRedo => _history.NextRedo;
        public JumperBatchHistory(int capacity = 32)
        {
            _history = new AtomicEditHistory<JumperBatchChange>(capacity);
        }
        public void Commit(JumperBatchChange change, JumperEditContext context, bool acknowledgement)
        {
            _history.Commit(change, item => item.Apply(context, acknowledgement));
        }
        public JumperBatchChange Undo(JumperEditContext context, bool acknowledgement)
        {
            return _history.Replay(false, item => item.Undo(context, acknowledgement));
        }
        public JumperBatchChange Redo(JumperEditContext context, bool acknowledgement)
        {
            return _history.Replay(true, item => item.Apply(context, acknowledgement));
        }
        public void Clear()
        {
            _history.Clear();
        }
    }
}
