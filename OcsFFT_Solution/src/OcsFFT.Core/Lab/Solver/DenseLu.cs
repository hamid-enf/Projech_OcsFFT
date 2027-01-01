// =====================================================================
// ENF OcsFFT — Core / Lab / Solver / DenseLu.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 3: the only linear solver the laboratory uses.
//
// MNA produces A·x = b where A is square, mostly zero, and — at a good
// operating point — non-singular. At a bad one it is singular for a real
// physical reason: a floating node, a current source into nothing, two
// ideal voltage sources shorted together. A normal circuit assembles that
// anyway. What happens next decides whether the laboratory is honest.
//
// The codebase already contains nine private copies of this routine (RF,
// robotics, DSP, health). Every one of them does this at the pivot:
//
//     double diag = Math.Abs(m[col, col]) < 1e-12 ? 1e-12 : m[col, col];
//
// which turns a singular matrix into a plausible finite answer and lets
// the caller draw a confident, wrong waveform. That is the defect this
// class exists to not have. A singular matrix here throws, naming the
// pivot and the node row, because the only useful response to "this
// circuit has no unique operating point" is to say so.
//
// Deliberate Phase 1 choices, per PHASE0_AUDIT D2:
//   * dense LU with partial pivoting — node counts on a breadboard are
//     small (≤64), and a sparse solver here would be an unbenchmarked
//     guess;
//   * scaled singularity threshold, so the answer does not depend on
//     whether the caller works in volts/amps or millivolts/milliamps;
//   * refactorisation is a real operation, because transient analysis
//     solves the same pattern many times with one changing entry.
//
// Handbook: §12 (numerics), §20.4 (errors name the object), §28 (no
// silent single-valued shortcuts).
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>
    /// Why a solve failed. Separatated from the exception so a caller can
    /// decide policy (Newton retries with Gmin; the UI reports) without
    /// catching and re-parsing a message.
    /// </summary>
    public enum SolveFailure
    {
        None = 0,
        /// <summary>The matrix is singular: no unique solution exists.</summary>
        Singular = 1,
        /// <summary>Bad dimensions, non-finite input, or an unassembled system.</summary>
        InvalidInput = 2
    }

    /// <summary>
    /// Dense LU with partial (row) pivoting, scaling-aware singularity
    /// detection and matrix-refactorisation support.
    ///
    /// Math, so the code below can be checked against it:
    ///
    ///   P·A = L·U   with L unit lower-triangular, U upper-triangular,
    ///   P a row permutation recorded as a pivot list.
    ///
    ///   A·x = b  ⇒  L·U·x = P·b
    ///             ⇒  L·y  = P·b   (forward substitution)
    ///             ⇒  U·x  = y     (back substitution)
    ///
    /// Nothing is inverted. An inverse is never formed, because forming
    /// one costs more and loses more accuracy than solving.
    /// </summary>
    public sealed class DenseLu
    {
        private readonly int _n;

        /// <summary>L and U packed together: U on and above the diagonal,
        /// the multipliers of L strictly below it. This is the standard
        /// in-place factorisation, and it is why refactorisation is cheap.</summary>
        private readonly double[] _lu;

        /// <summary>The un-factorised matrix as supplied by the assembler.
        /// SetEntry and Refactor operate on this copy; _lu is scratch storage
        /// and may contain L/U factors after Factor().</summary>
        private readonly double[] _matrix;

        /// <summary>pivot[i] is the row of the original matrix used as row i.</summary>
        private readonly int[] _pivot;

        private bool _factored;

        /// <summary>2027-01-21: true when _lu already holds the
        /// exact matrix SetMatrixTrusted assembled (Factor then
        /// skips its copy from _matrix). Cleared by Factor
        /// (which consumes _lu in place), SetMatrix, SetEntry.</summary>
        private bool _luCurrent;

        /// <summary>Number of row exchanges performed by Factor(). The sign of
        /// the determinant is (−1)^swaps; counting how many entries are out of
        /// place is NOT the parity and would give the wrong sign.</summary>
        private int _swaps;

        /// <summary>Set when Factor() refused a singular matrix. Solve()
        /// then throws rather than returning a plausible wrong answer.</summary>
        private SolveFailure _failure;

        /// <summary>Human-readable reason, for the exception and the log.</summary>
        private string _failureDetail = "";

        /// <summary>Row index that was singular, or -1. Kept so the error can
        /// name the equation (in MNA, the node or branch row) at fault.</summary>
        private int _singularRow = -1;

        public DenseLu(int n)
        {
            if (n <= 0)
                throw new ArgumentOutOfRangeException(nameof(n), n,
                    "a linear system needs at least one unknown");
            _n = n;
            _lu = new double[n * n];
            _matrix = new double[n * n];
            _pivot = new int[n];
            _scale = new double[n];
            for (int i = 0; i < n; i++) _pivot[i] = i;
            _failure = SolveFailure.InvalidInput;
            _failureDetail = "the matrix has not been assembled yet";
        }

        /// <summary>Order of the system: the number of unknowns.</summary>
        public int Order => _n;

        /// <summary>True when the last Factor() succeeded.</summary>
        public bool IsFactored => _factored;

        /// <summary>Why the last Factor() failed, or <see cref="SolveFailure.None"/>.</summary>
        public SolveFailure Failure => _failure;

        /// <summary>The 0-based row that made the matrix singular, or -1.</summary>
        public int SingularRow => _singularRow;

        /// <summary>Rows are the equations by default. MNA calls one row a
        /// node voltage and another a branch current, so the label lets an
        /// error say "row 7 (n_mid)" instead of "row 7".</summary>
        public string[] RowLabels;

        // INVERSE row scales (1/max|A[i,j]|) for the scaled-pivot
        // test — owned and REUSED by Factor. Factor runs once per
        // simulation substep (round-36 hot path): allocating a
        // fresh scale[] here was a gen-0 hit per substep (~15.7k
        // arrays/tick at a 1 MS/s bench). 2027-01-21: setters
        // fill it during their copy loop (_scaleCurrent); Factor
        // recomputes only when stale (SetEntry/complex setter).
        // Zero inverse scale <=> entirely-zero row.
        private readonly double[] _scale;
        private bool _scaleCurrent;

        // =================================================================
        // Assembly
        // =================================================================

        /// <summary>Fill the matrix row-major, overwriting everything.
        /// Does not factor: a caller assembling a system usually fills it
        /// once and factors once, and conflating the two hides which step
        /// failed.</summary>
        public void SetMatrix(double[,] a)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (a.GetLength(0) != _n || a.GetLength(1) != _n)
                throw new ArgumentException(
                    "matrix is " + a.GetLength(0) + "x" + a.GetLength(1)
                    + ", but this solver was built for " + _n + "x" + _n, nameof(a));

            for (int r = 0; r < _n; r++)
                for (int c = 0; c < _n; c++)
                {
                    double v = a[r, c];
                    if (double.IsNaN(v) || double.IsInfinity(v))
                        throw new ArgumentException(
                            "matrix entry [" + r + "," + c + "] is not a finite number",
                            nameof(a));
                }
            for (int r = 0; r < _n; r++)
            {
                double m = 0.0;
                int rowBase = r * _n;
                for (int c = 0; c < _n; c++)
                {
                    double v = a[r, c];
                    _matrix[rowBase + c] = v;
                    double av = Math.Abs(v);
                    if (av > m) m = av;
                }
                _scale[r] = m > 0.0 ? 1.0 / m : 0.0;
            }

            _factored = false;
            _luCurrent = false;
            _scaleCurrent = true;
            _failure = SolveFailure.InvalidInput;
            _failureDetail = "the matrix has not been factored yet";
            _singularRow = -1;
        }

        /// <summary>2027-01-21: SetMatrix WITHOUT the finite
        /// re-validation scan, for callers that have just
        /// verified finiteness themselves (the engine fused
        /// stamp check). Assembles _matrix and _lu in the same
        /// loop so Factor skips its copy. Dimension checks and
        /// the not-factored state are identical to SetMatrix.</summary>
        public void SetMatrixTrusted(double[,] a)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (a.GetLength(0) != _n || a.GetLength(1) != _n)
                throw new ArgumentException(
                    "matrix is " + a.GetLength(0) + "x" + a.GetLength(1)
                    + ", but this solver was built for " + _n + "x" + _n, nameof(a));
            for (int r = 0; r < _n; r++)
            {
                double m = 0.0;
                int rowBase = r * _n;
                for (int c = 0; c < _n; c++)
                {
                    double v = a[r, c];
                    _matrix[rowBase + c] = v;
                    _lu[rowBase + c] = v;
                    double av = Math.Abs(v);
                    if (av > m) m = av;
                }
                _scale[r] = m > 0.0 ? 1.0 / m : 0.0;
            }
            _factored = false;
            _luCurrent = true;
            _scaleCurrent = true;
            _failure = SolveFailure.InvalidInput;
            _failureDetail = "the matrix has not been factored yet";
            _singularRow = -1;
        }

        // Assemble [ Re -Im ; Im Re ] directly into the owned original-matrix
        // buffer. The AC path avoids a separate temporary real block matrix.
        // Inputs are borrowed only for this call; Factor works on the LU copy.
        internal void SetComplexBlockMatrix(ReadOnlySpan<double> real, ReadOnlySpan<double> imaginary,
            bool allowSimd = true)
        {
            if ((_n & 1) != 0)
                throw new ArgumentException("A complex block matrix requires an even real-system order.");
            int n = _n / 2;
            int count = checked(n * n);
            if (real.Length != count || imaginary.Length != count)
                throw new ArgumentException("Complex packed matrices must match half the real-system order.");
            // Validate every borrowed span before mutating owned storage.
            // A rejected update must not leave a partially replaced matrix.
            for (int row = 0; row < n; row++)
            {
                var re = real.Slice(row * n, n);
                var im = imaginary.Slice(row * n, n);
                for (int col = 0; col < n; col++)
                    if (!double.IsFinite(re[col]))
                        throw new ArgumentException("matrix entry [" + row + "," + col + "] is not a finite number", "a");
                for (int col = 0; col < n; col++)
                    if (!double.IsFinite(im[col]))
                        throw new ArgumentException("matrix entry [" + row + "," + (col + n) + "] is not a finite number", "a");
            }
            for (int row = 0; row < n; row++)
            {
                var re = real.Slice(row * n, n);
                var im = imaginary.Slice(row * n, n);
                re.CopyTo(_matrix.AsSpan(row * _n, n));
                DenseRowKernels.CopyNegated(im, _matrix.AsSpan(row * _n + n, n), allowSimd);
                im.CopyTo(_matrix.AsSpan((row + n) * _n, n));
                re.CopyTo(_matrix.AsSpan((row + n) * _n + n, n));
            }
            _factored = false;
            _luCurrent = false;
            _scaleCurrent = false;
            _failure = SolveFailure.InvalidInput;
            _failureDetail = "the matrix has not been factored yet";
            _singularRow = -1;
        }

        /// <summary>2027-01-21: bulk-copy the matrix exactly as
        /// set (the pristine original Factor copies from, never
        /// the L/U factors) into a flat row-major destination.
        /// Lets callers snapshot the factored matrix for reuse
        /// compares without re-reading their 2-D assembly.</summary>
        public void CopyOriginalTo(double[] dst)
        {
            if (dst == null) throw new ArgumentNullException(nameof(dst));
            if (dst.Length != _matrix.Length)
                throw new ArgumentException(
                    "destination length " + dst.Length
                    + ", but this solver was built for " + _n + "x" + _n,
                    nameof(dst));
            Array.Copy(_matrix, dst, _matrix.Length);
        }

        /// <summary>Read an entry back as the caller assembled it. Needed by
        /// the MNA assembler to accumulate stamps, and by tests to prove the
        /// matrix was not silently changed.</summary>
        public double GetMatrix(int row, int col)
        {
            if ((uint)row >= (uint)_n) throw new ArgumentOutOfRangeException(nameof(row));
            if ((uint)col >= (uint)_n) throw new ArgumentOutOfRangeException(nameof(col));
            return _matrix[row * _n + col];
        }

        /// <summary>Change one entry of the assembled matrix and mark the
        /// factors stale. A transient step changes only the companion-model
        /// diagonals, and this keeps that visible.</summary>
        public void SetEntry(int row, int col, double value)
        {
            if ((uint)row >= (uint)_n) throw new ArgumentOutOfRangeException(nameof(row));
            if ((uint)col >= (uint)_n) throw new ArgumentOutOfRangeException(nameof(col));
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException("entry is not a finite number", nameof(value));
            _matrix[row * _n + col] = value;
            _factored = false;
            _luCurrent = false;
            _scaleCurrent = false;
            _failure = SolveFailure.InvalidInput;
            _failureDetail = "an entry changed after the last factorisation";
            _singularRow = -1;
        }

        // =================================================================
        // Factorisation
        // =================================================================

        /// <summary>
        /// Factor in place with partial pivoting. Throws when the matrix is
        /// singular — see the class comment for why that is not a clamp.
        ///
        /// The singularity test is scaled: a pivot is small relative to the
        /// largest entry of the vector it would divide (its row of U), not
        /// relative to an absolute constant. An unscaled test would call a
        /// perfectly good 1e-13 S conductance singular, and a scaled test
        /// catches the real case, which is a pivot that vanished because two
        /// equations became the same equation.
        /// </summary>
        public void Factor()
        {
            _factored = false;
            _failure = SolveFailure.InvalidInput;
            _singularRow = -1;
            _failureDetail = "";
            _swaps = 0;

            // A previous factorisation may have permuted rows. Start every
            // factorisation from the caller's original matrix and identity
            // permutation; never factor the previous L/U data or reuse its
            // pivot order. (2027-01-21: SetMatrixTrusted already
            // assembled _lu; skip the copy then. _luCurrent is
            // cleared here because Factor consumes _lu in place.)
            if (!_luCurrent)
                Array.Copy(_matrix, _lu, _matrix.Length);
            _luCurrent = false;
            for (int i = 0; i < _n; i++) _pivot[i] = i;

            // scale[i] = max |A[i,j]| over the original row i. Used to decide
            // whether a pivot is small IN ITS OWN UNITS. Owned (_scale,
            // zeroed above) — Factor runs per substep, so a fresh array
            // here was a per-substep gen-0 hit (round-36).
            // 2027-01-21: _scale holds INVERSE row scales.
            // Setters fill it during their copy loop; recompute
            // here only when stale (SetEntry / complex setter).
            // Zero inverse scale <=> entirely-zero row: same
            // singular throw as the old m==0 check.
            var scale = _scale;
            if (!_scaleCurrent)
            {
                Array.Clear(_scale, 0, _n);
                for (int r = 0; r < _n; r++)
                {
                    double m = 0.0;
                    int rowBase = r * _n;
                    for (int c = 0; c < _n; c++)
                    {
                        double v = Math.Abs(_lu[rowBase + c]);
                        if (v > m) m = v;
                    }
                    if (m == 0.0)
                    {
                        _failure = SolveFailure.Singular;
                        _singularRow = r;
                        _failureDetail = "row " + r + Record(r)
                            + " is entirely zero, so it contains no equation";
                        throw new SingularMatrixException(_failureDetail, r, _failure);
                    }
                    scale[r] = 1.0 / m;
                }
                _scaleCurrent = true;
            }
            else
            {
                for (int r = 0; r < _n; r++)
                {
                    if (scale[r] == 0.0)
                    {
                        _failure = SolveFailure.Singular;
                        _singularRow = r;
                        _failureDetail = "row " + r + Record(r)
                            + " is entirely zero, so it contains no equation";
                        throw new SingularMatrixException(_failureDetail, r, _failure);
                    }
                }
            }
            // Elimination below swaps scale entries along with
            // rows, so _scale ends Factor permuted: invalidate
            // here (like _luCurrent) so a second Factor() without
            // a new setter recomputes instead of reading permuted
            // scales.
            _scaleCurrent = false;

            for (int k = 0; k < _n; k++)
            {
                // --- pivot: largest SCALED magnitude in column k, row >= k.
                // scale[i] belongs to LU row i, so it is indexed by the row
                // itself; _pivot[row] only says which original row lives
                // there, and is used for error messages, never for scaling.
                int pivRow = k;
                double pivVal = Math.Abs(_lu[k * _n + k]) * scale[k];
                for (int r = k + 1; r < _n; r++)
                {
                    double v = Math.Abs(_lu[r * _n + k]) * scale[r];
                    if (v > pivVal) { pivVal = v; pivRow = r; }
                }

                // A zero-largest-scaled-entry means the whole column from k
                // down is negligible relative to the rows it sits in.
                if (!(pivVal > 1e-13) || double.IsNaN(pivVal))
                {
                    _failure = SolveFailure.Singular;
                    _singularRow = k;
                    _failureDetail = "the matrix is singular at unknown " + k
                        + Record(k) + ": its pivot vanished after elimination, so"
                        + " two equations are the same equation (or an equation is"
                        + " empty). Check for a floating node, a current source with"
                        + " no return path, or two ideal sources in parallel.";
                    throw new SingularMatrixException(_failureDetail, k, _failure);
                }

                if (pivRow != k)
                {
                    int a = k * _n, b = pivRow * _n;
                    DenseRowKernels.Swap(_lu.AsSpan(a, _n), _lu.AsSpan(b, _n));
                    int p = _pivot[k]; _pivot[k] = _pivot[pivRow]; _pivot[pivRow] = p;
                    double s = scale[k]; scale[k] = scale[pivRow]; scale[pivRow] = s;
                    _swaps++;
                }

                // --- eliminate below the pivot
                double diag = _lu[k * _n + k];
                if (double.IsNaN(diag) || double.IsInfinity(diag))
                {
                    _failure = SolveFailure.Singular;
                    _singularRow = k;
                    _failureDetail = "the pivot at unknown " + k + Record(k)
                        + " is not a finite number; an assembler produced inf or NaN";
                    throw new SingularMatrixException(_failureDetail, k, _failure);
                }
                int kBase = k * _n;
                for (int r = k + 1; r < _n; r++)
                {
                    int rBase = r * _n;
                    double f = _lu[rBase + k] / diag;
                    _lu[rBase + k] = f;                 // store the multiplier
                    if (f == 0.0) continue;
                    int remaining = _n - k - 1;
                    DenseRowKernels.SubtractScaled(_lu.AsSpan(rBase + k + 1, remaining),
                        _lu.AsSpan(kBase + k + 1, remaining), f);
                }
            }

            _factored = true;
            _failure = SolveFailure.None;
            _failureDetail = "";
        }

        /// <summary>Appends the caller's label for a row, when it has one, so
        /// an error can say "unknown 7 (n_mid)" rather than "unknown 7".</summary>
        private string Record(int row)
        {
            if (RowLabels != null && row >= 0 && row < RowLabels.Length
                && !string.IsNullOrEmpty(RowLabels[row]))
                return " (" + RowLabels[row] + ")";
            return "";
        }

        // =================================================================
        // Solve
        // =================================================================

        /// <summary>
        /// Solve A·x = b with the factors from the last Factor(). Does not
        /// refactor: a caller that changed the matrix must say so, and
        /// silently refactoring here would hide that it did.
        ///
        /// The input b is copied for the forward pass and never modified,
        /// so a caller can reuse it (Newton reuses the RHS across a line
        /// search).
        /// </summary>
        public double[] Solve(double[] b)
        {
            var x = new double[_n];
            return Solve(b, x);
        }

        /// <summary>Solve into the CALLER's buffer (round-33): the
        /// engine's sub-step loop solves thousands of times per
        /// frame — one fresh double[] per solve was pure gen0
        /// churn. Same math as Solve(b), result written into x
        /// (which must have _n entries); returns x.</summary>
        public double[] Solve(double[] b, double[] x)
        {
            if (b == null) throw new ArgumentNullException(nameof(b));
            if (x == null) throw new ArgumentNullException(nameof(x));
            if (b.Length != _n)
                throw new ArgumentException(
                    "right-hand side has " + b.Length + " entries, system has " + _n,
                    nameof(b));
            if (x.Length != _n)
                throw new ArgumentException(
                    "solution buffer has " + x.Length + " entries, system has " + _n,
                    nameof(x));
            if (!_factored)
                throw new InvalidOperationException(
                    "Solve() was called before Factor();"
                    + (_failureDetail.Length > 0 ? " last state: " + _failureDetail : ""));

            // y = P·b : apply the pivot order (into x).
            for (int i = 0; i < _n; i++) x[i] = b[_pivot[i]];

            // L·y = P·b, forward. L is unit-diagonal.
            for (int r = 0; r < _n; r++)
            {
                double sum = x[r];
                int baseR = r * _n;
                for (int c = 0; c < r; c++) sum -= _lu[baseR + c] * x[c];
                x[r] = sum;
            }

            // U·x = y, back.
            for (int r = _n - 1; r >= 0; r--)
            {
                double sum = x[r];
                int baseR = r * _n;
                for (int c = r + 1; c < _n; c++) sum -= _lu[baseR + c] * x[c];
                x[r] = sum / _lu[baseR + r];
            }
            return x;
        }

        /// <summary>Refactor after entries changed. Named separately from
        /// Factor so a reader can see the caller knew the factors were stale.</summary>
        public void Refactor() => Factor();

        /// <summary>
        /// det(A) = det(P)⁻¹ · Π U[i,i]. With partial pivoting det(P) is
        /// ±1, recorded as the sign of the permutation. Returned because a
        /// nodal admittance determinant is a real diagnostic: its sign flips
        /// when an orientation is wrong.
        /// </summary>
        public double Determinant()
        {
            if (!_factored)
                throw new InvalidOperationException("Determinant() needs Factor() first");
            double det = 1.0;
            for (int i = 0; i < _n; i++) det *= _lu[i * _n + i];
            return (_swaps % 2 == 0) ? det : -det;
        }

        /// <summary>
        /// The honest relative residual: max over rows of
        /// |Σ A[i,j]·x[j] − b[i]|, divided by max|b[i]| so it is
        /// dimensionless. The normaliser is max|b| ALONE, deliberately:
        /// including |A·x| as well makes the divisor depend on the answer
        /// being measured, which hides exactly the perturbation the caller
        /// wants to see, and makes the number impossible to predict by hand.
        /// Static because it must be computed from the ORIGINAL matrix —
        /// reconstructing A from L and U would hide the very error measured.
        /// </summary>
        public static double ResidualNorm(double[,] a, double[] x, double[] b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (x == null) throw new ArgumentNullException(nameof(x));
            if (b == null) throw new ArgumentNullException(nameof(b));
            int n = b.Length;
            if (a.GetLength(0) != n || a.GetLength(1) != n || x.Length != n)
                throw new ArgumentException("dimension mismatch");

            double worst = 0.0, norm = 0.0;
            for (int r = 0; r < n; r++)
            {
                double sum = 0.0;
                for (int c = 0; c < n; c++) sum += a[r, c] * x[c];
                double d = Math.Abs(sum - b[r]);
                if (d > worst) worst = d;
                double s = Math.Abs(b[r]);
                if (s > norm) norm = s;
            }
            return norm == 0.0 ? worst : worst / norm;
        }

        /// <summary>Number of pivots that were not already in place — a
        /// cheap indicator that the caller's row order is poor.</summary>
        public int PivotCount()
        {
            if (!_factored) return 0;
            int c = 0;
            for (int i = 0; i < _n; i++) if (_pivot[i] != i) c++;
            return c;
        }

        public string Describe()
        {
            return "DenseLu n=" + _n.ToString(CultureInfo.InvariantCulture)
                + (_factored ? " factored" : " unfactored")
                + (_failure == SolveFailure.None ? "" : " (" + _failureDetail + ")");
        }
    }

    /// <summary>
    /// A singular (or otherwise unsolvable) system. Thrown, not clamped:
    /// see <see cref="DenseLu"/>. Carries the row and a kind so Newton can
    /// branch on it.
    /// </summary>
    public sealed class SingularMatrixException : InvalidOperationException
    {
        public SingularMatrixException(string message, int row, SolveFailure failure)
            : base(message)
        {
            Row = row;
            Failure = failure;
        }

        /// <summary>The 0-based row that failed, for naming the node.</summary>
        public int Row { get; }

        public SolveFailure Failure { get; }
    }
}
