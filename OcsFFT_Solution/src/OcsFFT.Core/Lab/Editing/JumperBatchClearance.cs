using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class JumperBatchClearancePreparation
    {
        private readonly JumperBatchChange _change;
        private readonly JumperClearanceGuard _guard;
        private readonly BreadboardWorkspace _snapshot;
        private readonly IReadOnlyList<JumperRouteCandidate> _candidates;
        public JumperBatchClearancePreparation(JumperEditContext context, JumperBatchChange change, int sceneRevision)
        {
            if (context == null || change == null || change.Applied)
                throw new ArgumentException("Batch clearance needs context and an unapplied batch.");
            _change = change;
            _guard = new JumperClearanceGuard(context, sceneRevision);
            _snapshot = JumperClearanceGuard.Snapshot(context.Workspace);
            _candidates = Candidates(_snapshot, change.Before, change.After);
        }
        internal static IReadOnlyList<JumperRouteCandidate> Candidates(BreadboardWorkspace workspace,
            IReadOnlyList<BreadboardJumper> before, IReadOnlyList<BreadboardJumper> after)
        {
            if (before.Count != after.Count)
                throw new InvalidOperationException("Batch before/after coverage mismatch.");
            var targets = new Dictionary<string, BreadboardJumper>(StringComparer.Ordinal);
            foreach (var wire in after)
                targets.Add(wire.Id, wire);
            var candidates = new List<JumperRouteCandidate>();
            foreach (var source in before)
            {
                BreadboardJumper target;
                if (!targets.TryGetValue(source.Id, out target))
                    throw new InvalidOperationException("Batch target identity missing.");
                candidates.Add(new JumperRouteCandidate(workspace, source, target));
            }
            return candidates.AsReadOnly();
        }
        public JumperCheckedBatch Check(JumperClearanceWorkspace scene, JumperClearanceOptions options = null,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (scene == null)
                throw new ArgumentNullException(nameof(scene));
            var report = scene.Check(_snapshot, _candidates, options, cancellation);
            return new JumperCheckedBatch(_change, _guard, report);
        }
    }
    public sealed class JumperCheckedBatch
    {
        private readonly JumperBatchChange _change;
        private readonly JumperClearanceGuard _guard;
        public JumperClearanceReport Clearance { get; }
        public int Count => _change.Count;
        public bool ChangesElectricalModel => _change.ChangesElectricalModel;
        internal JumperCheckedBatch(JumperBatchChange change, JumperClearanceGuard guard, JumperClearanceReport report)
        {
            _change = change;
            _guard = guard;
            Clearance = report;
        }
        public void Commit(JumperBatchHistory history, JumperEditContext context, int sceneRevision, bool acknowledgement)
        {
            if (history == null)
                throw new ArgumentNullException(nameof(history));
            _guard.Validate(context, sceneRevision);
            Clearance.RequirePassed();
            history.Commit(_change, context, acknowledgement);
        }
    }
    public sealed class JumperBatchReplayPreparation
    {
        private readonly JumperBatchChange _change;
        private readonly JumperClearanceGuard _guard;
        private readonly BreadboardWorkspace _snapshot;
        private readonly IReadOnlyList<JumperRouteCandidate> _candidates;
        private readonly bool _redo;
        public JumperBatchReplayPreparation(JumperBatchHistory history, JumperEditContext context, bool redo, int sceneRevision)
        {
            if (history == null || context == null)
                throw new ArgumentNullException();
            _change = redo ? history.NextRedo : history.NextUndo;
            if (_change == null)
                throw new InvalidOperationException("No batch history entry in the requested direction.");
            _redo = redo;
            var before = redo ? _change.Before : _change.After;
            var after = redo ? _change.After : _change.Before;
            context.ValidateBatchCandidates(after);
            _guard = new JumperClearanceGuard(context, sceneRevision);
            _snapshot = JumperClearanceGuard.Snapshot(context.Workspace);
            _candidates = JumperBatchClearancePreparation.Candidates(_snapshot, before, after);
        }
        public JumperCheckedBatchReplay Check(JumperClearanceWorkspace scene, JumperClearanceOptions options = null,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (scene == null)
                throw new ArgumentNullException(nameof(scene));
            return new JumperCheckedBatchReplay(_change, _guard, _redo, scene.Check(_snapshot, _candidates, options, cancellation));
        }
    }
    public sealed class JumperCheckedBatchReplay
    {
        private readonly JumperBatchChange _change;
        private readonly JumperClearanceGuard _guard;
        private readonly bool _redo;
        public JumperClearanceReport Clearance { get; }
        internal JumperCheckedBatchReplay(JumperBatchChange change, JumperClearanceGuard guard, bool redo, JumperClearanceReport report)
        {
            _change = change;
            _guard = guard;
            _redo = redo;
            Clearance = report;
        }
        public void Replay(JumperBatchHistory history, JumperEditContext context, int sceneRevision, bool acknowledgement)
        {
            if (history == null || !ReferenceEquals(_redo ? history.NextRedo : history.NextUndo, _change))
                throw new InvalidOperationException("Batch history changed while clearance was checked.");
            _guard.Validate(context, sceneRevision);
            Clearance.RequirePassed();
            if (_redo)
                history.Redo(context, acknowledgement);
            else
                history.Undo(context, acknowledgement);
        }
    }
}
