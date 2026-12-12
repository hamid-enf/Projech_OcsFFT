using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class JumperClearanceOptions
    {
        public double InsulationRadiusMetres { get; }
        public double SurfaceMarginMetres { get; }
        public int ComparisonBudget { get; }
        public JumperClearanceOptions(double radius = .00055, double margin = .001, int budget = 250000)
        {
            if (!double.IsFinite(radius) || radius < 1e-6 || radius > .01 ||
                !double.IsFinite(margin) || margin < 0 || margin > .05 || budget < 1 || budget > 2000000)
                throw new ArgumentException("Jumper clearance requires radius 1 um..10 mm, surface margin 0..50 mm and 1..2000000 comparisons.");
            InsulationRadiusMetres = radius;
            SurfaceMarginMetres = margin;
            ComparisonBudget = budget;
        }
    }
    public enum JumperClearanceStatus
    {
        PassedSuppliedChecks,
        Witnesses,
        Incomplete
    }
    public sealed class JumperClearancePeer
    {
        public string CandidateId { get; internal set; }
        public string PeerCaptureId { get; internal set; }
        public string PeerJumperId { get; internal set; }
        public bool PeerIsCandidate { get; internal set; }
        public bool Complete { get; internal set; }
        public int Comparisons { get; internal set; }
        public int Witnesses { get; internal set; }
    }
    public sealed class JumperClearanceRoute
    {
        public string JumperId { get; internal set; }
        public string ExcludedCaptureId { get; internal set; }
        public string CandidateAuditId { get; internal set; }
        public bool OriginalWasAutomatic { get; internal set; }
        public bool OriginalExactPolyline { get; internal set; }
        public bool CandidateExactPolyline { get; internal set; }
        public double OriginalLengthMetres { get; internal set; }
        public double CandidateLengthMetres { get; internal set; }
        public double TerminalAccessMetres { get; internal set; }
        public IReadOnlyList<BenchCablePoint> OriginalPoints { get; internal set; }
        public IReadOnlyList<BenchCablePoint> CandidatePoints { get; internal set; }
        public bool BodyAndSelfComplete { get; internal set; }
        public int BodyAndSelfComparisons { get; internal set; }
    }
    public sealed class JumperRouteCandidate
    {
        private readonly BreadboardJumper _before;
        private readonly BreadboardJumper _after;
        private readonly IReadOnlyList<BenchCablePoint> _points;
        public string Id => _before.Id;
        public BreadboardJumper Before => JumperEditValue.Copy(_before);
        public BreadboardJumper After => JumperEditValue.Copy(_after);
        public IReadOnlyList<BenchCablePoint> Points => _points;
        internal BreadboardJumper Source => _before;
        internal BreadboardJumper Target => _after;
        public JumperRouteCandidate(BreadboardWorkspace workspace, BreadboardJumper before, BreadboardJumper after)
        {
            if (workspace == null || before == null || after == null || before.Id != after.Id)
                throw new ArgumentException("Jumper route candidate requires matching saved source/target and board frames.");
            if (!after.HasAuthoredPath)
                throw new ArgumentException("Automatic destination routing is not frozen. Capture a direct polyline or supply explicit bends; an unknown future automatic route cannot pass a stored-path clearance gate.");
            var current = JumperEditValue.Find(workspace, before.Id);
            if (!JumperEditValue.Same(current, before))
                throw new InvalidOperationException("Saved jumper changed before clearance preparation.");
            _before = JumperEditValue.Copy(before);
            _after = JumperEditValue.Copy(after);
            var points = new List<BenchCablePoint>();
            foreach (var p in JumperAuthoredPath.Rounded(workspace, _after))
                points.Add(new BenchCablePoint(p.X, p.Y, p.Z));
            _points = CableGeometry.Snapshot(points, 4096).AsReadOnly();
            if (CableGeometry.PolylineLength(_points) <= 1e-12)
                throw new ArgumentException("Jumper candidate requires nonzero physical centerline length.");
        }
    }
    public sealed partial class JumperClearanceReport
    {
        public JumperClearanceOptions Options { get; internal set; }
        public bool CaptureComplete { get; internal set; }
        public string CaptureFailure { get; internal set; }
        public bool Complete { get; internal set; }
        public int Comparisons { get; internal set; }
        public int BodyCount { get; internal set; }
        public int CapturedParts { get; internal set; }
        public long ExpectedPeerPairs { get; internal set; }
        public string Failure { get; internal set; }
        public IReadOnlyList<JumperClearanceRoute> Routes { get; internal set; }
        public IReadOnlyList<JumperClearancePeer> PeerChecks { get; internal set; }
        public IReadOnlyList<CableClearanceFinding> Findings { get; internal set; }
        public JumperClearanceStatus Status => !CaptureComplete || !Complete || Failure != null || PeerChecks.Count != ExpectedPeerPairs ?
            JumperClearanceStatus.Incomplete : Findings.Count > 0 ? JumperClearanceStatus.Witnesses : JumperClearanceStatus.PassedSuppliedChecks;
        public bool Passed => Status == JumperClearanceStatus.PassedSuppliedChecks;
    }
}
