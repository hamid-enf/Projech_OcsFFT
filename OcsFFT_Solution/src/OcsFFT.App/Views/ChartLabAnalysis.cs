// Chart Lab adapters: product calculations on bounded synthetic fixtures only.
// The independent renderer has no Core or SciChart dependency.
using System;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Physical domains and quality counts for a normalized display
    /// mesh. Heights are clipped for display, not measurement values.</summary>
    public sealed class LabStftMesh
    {
        public NativeHeightMesh Mesh { get; private set; }
        public double TimeFirst { get; private set; }
        public double TimeLast { get; private set; }
        public double FrequencyFirst { get; private set; }
        public double FrequencyLast { get; private set; }
        public double FloorDb { get; private set; }
        public double CeilingDb { get; private set; }
        public int Unknown { get; private set; }
        public int ClippedBelow { get; private set; }
        public int ClippedAbove { get; private set; }
        internal LabStftMesh(NativeHeightMesh mesh, double first, double last, double nyquist,
            double floor, double ceiling, int unknown, int below, int above)
        {
            Mesh = mesh; TimeFirst = first; TimeLast = last; FrequencyFirst = 0; FrequencyLast = nyquist;
            FloorDb = floor; CeilingDb = ceiling; Unknown = unknown; ClippedBelow = below; ClippedAbove = above;
        }
    }

    /// <summary>An immutable, display-only copy of ALL original analyzer bins.
    /// Pages are disjoint, balanced and never interpolate across their seam.
    /// Source arrays must not be mutated concurrently with construction.</summary>
    public sealed class LabSpectrumPages
    {
        public const int MaximumBlockSize = 262144;
        private readonly double[] _hz, _db;
        public int BlockSize { get; private set; }
        public int NonFiniteInputSamples { get; private set; }
        public int BinCount { get { return _hz.Length; } }
        public int PageCount { get { return (BinCount + NativeTrace.MaxSamples - 1) / NativeTrace.MaxSamples; } }

        public LabSpectrumPages(SpectrumResult result)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (result.Length < 2 || result.Length > MaximumBlockSize || !FftEngine.IsPowerOfTwo(result.Length)
                || result.NonFiniteSamples < 0 || result.NonFiniteSamples > result.Length
                || !NativeTrace.IsFinite(result.SampleRateHz) || result.SampleRateHz <= 0
                || result.BinWidthHz != result.SampleRateHz / result.Length
                || !NativeTrace.IsFinite(result.BinWidthHz) || result.BinWidthHz < NativeTrace.MinimumSpan
                || result.Frequencies == null || result.Db == null
                || result.Frequencies.Length != result.Length / 2 + 1
                || result.Db.Length != result.Frequencies.Length)
                throw new ArgumentException("Invalid or unsupported spectrum result.", "result");
            // Clone before checking the array content, then retain the exact
            // analyzer dB, even when input quality requires display masking.
            _hz = (double[])result.Frequencies.Clone(); _db = (double[])result.Db.Clone();
            BlockSize = result.Length; NonFiniteInputSamples = result.NonFiniteSamples;
            for (int i = 0; i < _hz.Length; i++)
            {
                if (!NativeTrace.IsFinite(_hz[i]) || _hz[i] != i * result.BinWidthHz
                    || _hz[i] < 0 || _hz[i] > NativeTrace.CoordinateLimit || (i > 0 && _hz[i] <= _hz[i - 1])
                    || (NativeTrace.IsFinite(_db[i]) && Math.Abs(_db[i]) > NativeTrace.CoordinateLimit))
                    throw new ArgumentException("Unsafe or inconsistent source bin.", "result");
            }
        }

        public double OriginalFrequencyAt(int index) { return _hz[index]; }
        public double OriginalDbAt(int index) { return _db[index]; }
        public int StartOf(int page)
        {
            if (page < 0 || page >= PageCount) throw new ArgumentOutOfRangeException("page");
            int perPage = BinCount / PageCount, larger = BinCount % PageCount;
            return page * perPage + Math.Min(page, larger);
        }
        public int CountOf(int page)
        {
            StartOf(page); // validates page even for a one-page result
            return BinCount / PageCount + (page < BinCount % PageCount ? 1 : 0);
        }
        public NativeTrace Page(int page)
        {
            int start = StartOf(page), count = CountOf(page);
            var hz = new double[count]; var db = new double[count];
            for (int i = 0; i < count; i++)
            {
                hz[i] = OriginalFrequencyAt(start + i); double value = OriginalDbAt(start + i);
                db[i] = NonFiniteInputSamples != 0 || !NativeTrace.IsFinite(value) ? double.NaN : value;
            }
            return new NativeTrace(hz, db, null, NativeTraceMode.Analog);
        }
    }

    /// <summary>A single explicitly chosen comparison point inside a Lab
    /// page cell. The product and Lab can legitimately name different bins.</summary>
    public sealed class LabStftOwnershipComparison
    {
        public int LabFrame { get; internal set; }
        public int LabBin { get; internal set; }
        public int ProductFrame { get; internal set; }
        public int ProductBin { get; internal set; }
        public double Time { get; internal set; }
        public double Frequency { get; internal set; }
        public double LabDb { get; internal set; }
        public double ProductDb { get; internal set; }
    }

    public static class ChartLabAnalysis
    {
        public const int SpectrumSize = 1024;
        public const double SpectrumSampleRate = 48000.0;

        /// <summary>Synthetic two-tap FIR [1, -1], evaluated by the same
        /// product Core evaluator at the Filter Designer's 257 frequencies.
        /// This is not a live Designer response or acquired data.</summary>
        public static NativeFilterResponse FilterResponseFixture()
        {
            return FilterResponseFixtureCore(new[] { 1.0, -1.0 });
        }

        /// <summary>Second artificial FIR on the identical frequency grid,
        /// for testing response replacement without board or Designer input.</summary>
        public static NativeFilterResponse FilterResponseUpdateFixture()
        {
            return FilterResponseFixtureCore(new[] { 0.5, 0.5 });
        }

        private static NativeFilterResponse FilterResponseFixtureCore(double[] taps)
        {
            const int points = 257;
            const double sampleRate = 48000.0;
            var frequencies = new double[points]; var db = new double[points];
            for (int i = 0; i < points; i++)
            {
                frequencies[i] = sampleRate / 2.0 * i / (points - 1);
                db[i] = FirDesign.MagnitudeDb(taps, sampleRate, frequencies[i]);
            }
            return new NativeFilterResponse(frequencies, db);
        }

        /// <summary>Run the product analyzer on a deterministic synthetic
        /// two-tone block. Only the four product FFT sizes are offered.</summary>
        public static LabSpectrumPages PagedSpectrumFixture(int size)
        {
            if (size != 4096 && size != 16384 && size != 65536 && size != 262144)
                throw new ArgumentOutOfRangeException("size");
            var samples = new double[size];
            for (int i = 0; i < size; i++)
                samples[i] = .7 * Math.Sin(2 * Math.PI * 37 * i / size)
                    + .25 * Math.Sin(2 * Math.PI * (size / 4 + 11) * i / size);
            return new LabSpectrumPages(SpectrumAnalyzer.Analyze(samples, SpectrumSampleRate, WindowKind.Rect, 1));
        }

        /// <summary>Generated waveform, not input from an instrument.</summary>
        public static double[] SpectrumFixture()
        {
            var samples = new double[SpectrumSize];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = 0.7 * Math.Sin(2.0 * Math.PI * 32 * i / SpectrumSize)
                    + 0.25 * Math.Sin(2.0 * Math.PI * 123 * i / SpectrumSize);
            return samples;
        }

        /// <summary>Copy actual analyzer bins into the display snapshot.
        /// The caller must not mutate the result while it is being copied.
        /// A poisoned input invalidates the WHOLE spectrum: the analyzer's
        /// dB floor must not make a broken input look like silence.</summary>
        public static NativeTrace SpectrumSnapshot(SpectrumResult result)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (result.Length < 2 || !FftEngine.IsPowerOfTwo(result.Length)
                || result.NonFiniteSamples < 0 || result.NonFiniteSamples > result.Length
                || !NativeTrace.IsFinite(result.SampleRateHz) || result.SampleRateHz <= 0
                || result.BinWidthHz != result.SampleRateHz / result.Length
                || result.Frequencies == null || result.Db == null
                || result.Frequencies.Length != result.Length / 2 + 1
                || result.Db.Length != result.Frequencies.Length
                || result.Db.Length > NativeTrace.MaxSamples)
                throw new ArgumentException("Invalid or unsupported spectrum result.", "result");
            var hz = (double[])result.Frequencies.Clone();
            var db = new double[result.Db.Length];
            for (int k = 0; k < db.Length; k++)
            {
                if (hz[k] != k * result.BinWidthHz)
                    throw new ArgumentException("Spectrum frequency bins do not match its metadata.", "result");
                double value = result.Db[k];
                db[k] = result.NonFiniteSamples != 0 || !NativeTrace.IsFinite(value) ? double.NaN : value;
            }
            return new NativeTrace(hz, db, null, NativeTraceMode.Analog);
        }

        public const int StftSize = 64;
        public const int StftHop = 32;
        public const int StftFrames = 48;

        /// <summary>A chirp-like synthetic waveform with an optional explicit
        /// invalid sample. It never reads a board, file, or acquisition buffer.</summary>
        public static double[] StftFixture(bool includeGap)
        {
            var samples = new double[StftSize + (StftFrames - 1) * StftHop];
            double duration = (samples.Length - 1) / SpectrumSampleRate;
            for (int i = 0; i < samples.Length; i++)
            {
                double time = i / SpectrumSampleRate;
                samples[i] = 0.7 * Math.Sin(2.0 * Math.PI * (3000.0 * time + 4500.0 * time * time / duration));
            }
            if (includeGap) samples[700] = double.NaN;
            return samples;
        }

        /// <summary>Copy one bounded batch STFT result. Time edges are the
        /// product's frame-cell starts. Frequency bands are centred on the
        /// actual bins and clipped to [0, Nyquist]; this intentionally differs
        /// from the product's floor-based CellDb ownership. No interpolation.
        /// The caller must keep the source stable during this copy. When the
        /// source reports amplitude failures without cell identities, every
        /// cell is unknown rather than silently presenting its dB floor.</summary>
        public static NativeHeatmap StftSnapshot(StftResult result)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (result.FftSize < 8 || !FftEngine.IsPowerOfTwo(result.FftSize)
                || result.Hop < 1 || result.Hop > result.FftSize
                || result.FrameCount < 1 || result.FrameCount > NativeHeatmap.MaxColumns
                || result.Bins != result.FftSize / 2 + 1 || result.Bins > NativeHeatmap.MaxRows
                || !NativeTrace.IsFinite(result.SampleRateHz) || result.SampleRateHz <= 0
                || result.BinWidthHz != result.SampleRateHz / result.FftSize
                || result.HopSeconds != (double)result.Hop / result.SampleRateHz
                || result.WindowSeconds != (double)result.FftSize / result.SampleRateHz
                || result.NonFiniteFrames < 0 || result.NonFiniteFrames > result.FrameCount
                || result.InvalidAmplitudeCells < 0 || result.Db == null || result.Db.Length != result.FrameCount
                || result.FrameStartSeconds == null || result.FrameStartSeconds.Length != result.FrameCount)
                throw new ArgumentException("Invalid or unsupported STFT result.", "result");
            var times = new double[result.FrameCount + 1];
            var frequencies = new double[result.Bins + 1];
            var levels = new double[result.Bins, result.FrameCount];
            for (int f = 0; f < result.FrameCount; f++)
            {
                double expected = ((double)f * result.Hop + (result.FftSize - result.Hop) / 2.0) / result.SampleRateHz;
                if (result.FrameStartSeconds[f] != expected || result.Db[f] == null || result.Db[f].Length != result.Bins)
                    throw new ArgumentException("STFT frame coordinates or dimensions do not match metadata.", "result");
                times[f] = result.FrameStartSeconds[f];
                for (int k = 0; k < result.Bins; k++)
                {
                    double value = result.Db[f][k];
                    levels[k, f] = result.InvalidAmplitudeCells != 0 || !NativeTrace.IsFinite(value) ? double.NaN : value;
                }
            }
            times[result.FrameCount] = times[result.FrameCount - 1] + result.HopSeconds;
            frequencies[0] = 0;
            for (int k = 1; k < result.Bins; k++) frequencies[k] = (k - 0.5) * result.BinWidthHz;
            frequencies[result.Bins] = result.SampleRateHz / 2.0;
            return new NativeHeatmap(times, frequencies, levels);
        }

        /// <summary>Copy an explicit bounded rectangular page from a larger
        /// batch STFT. No frames/bins are pooled, interpolated or fabricated;
        /// limits apply to the display copy, not to acquisition. Frequencies
        /// use the same bin-centred ownership as StftSnapshot. The page may
        /// omit other real cells, so callers must disclose its source indices.
        /// The caller must keep the whole result stable throughout the copy.</summary>
        public static NativeHeatmap StftSnapshotPage(StftResult result, int firstFrame, int frameCount, int firstBin, int binCount)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (result.FftSize < 8 || result.FftSize > 4096 || !FftEngine.IsPowerOfTwo(result.FftSize)
                || result.Hop < 1 || result.Hop > result.FftSize
                || result.FrameCount < 1 || result.FrameCount > 4800
                || result.Bins != result.FftSize / 2 + 1
                || !NativeTrace.IsFinite(result.SampleRateHz) || result.SampleRateHz <= 0
                || result.BinWidthHz != result.SampleRateHz / result.FftSize
                || result.HopSeconds != (double)result.Hop / result.SampleRateHz
                || result.WindowSeconds != (double)result.FftSize / result.SampleRateHz
                || result.NonFiniteFrames < 0 || result.NonFiniteFrames > result.FrameCount
                || result.InvalidAmplitudeCells < 0 || result.InvalidAmplitudeCells > (long)result.FrameCount * result.Bins
                || result.Db == null || result.Db.Length != result.FrameCount
                || result.FrameStartSeconds == null || result.FrameStartSeconds.Length != result.FrameCount)
                throw new ArgumentException("Invalid or unsupported paged STFT result.", "result");
            if (frameCount < 1 || frameCount > NativeHeatmap.MaxColumns || firstFrame < 0
                || firstFrame > result.FrameCount - frameCount || binCount < 1 || binCount > NativeHeatmap.MaxRows
                || firstBin < 0 || firstBin > result.Bins - binCount)
                throw new ArgumentOutOfRangeException("firstFrame", "Page must lie entirely inside the source and display bounds.");
            // Validate every source frame, not only the requested page. A page
            // of an inconsistent source must not appear trustworthy.
            for (int f = 0; f < result.FrameCount; f++)
            {
                double expected = ((double)f * result.Hop + (result.FftSize - result.Hop) / 2.0) / result.SampleRateHz;
                if (result.FrameStartSeconds[f] != expected || result.Db[f] == null || result.Db[f].Length != result.Bins)
                    throw new ArgumentException("STFT frame coordinates or dimensions do not match metadata.", "result");
            }
            var times = new double[frameCount + 1];
            var frequencies = new double[binCount + 1];
            var levels = new double[binCount, frameCount];
            bool amplitudesUnknown = result.InvalidAmplitudeCells != 0;
            for (int f = 0; f < frameCount; f++)
            {
                times[f] = result.FrameStartSeconds[firstFrame + f];
                for (int k = 0; k < binCount; k++)
                {
                    double value = result.Db[firstFrame + f][firstBin + k];
                    levels[k, f] = amplitudesUnknown || !NativeTrace.IsFinite(value) ? double.NaN : value;
                }
            }
            int next = firstFrame + frameCount;
            times[frameCount] = next < result.FrameCount ? result.FrameStartSeconds[next]
                : result.FrameStartSeconds[result.FrameCount - 1] + result.HopSeconds;
            for (int k = 0; k <= binCount; k++)
            {
                int edge = firstBin + k;
                frequencies[k] = edge == 0 ? 0 : edge == result.Bins ? result.SampleRateHz / 2.0
                    : (edge - 0.5) * result.BinWidthHz;
            }
            return new NativeHeatmap(times, frequencies, levels);
        }

        /// <summary>Compare Lab's bin-centred cell with the actual product
        /// CellDb ownership at a disclosed representative point: the time
        /// midpoint and 25% of the cell's frequency interval. This is NOT
        /// the mouse coordinate. The selected cell's edges and value must
        /// match the source; this does not attest the rest of the page.
        /// Unknown amplitudes stay NaN even if a producer floored them.</summary>
        public static bool TryComparePagedStftCell(StftResult source, NativeHeatmap page,
            int firstFrame, int firstBin, int row, int column, out LabStftOwnershipComparison comparison)
        {
            comparison = null;
            if (source == null || page == null || firstFrame < 0 || firstBin < 0
                || row < 0 || row >= page.Rows || column < 0 || column >= page.Columns
                || source.FftSize < 8 || source.FftSize > 4096 || !FftEngine.IsPowerOfTwo(source.FftSize)
                || source.Hop < 1 || source.Hop > source.FftSize || source.FrameCount < 1 || source.FrameCount > 4800
                || source.Bins != source.FftSize / 2 + 1 || firstFrame > source.FrameCount - page.Columns
                || firstBin > source.Bins - page.Rows || !NativeTrace.IsFinite(source.SampleRateHz) || source.SampleRateHz <= 0
                || source.BinWidthHz != source.SampleRateHz / source.FftSize || source.BinWidthHz <= 0
                || source.HopSeconds != (double)source.Hop / source.SampleRateHz
                || source.InvalidAmplitudeCells < 0 || source.InvalidAmplitudeCells > (long)source.FrameCount * source.Bins
                || source.NonFiniteFrames < 0 || source.NonFiniteFrames > source.FrameCount
                || source.FrameStartSeconds == null || source.FrameStartSeconds.Length != source.FrameCount
                || source.Db == null || source.Db.Length != source.FrameCount) return false;
            int frame = firstFrame + column, bin = firstBin + row;
            if (source.Db[frame] == null || source.Db[frame].Length != source.Bins) return false;
            double t0 = source.FrameStartSeconds[frame];
            double expected = ((double)frame * source.Hop + (source.FftSize - source.Hop) / 2.0) / source.SampleRateHz;
            double t1 = frame + 1 < source.FrameCount ? source.FrameStartSeconds[frame + 1] : t0 + source.HopSeconds;
            double expectedEnd = frame + 1 < source.FrameCount
                ? ((double)(frame + 1) * source.Hop + (source.FftSize - source.Hop) / 2.0) / source.SampleRateHz
                : expected + source.HopSeconds;
            double f0 = bin == 0 ? 0 : (bin - .5) * source.BinWidthHz;
            double f1 = bin == source.Bins - 1 ? source.SampleRateHz / 2.0 : (bin + .5) * source.BinWidthHz;
            double raw = source.Db[frame][bin]; double shown = page.LevelAt(row, column);
            bool unknown = source.InvalidAmplitudeCells != 0 || !NativeTrace.IsFinite(raw);
            if (t0 != expected || t1 != expectedEnd || page.TimeEdge(column) != t0 || page.TimeEdge(column + 1) != t1
                || page.FrequencyEdge(row) != f0 || page.FrequencyEdge(row + 1) != f1
                || (unknown ? !double.IsNaN(shown) : shown != raw)) return false;
            double time = t0 + (t1 - t0) * .5, frequency = f0 + (f1 - f0) * .25;
            int actualRow, actualColumn;
            if (!page.TryFindCell(time, frequency, out actualRow, out actualColumn)
                || actualRow != row || actualColumn != column) return false;
            // Precheck the product frame before CellDb indexes a mutable source.
            double framePosition = (time * source.SampleRateHz - (source.FftSize - source.Hop) / 2.0) / source.Hop;
            if (!NativeTrace.IsFinite(framePosition) || framePosition < 0 || framePosition >= source.FrameCount) return false;
            int probeFrame = (int)Math.Floor(framePosition);
            if (source.Db[probeFrame] == null
                || source.Db[probeFrame].Length != source.Bins) return false;
            int productFrame, productBin;
            double? product = StftAnalyzer.CellDb(source, time, frequency, out productFrame, out productBin);
            if (!product.HasValue) return false;
            comparison = new LabStftOwnershipComparison { LabFrame = frame, LabBin = bin,
                ProductFrame = productFrame, ProductBin = productBin, Time = time, Frequency = frequency,
                LabDb = shown, ProductDb = source.InvalidAmplitudeCells != 0 || !NativeTrace.IsFinite(product.Value)
                    ? double.NaN : product.Value };
            return true;
        }

        public static NativeHeatmap CalculatedStftFixture(bool includeGap)
        {
            StftResult result = StftAnalyzer.Analyze(StftFixture(includeGap), SpectrumSampleRate, WindowKind.Hann, StftSize, StftHop);
            return StftSnapshot(result);
        }

        /// <summary>Select one of three explicit windows for the same small
        /// synthetic STFT; no window is silently substituted. Paged and 3D
        /// fixtures retain their separately advertised Hann configuration.</summary>
        public static NativeHeatmap CalculatedStftFixture(bool includeGap, WindowKind window)
        {
            if (window == WindowKind.Hann) return CalculatedStftFixture(includeGap);
            if (window != WindowKind.Rect && window != WindowKind.Hamming)
                throw new ArgumentOutOfRangeException("window");
            return StftSnapshot(StftAnalyzer.Analyze(StftFixture(includeGap), SpectrumSampleRate, window, StftSize, StftHop));
        }

        /// <summary>Three explicitly offered hop sizes on the same 1568-sample
        /// synthetic Hann fixture; never changes the product or acquisition.
        /// H=64 leaves 32 trailing input samples outside complete windows.</summary>
        public static NativeHeatmap CalculatedStftHopFixture(bool includeGap, int hop)
        {
            if (hop != 16 && hop != 32 && hop != 64) throw new ArgumentOutOfRangeException("hop");
            return StftSnapshot(StftAnalyzer.Analyze(StftFixture(includeGap), SpectrumSampleRate,
                WindowKind.Hann, StftSize, hop));
        }

        /// <summary>Product STFT on a deterministic synthetic chirp for the
        /// explicit page controls. N=256 has 132 frames to exercise a time
        /// page boundary; larger sizes use 16 to keep this fixture small.
        /// An optional invalid sample straddles the 256-point page seam.</summary>
        public static StftResult CalculatedPagedStftFixture(int size, bool includeGap)
        {
            if (size != 256 && size != 1024 && size != 4096) throw new ArgumentOutOfRangeException("size");
            int hop = size / 2, frames = size == 256 ? 132 : 16;
            var samples = new double[size + (frames - 1) * hop];
            double duration = (samples.Length - 1) / SpectrumSampleRate;
            for (int i = 0; i < samples.Length; i++)
            {
                double time = i / SpectrumSampleRate;
                samples[i] = 0.7 * Math.Sin(2.0 * Math.PI * (3000.0 * time + 4500.0 * time * time / duration));
            }
            if (includeGap) samples[(size == 256 ? 128 : frames / 2) * hop + 1] = double.NaN;
            return StftAnalyzer.Analyze(samples, SpectrumSampleRate, WindowKind.Hann, size, hop);
        }

        /// <summary>Build a bounded index-grid wireframe from one product
        /// STFT. X vertices represent frame-cell starts, Y vertices bin centres
        /// from DC through Nyquist; Z is dB clipped and normalized for display.
        /// No frames/bins are pooled or interpolated and NaN stays unknown.
        /// The caller must keep result stable during this copy.</summary>
        public static LabStftMesh StftMeshSnapshot(StftResult result, double floorDb, double ceilingDb)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (result.FrameCount < 2 || result.FrameCount > NativeHeightMesh.MaxSide
                || result.Bins < 2 || result.Bins > NativeHeightMesh.MaxSide
                || !NativeTrace.IsFinite(floorDb) || !NativeTrace.IsFinite(ceilingDb)
                || floorDb < -1000 || ceilingDb > 1000 || ceilingDb - floorDb < 0.000001)
                throw new ArgumentException("Invalid or unsupported STFT mesh domain.");
            NativeHeatmap map = StftSnapshot(result);
            var heights = new double[map.Rows, map.Columns];
            int unknown = 0, below = 0, above = 0;
            for (int row = 0; row < map.Rows; row++)
                for (int col = 0; col < map.Columns; col++)
                {
                    double db = map.LevelAt(row, col);
                    if (double.IsNaN(db)) { heights[row, col] = double.NaN; unknown++; continue; }
                    if (db < floorDb) below++;
                    if (db > ceilingDb) above++;
                    double clipped = Math.Max(floorDb, Math.Min(ceilingDb, db));
                    heights[row, col] = 2.0 * (clipped - floorDb) / (ceilingDb - floorDb) - 1.0;
                }
            return new LabStftMesh(new NativeHeightMesh(heights), result.FrameStartSeconds[0],
                result.FrameStartSeconds[result.FrameCount - 1], result.SampleRateHz / 2.0,
                floorDb, ceilingDb, unknown, below, above);
        }

        public static LabStftMesh CalculatedStftMeshFixture(bool includeGap)
        {
            StftResult result = StftAnalyzer.Analyze(StftFixture(includeGap), SpectrumSampleRate, WindowKind.Hann, StftSize, StftHop);
            return StftMeshSnapshot(result, -110, 0);
        }

        /// <summary>Parametric Kaiser fixture on the same synthetic input.
        /// Unlike the product's general clamping UI, this Lab path refuses an
        /// invalid beta so its label always matches the actual computation.
        /// The product Kaiser window is symmetric over N-1, not periodic.</summary>
        public static NativeTrace CalculatedKaiserSpectrumFixture(double beta)
        {
            if (!NativeTrace.IsFinite(beta) || beta < 0.0 || beta > 30.0)
                throw new ArgumentOutOfRangeException("beta");
            var settings = new WindowParams { KaiserBeta = beta };
            SpectrumResult result = SpectrumAnalyzer.Analyze(SpectrumFixture(), SpectrumSampleRate,
                WindowKind.Kaiser, 1, settings, InterpolationMethod.None, true, false, false);
            return SpectrumSnapshot(result);
        }

        public static NativeTrace CalculatedSpectrumFixture(WindowKind window)
        {
            if (window != WindowKind.Hann && window != WindowKind.Rect && window != WindowKind.Hamming
                && window != WindowKind.Blackman && window != WindowKind.FlatTop)
                throw new ArgumentOutOfRangeException("window");
            return SpectrumSnapshot(SpectrumAnalyzer.Analyze(SpectrumFixture(), SpectrumSampleRate, window, 1));
        }
    }
}
