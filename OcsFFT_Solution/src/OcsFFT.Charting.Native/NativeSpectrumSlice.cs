// Read-only, bounded copy of supplied spectrum bins; not an FFT or acquisition.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeSpectrumSnapshot
    {
        internal NativeSpectrumSnapshot(NativeFilterResponse response, int first, int total)
        { Response = response; FirstBin = first; TotalBins = total; }
        public NativeFilterResponse Response { get; private set; }
        public NativeTrace Trace { get { return Response.Trace; } }
        public int FirstBin { get; private set; }
        public int TotalBins { get; private set; }
        public int Count { get { return Trace.Count; } }
    }

    public static class NativeSpectrumSlice
    {
        /// <summary>Copy all supplied bins whose original frequency lies in
        /// the requested inclusive interval. The caller must provide stable,
        /// strictly increasing source frequencies until the copy completes.
        /// Refuses 0/1 or more than 8192 visible bins: no silent crop,
        /// bin averaging, interpolation or new spectral calculation.</summary>
        public static NativeSpectrumSnapshot FromVisible(double[] frequencyHz, double[] levelsDb,
            double minHz, double maxHz)
        {
            if (frequencyHz == null || levelsDb == null || frequencyHz.Length != levelsDb.Length || frequencyHz.Length < 2)
                throw new ArgumentException("Frequency and level arrays must have the same length, at least two.");
            if (!NativeTrace.IsFinite(minHz) || !NativeTrace.IsFinite(maxHz) || maxHz <= minHz)
                throw new ArgumentException("The frequency interval must be finite and increasing.");
            // The analyzer owns a sorted frequency array. Compare its actual
            // stored coordinates, not rounded bin-width multiplication.
            int lo = 0, hi = frequencyHz.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (frequencyHz[mid] < minHz) lo = mid + 1; else hi = mid;
            }
            int first = lo; hi = frequencyHz.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (frequencyHz[mid] <= maxHz) lo = mid + 1; else hi = mid;
            }
            int count = lo - first;
            if (count < 2) throw new ArgumentException("Zoom to at least two visible original frequency bins.");
            if (count > NativeTrace.MaxSamples)
                throw new ArgumentException("Zoom to at most 8192 visible bins; no bins were cropped.");
            var hz = new double[count]; var db = new double[count];
            Array.Copy(frequencyHz, first, hz, 0, count);
            Array.Copy(levelsDb, first, db, 0, count);
            return new NativeSpectrumSnapshot(new NativeFilterResponse(hz, db), first, frequencyHz.Length);
        }
    }
}
