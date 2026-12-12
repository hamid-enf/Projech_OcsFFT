using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class JumperPolylineCapture
    {
        private readonly BreadboardJumper _candidate;
        public BreadboardJumper Candidate => JumperEditValue.Copy(_candidate);
        public string CaptureId { get; }
        public bool WasAutomatic { get; }
        public double MaximumFrameRoundtripErrorMetres { get; }
        public IReadOnlyList<BenchCablePoint> CapturedPoints { get; }
        public IReadOnlyList<BenchCablePoint> ReconstructedPoints { get; }
        internal JumperPolylineCapture(string captureId, bool automatic, BreadboardJumper candidate,
            IReadOnlyList<BenchCablePoint> captured, IReadOnlyList<BenchCablePoint> reconstructed, double error)
        {
            CaptureId = captureId;
            WasAutomatic = automatic;
            _candidate = JumperEditValue.Copy(candidate);
            CapturedPoints = CableGeometry.Snapshot(captured, 258).AsReadOnly();
            ReconstructedPoints = CableGeometry.Snapshot(reconstructed, 258).AsReadOnly();
            MaximumFrameRoundtripErrorMetres = error;
        }
        public string ToText()
        {
            var text = new StringBuilder("CAPTURED CENTERLINE TO DIRECT POLYLINE / ").AppendLine(_candidate.Id);
            text.Append("Typed capture ").Append(CaptureId).Append("; originally automatic ").Append(WasAutomatic)
                .Append("; retained vertices ").Append(CapturedPoints.Count).AppendLine();
            text.Append("Maximum inverse/forward board-frame roundtrip difference ")
                .Append(MaximumFrameRoundtripErrorMetres.ToString("G17", CultureInfo.InvariantCulture)).AppendLine(" m");
            text.AppendLine("Every intermediate captured vertex is retained; no smoothing, extra lift, decimation or rerouting. Exact polyline means direct segment interpretation, not bitwise exact coordinate arithmetic.");
            text.AppendLine("Intermediate vertices are saved in the start-board frame. Moving that board moves those vertices; endpoint positions follow their own physical boards. Freeze is a geometry edit, not a promise of world immobility after board movement.");
            text.AppendLine("This is a proposal only. Original geometry, contact identities and electrical conductor parameters have not changed. Mandatory current-scene clearance and explicit Apply are still required.");
            return text.ToString();
        }
    }
    public sealed partial class JumperClearanceWorkspace
    {
        public JumperPolylineCapture CapturePolyline(BreadboardWorkspace workspace, BreadboardJumper source)
        {
            if (workspace == null || source == null)
                throw new ArgumentNullException();
            if (!_complete)
                throw new InvalidOperationException("Cannot freeze an incomplete geometry capture: " + _failure);
            if (!JumperEditValue.Same(JumperEditValue.Find(workspace, source.Id), source))
                throw new InvalidOperationException("Jumper changed since the capture request.");
            var entry = Original(source.Id);
            ValidateAuthored(workspace, source, entry.Points);
            if (entry.Points.Count > 258)
                throw new InvalidOperationException("Exact saved polyline supports 258 total vertices. This capture is longer; refusing rather than silently simplifying it.");
            BreadboardInstance board;
            if (!workspace.TryGet(source.Start.BoardId, out board))
                throw new InvalidOperationException("Missing captured start-board frame.");
            var bends = new List<WireRoutePoint>();
            for (int i = 1; i < entry.Points.Count - 1; i++)
            {
                var point = entry.Points[i];
                double x, y, z;
                board.WorldToLocal(point.X, point.Y, point.Z, out x, out y, out z);
                bends.Add(new WireRoutePoint(x, y, z));
            }
            var candidate = new BreadboardJumper(source.Id, source.Start, source.End, source.Role, source.ColorHex,
                JumperEditValue.Copy(source.Resistance), bends, JumperEditValue.Copy(source.Conductor), true);
            var reconstructed = new List<BenchCablePoint>();
            foreach (var point in JumperAuthoredPath.Rounded(workspace, candidate))
                reconstructed.Add(new BenchCablePoint(point.X, point.Y, point.Z));
            if (reconstructed.Count != entry.Points.Count)
                throw new InvalidOperationException("Captured polyline vertex coverage changed during board-frame conversion.");
            double maximum = 0;
            for (int i = 0; i < reconstructed.Count; i++)
                maximum = Math.Max(maximum, CableGeometry.Distance(reconstructed[i], entry.Points[i]));
            if (!double.IsFinite(maximum) || maximum > 1e-10)
                throw new InvalidOperationException("Captured centerline cannot be reconstructed within the 0.1 nm coordinate comparison tolerance.");
            if (CableGeometry.PolylineLength(reconstructed) <= 1e-12)
                throw new InvalidOperationException("Captured polyline has no supported physical length.");
            return new JumperPolylineCapture(entry.Id, !source.HasAuthoredPath, candidate, entry.Points,
                reconstructed.AsReadOnly(), maximum);
        }
    }
}
