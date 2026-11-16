// =====================================================================
// ENF OcsFFT — Core / Features / FeatureModels.cs
// ---------------------------------------------------------------------
// LX-02: Common feature extraction infrastructure shared across DSP,
// Audio, Component Health (LX-03/LX-11), and offline Statistical AI
// (LX-20).
//
// HONEST SCOPE:
//   * Pure deterministic signal-level statistics, spectral descriptors,
//     and optional analytic-signal (Hilbert) envelope metrics.
//   * Features whose minimum sample count N is not met are emitted with
//     IsValid = false and Value = double.NaN (never fabricated).
//   * Non-finite input samples (NaN / ±Inf) are filtered before feature
//     math and counted in FeatureSet.NonFiniteSkipped.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Features
{
    public sealed class FeatureOptions
    {
        public bool IncludeSpectral = true;
        public bool IncludeHilbert = false;
        /// <summary>0 = automatic next power of 2 (capped cleanly at available finite samples).</summary>
        public int FftSize = 0;
        public WindowKind Window = WindowKind.Hann;
        /// <summary>Zero-crossing hysteresis fraction of peak-to-peak amplitude (default 5 %).</summary>
        public double ZcHysteresisRel = 0.05;
        /// <summary>0 = Freedman-Diaconis automatic bin rule.</summary>
        public int HistBins = 0;

        public static FeatureOptions Default
        {
            get { return new FeatureOptions(); }
        }
    }

    public struct FeatureValue
    {
        public string Name;
        public string Unit;
        public double Value;
        public bool IsValid;

        public FeatureValue(string name, string unit, double value, bool isValid)
        {
            Name = name ?? "";
            Unit = unit ?? "";
            Value = value;
            IsValid = isValid;
        }
    }

    public sealed class FeatureSet
    {
        private readonly List<FeatureValue> _items = new List<FeatureValue>();
        private readonly Dictionary<string, FeatureValue> _byName =
            new Dictionary<string, FeatureValue>(StringComparer.Ordinal);

        public IReadOnlyList<FeatureValue> Items
        {
            get { return _items; }
        }

        public int SamplesUsed { get; set; }
        public int NonFiniteSkipped { get; set; }
        public int MinN { get; set; }
        public double SampleRateHz { get; set; }
        public string SignalUnit { get; set; }
        public string InsufficientReason { get; set; }

        public void Add(string name, string unit, double value)
        {
            bool ok = !double.IsNaN(value) && !double.IsInfinity(value);
            var fv = new FeatureValue(name, unit, ok ? value : double.NaN, ok);
            _items.Add(fv);
            _byName[fv.Name] = fv;
        }

        public void AddInvalid(string name, string unit)
        {
            var fv = new FeatureValue(name, unit, double.NaN, false);
            _items.Add(fv);
            _byName[fv.Name] = fv;
        }

        public bool TryGet(string name, out FeatureValue value)
        {
            if (string.IsNullOrEmpty(name))
            {
                value = default(FeatureValue);
                return false;
            }
            return _byName.TryGetValue(name, out value);
        }

        public double GetValueOrNaN(string name)
        {
            FeatureValue fv;
            return TryGet(name, out fv) && fv.IsValid ? fv.Value : double.NaN;
        }

        public Dictionary<string, double> ToValidMap()
        {
            var map = new Dictionary<string, double>(StringComparer.Ordinal);
            for (int i = 0; i < _items.Count; i++)
            {
                FeatureValue item = _items[i];
                if (item.IsValid)
                {
                    map[item.Name] = item.Value;
                }
            }
            return map;
        }
    }
}
