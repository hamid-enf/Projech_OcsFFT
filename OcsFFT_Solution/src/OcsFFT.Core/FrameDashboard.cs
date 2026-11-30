// =====================================================================
// Enf.OcsFFT — Core / FrameDashboard.cs
// ---------------------------------------------------------------------------
// R164 (Epoch 4.7, gap C2): the FRAME DASHBOARD — name=value frames from
// the console's RX stream become named live channels for the workbench
// charts (the Serial Studio gap, on OUR chart stack). The creative angle
// vs Serial Studio / SerialPortTool: theirs is a closed dashboard app;
// ours is the SerialLineTap's SIBLING (stage 4.8 pinned those line rules;
// R164 reuses them verbatim) fed from the SAME SerialTapHub tap — the
// dashboard is a VIEW of the console, never a detour — and the channels
// land on the native WPF chart stack used by the scope and Signal Lab.
//
// Line rules (the SerialLineTap convention, mirror-verified there and
// re-pinned for the pair format by mirror_r164.py, 17/17, written BEFORE
// this file):
//   * '\n' or '\r' each end a line; a \r\n / \n\r PAIR is ONE terminator
//     (even split across chunk boundaries — so \r\n\r\n collapses to
//     nothing and produces NO phantom empty line);
//   * a partial line is held across Feed calls (chunk continuity);
//   * a non-ASCII byte makes the line invalid (skipped, counted);
//   * nothing is invented, nothing silently accepted — every drop counted.
//
// Frame rules (mirror_r164 goldens):
//   * "name=value" pairs, comma-separated; whitespace around tokens is
//     tolerated; InvariantCulture doubles; NaN/Infinity are REJECTED
//     (a chart of NaN only hides a parse failure — the R163 lesson);
//   * every comma SEGMENT is a pair attempt (a no-'=' segment counts as
//     a skipped pair); a duplicate name in one frame -> LAST wins;
//   * a frame with >= 1 good pair is accepted even if other pairs failed
//     (the bad pairs are counted); a line with 0 good pairs -> skipped;
//   * channels appear in FIRST-SEEN order; a new name beyond
//     maxChannels is refused and counted (PairsRefusedNoChannel — the
//     chart has 7 lines, the cap is honest, not silent); a frame whose
//     only pair is refused is still UNDERSTOOD (FramesParsed counts the
//     parse, not the landing);
//   * each channel is an independent drop-oldest ring; a frame not
//     naming a channel simply does not grow it — channels count samples
//     independently (the chart X is the sample index).
//
// Threading: the SerialLineTap convention — Feed is feed-only (the line
// assembly state and the counters live on the feeding thread); only the
// channel store is locked (the UI reads snapshots from its own thread).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core
{
    /// <summary>
    /// Stateful name=value frame parser + bounded per-channel store:
    /// console RX bytes in, named live channels out.
    /// </summary>
    public sealed class FrameDashboard
    {
        private sealed class Channel
        {
            public readonly string Name;
            public readonly Queue<double> Values;
            public double LastValue;

            public Channel(string name, int capacity)
            {
                Name = name;
                Values = new Queue<double>(Math.Min(capacity, 1024));
            }
        }

        private readonly int _capacity;
        private readonly int _maxChannels;
        private readonly List<Channel> _channels = new List<Channel>();   // first-seen order
        private readonly Dictionary<string, Channel> _index =
            new Dictionary<string, Channel>(StringComparer.Ordinal);
        private readonly object _gate = new object();
        private readonly StringBuilder _line = new StringBuilder(64);
        private int _lastEol = -1;   // -1 = previous byte was not a terminator
        private bool _invalid;

        public long BytesFed { get; private set; }
        public long FramesParsed { get; private set; }
        public long FramesSkipped { get; private set; }
        public long PairsParsed { get; private set; }
        public long PairsSkipped { get; private set; }
        public long PairsRefused { get; private set; }
        public long ValuesDropped { get; private set; }

        /// <summary>historyPerChannel >= 1; maxChannels 1..64 (the chart
        /// has 7 lines — the default cap — but the engine stays
        /// chart-agnostic and honest about its bounds).</summary>
        public FrameDashboard(int historyPerChannel, int maxChannels)
        {
            if (historyPerChannel < 1)
                throw new ArgumentException("History per channel must be >= 1 (got " + historyPerChannel + ").");
            if (maxChannels < 1 || maxChannels > 64)
                throw new ArgumentException("Max channels must be 1..64 (got " + maxChannels + ").");
            _capacity = historyPerChannel;
            _maxChannels = maxChannels;
        }

        /// <summary>Channels currently live, in first-seen order.</summary>
        public int ChannelCount
        {
            get { lock (_gate) { return _channels.Count; } }
        }

        /// <summary>Channel names in first-seen order (a snapshot).</summary>
        public string[] ChannelNames()
        {
            lock (_gate)
            {
                var names = new string[_channels.Count];
                for (int i = 0; i < _channels.Count; i++) names[i] = _channels[i].Name;
                return names;
            }
        }

        /// <summary>Samples currently held for a channel, oldest first
        /// (a snapshot copy for charting; an unknown channel reads
        /// empty — never null, never invented).</summary>
        public double[] Samples(string name)
        {
            lock (_gate)
            {
                Channel ch;
                if (name == null || !_index.TryGetValue(name, out ch)) return new double[0];
                var values = new double[ch.Values.Count];
                int i = 0;
                foreach (double v in ch.Values) values[i++] = v;
                return values;
            }
        }

        /// <summary>Samples currently held for a channel.</summary>
        public int Count(string name)
        {
            lock (_gate)
            {
                Channel ch;
                return name != null && _index.TryGetValue(name, out ch) ? ch.Values.Count : 0;
            }
        }

        /// <summary>The newest value of a channel (false for an unknown
        /// or still-empty channel).</summary>
        public bool TryGetLast(string name, out double last)
        {
            lock (_gate)
            {
                Channel ch;
                if (name == null || !_index.TryGetValue(name, out ch) || ch.Values.Count == 0)
                {
                    last = 0;
                    return false;
                }
                last = ch.LastValue;
                return true;
            }
        }

        /// <summary>Feed a raw RX chunk (chunk-continuous).</summary>
        public void Feed(byte[] chunk)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            BytesFed += chunk.Length;

            for (int i = 0; i < chunk.Length; i++)
            {
                int b = chunk[i];
                if (b == '\n' || b == '\r')
                {
                    if (_lastEol >= 0 && _lastEol != b && _line.Length == 0)
                    {
                        _lastEol = b;   // \r\n / \n\r pair = ONE terminator
                        continue;
                    }
                    CompleteLine();
                    _lastEol = b;
                }
                else
                {
                    _lastEol = -1;
                    _line.Append((char)b);
                    if (b > 127) _invalid = true;
                }
            }
        }

        /// <summary>Clear the channels, the line state and every counter.</summary>
        public void Clear()
        {
            lock (_gate)
            {
                _channels.Clear();
                _index.Clear();
            }
            _line.Length = 0;
            _lastEol = -1;
            _invalid = false;
            BytesFed = 0;
            FramesParsed = 0;
            FramesSkipped = 0;
            PairsParsed = 0;
            PairsSkipped = 0;
            PairsRefused = 0;
            ValuesDropped = 0;
        }

        private void CompleteLine()
        {
            try
            {
                if (_invalid)
                {
                    FramesSkipped++;
                    return;
                }
                string text = _line.ToString().Trim();
                if (text.Length == 0)
                {
                    FramesSkipped++;
                    return;
                }

                // Parse the pairs. names/values preserve order; a duplicate
                // name overwrites in place (LAST wins).
                var names = new List<string>();
                var values = new List<double>();
                int goodPairs = 0;
                int start = 0;
                while (start <= text.Length)
                {
                    int comma = text.IndexOf(',', start);
                    string seg = (comma < 0 ? text.Substring(start)
                                            : text.Substring(start, comma - start)).Trim();
                    start = comma < 0 ? text.Length + 1 : comma + 1;

                    int eq = seg.IndexOf('=');
                    if (eq <= 0)
                    {
                        PairsSkipped++;   // empty segment, no '=', or an empty name
                        continue;
                    }
                    string name = seg.Substring(0, eq).Trim();
                    string raw = seg.Substring(eq + 1).Trim();
                    double value;
                    if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                        || double.IsNaN(value) || double.IsInfinity(value))
                    {
                        PairsSkipped++;   // unparseable or non-finite (the R163 NaN lesson)
                        continue;
                    }
                    PairsParsed++;
                    int existing = names.IndexOf(name);
                    if (existing >= 0)
                    {
                        values[existing] = value;
                    }
                    else
                    {
                        names.Add(name);
                        values.Add(value);
                    }
                    goodPairs++;
                }

                if (goodPairs == 0)
                {
                    FramesSkipped++;
                    return;
                }
                FramesParsed++;

                lock (_gate)
                {
                    for (int p = 0; p < names.Count; p++)
                    {
                        Channel ch;
                        if (!_index.TryGetValue(names[p], out ch))
                        {
                            if (_channels.Count >= _maxChannels)
                            {
                                PairsRefused++;   // no slot: counted, never silent
                                continue;
                            }
                            ch = new Channel(names[p], _capacity);
                            _channels.Add(ch);
                            _index[names[p]] = ch;
                        }
                        if (ch.Values.Count >= _capacity)
                        {
                            ch.Values.Dequeue();
                            ValuesDropped++;
                        }
                        ch.Values.Enqueue(values[p]);
                        ch.LastValue = values[p];
                    }
                }
            }
            finally
            {
                _line.Length = 0;
                _invalid = false;
            }
        }
    }
}
