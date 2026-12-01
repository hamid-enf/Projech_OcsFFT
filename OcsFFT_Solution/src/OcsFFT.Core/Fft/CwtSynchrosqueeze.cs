// Refuse phase-dependent operations until complex coefficients are available.
using System;

namespace Enf.OcsFFT.Core.Fft
{
    public static class CwtSynchrosqueeze
    {
        // A magnitude-squared CwtResult has discarded complex phase. Neither
        // synchrosqueezing nor instantaneous frequency can be recovered from it.
        public static double[,] Squeeze(CwtResult r, double fs)
        {
            throw new NotSupportedException("Synchrosqueezing requires complex CWT coefficients and phase derivatives, which CwtResult does not retain.");
        }

        public static double[] InstantaneousFrequency(CwtResult r, int timeIndex)
        {
            throw new NotSupportedException("Instantaneous frequency requires CWT phase; use RidgeFrequencyHz for the magnitude-peak scale.");
        }
    }
}
