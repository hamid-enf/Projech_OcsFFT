// =====================================================================
// ENF OcsFFT — Core / Signals / PoleZeroSystem.cs
// ---------------------------------------------------------------------
// LX-05.3: Digital Z-plane Pole-Zero system representation, SOS pairing,
// analytical group delay, minimum-phase / stability checks, and impulse
// response synthesis.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Numerics;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class PoleZeroSystem
    {
        public List<Complex> Poles = new List<Complex>();
        public List<Complex> Zeros = new List<Complex>();
        public double Gain = 1.0;

        public SosFilter ToSos(double fsHz = 1.0)
        {
            return ClassicFilterDesign.ZpkToSos(Zeros, Poles, Gain, fsHz);
        }

        /// <summary>Analytical group delay in samples (or seconds if fsHz &gt; 0):
        /// tau(w) = Re[ sum p_k/(e^jw - p_k) - sum z_k/(e^jw - z_k) ] + 0.5*(M - N)
        /// equivalently computed from H(e^jw) phase derivative or closed pole/zero sum.</summary>
        public double[] GroupDelay(int nPts, double fsHz = 1.0)
        {
            if (nPts < 2) throw new ArgumentOutOfRangeException("nPts");
            if (!(fsHz > 0.0)) throw new ArgumentOutOfRangeException("fsHz");

            var gd = new double[nPts];
            for (int i = 0; i < nPts; i++)
            {
                double w = Math.PI * i / (nPts - 1);
                Complex ejw = new Complex(Math.Cos(w), Math.Sin(w));
                // d/dw [-arg(ejw - r)] = Re[ ejw / (ejw - r) ]
                double tauSamples = 0.0;
                for (int k = 0; k < Poles.Count; k++)
                {
                    Complex d = ejw - Poles[k];
                    if (d.Magnitude > 1e-12) tauSamples += (ejw / d).Real;
                }
                for (int k = 0; k < Zeros.Count; k++)
                {
                    Complex d = ejw - Zeros[k];
                    if (d.Magnitude > 1e-12) tauSamples -= (ejw / d).Real;
                }
                gd[i] = tauSamples / fsHz;
            }
            return gd;
        }

        public bool IsStable(double tol = 1e-9)
        {
            for (int i = 0; i < Poles.Count; i++)
            {
                if (Poles[i].Magnitude >= 1.0 - tol) return false;
            }
            return true;
        }

        public bool IsMinimumPhase(double tol = 1e-9)
        {
            if (!IsStable(tol)) return false;
            for (int i = 0; i < Zeros.Count; i++)
            {
                if (Zeros[i].Magnitude >= 1.0 + tol) return false;
            }
            return true;
        }

        public double[] ImpulseResponse(int nSamples, double fsHz = 1.0)
        {
            if (nSamples < 1) throw new ArgumentOutOfRangeException("nSamples");
            var imp = new double[nSamples];
            imp[0] = 1.0;
            SosFilter sos = ToSos(fsHz);
            return sos.Apply(imp);
        }
    }
}
