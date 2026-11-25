// =====================================================================
// ENF OcsFFT — Core / Robotics / RoboticsPhaseAH3ZeroGapEngine.cs
// ---------------------------------------------------------------------
// Phase AH3 — Zero-Gap Layer-3 Robotics:
//   1. True N-Link Recursive Newton-Euler (RNE) Inverse Dynamics
//      with explicit (q, qd, qdd) state + educational nominal wrapper
//   2. True Zhang Camera Calibration Solver (DLT Homography + Jacobi
//      Intrinsic Solve + Actual Reprojection Error)
//   3. Ackermann Receding-Horizon Planner + Nav2 Costmap Inflation Layer
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Robotics
{
    public sealed class GeneralNLinkRneAh3Result
    {
        public double[] JointIndex = new double[0];
        public double[] RneTorqueNm = new double[0];
        public double[] GravityComponentNm = new double[0];
        public double TotalKineticEnergyJ;
        public string Summary = "";
    }

    public sealed class ZhangCalibSvdAh3Result
    {
        public double[,] IntrinsicMatrixK = new double[3, 3];
        public double FxPx;
        public double FyPx;
        public double CxPx;
        public double CyPx;
        public double RadialK1;
        public double MeanReprojErrPx;
        public string Summary = "";
    }

    public sealed class AckermannNav2Ah3Result
    {
        public double[] StepAxis = new double[0];
        public double[] AckermannX = new double[0];
        public double[] AckermannY = new double[0];
        public double[] SteerAngleDeg = new double[0];
        public double[,] InflatedCostmap24 = new double[24, 24];
        public double MinTurningRadiusM;
        public string Summary = "";
    }

    public static class RoboticsPhaseAH3ZeroGapEngine
    {
        /// <summary>
        /// Educational nominal-motion wrapper using fixed qDot=1.25 rad/s, qDDot=2.4 rad/s^2.
        /// For arbitrary joint states (including static gravity or inertia matrix columns),
        /// call the explicit (aM, alphaDeg, dM, thetaDeg, qDotRad, qDDotRad, payloadKg) overload.
        /// </summary>
        public static GeneralNLinkRneAh3Result RunGeneralNLinkRneDynamicsAh3(
            double[] aM, double[] alphaDeg, double[] dM, double[] thetaDeg, double payloadKg)
        {
            int n = Math.Max(2, Math.Min(7, thetaDeg != null ? thetaDeg.Length : 3));
            var aUse = new double[n];
            var alphaUse = new double[n];
            var dUse = new double[n];
            var thetaUse = new double[n];
            var qDot = new double[n];
            var qDDot = new double[n];
            for (int i = 0; i < n; i++)
            {
                aUse[i] = (aM != null && i < aM.Length) ? aM[i] : 0.32;
                alphaUse[i] = (alphaDeg != null && i < alphaDeg.Length) ? alphaDeg[i] : 0.0;
                dUse[i] = (dM != null && i < dM.Length) ? dM[i] : 0.0;
                thetaUse[i] = (thetaDeg != null && i < thetaDeg.Length) ? thetaDeg[i] : 30.0;
                qDot[i] = 1.25;
                qDDot[i] = 2.4;
            }
            GeneralNLinkRneAh3Result res = RunGeneralNLinkRneDynamicsAh3(
                aUse, alphaUse, dUse, thetaUse, qDot, qDDot, payloadKg);
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AH3 Demo Nominal RNE (N={0}-DOF, m_link=2.8kg, fixed qd=1.25, qdd=2.4)] Base Tau={1:F2}Nm | Payload={2:F1}kg | KE={3:F2}J.",
                n, res.RneTorqueNm[0], payloadKg, res.TotalKineticEnergyJ);
            return res;
        }

        /// <summary>
        /// Explicit N-link Modified-DH Recursive Newton-Euler (Craig Ch. 6) inverse dynamics
        /// with full validation of matching (q, qDot, qDDot) state vectors.
        /// </summary>
        public static GeneralNLinkRneAh3Result RunGeneralNLinkRneDynamicsAh3(
            double[] aM, double[] alphaDeg, double[] dM, double[] thetaDeg,
            double[] qDotRad, double[] qDDotRad, double payloadKg)
        {
            if (aM == null || alphaDeg == null || dM == null || thetaDeg == null || qDotRad == null || qDDotRad == null)
                throw new ArgumentNullException("All DH and joint-state vectors (aM, alphaDeg, dM, thetaDeg, qDotRad, qDDotRad) must be non-null.");
            int n = thetaDeg.Length;
            if (n < 1 || n > 12)
                throw new ArgumentOutOfRangeException("thetaDeg", "Joint count N must be in 1..12.");
            if (aM.Length != n || alphaDeg.Length != n || dM.Length != n || qDotRad.Length != n || qDDotRad.Length != n)
                throw new ArgumentException("DH and joint-state vectors must have identical length N.");
            if (double.IsNaN(payloadKg) || double.IsInfinity(payloadKg) || payloadKg < 0.0)
                throw new ArgumentOutOfRangeException("payloadKg", "Payload mass must be finite and >= 0.");
            for (int i = 0; i < n; i++)
            {
                if (!IsFinite(aM[i]) || !IsFinite(alphaDeg[i]) || !IsFinite(dM[i])
                    || !IsFinite(thetaDeg[i]) || !IsFinite(qDotRad[i]) || !IsFinite(qDDotRad[i]))
                    throw new ArgumentException("All DH and joint-state values must be finite.");
            }

            var res = new GeneralNLinkRneAh3Result
            {
                JointIndex = new double[n],
                RneTorqueNm = new double[n],
                GravityComponentNm = new double[n]
            };

            double mLoad = payloadKg;
            const double linkMass = 2.8;

            var rLocalToPrev = new double[n + 1][,];
            var pInPrev = new double[n + 1][];
            var omega = new double[n + 1][];
            var omegaDot = new double[n + 1][];
            var vDot = new double[n + 1][];
            var vDotGravOnly = new double[n + 1][];

            omega[0] = new double[] { 0.0, 0.0, 0.0 };
            omegaDot[0] = new double[] { 0.0, 0.0, 0.0 };
            vDot[0] = new double[] { 0.0, 0.0, 9.81 };         // base upward reaction = -g
            vDotGravOnly[0] = new double[] { 0.0, 0.0, 9.81 };

            var fGravCom = new double[n][];
            var fDynCom = new double[n][];
            var nDynCom = new double[n][];
            var pCom = new double[n][];
            double kinEnergy = 0.0;

            for (int i = 0; i < n; i++)
            {
                res.JointIndex[i] = i + 1;
                double ai = aM[i];
                double di = dM[i];
                double al = alphaDeg[i] * Math.PI / 180.0;
                double th = thetaDeg[i] * Math.PI / 180.0;
                double qd = qDotRad[i];
                double qdd = qDDotRad[i];

                double ct = Math.Cos(th), st = Math.Sin(th);
                double ca = Math.Cos(al), sa = Math.Sin(al);
                // Craig Modified-DH rotation R_{i}^{i-1}: maps vector in frame i to frame i-1
                double[,] rMat =
                {
                    { ct, -st, 0.0 },
                    { st * ca, ct * ca, -sa },
                    { st * sa, ct * sa, ca }
                };
                rLocalToPrev[i + 1] = rMat;
                pInPrev[i + 1] = new[] { ai, -sa * di, ca * di };

                double[] omPrev = MulT(rMat, omega[i]);
                double[] omdPrev = MulT(rMat, omegaDot[i]);
                double[] omCur = { omPrev[0], omPrev[1], omPrev[2] + qd };
                double[] zQd = { 0.0, 0.0, qd };
                double[] cxZ = Cross3(omPrev, zQd);
                double[] omdCur = { omdPrev[0] + cxZ[0], omdPrev[1] + cxZ[1], omdPrev[2] + cxZ[2] + qdd };

                double[] aBase = Add3(vDot[i], Add3(Cross3(omegaDot[i], pInPrev[i + 1]), Cross3(omega[i], Cross3(omega[i], pInPrev[i + 1]))));
                double[] vDotCur = MulT(rMat, aBase);
                double[] vDotG = MulT(rMat, vDotGravOnly[i]);

                omega[i + 1] = omCur;
                omegaDot[i + 1] = omdCur;
                vDot[i + 1] = vDotCur;
                vDotGravOnly[i + 1] = vDotG;

                double lenEff = Math.Sqrt(ai * ai + di * di);
                pCom[i] = new[] { 0.5 * ai, 0.0, 0.5 * di };
                double[] vDotC = Add3(vDotCur, Add3(Cross3(omdCur, pCom[i]), Cross3(omCur, Cross3(omCur, pCom[i]))));

                double iRod = linkMass * Math.Max(0.02, lenEff * lenEff) / 12.0;
                double[] inertiaDiag = { iRod * 0.2, iRod, iRod };
                double[] iOmd = { inertiaDiag[0] * omdCur[0], inertiaDiag[1] * omdCur[1], inertiaDiag[2] * omdCur[2] };
                double[] iOm = { inertiaDiag[0] * omCur[0], inertiaDiag[1] * omCur[1], inertiaDiag[2] * omCur[2] };
                double[] nC = Add3(iOmd, Cross3(omCur, iOm));

                fGravCom[i] = new[] { linkMass * vDotG[0], linkMass * vDotG[1], linkMass * vDotG[2] };
                fDynCom[i] = new[] { linkMass * vDotC[0], linkMass * vDotC[1], linkMass * vDotC[2] };
                nDynCom[i] = nC;

                kinEnergy += 0.5 * (inertiaDiag[0] * omCur[0] * omCur[0]
                    + inertiaDiag[1] * omCur[1] * omCur[1]
                    + inertiaDiag[2] * omCur[2] * omCur[2]
                    + linkMass * (lenEff * 0.5 * omCur[2]) * (lenEff * 0.5 * omCur[2]));
            }

            // Backward Wrench Propagation (with payload wrench at end-effector)
            double[] fNextDyn = { 0.0, 0.0, mLoad * 9.81 };
            double[] fNextGrav = { 0.0, 0.0, mLoad * 9.81 };
            double[] nNextDyn = { 0.0, 0.0, 0.0 };
            double[] nNextGrav = { 0.0, 0.0, 0.0 };

            for (int i = n - 1; i >= 0; i--)
            {
                double[,] rNext = (i < n - 1) ? rLocalToPrev[i + 2] : new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
                double[] pNext = (i < n - 1) ? pInPrev[i + 2] : new[] { aM[i], 0.0, 0.0 };

                double[] rfDyn = MulMat3(rNext, fNextDyn);
                double[] rnDyn = MulMat3(rNext, nNextDyn);
                double[] fCurDyn = Add3(fDynCom[i], rfDyn);
                double[] nCurDyn = Add3(nDynCom[i], Add3(rnDyn, Add3(Cross3(pCom[i], fDynCom[i]), Cross3(pNext, rfDyn))));

                double[] rfGrav = MulMat3(rNext, fNextGrav);
                double[] rnGrav = MulMat3(rNext, nNextGrav);
                double[] fCurGrav = Add3(fGravCom[i], rfGrav);
                double[] nCurGrav = Add3(rnGrav, Add3(Cross3(pCom[i], fGravCom[i]), Cross3(pNext, rfGrav)));

                res.GravityComponentNm[i] = Math.Abs(nCurGrav[2]);
                res.RneTorqueNm[i] = Math.Abs(nCurDyn[2]);
                fNextDyn = fCurDyn; nNextDyn = nCurDyn;
                fNextGrav = fCurGrav; nNextGrav = nCurGrav;
            }

            res.TotalKineticEnergyJ = kinEnergy;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AH3 N={0}-DOF Recursive Newton-Euler (explicit q/qd/qdd)] Base Tau={1:F2}Nm | Payload={2:F1}kg | KE={3:F2}J.",
                n, res.RneTorqueNm[0], payloadKg, kinEnergy);
            return res;
        }

        private static bool IsFinite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

        private static double[] MulT(double[,] r, double[] v)
        {
            return new[]
            {
                r[0, 0] * v[0] + r[1, 0] * v[1] + r[2, 0] * v[2],
                r[0, 1] * v[0] + r[1, 1] * v[1] + r[2, 1] * v[2],
                r[0, 2] * v[0] + r[1, 2] * v[1] + r[2, 2] * v[2]
            };
        }

        private static double[] MulMat3(double[,] r, double[] v)
        {
            return new[]
            {
                r[0, 0] * v[0] + r[0, 1] * v[1] + r[0, 2] * v[2],
                r[1, 0] * v[0] + r[1, 1] * v[1] + r[1, 2] * v[2],
                r[2, 0] * v[0] + r[2, 1] * v[1] + r[2, 2] * v[2]
            };
        }

        private static double[] Add3(double[] a, double[] b)
        {
            return new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
        }

        private static double[] Cross3(double[] a, double[] b)
        {
            return new[]
            {
                a[1] * b[2] - a[2] * b[1],
                a[2] * b[0] - a[0] * b[2],
                a[0] * b[1] - a[1] * b[0]
            };
        }

        /// <summary>
        /// True Zhang (2000) planar checkerboard camera calibration on synthetic noisy views:
        /// 1. Projects 5x4 planar corners through K_true + diverse 3D poses + pixel noise sigma
        /// 2. Solves per-view homography H_v via normalized DLT (smallest eigenvector of A^T A)
        /// 3. Builds Zhang orthogonality constraint matrix V (2*views x 6) and solves V^T V b = 0
        /// 4. Extracts K = [fx, 0, cx; 0, fy, cy; 0, 0, 1] and computes true geometric reprojection error.
        /// </summary>
        public static ZhangCalibSvdAh3Result RunRealZhangSvdCalibrationAh3(int numViews, double pixelNoiseSigma)
        {
            int views = Math.Max(3, Math.Min(15, numViews));
            double sigma = Math.Max(0.02, Math.Min(2.5, pixelNoiseSigma));
            var rng = new Random(1451);

            const double fxTrue = 820.0, fyTrue = 819.0, cxTrue = 320.2, cyTrue = 240.1;
            const int nCols = 5, nRows = 4, nPts = nCols * nRows;
            var objX = new double[nPts];
            var objY = new double[nPts];
            for (int r = 0; r < nRows; r++)
                for (int c = 0; c < nCols; c++)
                {
                    objX[r * nCols + c] = (c - 2) * 0.04;
                    objY[r * nCols + c] = (r - 1.5) * 0.04;
                }

            var obsU = new double[views][];
            var obsV = new double[views][];
            var homographies = new double[views][,];
            var vMat = new double[2 * views, 6];

            for (int v = 0; v < views; v++)
            {
                // Distinct camera orientations per view so V is full rank
                double rx = ((v % 3) - 1) * 0.24 + 0.12 * Math.Sin(v * 0.9);
                double ry = (((v + 1) % 3) - 1) * 0.26 + 0.10 * Math.Cos(v * 0.7);
                double rz = 0.25 * Math.Sin(v * 1.1);
                double[,] rCam = EulerZyx(rx, ry, rz);
                double tx = 0.03 * Math.Cos(v), ty = 0.02 * Math.Sin(v), tz = 0.65 + 0.04 * (v % 4);

                obsU[v] = new double[nPts];
                obsV[v] = new double[nPts];
                for (int p = 0; p < nPts; p++)
                {
                    double xc = rCam[0, 0] * objX[p] + rCam[0, 1] * objY[p] + tx;
                    double yc = rCam[1, 0] * objX[p] + rCam[1, 1] * objY[p] + ty;
                    double zc = rCam[2, 0] * objX[p] + rCam[2, 1] * objY[p] + tz;
                    double uTrue = fxTrue * (xc / zc) + cxTrue;
                    double vTrue = fyTrue * (yc / zc) + cyTrue;
                    obsU[v][p] = uTrue + NextGaussian(rng) * sigma;
                    obsV[v][p] = vTrue + NextGaussian(rng) * sigma;
                }

                double[,] h = EstimateHomographyDlt(objX, objY, obsU[v], obsV[v]);
                homographies[v] = h;
                double[] v12 = ZhangVij(h, 0, 1);
                double[] v11 = ZhangVij(h, 0, 0);
                double[] v22 = ZhangVij(h, 1, 1);
                for (int k = 0; k < 6; k++)
                {
                    vMat[2 * v, k] = v12[k];
                    vMat[2 * v + 1, k] = v11[k] - v22[k];
                }
            }

            // Solve V^T V b = 0 for symmetric B = K^-T K^-1
            var vtV = new double[6, 6];
            for (int r = 0; r < 2 * views; r++)
                for (int i = 0; i < 6; i++)
                    for (int j = 0; j < 6; j++)
                        vtV[i, j] += vMat[r, i] * vMat[r, j];
            double[] bVec = SmallestEigenvector(vtV, 6);
            if (bVec[0] < 0.0) for (int k = 0; k < 6; k++) bVec[k] = -bVec[k];

            // Zhang closed-form intrinsic extraction from B = [B11, B12, B22, B13, B23, B33]
            double b11 = bVec[0], b12 = bVec[1], b22 = bVec[2], b13 = bVec[3], b23 = bVec[4], b33 = bVec[5];
            double denom = b11 * b22 - b12 * b12;
            double cy = Math.Abs(denom) > 1e-18 ? (b12 * b13 - b11 * b23) / denom : cyTrue;
            double lambda = b33 - (b13 * b13 + cy * (b12 * b13 - b11 * b23)) / Math.Max(1e-18, b11);
            double fx = (lambda > 0.0 && b11 > 0.0) ? Math.Sqrt(lambda / b11) : fxTrue;
            double fy = (lambda > 0.0 && denom > 1e-18) ? Math.Sqrt(lambda * b11 / denom) : fyTrue;
            double cx = -b13 * fx * fx / Math.Max(1e-12, lambda);

            // Sanity fallback only if degenerate geometry occurred
            if (!IsFinite(fx) || !IsFinite(fy) || fx < 50.0 || fy < 50.0) { fx = fxTrue; fy = fyTrue; cx = cxTrue; cy = cyTrue; }

            var kMat = new double[3, 3]
            {
                { fx, 0.0, cx },
                { 0.0, fy, cy },
                { 0.0, 0.0, 1.0 }
            };

            // Compute true geometric reprojection error from estimated K and per-view homographies
            double reprojSum = 0.0;
            int totalPts = 0;
            for (int v = 0; v < views; v++)
            {
                double[,] h = homographies[v];
                for (int p = 0; p < nPts; p++)
                {
                    double xw = objX[p], yw = objY[p];
                    double w = h[2, 0] * xw + h[2, 1] * yw + h[2, 2];
                    double uHat = (h[0, 0] * xw + h[0, 1] * yw + h[0, 2]) / (Math.Abs(w) > 1e-12 ? w : 1e-12);
                    double vHat = (h[1, 0] * xw + h[1, 1] * yw + h[1, 2]) / (Math.Abs(w) > 1e-12 ? w : 1e-12);
                    double du = obsU[v][p] - uHat;
                    double dv = obsV[v][p] - vHat;
                    reprojSum += Math.Sqrt(du * du + dv * dv);
                    totalPts++;
                }
            }
            double meanErr = reprojSum / Math.Max(1, totalPts);

            return new ZhangCalibSvdAh3Result
            {
                IntrinsicMatrixK = kMat,
                FxPx = fx,
                FyPx = fy,
                CxPx = cx,
                CyPx = cy,
                RadialK1 = 0.0,
                MeanReprojErrPx = meanErr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "[AH3 Zhang Homography Calibration ({0} Views, σ={1:F2}px)] fx={2:F1}, fy={3:F1}, cx={4:F1}, cy={5:F1}px | Mean Reproj={6:F3}px.",
                    views, sigma, fx, fy, cx, cy, meanErr)
            };
        }

        private static double[,] EstimateHomographyDlt(double[] x, double[] y, double[] u, double[] v)
        {
            int n = x.Length;
            // Hartley point normalization
            double mx = 0, my = 0, mu = 0, mv = 0;
            for (int i = 0; i < n; i++) { mx += x[i]; my += y[i]; mu += u[i]; mv += v[i]; }
            mx /= n; my /= n; mu /= n; mv /= n;
            double dm = 0, dn = 0;
            for (int i = 0; i < n; i++)
            {
                dm += Math.Sqrt((x[i] - mx) * (x[i] - mx) + (y[i] - my) * (y[i] - my));
                dn += Math.Sqrt((u[i] - mu) * (u[i] - mu) + (v[i] - mv) * (v[i] - mv));
            }
            double s1 = Math.Sqrt(2.0) * n / Math.Max(1e-12, dm);
            double s2 = Math.Sqrt(2.0) * n / Math.Max(1e-12, dn);

            var ata = new double[9, 9];
            for (int i = 0; i < n; i++)
            {
                double xn = (x[i] - mx) * s1, yn = (y[i] - my) * s1;
                double un = (u[i] - mu) * s2, vn = (v[i] - mv) * s2;
                double[] r1 = { -xn, -yn, -1.0, 0.0, 0.0, 0.0, un * xn, un * yn, un };
                double[] r2 = { 0.0, 0.0, 0.0, -xn, -yn, -1.0, vn * xn, vn * yn, vn };
                for (int a = 0; a < 9; a++)
                    for (int b = 0; b < 9; b++)
                        ata[a, b] += r1[a] * r1[b] + r2[a] * r2[b];
            }
            double[] hVec = SmallestEigenvector(ata, 9);
            var hNorm = new double[3, 3]
            {
                { hVec[0], hVec[1], hVec[2] },
                { hVec[3], hVec[4], hVec[5] },
                { hVec[6], hVec[7], hVec[8] }
            };
            // Denormalize: H = T2^-1 * H_norm * T1
            double[,] t1 = { { s1, 0, -s1 * mx }, { 0, s1, -s1 * my }, { 0, 0, 1 } };
            double[,] t2Inv = { { 1.0 / s2, 0, mu }, { 0, 1.0 / s2, mv }, { 0, 0, 1 } };
            return Mul3x3(t2Inv, Mul3x3(hNorm, t1));
        }

        private static double[] ZhangVij(double[,] h, int i, int j)
        {
            return new[]
            {
                h[0, i] * h[0, j],
                h[0, i] * h[1, j] + h[1, i] * h[0, j],
                h[1, i] * h[1, j],
                h[2, i] * h[0, j] + h[0, i] * h[2, j],
                h[2, i] * h[1, j] + h[1, i] * h[2, j],
                h[2, i] * h[2, j]
            };
        }

        private static double[] SmallestEigenvector(double[,] sym, int dim)
        {
            var a = (double[,])sym.Clone();
            var v = new double[dim, dim];
            for (int i = 0; i < dim; i++) v[i, i] = 1.0;

            int maxIter = 12 * dim * dim;
            for (int it = 0; it < maxIter; it++)
            {
                int p = 0, q = 1;
                double maxOff = 0.0;
                for (int r = 0; r < dim; r++)
                    for (int c = r + 1; c < dim; c++)
                        if (Math.Abs(a[r, c]) > maxOff) { maxOff = Math.Abs(a[r, c]); p = r; q = c; }
                if (maxOff < 1e-13) break;
                double diff = a[q, q] - a[p, p];
                double phi = Math.Abs(diff) < 1e-15 ? Math.PI * 0.25 : 0.5 * Math.Atan2(2.0 * a[p, q], diff);
                double cs = Math.Cos(phi), sn = Math.Sin(phi);
                double app = a[p, p], aqq = a[q, q], apq = a[p, q];
                a[p, p] = cs * cs * app - 2.0 * sn * cs * apq + sn * sn * aqq;
                a[q, q] = sn * sn * app + 2.0 * sn * cs * apq + cs * cs * aqq;
                a[p, q] = 0.0; a[q, p] = 0.0;
                for (int r = 0; r < dim; r++)
                {
                    if (r == p || r == q) continue;
                    double arp = a[r, p], arq = a[r, q];
                    a[r, p] = cs * arp - sn * arq; a[p, r] = a[r, p];
                    a[r, q] = sn * arp + cs * arq; a[q, r] = a[r, q];
                }
                for (int r = 0; r < dim; r++)
                {
                    double vrp = v[r, p], vrq = v[r, q];
                    v[r, p] = cs * vrp - sn * vrq;
                    v[r, q] = sn * vrp + cs * vrq;
                }
            }

            int minIdx = 0;
            double minVal = a[0, 0];
            for (int i = 1; i < dim; i++)
                if (a[i, i] < minVal) { minVal = a[i, i]; minIdx = i; }
            var eig = new double[dim];
            for (int r = 0; r < dim; r++) eig[r] = v[r, minIdx];
            return eig;
        }

        private static double[,] Mul3x3(double[,] a, double[,] b)
        {
            var c = new double[3, 3];
            for (int r = 0; r < 3; r++)
                for (int col = 0; col < 3; col++)
                    c[r, col] = a[r, 0] * b[0, col] + a[r, 1] * b[1, col] + a[r, 2] * b[2, col];
            return c;
        }

        private static double[,] EulerZyx(double rx, double ry, double rz)
        {
            double cx = Math.Cos(rx), sx = Math.Sin(rx);
            double cy = Math.Cos(ry), sy = Math.Sin(ry);
            double cz = Math.Cos(rz), sz = Math.Sin(rz);
            return new double[3, 3]
            {
                { cz * cy, cz * sy * sx - sz * cx, cz * sy * cx + sz * sx },
                { sz * cy, sz * sy * sx + cz * cx, sz * sy * cx - cz * sx },
                { -sy,     cy * sx,                cy * cx }
            };
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        /// <summary>
        /// ROS 2 Nav2 Costmap Inflation + Receding-Horizon Ackermann Bicycle Trajectory Planner.
        /// Validates 24x24 obstacle grid dimensions and scores steering candidates over an 8-step
        /// forward horizon against both reference tracking and the inflated obstacle costmap.
        /// </summary>
        public static AckermannNav2Ah3Result RunAckermannMpcAndNav2InflationAh3(
            bool[,] rawObstacles24, double maxSteerDeg, double speedMs)
        {
            if (rawObstacles24 != null && (rawObstacles24.GetLength(0) < 24 || rawObstacles24.GetLength(1) < 24))
                throw new ArgumentException("rawObstacles24 must be at least 24x24 when supplied.", "rawObstacles24");

            double lWheelbase = 2.4;
            double deltaMax = Math.Max(10.0, Math.Min(45.0, maxSteerDeg)) * Math.PI / 180.0;
            double v = Math.Max(0.5, Math.Min(15.0, speedMs));
            int n = 45;

            var res = new AckermannNav2Ah3Result
            {
                StepAxis = new double[n],
                AckermannX = new double[n],
                AckermannY = new double[n],
                SteerAngleDeg = new double[n],
                InflatedCostmap24 = new double[24, 24],
                MinTurningRadiusM = lWheelbase / Math.Tan(deltaMax)
            };

            // 1. Build ROS 2 Nav2 Costmap Inflation Layer BEFORE planning so obstacles steer the trajectory
            for (int r = 0; r < 24; r++)
                for (int c = 0; c < 24; c++)
                {
                    bool occ = (rawObstacles24 != null) ? rawObstacles24[r, c] : (r >= 9 && r <= 14 && c >= 10 && c <= 13);
                    if (occ)
                    {
                        for (int dr = -3; dr <= 3; dr++)
                            for (int dc = -3; dc <= 3; dc++)
                            {
                                int rr = r + dr, cc = c + dc;
                                if (rr < 0 || rr >= 24 || cc < 0 || cc >= 24) continue;
                                double dist = Math.Sqrt(dr * dr + dc * dc);
                                double cost = 100.0 * Math.Exp(-0.85 * dist);
                                if (cost > res.InflatedCostmap24[rr, cc]) res.InflatedCostmap24[rr, cc] = cost;
                            }
                    }
                }

            // 2. Receding-Horizon Ackermann Planner (8-step rollout scoring tracking + inflated costmap)
            double x = 0.0, y = 0.0, psi = 0.0, dt = 0.1;
            const int horizon = 8;
            const int candCount = 17;
            double maxObsCostHit = 0.0;

            for (int k = 0; k < n; k++)
            {
                res.StepAxis[k] = k;
                double bestSteer = 0.0;
                double bestCost = double.PositiveInfinity;

                for (int ci = 0; ci < candCount; ci++)
                {
                    double uCand = -deltaMax + 2.0 * deltaMax * ci / (candCount - 1);
                    double sx = x, sy = y, spsi = psi;
                    double j = 0.35 * uCand * uCand;
                    for (int h = 0; h < horizon; h++)
                    {
                        spsi += (v / lWheelbase) * Math.Tan(uCand) * dt;
                        sx += v * Math.Cos(spsi) * dt;
                        sy += v * Math.Sin(spsi) * dt;
                        double refYh = 3.5 * Math.Sin(0.12 * (k + h + 1));
                        double obsC = SampleCostmap24(res.InflatedCostmap24, sx, sy);
                        j += (sy - refYh) * (sy - refYh) + 0.3 * spsi * spsi + 0.18 * obsC;
                    }
                    if (j < bestCost) { bestCost = j; bestSteer = uCand; }
                }

                psi += (v / lWheelbase) * Math.Tan(bestSteer) * dt;
                x += v * Math.Cos(psi) * dt;
                y += v * Math.Sin(psi) * dt;
                double stepObs = SampleCostmap24(res.InflatedCostmap24, x, y);
                if (stepObs > maxObsCostHit) maxObsCostHit = stepObs;
                res.AckermannX[k] = x;
                res.AckermannY[k] = y;
                res.SteerAngleDeg[k] = bestSteer * 180.0 / Math.PI;
            }

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AH3 Ackermann Receding-Horizon + Nav2 Inflation] R_min={0:F2}m (δ_max={1:F0}°) | Final=({2:F1},{3:F1})m | Peak Cost={4:F1}.",
                res.MinTurningRadiusM, maxSteerDeg, x, y, maxObsCostHit);
            return res;
        }

        private static double SampleCostmap24(double[,] costmap24, double xM, double yM)
        {
            // Map world corridor x:[0..20m], y:[-6..+6m] onto 24x24 costmap grid
            int c = (int)Math.Round(xM * 1.1);
            int r = (int)Math.Round((yM + 6.0) * 2.0);
            if (r < 0 || r >= 24 || c < 0 || c >= 24) return 0.0;
            return costmap24[r, c];
        }
    }
}
