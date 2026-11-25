// =====================================================================
// ENF OcsFFT — Core / Signals / IqSignal.cs
// ---------------------------------------------------------------------------
// R222 (SL-10): IQ GENERATION — the answer to EasyIQ. A constellation
// (ModulationMath's unit-average-power square grids: order 4 = QPSK grid,
// 16 / 64 = square QAM) driven by a seeded LCG symbol stream at a symbol
// rate; I rides DAC-A, Q rides DAC-B (SignalFactory.CreatePair builds the
// DualChannelSource straight from this engine — no mutual AM, the pair
// stays orthonormal). The XY view shows the constellation for free.
//
// The pair trick: DualChannelSource.GeneratePair calls A.Generate(n) then
// B.Generate(n) — sequential. Both channel views share ONE engine; the
// first view's call produces BOTH halves (one pass over the symbol
// stream), caches the twin, and the twin's call returns the cached half —
// so the symbols advance exactly once per pair tick. Once both views have
// been requested, a pending twin must be read with the same count before
// either side advances again. A standalone view still produces on every call.
// Joining late after multiple unpaired solo chunks requires Reset; a single
// fully cached initial chunk can still be paired. The engine does not imply
// physical DAC synchronization.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>An IQ constellation engine: PRBS symbols stepped onto the
    /// ideal grid, exposed as two coherent ISampleSource views.</summary>
    public sealed class IqSignal
    {
        private readonly double[] _pointsI;
        private readonly double[] _pointsQ;
        private readonly double _samplesPerSymbol;
        private readonly int _order;
        private readonly uint _initialSeed;
        private uint _lcg;                 // the seeded symbol stream (deterministic)
        private long _iEmitted, _qEmitted; // views share one reset/phase origin
        private bool _iViewSeen, _qViewSeen; // become paired when both are requested
        private int _symbol;
        private double _posInSymbol;

        // the pair-cache state: which half was produced last
        private const int NonePending = 0, IPending = 1, QPending = 2;
        private int _pendingSide;
        private double[] _lastI;
        private double[] _lastQ;

        public double SampleRateHz { get; private set; }

        public IqSignal(double sampleRateHz, int order, double symbolRateHz,
                        int seed, double peakAmplitude)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (order != 4 && order != 16 && order != 64)
                throw new ArgumentOutOfRangeException("order", "IQ order must be 4, 16 or 64.");
            NumericGuard.PositiveFinite(symbolRateHz, "symbolRateHz");   // GPT-F10: NaN slipped past BOTH clauses of the compound range check
            if (symbolRateHz <= 0 || symbolRateHz > sampleRateHz / 2)
                throw new ArgumentOutOfRangeException("symbolRateHz",
                    "Symbol rate must be > 0 and at most half the sample rate.");
            NumericGuard.PositiveFinite(peakAmplitude, "peakAmplitude");

            SampleRateHz = sampleRateHz;
            _order = order;
            _samplesPerSymbol = sampleRateHz / symbolRateHz;
            _initialSeed = seed <= 0 ? 0x2A5F1E3Du : (uint)seed;
            _lcg = _initialSeed;

            // the ideal grid (unit average power), scaled so the LARGEST
            // |I| or |Q| equals the requested per-axis peak.
            double[] gi = ModulationMath.IdealI(order);
            double[] gq = ModulationMath.IdealQ(order);
            double maxAbs = 0;
            for (int i = 0; i < gi.Length; i++)
            {
                double m = Math.Max(Math.Abs(gi[i]), Math.Abs(gq[i]));
                if (m > maxAbs) maxAbs = m;
            }
            double scale = maxAbs > 0 ? peakAmplitude / maxAbs : peakAmplitude;
            _pointsI = new double[gi.Length];
            _pointsQ = new double[gq.Length];
            for (int i = 0; i < gi.Length; i++)
            {
                _pointsI[i] = gi[i] * scale;
                _pointsQ[i] = gq[i] * scale;
            }
            _symbol = NextSymbol();
        }

        private int NextSymbol()
        {
            // a 32-bit LCG (Numerical Recipes) — deterministic, fast
            _lcg = 1103515245u * _lcg + 12345u;
            return (int)((_lcg >> 16) % (uint)_order);
        }

        /// <summary>Produce both halves for n samples (one pass over the
        /// symbol stream); caches for the twin view.</summary>
        private void ProduceBoth(int count, out double[] i, out double[] q)
        {
            i = new double[count];
            q = new double[count];
            for (int n = 0; n < count; n++)
            {
                i[n] = _pointsI[_symbol];
                q[n] = _pointsQ[_symbol];
                _posInSymbol += 1.0;
                if (_posInSymbol >= _samplesPerSymbol)
                {
                    _posInSymbol -= _samplesPerSymbol;
                    _symbol = NextSymbol();
                }
            }
        }

        /// <summary>The I channel (DAC-A). Coherent with QChannel: when the
        /// pair engine calls I then Q with the same count, the symbols
        /// advance exactly once.</summary>
        public ISampleSource IChannel
        {
            get
            {
                lock (((System.Collections.ICollection)_pointsI).SyncRoot)
                {
                    _iViewSeen = true;
                    return new View(this, true);
                }
            }
        }

        /// <summary>The Q channel (DAC-B). Once both views are requested,
        /// each produced block must be consumed by its twin with the same
        /// count before either view advances again.</summary>
        public ISampleSource QChannel
        {
            get
            {
                lock (((System.Collections.ICollection)_pointsI).SyncRoot)
                {
                    _qViewSeen = true;
                    return new View(this, false);
                }
            }
        }

        private sealed class View : ISampleSource
        {
            private readonly IqSignal _engine;
            private readonly bool _isI;

            public View(IqSignal engine, bool isI)
            {
                _engine = engine;
                _isI = isI;
            }

            public double SampleRateHz
            {
                get { return _engine.SampleRateHz; }
            }

            public long SamplesEmitted
            {
                get
                {
                    lock (((System.Collections.ICollection)_engine._pointsI).SyncRoot)
                    {
                        return _isI ? _engine._iEmitted : _engine._qEmitted;
                    }
                }
            }

            public void Reset()
            {
                // Either view resets the shared phase, seed, cache and both
                // counters. DualChannelSource.Reset may call both in turn.
                lock (((System.Collections.ICollection)_engine._pointsI).SyncRoot)
                {
                    _engine.ResetEngine();
                }
            }

            public double[] Generate(int count)
            {
                if (count < 0) throw new ArgumentOutOfRangeException("count");
                if (count == 0) return new double[0];
                lock (((System.Collections.ICollection)_engine._pointsI).SyncRoot)
                {
                    double[] i, q;
                    int side = _isI ? IPending : QPending;
                    int twin = _isI ? QPending : IPending;
                    long mineCount = _isI ? _engine._iEmitted : _engine._qEmitted;
                    long otherCount = _isI ? _engine._qEmitted : _engine._iEmitted;
                    if (mineCount > long.MaxValue - count)
                        throw new InvalidOperationException("IQ view sample counter is exhausted.");
                    if (_engine._iViewSeen && _engine._qViewSeen)
                    {
                        // The cache represents one full block only. After
                        // several solo blocks it cannot supply the missing
                        // history; require an explicit shared Reset instead.
                        if (_engine._pendingSide == NonePending)
                        {
                            if (mineCount != otherCount)
                                throw new InvalidOperationException("IQ views have different histories; reset both views before pairing.");
                        }
                        else
                        {
                            if (_engine._pendingSide != twin)
                                throw new InvalidOperationException("The other IQ view must consume its pending block first.");
                            if (_engine._lastI == null || _engine._lastQ == null
                                || _engine._lastI.Length != count || _engine._lastQ.Length != count)
                                throw new InvalidOperationException("IQ views must request the same pending block length.");
                            if (mineCount + count != otherCount)
                                throw new InvalidOperationException("IQ views have different histories; reset both views before pairing.");
                        }
                    }
                    if (_engine._pendingSide == twin
                        && (_isI ? _engine._lastQ : _engine._lastI) != null
                        && (_isI ? _engine._lastQ : _engine._lastI).Length == count)
                    {
                        // the twin just produced this tick — return the cached half
                        double[] mine = _isI ? _engine._lastI : _engine._lastQ;
                        _engine._pendingSide = NonePending;
                        if (_isI) _engine._iEmitted += count;
                        else _engine._qEmitted += count;
                        return mine;
                    }
                    _engine.ProduceBoth(count, out i, out q);
                    _engine._lastI = i;
                    _engine._lastQ = q;
                    _engine._pendingSide = side;
                    if (_isI) _engine._iEmitted += count;
                    else _engine._qEmitted += count;
                    return _isI ? i : q;
                }
            }
        }

        private void ResetEngine()
        {
            _lcg = _initialSeed;
            _symbol = NextSymbol();
            _posInSymbol = 0;
            _iEmitted = 0;
            _qEmitted = 0;
            _pendingSide = NonePending;
            _lastI = null;
            _lastQ = null;
        }
    }
}
