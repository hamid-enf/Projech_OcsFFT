// Immutable post-capture decoder evidence index. Nothing in here decodes or
// fabricates a frame/bit interval; every item comes from a decoder result.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>Viewport search over explicit per-lane decoder boundaries.
    /// A prefix maximum of ends lets a long frame that starts before the
    /// viewport still be found without rewalking the entire record.</summary>
    public sealed class FrozenDecoderAtlas
    {
        private sealed class LaneIndex
        {
            public LaneBand[] Items;
            public double[] MaxEnd;
        }
        private readonly LaneIndex[] _lanes = new LaneIndex[NativeLogicAnalyzerChart.LaneCount + 1];
        public int Count { get; private set; }

        public FrozenDecoderAtlas(IList<LaneBand> bands)
        {
            var lists = new List<LaneBand>[_lanes.Length];
            if (bands != null) foreach (LaneBand item in bands)
            {
                if (item == null || item.Lane < -1 || item.Lane >= NativeLogicAnalyzerChart.LaneCount
                    || double.IsNaN(item.StartSeconds) || double.IsInfinity(item.StartSeconds)
                    || double.IsNaN(item.EndSeconds) || double.IsInfinity(item.EndSeconds)
                    || item.EndSeconds < item.StartSeconds) continue;
                int index = item.Lane + 1; // 0 = explicitly unassigned lane
                if (lists[index] == null) lists[index] = new List<LaneBand>();
                lists[index].Add(item);
                Count++;
            }
            for (int lane = 0; lane < lists.Length; lane++)
            {
                if (lists[lane] == null) continue;
                // Stable ties keep simultaneous decoder-instance evidence distinct.
                var numbered = new List<KeyValuePair<int, LaneBand>>(lists[lane].Count);
                for (int i = 0; i < lists[lane].Count; i++)
                    numbered.Add(new KeyValuePair<int, LaneBand>(i, lists[lane][i]));
                numbered.Sort((a, b) => {
                    int c = a.Value.StartSeconds.CompareTo(b.Value.StartSeconds);
                    return c != 0 ? c : a.Key.CompareTo(b.Key);
                });
                var items = new LaneBand[numbered.Count];
                var maxEnd = new double[items.Length];
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = numbered[i].Value;
                    maxEnd[i] = i == 0 ? items[i].EndSeconds : Math.Max(maxEnd[i - 1], items[i].EndSeconds);
                }
                _lanes[lane] = new LaneIndex { Items = items, MaxEnd = maxEnd };
            }
        }

        public List<LaneBand> Between(int lane, double from, double to)
        {
            var result = new List<LaneBand>();
            if (lane < -1 || lane >= NativeLogicAnalyzerChart.LaneCount || to < from
                || double.IsNaN(from) || double.IsNaN(to)) return result;
            LaneIndex index = _lanes[lane + 1];
            if (index == null) return result;
            int lo = 0, hi = index.Items.Length;
            while (lo < hi) // first prefix end >= from
            {
                int mid = lo + ((hi - lo) >> 1);
                if (index.MaxEnd[mid] < from) lo = mid + 1;
                else hi = mid;
            }
            for (int i = lo; i < index.Items.Length && index.Items[i].StartSeconds <= to; i++)
                if (index.Items[i].EndSeconds >= from) result.Add(index.Items[i]);
            return result;
        }
    }
}
