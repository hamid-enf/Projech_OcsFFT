// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / BreadboardDefinition.cs
// ---------------------------------------------------------------------
// A data-driven physical and electrical contact layout for one board type.
// The same immutable definition drives hole geometry, snapping, seating,
// board inspectors and MNA copper-strip identities.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>
    /// One physically continuous set of holes. Position is an index along
    /// the spring-contact strip, not a row/column guess made by the renderer.
    /// </summary>
    public sealed class BreadboardContactStripDefinition
    {
        public string Id { get; private set; }
        public string Label { get; private set; }
        public string SemanticRole { get; private set; }
        public BreadboardContactKind Kind { get; private set; }
        public int Count { get; private set; }
        public double StartX { get; private set; }
        public double StartY { get; private set; }
        public double StepX { get; private set; }
        public double StepY { get; private set; }

        public BreadboardContactStripDefinition(string id, string label,
            string semanticRole, BreadboardContactKind kind, int count,
            double startX, double startY, double stepX, double stepY)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("a contact strip needs an id.", nameof(id));
            if (count < 1 || count > 512)
                throw new ArgumentOutOfRangeException(nameof(count));
            RequireFinite(startX, nameof(startX));
            RequireFinite(startY, nameof(startY));
            RequireFinite(stepX, nameof(stepX));
            RequireFinite(stepY, nameof(stepY));
            if (Math.Sqrt(stepX * stepX + stepY * stepY) < 1e-9)
                throw new ArgumentException("a contact strip needs a non-zero pitch vector.");

            Id = id.Trim();
            Label = label ?? "";
            SemanticRole = semanticRole ?? "signal";
            Kind = kind;
            Count = count;
            StartX = startX;
            StartY = startY;
            StepX = stepX;
            StepY = stepY;
        }

        public void GetHolePosition(int position, out double x, out double y)
        {
            if (position < 0 || position >= Count)
                throw new ArgumentOutOfRangeException(nameof(position));
            x = StartX + StepX * position;
            y = StartY + StepY * position;
        }

        public bool TryFindNearest(double x, double y, double maximumDistance,
            out int position, out double holeX, out double holeY, out double distance)
        {
            position = -1;
            holeX = 0.0;
            holeY = 0.0;
            distance = double.PositiveInfinity;
            if (double.IsNaN(x) || double.IsInfinity(x)
                || double.IsNaN(y) || double.IsInfinity(y)
                || maximumDistance < 0.0)
                return false;

            double dx = x - StartX;
            double dy = y - StartY;
            double pitchSquared = StepX * StepX + StepY * StepY;
            int candidate = (int)Math.Round((dx * StepX + dy * StepY) / pitchSquared);
            candidate = Math.Max(0, Math.Min(Count - 1, candidate));
            double px = StartX + StepX * candidate;
            double py = StartY + StepY * candidate;
            double ex = x - px;
            double ey = y - py;
            double d = Math.Sqrt(ex * ex + ey * ey);
            if (d > maximumDistance) return false;

            position = candidate;
            holeX = px;
            holeY = py;
            distance = d;
            return true;
        }

        private static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentOutOfRangeException(name, "strip coordinates must be finite.");
        }
    }

    /// <summary>
    /// Immutable mechanical/contact definition. Editing a board creates a new
    /// definition value; the previous one remains available for rollback and
    /// the circuit graph is never used as a source of physical geometry.
    /// </summary>
    public sealed class BreadboardDefinition
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public int TerminalColumns { get; private set; }
        public int RowsPerField { get; private set; }
        public double PitchM { get; private set; }
        public int RailCount { get; private set; }
        public int RailColumns { get; private set; }
        public double WidthM { get; private set; }
        public double DepthM { get; private set; }
        public double HeightM { get; private set; }
        public double TrenchWidthM { get; private set; }
        public double HoleRadiusM { get; private set; }
        public double HoleToleranceM { get; private set; }
        public double TerminalFirstRowYM { get; private set; }
        public double RailFirstRowYM { get; private set; }
        public double RailRowPitchM { get; private set; }
        public double HoleTopZ { get; private set; }

        private readonly List<BreadboardContactStripDefinition> _strips;
        private readonly Dictionary<string,BreadboardContactStripDefinition> _stripIndex;
        private readonly System.Collections.ObjectModel.ReadOnlyCollection<BreadboardContactStripDefinition> _stripView;
        public IReadOnlyList<BreadboardContactStripDefinition> Strips
        {
            get { return _stripView; }
        }

        public int TerminalHoleCount { get { return TerminalColumns * RowsPerField * 2; } }
        public int RailHoleCount { get { return RailCount * RailColumns; } }
        public int TotalHoleCount { get { return TerminalHoleCount + RailHoleCount; } }

        public BreadboardDefinition(string id, string name, int terminalColumns,
            int rowsPerField, double pitchM, int railCount, int railColumns,
            double widthM, double depthM, double heightM, double trenchWidthM,
            double holeRadiusM, double railFirstRowYM, double railRowPitchM)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("a breadboard definition needs a stable id.", nameof(id));
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("a breadboard definition needs a display name.", nameof(name));
            if (terminalColumns < 2 || terminalColumns > 200)
                throw new ArgumentOutOfRangeException(nameof(terminalColumns), "terminal columns must be 2..200.");
            if (rowsPerField < 1 || rowsPerField > 12)
                throw new ArgumentOutOfRangeException(nameof(rowsPerField), "terminal rows per field must be 1..12.");
            if (railCount < 0 || railCount > 8)
                throw new ArgumentOutOfRangeException(nameof(railCount), "rail count must be 0..8.");
            if (railColumns < 0 || railColumns > 200 || (railCount > 0 && railColumns < 2))
                throw new ArgumentOutOfRangeException(nameof(railColumns), "rail columns must be 0, or 2..200 when rails exist.");
            RequirePositive(pitchM, nameof(pitchM));
            RequirePositive(widthM, nameof(widthM));
            RequirePositive(depthM, nameof(depthM));
            RequirePositive(heightM, nameof(heightM));
            RequirePositive(trenchWidthM, nameof(trenchWidthM));
            RequirePositive(holeRadiusM, nameof(holeRadiusM));
            RequirePositive(railFirstRowYM, nameof(railFirstRowYM));
            RequirePositive(railRowPitchM, nameof(railRowPitchM));
            if (pitchM < 0.0015 || pitchM > 0.0050)
                throw new ArgumentOutOfRangeException(nameof(pitchM), "hole pitch must be 1.5..5.0 mm.");
            if (holeRadiusM >= pitchM * 0.38)
                throw new ArgumentOutOfRangeException(nameof(holeRadiusM), "hole radius must leave a visible plastic web between adjacent holes.");

            Id = id.Trim();
            Name = name.Trim();
            TerminalColumns = terminalColumns;
            RowsPerField = rowsPerField;
            PitchM = pitchM;
            RailCount = railCount;
            RailColumns = railColumns;
            WidthM = widthM;
            DepthM = depthM;
            HeightM = heightM;
            TrenchWidthM = trenchWidthM;
            HoleRadiusM = holeRadiusM;
            HoleToleranceM = Math.Min(35e-6, pitchM * 0.02);
            TerminalFirstRowYM = trenchWidthM * 0.5 + pitchM * 0.5;
            RailFirstRowYM = railFirstRowYM;
            RailRowPitchM = railRowPitchM;
            HoleTopZ = 0.00017;

            double terminalHalfSpan = (terminalColumns - 1) * pitchM * 0.5;
            double railHalfSpan = railCount == 0 ? 0.0 : (railColumns - 1) * pitchM * 0.5;
            double maxRailY = railCount == 0 ? 0.0
                : railFirstRowYM + ((railCount + 1) / 2 - 1) * railRowPitchM;
            double minimumWidth = 2.0 * Math.Max(terminalHalfSpan, railHalfSpan)
                + Math.Max(0.004, pitchM * 1.5);
            double minimumDepth = 2.0 * Math.Max(
                TerminalFirstRowYM + (rowsPerField - 1) * pitchM, maxRailY)
                + Math.Max(0.004, pitchM * 1.5);
            if (widthM + 1e-9 < minimumWidth)
                throw new ArgumentException("board width is too small for the configured hole pattern.");
            if (depthM + 1e-9 < minimumDepth)
                throw new ArgumentException("board depth is too small for the configured hole pattern and rails.");

            if (railCount > 0)
            {
                double terminalEdge = TerminalFirstRowYM + (rowsPerField - 1) * pitchM;
                if (railFirstRowYM - terminalEdge < 2 * holeRadiusM + 0.0002)
                    throw new ArgumentException("power rails overlap the terminal contact bank.");
                if (railRowPitchM < 2 * holeRadiusM + 0.0002)
                    throw new ArgumentException("power-rail rows overlap each other.");
            }
            _strips = BuildStrips();
            _stripView=_strips.AsReadOnly();
            _stripIndex=new Dictionary<string,BreadboardContactStripDefinition>(_strips.Count,StringComparer.Ordinal);
            foreach(var strip in _strips) _stripIndex.TryAdd(strip.Id,strip);
        }

        public static BreadboardDefinition CreateStandard830()
        {
            return new BreadboardDefinition(
                BreadboardInstance.FullSize830DefinitionId,
                "830-point solderless breadboard",
                63, 5, 2.54e-3, 4, 50,
                165.1e-3, 55.0e-3, 8.5e-3, 7.62e-3,
                0.00068, 20.32e-3, 2.54e-3);
        }

        public BreadboardDefinition WithGeometry(string name, int terminalColumns,
            int rowsPerField, double pitchM, int railCount, int railColumns,
            double widthM, double depthM, double heightM, double trenchWidthM,
            double holeRadiusM)
        {
            return new BreadboardDefinition(Id, name, terminalColumns, rowsPerField,
                pitchM, railCount, railColumns, widthM, depthM, heightM,
                trenchWidthM, holeRadiusM, RailFirstRowYM, RailRowPitchM);
        }

        public BreadboardContactStripDefinition FindStrip(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            BreadboardContactStripDefinition strip;
            return _stripIndex.TryGetValue(id,out strip)?strip:null;
        }

        public bool TryGetContactLocation(double x, double y, BoardId boardId,
            out BreadboardContactLocation location)
        {
            return TryFindNearestHole(x, y, boardId, HoleToleranceM,
                out location, out double ignoredX, out double ignoredY, out double ignoredDistance);
        }

        public bool TryFindNearestHole(double x, double y, BoardId boardId,
            double maximumDistance, out BreadboardContactLocation location,
            out double holeX, out double holeY, out double distance)
        {
            location = default(BreadboardContactLocation);
            holeX = holeY = 0.0;
            distance = double.PositiveInfinity;
            if (boardId.IsEmpty) return false;

            bool found = false;
            for (int i = 0; i < _strips.Count; i++)
            {
                BreadboardContactStripDefinition strip = _strips[i];
                int position;
                double candidateX, candidateY, candidateDistance;
                if (!strip.TryFindNearest(x, y, maximumDistance,
                    out position, out candidateX, out candidateY, out candidateDistance))
                    continue;
                if (!found || candidateDistance < distance)
                {
                    location = new BreadboardContactLocation(boardId,
                        new NetId(strip.Id), position, strip.Kind);
                    holeX = candidateX;
                    holeY = candidateY;
                    distance = candidateDistance;
                    found = true;
                }
            }
            return found;
        }

        public bool TryGetHolePosition(BreadboardContactLocation location,
            out double x, out double y)
        {
            x = y = 0.0;
            BreadboardContactStripDefinition strip = FindStrip(location.StripId.Value);
            if (strip == null || location.Position < 0 || location.Position >= strip.Count
                || strip.Kind != location.Kind)
                return false;
            strip.GetHolePosition(location.Position, out x, out y);
            return true;
        }

        public IEnumerable<WireRoutePoint> EnumerateHolePoints(double z)
        {
            for (int i = 0; i < _strips.Count; i++)
                for (int p = 0; p < _strips[i].Count; p++)
                {
                    double x, y;
                    _strips[i].GetHolePosition(p, out x, out y);
                    yield return new WireRoutePoint(x, y, z);
                }
        }

        private List<BreadboardContactStripDefinition> BuildStrips()
        {
            var result = new List<BreadboardContactStripDefinition>(
                TerminalColumns * 2 + RailCount);
            double firstX = -(TerminalColumns - 1) * PitchM * 0.5;
            double firstY = TerminalFirstRowYM;
            for (int column = 0; column < TerminalColumns; column++)
            {
                double x = firstX + column * PitchM;
                string suffix = column.ToString(TerminalColumns > 99 ? "D3" : "D2",
                    CultureInfo.InvariantCulture);
                result.Add(new BreadboardContactStripDefinition(
                    "bb.tl." + suffix, "A-E / " + (column + 1), "terminal",
                    BreadboardContactKind.TerminalStrip, RowsPerField,
                    x, firstY, 0.0, PitchM));
                result.Add(new BreadboardContactStripDefinition(
                    "bb.tr." + suffix, "F-J / " + (column + 1), "terminal",
                    BreadboardContactKind.TerminalStrip, RowsPerField,
                    x, -firstY, 0.0, -PitchM));
            }

            if (RailCount > 0)
            {
                double firstRailX = -(RailColumns - 1) * PitchM * 0.5;
                int topCount = (RailCount + 1) / 2;
                for (int rail = 0; rail < RailCount; rail++)
                {
                    bool top = rail < topCount;
                    int inBank = top ? rail : rail - topCount;
                    double y = (top ? 1.0 : -1.0)
                        * (RailFirstRowYM + inBank * RailRowPitchM);
                    bool positive = (inBank & 1) == 0;
                    string suffix = rail.ToString("D2", CultureInfo.InvariantCulture);
                    string railId;
                    if (RailCount == 4 && RailColumns == 50)
                    {
                        string[] standardIds = {
                            "bb.rail.top.plus", "bb.rail.top.minus",
                            "bb.rail.bottom.plus", "bb.rail.bottom.minus"
                        };
                        railId = standardIds[rail];
                    }
                    else
                    {
                        railId = "bb.rail." + suffix;
                    }
                    result.Add(new BreadboardContactStripDefinition(
                        railId, (top ? "Top " : "Bottom ") + (positive ? "+" : "−"),
                        positive ? "power-positive" : "power-negative",
                        BreadboardContactKind.PowerRail, RailColumns,
                        firstRailX, y, PitchM, 0.0));
                }
            }
            return result;
        }

        private static void RequirePositive(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0.0)
                throw new ArgumentOutOfRangeException(name, "dimensions must be finite and positive.");
        }
    }
}
