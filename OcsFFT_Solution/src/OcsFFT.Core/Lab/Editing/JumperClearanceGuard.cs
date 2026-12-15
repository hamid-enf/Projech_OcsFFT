using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    internal sealed class JumperClearanceGuard
    {
        private readonly BreadboardWorkspace _workspace;
        private readonly List<BreadboardInstance> _boards = new List<BreadboardInstance>();
        private readonly Dictionary<BoardId,BreadboardElectricalProfile> _profiles = new Dictionary<BoardId,BreadboardElectricalProfile>();
        private readonly List<BreadboardJumper> _jumpers = new List<BreadboardJumper>();
        private readonly BreadboardSeatMap _seats;
        private readonly int _sceneRevision;
        internal JumperClearanceGuard(JumperEditContext context, int sceneRevision)
        {
            if (context == null || sceneRevision < 0)
                throw new ArgumentException("Clearance guard requires a live context and nonnegative scene revision.");
            _workspace = context.Workspace;
            _sceneRevision = sceneRevision;
            foreach (var board in context.Workspace.Boards)
            {
                _boards.Add(board.Clone());
                _profiles.Add(board.Id,board.ElectricalProfile);
            }
            foreach (var wire in context.Workspace.Jumpers)
                _jumpers.Add(JumperEditValue.Copy(wire));
            _seats = context.Seats.Clone();
        }
        internal void Validate(JumperEditContext context, int sceneRevision)
        {
            if (context == null || !ReferenceEquals(context.Workspace, _workspace) || sceneRevision != _sceneRevision)
                throw new InvalidOperationException("Clearance result belongs to a different workspace or scene revision.");
            if (_workspace.Count != _boards.Count || _workspace.Jumpers.Count != _jumpers.Count || context.Seats.Count != _seats.Count)
                throw new InvalidOperationException("Board/jumper/seat inventory changed after clearance capture.");
            foreach (var saved in _boards)
            {
                BreadboardInstance current;
                if (!_workspace.TryGet(saved.Id, out current) || !ReferenceEquals(saved.Definition, current.Definition) ||
                    !ReferenceEquals(_profiles[saved.Id], current.ElectricalProfile) ||
                    !SameProfile(saved.ElectricalProfile,current.ElectricalProfile) ||
                    saved.Placement.X != current.Placement.X || saved.Placement.Y != current.Placement.Y ||
                    saved.Placement.Z != current.Placement.Z || saved.Placement.RotationRadians != current.Placement.RotationRadians)
                    throw new InvalidOperationException("A board moved, was resized or changed profile since clearance capture.");
            }
            foreach (var wire in _jumpers)
                if (!JumperEditValue.Same(JumperEditValue.Find(_workspace, wire.Id), wire))
                    throw new InvalidOperationException("A peer jumper changed since clearance capture.");
            foreach (var seat in _seats.Seats)
            {
                BreadboardContactLocation actual;
                if (!context.Seats.TryGet(seat.Pin, out actual) || !actual.Equals(seat.Location))
                    throw new InvalidOperationException("A physical part seating changed since clearance capture.");
            }
        }
        private static bool SameProfile(BreadboardElectricalProfile a,BreadboardElectricalProfile b)
        {
            return a.RailSecondSegmentStartsAtColumn==b.RailSecondSegmentStartsAtColumn
                &&JumperEditValue.Same(a.ContactResistance,b.ContactResistance)
                &&JumperEditValue.Same(a.CopperResistancePerPitch,b.CopperResistancePerPitch)
                &&JumperEditValue.Same(a.CopperInductancePerPitch,b.CopperInductancePerPitch)
                &&JumperEditValue.Same(a.AdjacentContactCapacitance,b.AdjacentContactCapacitance);
        }
        internal static BreadboardWorkspace Snapshot(BreadboardWorkspace workspace)
        {
            if (workspace == null)
                throw new ArgumentNullException(nameof(workspace));
            var copy = BreadboardWorkspace.CreateEmpty();
            foreach (var board in workspace.Boards)
                copy.Add(board.Clone());
            foreach (var jumper in workspace.Jumpers)
                copy.AddJumper(JumperEditValue.Copy(jumper));
            foreach (var mount in workspace.Mounts)
                copy.Mount(mount.Key, mount.Value);
            return copy;
        }
    }
    public sealed class JumperClearancePreparation
    {
        private readonly BreadboardWorkspace _snapshot;
        private readonly JumperRouteCandidate _candidate;
        private readonly JumperEditChange _change;
        private readonly JumperClearanceGuard _guard;
        public string JumperId => _change.Id;
        public JumperClearancePreparation(JumperEditContext context, JumperEditChange change, int sceneRevision)
        {
            if (context == null || change == null || change.Applied)
                throw new ArgumentException("Clearance preparation requires a live context and unapplied jumper change.");
            _change = change;
            _guard = new JumperClearanceGuard(context, sceneRevision);
            _snapshot = JumperClearanceGuard.Snapshot(context.Workspace);
            _candidate = new JumperRouteCandidate(_snapshot, change.Before, change.After);
        }
        public JumperCheckedEdit Check(JumperClearanceWorkspace scene, JumperClearanceOptions options = null,
            System.Threading.CancellationToken cancellation = default(System.Threading.CancellationToken))
        {
            if (scene == null)
                throw new ArgumentNullException(nameof(scene));
            cancellation.ThrowIfCancellationRequested();
            var report = scene.Check(_snapshot, new[] { _candidate }, options, cancellation);
            return new JumperCheckedEdit(_change, _guard, report);
        }
    }
    public sealed class JumperCheckedEdit
    {
        private readonly JumperEditChange _change;
        private readonly JumperClearanceGuard _guard;
        public JumperClearanceReport Clearance { get; }
        public string Id => _change.Id;
        public bool ChangesEndpoints => _change.ChangesEndpoints;
        public bool ChangesElectricalModel => _change.ChangesElectricalModel;
        public bool Applied => _change.Applied;
        internal JumperCheckedEdit(JumperEditChange change, JumperClearanceGuard guard, JumperClearanceReport report)
        {
            _change = change;
            _guard = guard;
            Clearance = report;
        }
        public void Commit(JumperEditHistory history, JumperEditContext context, int currentSceneRevision, bool electricalAcknowledgement)
        {
            if (history == null)
                throw new ArgumentNullException(nameof(history));
            _guard.Validate(context, currentSceneRevision);
            Clearance.RequirePassed();
            if (Applied)
                throw new InvalidOperationException("Checked jumper change already applied.");
            history.Commit(_change, context, electricalAcknowledgement);
        }
    }
    public sealed class JumperReplayPreparation
    {
        private readonly JumperEditChange _change;
        private readonly JumperClearanceGuard _guard;
        private readonly BreadboardWorkspace _snapshot;
        private readonly JumperRouteCandidate _candidate;
        private readonly bool _redo;
        public string Id => _change.Id;
        public JumperReplayPreparation(JumperEditHistory history, JumperEditContext context, bool redo, int sceneRevision)
        {
            if (history == null || context == null)
                throw new ArgumentNullException();
            _change = redo ? history.NextRedo : history.NextUndo;
            if (_change == null)
                throw new InvalidOperationException("No jumper history entry in the requested direction.");
            _redo = redo;
            var source = JumperEditValue.Find(context.Workspace, _change.Id);
            var target = redo ? _change.After : _change.Before;
            var expected = redo ? _change.Before : _change.After;
            if (!JumperEditValue.Same(source, expected))
                throw new InvalidOperationException("Current jumper differs from expected history state.");
            context.ValidateCandidate(target, target.Id);
            _guard = new JumperClearanceGuard(context, sceneRevision);
            _snapshot = JumperClearanceGuard.Snapshot(context.Workspace);
            _candidate = new JumperRouteCandidate(_snapshot, source, target);
        }
        public JumperCheckedReplay Check(JumperClearanceWorkspace scene, JumperClearanceOptions options = null,
            System.Threading.CancellationToken cancellation = default(System.Threading.CancellationToken))
        {
            if (scene == null)
                throw new ArgumentNullException(nameof(scene));
            var report = scene.Check(_snapshot, new[] { _candidate }, options, cancellation);
            return new JumperCheckedReplay(_change, _guard, _redo, report);
        }
    }
    public sealed class JumperCheckedReplay
    {
        private readonly JumperEditChange _change;
        private readonly JumperClearanceGuard _guard;
        private readonly bool _redo;
        public JumperClearanceReport Clearance { get; }
        public string Id => _change.Id;
        internal JumperCheckedReplay(JumperEditChange change, JumperClearanceGuard guard, bool redo, JumperClearanceReport report)
        {
            _change = change;
            _guard = guard;
            _redo = redo;
            Clearance = report;
        }
        public void Replay(JumperEditHistory history, JumperEditContext context, int currentSceneRevision, bool electricalAcknowledgement)
        {
            if (history == null)
                throw new ArgumentNullException(nameof(history));
            if (!ReferenceEquals(_redo ? history.NextRedo : history.NextUndo, _change))
                throw new InvalidOperationException("History changed while clearance replay was being checked.");
            _guard.Validate(context, currentSceneRevision);
            Clearance.RequirePassed();
            if (_redo)
                history.Redo(context, electricalAcknowledgement);
            else
                history.Undo(context, electricalAcknowledgement);
        }
    }
}
