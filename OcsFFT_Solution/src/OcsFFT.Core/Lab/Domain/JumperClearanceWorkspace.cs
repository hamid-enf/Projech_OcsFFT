using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class JumperClearanceWorkspace
    {
        private readonly List<CableGeometryEntry> _entries = new List<CableGeometryEntry>();
        private readonly List<BenchCableObstacle> _bodies = new List<BenchCableObstacle>();
        private readonly bool _complete;
        private readonly string _failure;
        public JumperClearanceWorkspace(IReadOnlyList<CableGeometryEntry> entries, IReadOnlyList<BenchCableObstacle> bodies,
            bool complete, string failure)
        {
            if (entries == null || entries.Count > 1024 || bodies == null || bodies.Count > 10000)
                throw new ArgumentException("Jumper clearance snapshot exceeds 1024 captured paths or 10000 body envelopes.");
            _complete = complete;
            _failure = failure;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int vertices = 0;
            foreach (var entry in entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || !ids.Add(entry.Id) ||
                    !double.IsFinite(entry.InsulationRadius) || entry.InsulationRadius < 1e-6 || entry.InsulationRadius > .01 ||
                    !double.IsFinite(entry.TerminalAccess) || entry.TerminalAccess < 0 || entry.TerminalAccess > .1 ||
                    entry.JumperId != null && string.IsNullOrWhiteSpace(entry.JumperId))
                    throw new ArgumentException("Invalid captured jumper/peer identity or insulation geometry.");
                if (entry.JumperId != null && entry.AuthoredRouteId != null)
                    throw new ArgumentException("A captured part cannot simultaneously identify a hole jumper and pin-to-pin authored route.");
                var points = CableGeometry.Snapshot(entry.Points);
                vertices += points.Count;
                if (vertices > 200000)
                    throw new ArgumentException("Jumper clearance snapshot exceeds 200000 centerline vertices.");
                _entries.Add(new CableGeometryEntry
                {
                    Id = entry.Id,
                    JumperId = entry.JumperId,
                    AuthoredRouteId = entry.AuthoredRouteId,
                    InsulationRadius = entry.InsulationRadius,
                    TerminalAccess = entry.TerminalAccess,
                    Points = points.AsReadOnly()
                });
            }
            new CableClearanceAudit(bodies, 1);
            foreach (var body in bodies)
                _bodies.Add(new BenchCableObstacle
                {
                    Left = body.Left,
                    Right = body.Right,
                    Bottom = body.Bottom,
                    Top = body.Top,
                    Height = body.Height,
                    Block = body.Block
                });
        }
        private CableGeometryEntry Original(string id)
        {
            CableGeometryEntry match = null;
            foreach (var entry in _entries)
                if (entry.JumperId == id)
                {
                    if (match != null)
                        throw new InvalidOperationException("Jumper has multiple captured parts; refusing ambiguous original-path exclusion: " + id);
                    match = entry;
                }
            if (match == null)
                throw new InvalidOperationException("Jumper lacks an explicit typed capture identity. Similar geometry never identifies a removable original: " + id);
            return match;
        }
        private static BenchCablePoint Point(WireRoutePoint point)
        {
            return new BenchCablePoint(point.X, point.Y, point.Z);
        }
        private static void ValidateEndpoints(BreadboardWorkspace workspace, BreadboardJumper wire, IReadOnlyList<BenchCablePoint> points)
        {
            var start = Point(JumperAuthoredPath.Hole(workspace, wire.Start));
            var end = Point(JumperAuthoredPath.Hole(workspace, wire.End));
            if (CableGeometry.Distance(points[0], start) > 1e-10 || CableGeometry.Distance(points[points.Count - 1], end) > 1e-10)
                throw new InvalidOperationException("Captured/resolved jumper endpoints no longer match exact physical hole centers.");
        }
        private static void ValidateAuthored(BreadboardWorkspace workspace, BreadboardJumper wire, IReadOnlyList<BenchCablePoint> points)
        {
            ValidateEndpoints(workspace, wire, points);
            if (!wire.HasAuthoredPath)
                return;
            var expected = JumperAuthoredPath.Rounded(workspace, wire);
            if (points.Count != expected.Count)
                throw new InvalidOperationException("Captured authored jumper differs in sample count; rebuild before editing.");
            for (int i = 0; i < expected.Count; i++)
                if (CableGeometry.Distance(points[i], Point(expected[i])) > 1e-10)
                    throw new InvalidOperationException("Captured authored jumper differs from authoritative saved local-frame path.");
        }
        public IReadOnlyList<WireRoutePoint> CapturedBends(BreadboardWorkspace workspace, BreadboardJumper source)
        {
            if (workspace == null || source == null)
                throw new ArgumentNullException();
            if (!_complete)
                throw new InvalidOperationException("Cannot copy route anchors from incomplete capture: " + _failure);
            if (!JumperEditValue.Same(JumperEditValue.Find(workspace, source.Id), source))
                throw new InvalidOperationException("Saved jumper changed before captured-anchor extraction.");
            var entry = Original(source.Id);
            ValidateAuthored(workspace, source, entry.Points);
            // These are editable anchors, NOT an exact freeze: the legacy jumper
            // renderer adds lifts and quadratic rounding again. The resulting
            // candidate must be prepared and independently checked.
            if (entry.Points.Count > 258)
                throw new InvalidOperationException("Captured path exceeds 256 editable intermediate anchors; no silent simplification is permitted.");
            BreadboardInstance board;
            workspace.TryGet(source.Start.BoardId, out board);
            var bends = new List<WireRoutePoint>();
            for (int i = 1; i < entry.Points.Count - 1; i++)
            {
                double x, y, z;
                var point = entry.Points[i];
                board.WorldToLocal(point.X, point.Y, point.Z, out x, out y, out z);
                bends.Add(new WireRoutePoint(x, y, z));
            }
            return bends.AsReadOnly();
        }
        public JumperClearanceReport Check(BreadboardWorkspace workspace, IReadOnlyList<JumperRouteCandidate> candidates,
            JumperClearanceOptions options = null, CancellationToken cancellation = default(CancellationToken))
        {
            if (workspace == null || candidates == null || candidates.Count < 1 || candidates.Count > 64)
                throw new ArgumentException("Check 1..64 explicitly saved jumper candidates against a current workspace.");
            cancellation.ThrowIfCancellationRequested();
            options = options ?? new JumperClearanceOptions();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            var routes = new List<JumperClearanceRoute>();
            int vertices = 0;
            foreach (var candidate in candidates)
            {
                if (candidate == null || !ids.Add(candidate.Id))
                    throw new ArgumentException("Null/duplicate jumper clearance candidate.");
                var actual = JumperEditValue.Find(workspace, candidate.Id);
                if (!JumperEditValue.Same(actual, candidate.Source))
                    throw new InvalidOperationException("Saved jumper changed since route candidate preparation.");
                var original = Original(candidate.Id);
                if (!excluded.Add(original.Id) || original.InsulationRadius != options.InsulationRadiusMetres)
                    throw new InvalidOperationException("Jumper source exclusion/radius mismatch.");
                ValidateAuthored(workspace, candidate.Source, original.Points);
                ValidateAuthored(workspace, candidate.Target, candidate.Points);
                vertices += candidate.Points.Count;
                if (vertices > 65536)
                    throw new ArgumentException("Jumper candidates exceed 65536 retained path vertices.");
                routes.Add(new JumperClearanceRoute
                {
                    JumperId = candidate.Id,
                    ExcludedCaptureId = original.Id,
                    OriginalWasAutomatic = !candidate.Source.HasAuthoredPath,
                    OriginalExactPolyline = candidate.Source.ExactPolyline,
                    CandidateExactPolyline = candidate.Target.ExactPolyline,
                    OriginalPoints = original.Points,
                    CandidatePoints = CableGeometry.Snapshot(candidate.Points, 4096).AsReadOnly(),
                    OriginalLengthMetres = CableGeometry.PolylineLength(original.Points),
                    CandidateLengthMetres = CableGeometry.PolylineLength(candidate.Points),
                    TerminalAccessMetres = original.TerminalAccess
                });
            }
            return Audit(routes.AsReadOnly(), excluded, options, cancellation);
        }
    }
}
