// Independent, bounded, display-only orthographic mesh for Chart Lab.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>A normalized height grid; NaN denotes missing cells. This is
    /// not an acquisition, STFT, interpolation or measurement representation.</summary>
    public sealed class NativeHeightMesh
    {
        public const int MaxSide = 64;
        private readonly double[,] _heights;
        public int Rows { get { return _heights.GetLength(0); } }
        public int Columns { get { return _heights.GetLength(1); } }
        public double HeightAt(int row, int column) { return _heights[row, column]; }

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

    public struct NativeMeshLine
    {
        public double X0, Y0, X1, Y1;
        public bool AlongRows;
        public NativeMeshLine(double x0, double y0, double x1, double y1, bool alongRows)
        { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; AlongRows = alongRows; }
    }

    /// <summary>Orthographic projection into bounded normalized screen units.
    /// Only immediately adjacent finite cells are linked; NaN is never bridged.
    /// At most 8064 lines are produced for a 64 by 64 mesh.</summary>
    public sealed class NativeMeshProjection
    {
        private readonly NativeMeshLine[] _lines;
        private NativeMeshProjection(NativeMeshLine[] lines) { _lines = lines; }
        public int Count { get { return _lines.Length; } }
        public NativeMeshLine LineAt(int index) { return _lines[index]; }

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
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < columns; col++)
                {
                    if (double.IsNaN(mesh.HeightAt(row, col))) continue;
                    if (col + 1 < columns && !double.IsNaN(mesh.HeightAt(row, col + 1)))
                        lines.Add(new NativeMeshLine(px[row, col], py[row, col], px[row, col + 1], py[row, col + 1], true));
                    if (row + 1 < rows && !double.IsNaN(mesh.HeightAt(row + 1, col)))
                        lines.Add(new NativeMeshLine(px[row, col], py[row, col], px[row + 1, col], py[row + 1, col], false));
                }
            return new NativeMeshProjection(lines.ToArray());
        }
    }
}
