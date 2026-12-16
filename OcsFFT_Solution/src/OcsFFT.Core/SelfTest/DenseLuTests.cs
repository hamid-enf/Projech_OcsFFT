// =====================================================================
// ENF OcsFFT — Core / SelfTest / DenseLuTests.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 3: the linear solver, proved by arithmetic.
//
// The audit's acceptance word is "solve a 3x3 by hand and match", and a test
// that only checks that a solver returns three numbers would pass on a solver
// that returned the same three numbers for every input. So each case here
// fails on a specific defect:
//
//   * wrong answer          -> the solution is checked against a system whose
//                              answer is known exactly, and against A·x = b;
//   * no pivoting           -> a matrix whose first pivot is ZERO is solved,
//                              so a solver that cannot swap cannot pass;
//   * silent singularity    -> a singular matrix must THROW. The nine existing
//                              private copies of this routine in the solution
//                              clamp |pivot| to 1e-12 and return a confident
//                              wrong answer; that is the defect being excluded;
//   * unit dependence       -> the same system scaled to mV/mA must give the
//                              identical solution;
//   * determinant sign      -> checked against a cofactor expansion, and again
//                              after a row swap, where the sign must flip.
//
// Every expected value below was derived by exact rational arithmetic before
// this file was written; the arithmetic is in the comment beside it so a
// reviewer can re-derive it rather than trust the constant.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class DenseLuTests
    {
        public static void Run()
        {
            DenseRowKernelTests.Run();
            ComplexBlockAssemblyTests.Run();
            HandSolvedThreeByThree();
            AZeroPivotRequiresPivoting();
            ASingularMatrixThrowsInsteadOfReturning();
            TheSolutionDoesNotDependOnUnits();
            TheDeterminantAndItsSign();
            BadInputIsRefusedByName();
            TheResidualIsMeasuredFromTheOriginalMatrix();
            RefactorResetsPriorPivotPermutation();
            SetEntryEditsTheOriginalMatrix();
        }

        /// <summary>
        /// The audit's step-3 acceptance test. System:
        ///
        ///    2x +  y −  z =   8
        ///   −3x −  y + 2z = −11
        ///   −2x +  y + 2z =  −3
        ///
        /// Solution x = 2, y = 3, z = −1. Verified exactly: substituting gives
        /// (4+3+1, −6−3−2, −4+3−2) = (8, −11, −3). det = −1 by cofactor
        /// expansion, so the system is well-conditioned and the answer unique.
        /// </summary>
        private static void HandSolvedThreeByThree()
        {
            var a = new double[,] { { 2, 1, -1 }, { -3, -1, 2 }, { -2, 1, 2 } };
            double[] b = { 8, -11, -3 };

            var lu = new DenseLu(3);
            lu.SetMatrix(a);
            lu.Factor();
            double[] x = lu.Solve(b);

            SelfTestHost.CheckEqual(2.0, Round(x[0]), "lu: hand-solved 3x3 gives x = 2");
            SelfTestHost.CheckEqual(3.0, Round(x[1]), "lu: hand-solved 3x3 gives y = 3");
            SelfTestHost.CheckEqual(-1.0, Round(x[2]), "lu: hand-solved 3x3 gives z = -1");

            // A·x must reproduce b, which is a stronger statement than "the
            // numbers looked right": it is the definition of a solution.
            for (int r = 0; r < 3; r++)
            {
                double sum = 0;
                for (int c = 0; c < 3; c++) sum += a[r, c] * x[c];
                SelfTestHost.CheckEqual(Round(b[r]), Round(sum),
                    "lu: A·x reproduces b on row " + r);
            }

            // The residuals must be zero to double precision, not merely
            // close: this system is integral and the factors are exact in
            // binary, so anything above 1e-12 means an arithmetic defect.
            double residual = DenseLu.ResidualNorm(a, x, b);
            SelfTestHost.Check(residual < 1e-12,
                "lu: the residual on the hand-solved system is below 1e-12",
                "residual was " + residual.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// The first pivot of this matrix is ZERO:
        ///
        ///     0  2  1        5
        ///     1  1  1   ·x = 6
        ///     2  1  3       10
        ///
        /// A solver that reads A[0,0] and divides passes every well-ordered
        /// test and cannot solve this one. The exact solution is
        /// x = (10/3, 7/3, 1/3); verified in rationals: row0 gives
        /// 2·(7/3)+1/3 = 15/3 = 5. Pivoting must move row 2 into row 0.
        /// </summary>
        private static void AZeroPivotRequiresPivoting()
        {
            var a = new double[,] { { 0, 2, 1 }, { 1, 1, 1 }, { 2, 1, 3 } };
            double[] b = { 5, 6, 10 };

            var lu = new DenseLu(3);
            lu.SetMatrix(a);
            lu.Factor();
            double[] x = lu.Solve(b);

            const double third = 1.0 / 3.0;
            SelfTestHost.Check(Math.Abs(x[0] - 10.0 * third) < 1e-12,
                "lu: a zero leading pivot is handled by swapping, x0 = 10/3",
                "x0 = " + x[0].ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(x[1] - 7.0 * third) < 1e-12,
                "lu: y = 7/3 on the zero-pivot system",
                "y = " + x[1].ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(x[2] - third) < 1e-12,
                "lu: z = 1/3 on the zero-pivot system",
                "z = " + x[2].ToString("R", System.Globalization.CultureInfo.InvariantCulture));

            SelfTestHost.Check(lu.PivotCount() > 0,
                "lu: the zero-pivot system really did require a row exchange");
        }

        /// <summary>
        /// A singular matrix has no unique solution, and the laboratory must
        /// say so. Two dependent rows:
        ///
        ///     1  2        4
        ///     2  4   ·x = 8
        ///
        /// Any point on x + 2y = 4 solves it. The only honest outcomes are a
        /// named failure or a throw. Returning a finite x is the defect: the
        /// existing copies in this solution clamp the pivot to 1e-12 and do
        /// exactly that.
        /// </summary>
        private static void ASingularMatrixThrowsInsteadOfReturning()
        {
            var a = new double[,] { { 1, 2 }, { 2, 4 } };
            var lu = new DenseLu(2);
            lu.SetMatrix(a);

            bool threw = false;
            string message = "";
            try { lu.Factor(); }
            catch (SingularMatrixException ex) { threw = true; message = ex.Message; }

            SelfTestHost.Check(threw,
                "lu: a singular matrix throws rather than inventing an answer");
            SelfTestHost.Check(message.IndexOf("singular", StringComparison.OrdinalIgnoreCase) >= 0,
                "lu: the singular error says the matrix is singular",
                "message was: " + message);
            SelfTestHost.Check(message.IndexOf("floating node", StringComparison.OrdinalIgnoreCase) >= 0,
                "lu: the singular error names a physical cause to check",
                "message was: " + message);
            SelfTestHost.Check(!lu.IsFactored, "lu: a failed factorisation does not report success");

            // Calling Solve after a failed factorisation must not return the
            // stale previous answer either.
            bool solveThrew = false;
            try { lu.Solve(new double[] { 4, 8 }); }
            catch (InvalidOperationException) { solveThrew = true; }
            SelfTestHost.Check(solveThrew, "lu: Solve() after a failed Factor() throws");

            // An all-zero row is singular too, and deserves its own wording:
            // "a row of the matrix contains no equation".
            var zeros = new DenseLu(2);
            zeros.SetMatrix(new double[,] { { 0, 0 }, { 1, 1 } });
            bool zeroThrew = false;
            string zeroMsg = "";
            try { zeros.Factor(); }
            catch (SingularMatrixException ex) { zeroThrew = true; zeroMsg = ex.Message; }
            SelfTestHost.Check(zeroThrew && zeroMsg.Contains("no equation"),
                "lu: an all-zero row is reported as a row with no equation",
                "message was: " + zeroMsg);
        }

        /// <summary>
        /// The same physical system expressed in millivolts and milliamps
        /// multiplies A and b by 1000 and must leave x unchanged. This is not
        /// pedantry: a solver with an ABSOLUTE pivot threshold (|p| &lt; 1e-12)
        /// solves the volts version and refuses the volts/1e6 version, or vice
        /// versa, so the same circuit would be "singular" or not depending on
        /// a unit choice. The scaled threshold is what removes that.
        /// </summary>
        private static void TheSolutionDoesNotDependOnUnits()
        {
            var a = new double[,] { { 2, 1, -1 }, { -3, -1, 2 }, { -2, 1, 2 } };
            double[] b = { 8, -11, -3 };

            var plain = new DenseLu(3);
            plain.SetMatrix(a);
            plain.Factor();
            double[] xPlain = plain.Solve(b);

            // Two directions, to catch a threshold that only survives scaling
            // up: 1e+6 (a resistor divider seen in microvolts) and 1e-6.
            double[] factors = { 1e6, 1e-6 };
            for (int f = 0; f < factors.Length; f++)
            {
                double k = factors[f];
                var scaled = new double[3, 3];
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++) scaled[r, c] = a[r, c] * k;
                var bs = new double[3];
                for (int r = 0; r < 3; r++) bs[r] = b[r] * k;

                var lu = new DenseLu(3);
                lu.SetMatrix(scaled);
                lu.Factor();
                double[] xs = lu.Solve(bs);

                for (int i = 0; i < 3; i++)
                    SelfTestHost.Check(Math.Abs(xs[i] - xPlain[i]) < 1e-9,
                        "lu: scaling the system by " + k.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                        + " leaves x[" + i + "] unchanged");
            }
        }

        /// <summary>
        /// det([[1,2,3],[4,5,6],[7,8,10]]) = −3 by cofactor:
        /// 1·(5·10−6·8) − 2·(4·10−6·7) + 3·(4·8−5·7) = 2 − 2·(−2) + 3·(−3) = −3.
        /// Swapping two rows must negate it, which is the standard proof that
        /// the permutation sign was applied at all. The earlier draft of this
        /// code counted "entries out of place" instead of exchanges, which
        /// gives the wrong sign for any permutation with an even number of
        /// misplaced entries.
        /// </summary>
        private static void TheDeterminantAndItsSign()
        {
            var a = new double[,] { { 1, 2, 3 }, { 4, 5, 6 }, { 7, 8, 10 } };
            var lu = new DenseLu(3);
            lu.SetMatrix(a);
            lu.Factor();
            double det = lu.Determinant();
            SelfTestHost.Check(Math.Abs(det - (-3.0)) < 1e-12,
                "lu: determinant matches the cofactor expansion (-3)",
                "det = " + det.ToString("R", System.Globalization.CultureInfo.InvariantCulture));

            var swapped = new double[,] { { 4, 5, 6 }, { 1, 2, 3 }, { 7, 8, 10 } };
            var lu2 = new DenseLu(3);
            lu2.SetMatrix(swapped);
            lu2.Factor();
            double det2 = lu2.Determinant();
            SelfTestHost.Check(Math.Abs(det2 - 3.0) < 1e-12,
                "lu: one row exchange flips the determinant sign",
                "det = " + det2.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Refusals must name what is wrong. A solver that throws
        /// NullReferenceException on a wrong-sized vector is technically safe
        /// and practically useless.
        /// </summary>
        private static void BadInputIsRefusedByName()
        {
            bool orderRefused = false;
            try { new DenseLu(0); } catch (ArgumentOutOfRangeException) { orderRefused = true; }
            SelfTestHost.Check(orderRefused, "lu: a zero-order system is refused at construction");

            var lu = new DenseLu(2);
            bool shapeRefused = false;
            string shapeMsg = "";
            try { lu.SetMatrix(new double[,] { { 1, 2, 3 }, { 4, 5, 6 } }); }
            catch (ArgumentException ex) { shapeRefused = true; shapeMsg = ex.Message; }
            SelfTestHost.Check(shapeRefused && shapeMsg.Contains("2x2"),
                "lu: a matrix of the wrong shape is refused, naming the size it wanted",
                "message was: " + shapeMsg);

            lu.SetMatrix(new double[,] { { 2, 0 }, { 0, 4 } });
            lu.Factor();
            bool rhsRefused = false;
            try { lu.Solve(new double[] { 1, 2, 3 }); }
            catch (ArgumentException) { rhsRefused = true; }
            SelfTestHost.Check(rhsRefused, "lu: a right-hand side of the wrong length is refused");

            // NaN must be caught at assembly, not allowed to poison the factors
            // and produce a solution that is NaN in one component only.
            var nan = new DenseLu(2);
            bool nanRefused = false;
            try { nan.SetMatrix(new double[,] { { 1, double.NaN }, { 0, 1 } }); }
            catch (ArgumentException) { nanRefused = true; }
            SelfTestHost.Check(nanRefused, "lu: a NaN entry is refused when the matrix is set");

            // Solve before Factor is a programming error, and it must say so
            // rather than solve with garbage.
            var unfactored = new DenseLu(2);
            unfactored.SetMatrix(new double[,] { { 1, 0 }, { 0, 1 } });
            bool earlySolve = false;
            try { unfactored.Solve(new double[] { 1, 1 }); }
            catch (InvalidOperationException) { earlySolve = true; }
            SelfTestHost.Check(earlySolve, "lu: Solve() before Factor() is refused");
        }

        /// <summary>
        /// The residual must be computed from the ORIGINAL matrix. A solver
        /// that kept only L and U and reconstructed A would report a residual
        /// of zero for its own wrong answer, which is the worst possible
        /// failure for a convergence test. A deliberately perturbed x must
        /// therefore show a residual proportional to the perturbation.
        /// </summary>
        private static void TheResidualIsMeasuredFromTheOriginalMatrix()
        {
            var a = new double[,] { { 2, 1, -1 }, { -3, -1, 2 }, { -2, 1, 2 } };
            double[] b = { 8, -11, -3 };

            var lu = new DenseLu(3);
            lu.SetMatrix(a);
            lu.Factor();
            double[] exact = lu.Solve(b);

            double rExact = DenseLu.ResidualNorm(a, exact, b);
            double[] wrong = { exact[0] + 0.001, exact[1], exact[2] };
            double rWrong = DenseLu.ResidualNorm(a, wrong, b);

            // The exact solution of an integral system has residual EXACTLY
            // zero in binary, so "100x larger" is 0 > 0 and false. The honest
            // statement is: the perturbed residual is large while the exact
            // one is at the floor.
            SelfTestHost.Check(rExact < 1e-15 && rWrong > 1e-6,
                "lu: a perturbed answer has a visibly larger residual",
                "exact " + rExact.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + " vs perturbed " + rWrong.ToString("R", System.Globalization.CultureInfo.InvariantCulture));

            // A +1e-3 change in x moves row r by A[r,0]·1e-3. The largest
            // coefficient in column 0 is |−3| on row 1, so the worst row error
            // is 3e-3; the normaliser is max|b| = 11. Expected residual
            // 3e-3/11 = 2.7273e-4. Checking the VALUE, not just its size, is
            // what makes this a measurement rather than a smoke test — and it
            // is how the first draft was caught predicting row 0's 2e-3.
            double expected = 3e-3 / 11.0;
            SelfTestHost.Check(Math.Abs(rWrong - expected) < 1e-6,
                "lu: the residual equals the perturbation times the largest row coefficient, over max|b|",
                "expected " + expected.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + ", got " + rWrong.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }

        private static void RefactorResetsPriorPivotPermutation()
        {
            var lu = new DenseLu(2);
            lu.SetMatrix(new double[,] { { 0, 1 }, { 1, 0 } });
            lu.Factor();
            double[] first = lu.Solve(new[] { 5.0, 7.0 });
            SelfTestHost.CheckEqual(7.0, first[0], "lu: first factorisation applies its row pivot");
            SelfTestHost.CheckEqual(5.0, first[1], "lu: first factorisation applies its row pivot");

            lu.SetMatrix(new double[,] { { 1, 0 }, { 0, 1 } });
            lu.Factor();
            double[] second = lu.Solve(new[] { 2.0, 3.0 });
            SelfTestHost.CheckEqual(2.0, second[0],
                "lu: refactorisation resets an obsolete row permutation");
            SelfTestHost.CheckEqual(3.0, second[1],
                "lu: refactorisation preserves identity-system solution");
        }

        private static void SetEntryEditsTheOriginalMatrix()
        {
            var lu = new DenseLu(2);
            lu.SetMatrix(new double[,] { { 1, 0 }, { 0, 1 } });
            lu.Factor();
            lu.SetEntry(0, 0, 2.0);
            SelfTestHost.CheckEqual(2.0, lu.GetMatrix(0, 0),
                "lu: GetMatrix returns the edited original matrix entry");
            lu.Refactor();
            double[] x = lu.Solve(new[] { 4.0, 3.0 });
            SelfTestHost.CheckEqual(2.0, x[0],
                "lu: Refactor factors the edited original matrix, not packed LU data");
            SelfTestHost.CheckEqual(3.0, x[1],
                "lu: Refactor leaves unaffected rows unchanged");
        }

        /// <summary>Rounds to 12 decimals so an exact integral answer is
        /// compared as a number, not as a float representation.</summary>
        private static double Round(double v) => Math.Round(v, 12);
    }
}
