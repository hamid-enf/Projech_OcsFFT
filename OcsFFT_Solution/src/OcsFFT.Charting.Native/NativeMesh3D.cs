// Independent, bounded, display-only orthographic mesh for Chart Lab.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>A cardinal neighbor is either invalid/outside the grid,
    /// explicitly unknown, or an original finite vertex.</summary>
    public enum NativeMeshNeighbor { Invalid, Unknown, Finite }

    /// <summary>A normalized display height grid; NaN denotes missing cells.
    /// No acquisition, STFT calculation, interpolation or measurement occurs here.</summary>
    public sealed class NativeHeightMesh
    {
        public const int MaxSide = 64;
        private readonly double[,] _heights;
        public int Rows { get { return _heights.GetLength(0); } }
        public int Columns { get { return _heights.GetLength(1); } }
        public double HeightAt(int row, int column) { return _heights[row, column]; }

        /// <summary>Inspect one adjacent grid index without wrapping, skipping
        /// unknowns or deriving an edge. Starting at an unknown is invalid;
        /// an unknown target returns its real indices but is not a vertex.</summary>
        public NativeMeshNeighbor Neighbor(int row, int column, int rowDelta, int columnDelta, out int nextRow, out int nextColumn)
        {
            nextRow = nextColumn = -1;
            bool cardinal = (rowDelta == 0 && (columnDelta == -1 || columnDelta == 1))
                || (columnDelta == 0 && (rowDelta == -1 || rowDelta == 1));
            if (!cardinal || row < 0 || row >= Rows || column < 0 || column >= Columns || double.IsNaN(_heights[row, column]))
                return NativeMeshNeighbor.Invalid;
            int r = row + rowDelta, c = column + columnDelta;
            if (r < 0 || r >= Rows || c < 0 || c >= Columns) return NativeMeshNeighbor.Invalid;
            nextRow = r; nextColumn = c;
            return double.IsNaN(_heights[r, c]) ? NativeMeshNeighbor.Unknown : NativeMeshNeighbor.Finite;
        }

        public NativeHeightMesh(double[,] heights)
        {
            if (heights == null) throw new ArgumentNullException("heights");
            int rows = heights.GetLength(0), columns = heights.GetLength(1);
            if (rows < 2 || columns < 2 || rows > MaxSide || columns > MaxSide)
                throw new ArgumentException("Mesh requires 2..64 rows and 2..64 columns.", "heights");
            var copy = (double[,])heights.Clone();
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < columns; col++)
                {
                    double z = copy[row, col];
                    if (double.IsInfinity(z) || (!double.IsNaN(z) && (z < -1.0 || z > 1.0)))
                        throw new ArgumentException("Mesh heights must be normalized or NaN gaps.", "heights");
                }
            _heights = copy;
        }
    }

    /// <summary>Display existing X-aligned rows, Y-aligned columns, or both.
    /// This does not change the input mesh, fill gaps or decimate acquisition.</summary>
    public enum NativeMeshDirections { Both, XRows, YColumns }

    /// <summary>Camera direction presets, not physical or robot axes.</summary>
    public enum NativeMeshPreset { Oblique, Top, Front, Side }

    /// <summary>Bounded orthographic camera state. Pan is measured in plot
    /// fractions, zoom is uniform, and rotation never changes mesh data.</summary>
    public struct NativeMeshView
    {
        public const double MinZoom = 0.25, MaxZoom = 8.0, MaxPan = 32.0;
        public double Yaw { get; private set; }
        public double Pitch { get; private set; }
        public double Zoom { get; private set; }
        public double PanX { get; private set; }
        public double PanY { get; private set; }
        public bool IsValid { get { return NativeTrace.IsFinite(Yaw) && NativeTrace.IsFinite(Pitch)
            && NativeTrace.IsFinite(Zoom) && NativeTrace.IsFinite(PanX) && NativeTrace.IsFinite(PanY)
            && Yaw >= -180 && Yaw <= 180 && Pitch >= 0 && Pitch <= 90
            && Zoom >= MinZoom && Zoom <= MaxZoom && Math.Abs(PanX) <= MaxPan && Math.Abs(PanY) <= MaxPan; } }
        public static NativeMeshView Initial
        { get { NativeMeshView view; TryCreate(-35, 42, 1, 0, 0, out view); return view; } }

        public static bool TryCreate(double yaw, double pitch, double zoom, double panX, double panY, out NativeMeshView view)
        {
            var candidate = new NativeMeshView { Yaw = yaw, Pitch = pitch, Zoom = zoom, PanX = panX, PanY = panY };
            view = default(NativeMeshView);
            if (!candidate.IsValid) return false;
            view = candidate; return true;
        }
        /// <summary>Change only the camera angles. Top shows X/Y, front
        /// X/Z and side -Y/Z; an edge-on direction has no screen bearing.
        /// The current bounded pan and zoom are preserved.</summary>
        public static bool TryPreset(NativeMeshView start, NativeMeshPreset preset, out NativeMeshView next)
        {
            next = start;
            if (!start.IsValid) return false;
            double yaw, pitch;
            switch (preset)
            {
                case NativeMeshPreset.Oblique: yaw = Initial.Yaw; pitch = Initial.Pitch; break;
                case NativeMeshPreset.Top: yaw = 0; pitch = 90; break;
                case NativeMeshPreset.Front: yaw = 0; pitch = 0; break;
                case NativeMeshPreset.Side: yaw = 90; pitch = 0; break;
                default: return false;
            }
            return TryCreate(yaw, pitch, start.Zoom, start.PanX, start.PanY, out next);
        }

        public static bool TryPan(NativeMeshView start, double dxFraction, double dyFraction, out NativeMeshView next)
        {
            next = start;
            NativeMeshView candidate;
            if (!start.IsValid || !NativeTrace.IsFinite(dxFraction) || !NativeTrace.IsFinite(dyFraction)
                || !TryCreate(start.Yaw, start.Pitch, start.Zoom, start.PanX + dxFraction, start.PanY + dyFraction, out candidate)) return false;
            next = candidate; return true;
        }
        public static bool TryRotate(NativeMeshView start, double dx, double dy, out NativeMeshView next)
        {
            next = start;
            if (!start.IsValid || !NativeTrace.IsFinite(dx) || !NativeTrace.IsFinite(dy) || Math.Abs(dx) > 1000000 || Math.Abs(dy) > 1000000) return false;
            double yaw = ((start.Yaw + dx * 0.35 + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
            double pitch = Math.Max(0, Math.Min(90, start.Pitch - dy * 0.25));
            NativeMeshView candidate;
            if (!TryCreate(yaw, pitch, start.Zoom, start.PanX, start.PanY, out candidate)) return false;
            next = candidate; return true;
        }
        /// <summary>Zoom uniformly around the original press position.
        /// Drag right/up zooms in; left/down zooms out. Overflow is refused.</summary>
        public static bool TryZoom(NativeMeshView start, double anchorX, double anchorY, double dx, double dy, out NativeMeshView next)
        {
            next = start;
            if (!start.IsValid || !NativeTrace.IsFinite(anchorX) || !NativeTrace.IsFinite(anchorY)
                || anchorX < 0 || anchorX > 1 || anchorY < 0 || anchorY > 1
                || !NativeTrace.IsFinite(dx) || !NativeTrace.IsFinite(dy) || Math.Abs(dx) > 1000000 || Math.Abs(dy) > 1000000) return false;
            double factor = Math.Exp(Math.Max(-20, Math.Min(20, (dx - dy) / 480.0)));
            double zoom = Math.Max(MinZoom, Math.Min(MaxZoom, start.Zoom * factor));
            double ratio = zoom / start.Zoom;
            double panX = anchorX - (anchorX - (0.5 + start.PanX)) * ratio - 0.5;
            double panY = anchorY - (anchorY - (0.52 + start.PanY)) * ratio - 0.52;
            NativeMeshView candidate;
            if (!TryCreate(start.Yaw, start.Pitch, zoom, panX, panY, out candidate)) return false;
            next = candidate; return true;
        }
    }

    /// <summary>Screen directions of the positive normalized mesh axes for
    /// an orthographic view. These are not physical calibration or robot axes.</summary>
    public struct NativeMeshAxes
    {
        public double Xx { get; private set; }
        public double Xy { get; private set; }
        public double Yx { get; private set; }
        public double Yy { get; private set; }
        public double Zx { get; private set; }
        public double Zy { get; private set; }
        public static bool TryCreate(double yawDegrees, double pitchDegrees, out NativeMeshAxes axes)
        {
            axes = default(NativeMeshAxes);
            if (!NativeTrace.IsFinite(yawDegrees) || !NativeTrace.IsFinite(pitchDegrees)
                || yawDegrees < -180 || yawDegrees > 180 || pitchDegrees < 0 || pitchDegrees > 90) return false;
            double yaw = yawDegrees * Math.PI / 180.0, pitch = pitchDegrees * Math.PI / 180.0;
            double cy = Math.Cos(yaw), sy = Math.Sin(yaw), sp = Math.Sin(pitch), cp = Math.Cos(pitch);
            axes = new NativeMeshAxes { Xx = cy, Xy = sy * sp, Yx = -sy, Yy = cy * sp, Zx = 0, Zy = -cp };
            return true;
        }
    }

    public struct NativeMeshLine
    {
        public double X0, Y0, X1, Y1;
        /// <summary>Mean of the two finite, normalized endpoint heights;
        /// for line coloring only, not a new sample or measurement.</summary>
        public double MeanHeight;
        public bool AlongRows;
        public NativeMeshLine(double x0, double y0, double x1, double y1, bool alongRows, double meanHeight)
        { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; AlongRows = alongRows; MeanHeight = meanHeight; }
    }

    /// <summary>Screen-space proximity may be ambiguous even when all
    /// source vertices are known. It is not depth or physical picking.</summary>
    public enum NativeMeshHit { None, One, Ambiguous }

    /// <summary>One projected finite input vertex, retaining its original
    /// row, column and normalized height. No samples are interpolated.</summary>
    public struct NativeMeshVertex
    {
        public double X { get; private set; }
        public double Y { get; private set; }
        public int Row { get; private set; }
        public int Column { get; private set; }
        public double Height { get; private set; }
        public NativeMeshVertex(double x, double y, int row, int column, double height)
        { X = x; Y = y; Row = row; Column = column; Height = height; }
    }

    /// <summary>Orthographic projection into bounded normalized screen units.
    /// Only immediately adjacent finite cells are linked; NaN is never bridged.
    /// At most 8064 lines and 4096 original finite vertices are produced
    /// for a 64 by 64 mesh.</summary>
    public sealed class NativeMeshProjection
    {
        private readonly NativeMeshLine[] _lines;
        private readonly NativeMeshVertex[] _vertices;
        private readonly int _rowCount;
        private NativeMeshProjection(NativeMeshLine[] lines, NativeMeshVertex[] vertices)
        {
            _lines = lines; _vertices = vertices;
            for (int i = 0; i < lines.Length; i++) if (lines[i].AlongRows) _rowCount++;
        }
        public int Count { get { return _lines.Length; } }
        public int VertexCount { get { return _vertices.Length; } }
        public NativeMeshVertex VertexAt(int index) { return _vertices[index]; }
        public int RowCount { get { return _rowCount; } }
        public int ColumnCount { get { return _lines.Length - _rowCount; } }
        public NativeMeshLine LineAt(int index) { return _lines[index]; }

        /// <summary>Pick an original projected vertex whose center lies inside
        /// the plot. The nearest screen-space candidate within radius wins only
        /// if the runner-up is more than 1 DIP farther away. Overlap is never
        /// resolved as depth; NaN source vertices never appear in this array.</summary>
        public NativeMeshHit HitVertex(double x, double y, double centerX, double centerY, double scale,
            double left, double top, double right, double bottom, double radius, out int index)
        {
            index = -1;
            if (!NativeTrace.IsFinite(x) || !NativeTrace.IsFinite(y) || !NativeTrace.IsFinite(centerX)
                || !NativeTrace.IsFinite(centerY) || !NativeTrace.IsFinite(scale) || scale <= 0
                || !NativeTrace.IsFinite(left) || !NativeTrace.IsFinite(top) || !NativeTrace.IsFinite(right)
                || !NativeTrace.IsFinite(bottom) || right <= left || bottom <= top
                || !NativeTrace.IsFinite(radius) || radius <= 0 || radius > 32
                || x < left || x > right || y < top || y > bottom) return NativeMeshHit.None;
            int best = -1; double closest = double.PositiveInfinity, second = double.PositiveInfinity;
            for (int i = 0; i < _vertices.Length; i++)
            {
                double px = centerX + scale * _vertices[i].X, py = centerY + scale * _vertices[i].Y;
                if (!NativeTrace.IsFinite(px) || !NativeTrace.IsFinite(py) || px < left || px > right || py < top || py > bottom) continue;
                double dx = px - x, dy = py - y;
                if (Math.Abs(dx) > radius || Math.Abs(dy) > radius) continue;
                double distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance > radius) continue;
                if (distance < closest) { second = closest; closest = distance; best = i; }
                else if (distance < second) second = distance;
            }
            if (best < 0) return NativeMeshHit.None;
            if (second <= closest + 1.0) return NativeMeshHit.Ambiguous;
            index = best; return NativeMeshHit.One;
        }

        public static NativeMeshProjection Build(NativeHeightMesh mesh, double yawDegrees, double pitchDegrees)
        {
            if (mesh == null) throw new ArgumentNullException("mesh");
            if (!NativeTrace.IsFinite(yawDegrees) || !NativeTrace.IsFinite(pitchDegrees)
                || yawDegrees < -180 || yawDegrees > 180 || pitchDegrees < 0 || pitchDegrees > 90)
                throw new ArgumentOutOfRangeException("yawDegrees", "Angles must be finite: yaw -180..180, pitch 0..90.");
            int rows = mesh.Rows, columns = mesh.Columns;
            double yaw = yawDegrees * Math.PI / 180.0, pitch = pitchDegrees * Math.PI / 180.0;
            double cy = Math.Cos(yaw), sy = Math.Sin(yaw), sp = Math.Sin(pitch), cp = Math.Cos(pitch);
            var px = new double[rows, columns]; var py = new double[rows, columns];
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < columns; col++)
                {
                    double x = 2.0 * col / (columns - 1) - 1.0;
                    double y = 2.0 * row / (rows - 1) - 1.0;
                    double z = mesh.HeightAt(row, col);
                    px[row, col] = x * cy - y * sy;
                    py[row, col] = (x * sy + y * cy) * sp - z * cp;
                }
            var lines = new List<NativeMeshLine>(rows * (columns - 1) + columns * (rows - 1));
            var vertices = new List<NativeMeshVertex>(rows * columns);
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < columns; col++)
                {
                    if (double.IsNaN(mesh.HeightAt(row, col))) continue;
                    vertices.Add(new NativeMeshVertex(px[row, col], py[row, col], row, col, mesh.HeightAt(row, col)));
                    if (col + 1 < columns && !double.IsNaN(mesh.HeightAt(row, col + 1)))
                        lines.Add(new NativeMeshLine(px[row, col], py[row, col], px[row, col + 1], py[row, col + 1], true,
                            (mesh.HeightAt(row, col) + mesh.HeightAt(row, col + 1)) * 0.5));
                    if (row + 1 < rows && !double.IsNaN(mesh.HeightAt(row + 1, col)))
                        lines.Add(new NativeMeshLine(px[row, col], py[row, col], px[row + 1, col], py[row + 1, col], false,
                            (mesh.HeightAt(row, col) + mesh.HeightAt(row + 1, col)) * 0.5));
                }
            return new NativeMeshProjection(lines.ToArray(), vertices.ToArray());
        }
    }
}
