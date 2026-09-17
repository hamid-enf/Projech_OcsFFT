// =====================================================================
// ENF OcsFFT — Core / SerialTap.cs
// ---------------------------------------------------------------------------
// Stage 4.8: serial console tap as a LIVE SOURCE. The console's RX byte
// stream is fed chunk by chunk; each COMPLETE line becomes one numeric
// sample (the "Serial.println(sensor)" pattern). Two parse modes:
//   * TextLine — the whole trimmed line must be one decimal number
//     (InvariantCulture; NaN/Infinity are REJECTED — a scope channel of
//     NaN would only hide a parse failure).
//   * HexLine  — the whole trimmed line must be one UNSIGNED hex value
//     (optional 0x/0X prefix; digits only — ulong.TryParse(HexNumber)
//     semantics, no sign, one value per line).
//
// Line rules (documented + mirror-verified, see SerialTapTests):
//   * Terminators: '\n' or '\r' each end a line; a \r\n / \n\r PAIR is
//     ONE terminator (even split across chunk boundaries).
//   * A partial line is held across Feed calls (chunk continuity).
//   * Non-ASCII bytes make the line invalid (skipped, counted).
//   * Invalid/empty lines are counted in LinesSkipped and dropped —
//     honest: nothing is invented, nothing silently accepted.
//
// Buffer: bounded, thread-safe, keeps the NEWEST values (drop-oldest —
// the RxAggregator/RingBuffer convention). Drain removes oldest→newest.
//
// SerialTapSource adapts a tap to the scope's ISampleSource: Generate(n)
// drains up to n live values (a shorter/empty result is honest — the
// line simply has not arrived yet; the rolling trace pauses, it never
// fabricates samples). Reset() is a documented no-op: a live external
// stream has no "initial state" to return to.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    /// <summary>Tap parse mode.</summary>
    public enum SerialTapMode
    {
        /// <summary>One decimal number per line ("3.25", "-7", "1e-3").</summary>
        TextLine,

        /// <summary>One unsigned hex value per line ("0x1A", "FF", "1a").</summary>
        HexLine
    }

    /// <summary>
    /// Stateful line tap over the RX byte stream: bytes in, numeric
    /// samples out (bounded, newest kept). Feed and Drain may be called
    /// from different threads; the line assembly state is Feed-only.
    /// </summary>
    public sealed class SerialLineTap
    {
        private readonly SerialTapMode _mode;
        private readonly int _capacity;
        private readonly Queue<double> _values = new Queue<double>();
        private readonly object _gate = new object();

        private readonly StringBuilder _line = new StringBuilder(32);
        private int _lastEol = -1;   // -1 = previous byte was not a terminator

        /// <summary>Lines that produced a value.</summary>
        public long LinesParsed { get; private set; }

        /// <summary>Invalid/empty lines (counted, dropped).</summary>
        public long LinesSkipped { get; private set; }

        /// <summary>Values dropped after the buffer reached capacity.</summary>
        public long ValuesDropped { get; private set; }

        /// <summary>Total bytes fed.</summary>
        public long BytesFed { get; private set; }

        public SerialLineTap(SerialTapMode mode, int capacity)
        {
            if (capacity < 1) throw new ArgumentException("Capacity must be >= 1 (got " + capacity + ").");
            _mode = mode;
            _capacity = capacity;
        }

        /// <summary>Values currently queued.</summary>
        public int Pending
        {
            get { lock (_gate) { return _values.Count; } }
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
                    double? value = CompleteLine();
                    _lastEol = b;
                    if (value.HasValue)
                    {
                        lock (_gate)
                        {
                            if (_values.Count >= _capacity)
                            {
                                _values.Dequeue();
                                ValuesDropped++;
                            }
                            _values.Enqueue(value.Value);
                        }
                        LinesParsed++;
                    }
                    else
                    {
                        LinesSkipped++;
                    }
                }
                else
                {
                    _lastEol = -1;
                    _line.Append((char)b);
                }
            }
        }

        /// <summary>
        /// Remove and return up to max values, oldest first (may be
        /// shorter than requested — honest: fewer have arrived).
        /// </summary>
        public double[] Drain(int max)
        {
            if (max < 0) throw new ArgumentOutOfRangeException("max");
            lock (_gate)
            {
                int count = Math.Min(max, _values.Count);
                if (count == 0) return new double[0];
                var result = new double[count];
                for (int i = 0; i < count; i++) result[i] = _values.Dequeue();
                return result;
            }
        }

        /// <summary>Clear the buffer, the line state and every counter.</summary>
        public void Clear()
        {
            lock (_gate) _values.Clear();
            _line.Length = 0;
            _lastEol = -1;
            LinesParsed = 0;
            LinesSkipped = 0;
            ValuesDropped = 0;
            BytesFed = 0;
        }

        private double? CompleteLine()
        {
            try
            {
                for (int i = 0; i < _line.Length; i++)
                {
                    if (_line[i] > 127) return null;   // non-ASCII byte: invalid line
                }
                string text = _line.ToString().Trim();
                if (text.Length == 0) return null;

                if (_mode == SerialTapMode.TextLine)
                {
                    double value;
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    {
                        return null;
                    }
                    if (double.IsNaN(value) || double.IsInfinity(value)) return null;
                    return value;
                }

                string hex = text;
                if (hex.Length >= 2 && (hex[0] == '0') && (hex[1] == 'x' || hex[1] == 'X'))
                {
                    hex = hex.Substring(2);
                }
                if (hex.Length == 0) return null;
                for (int i = 0; i < hex.Length; i++)
                {
                    bool digit = (hex[i] >= '0' && hex[i] <= '9')
                                 || (hex[i] >= 'a' && hex[i] <= 'f')
                                 || (hex[i] >= 'A' && hex[i] <= 'F');
                    if (!digit) return null;   // unsigned digits only (no sign)
                }
                ulong parsed;
                if (!ulong.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsed))
                {
                    return null;
                }
                return parsed;
            }
            finally
            {
                _line.Length = 0;
            }
        }
    }

    /// <summary>
    /// Adapts a SerialLineTap to the scope's ISampleSource: Generate
    /// drains live values (up to count; possibly fewer or none).
    /// </summary>
    public sealed class SerialTapSource : ISampleSource
    {
        private readonly SerialLineTap _tap;

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public SerialTapSource(SerialLineTap tap, double sampleRateHz)
        {
            if (tap == null) throw new ArgumentNullException("tap");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            _tap = tap;
            SampleRateHz = sampleRateHz;
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            double[] values = _tap.Drain(count);
            SamplesEmitted += values.Length;
            return values;
        }

        /// <summary>
        /// Documented no-op: the tap is a live external stream — there is
        /// no initial state to return to (resetting must not eat the
        /// console's queued data).
        /// </summary>
        public void Reset()
        {
        }
    }
}
