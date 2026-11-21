using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Bounded replay of each independently selected channel's FIRST continuous
    /// waveform epoch. No fabricated sample is inserted at a gap/rate/mode/index change.</summary>
    public sealed class ScopeSessionPreview
    {
        public readonly double[][] Samples = new double[2][];
        public readonly double[] Rates = new double[2];
        public readonly long[] FirstIndices = { -1, -1 };
        public readonly string[] Units = new string[2];
        public bool TimeAligned;
        public static ScopeSessionPreview Read(string path, bool ch1, bool ch2, int maxPerChannel = 1000000)
        {
            if (maxPerChannel < 1 || maxPerChannel > 1000000) throw new ArgumentOutOfRangeException("maxPerChannel");
            var result = new ScopeSessionPreview();
            var lists = new[] { new List<double>(), new List<double>() };
            var wanted = new[] { ch1, ch2 };
            var done = new[] { !ch1, !ch2 };
            var names = new string[2];
            var next = new long[] { -1, -1 };
            foreach (var record in ScopeSessionFormat.ReadRecoverable(path))
            {
                int ch = record.Channel;
                if (done[ch]) continue;
                if (record.Kind == ScopeLogKind.Gap && lists[ch].Count > 0
                    && (record.Name == "acquisition_gap" || record.Name == "writer_backpressure_Waveform"))
                { done[ch] = true; continue; }
                if (record.Kind != ScopeLogKind.Waveform) continue;
                if (lists[ch].Count == 0)
                {
                    result.Rates[ch] = record.RateHz;
                    result.FirstIndices[ch] = record.FirstIndex;
                    result.Units[ch] = record.Unit;
                    names[ch] = record.Name;
                }
                if (record.RateHz <= 0 || result.Rates[ch] != record.RateHz || names[ch] != record.Name
                    || (next[ch] >= 0 && record.FirstIndex != next[ch]))
                { done[ch] = true; continue; }
                int take = Math.Min(record.Values.Length, maxPerChannel - lists[ch].Count);
                for (int i = 0; i < take; i++) lists[ch].Add(record.Values[i]);
                next[ch] = record.FirstIndex < 0 ? -1 : record.FirstIndex + take;
                if (lists[ch].Count == maxPerChannel) done[ch] = true;
                if (done[0] && done[1]) break;
            }
            for (int ch = 0; ch < 2; ch++) result.Samples[ch] = wanted[ch] ? lists[ch].ToArray() : new double[0];
            result.TimeAligned = result.Samples[0].Length > 0 && result.Samples[1].Length > 0
                && result.Rates[0] == result.Rates[1]
                && result.FirstIndices[0] >= 0 && result.FirstIndices[1] >= 0;
            return result;
        }
    }
}
