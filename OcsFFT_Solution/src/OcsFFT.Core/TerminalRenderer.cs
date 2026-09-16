// =====================================================================
// ENF OcsFFT — Core / TerminalRenderer.cs
// ---------------------------------------------------------------------------
// Stateful chunk → text renderer shared by the live view and the exporters.
// Ported from serial_console/core/terminal_buffer.py (TerminalRenderer).
//
// Statefulness matters for two reasons:
//
//   * a timestamp must be inserted at the *start of a line*, and a chunk very
//     often stops in the middle of one — the naive "prefix every line of
//     every chunk" approach produces stamps in the middle of sentences;
//   * when the direction changes mid-line (a TX echo landing inside a partial
//     RX line) a break is inserted so the two never run together.
//
// Because the live view and a full re-render use the same class, toggling
// Hex or Timestamp reproduces byte-for-byte what streaming would have shown.
//
// Output model: a flat list of RenderSegments. Each segment belongs to one
// direction and may or may not end the current line — the UI maps segments
// to coloured runs and line ends to paragraphs, and exporters simply join
// the text.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core
{
    /// <summary>A rendered piece of terminal text.</summary>
    public sealed class RenderSegment
    {
        public Direction Direction;
        /// <summary>True for timestamp prefixes (rendered in the accent-gray style).</summary>
        public bool IsTimestamp;
        public string Text;
        /// <summary>True when this segment terminates the current output line.</summary>
        public bool EndLine;

        public RenderSegment(Direction direction, string text, bool isTimestamp, bool endLine)
        {
            Direction = direction;
            Text = text ?? string.Empty;
            IsTimestamp = isTimestamp;
            EndLine = endLine;
        }
    }

    /// <summary>Rendering options shared by the view and the exporters.</summary>
    public sealed class RenderOptions
    {
        public DisplayMode DisplayMode = DisplayMode.Ascii;
        public bool ShowTimestamp;
        public string Encoding = "utf-8";
        public int HexBytesPerLine = 16;
        public bool TimestampLocal = true;
    }

    public sealed class TerminalRenderer
    {
        private readonly RenderOptions _options;
        private bool _atLineStart = true;
        private Direction? _lastDirection;
        private readonly Dictionary<Direction, StreamDecoder> _decoders =
            new Dictionary<Direction, StreamDecoder>();

        public TerminalRenderer(RenderOptions options)
        {
            _options = options ?? new RenderOptions();
        }

        /// <summary>True when the renderer sits at column 0 of a fresh line.</summary>
        public bool AtLineStart
        {
            get { return _atLineStart; }
        }

        public void Reset()
        {
            _atLineStart = true;
            _lastDirection = null;
            _decoders.Clear();
        }

        private StreamDecoder DecoderFor(Direction direction)
        {
            StreamDecoder decoder;
            if (!_decoders.TryGetValue(direction, out decoder))
            {
                decoder = new StreamDecoder(_options.Encoding);
                _decoders[direction] = decoder;
            }
            return decoder;
        }

        // ------------------------------------------------------------------
        /// <summary>Render one chunk into zero or more segments.</summary>
        public List<RenderSegment> RenderChunk(TerminalChunk chunk)
        {
            var segments = new List<RenderSegment>();
            if (chunk == null) return segments;

            if (_lastDirection.HasValue && chunk.Direction != _lastDirection.Value && !_atLineStart)
            {
                // A direction switch mid-line would splice TX into an unfinished
                // RX line; break first so the two stay visually distinct.
                segments.Add(new RenderSegment(_lastDirection.Value, string.Empty, false, true));
                _atLineStart = true;
            }
            _lastDirection = chunk.Direction;

            if (chunk.Direction == Direction.Info || chunk.Direction == Direction.Error)
            {
                // Locally generated text: always complete, never partial chars.
                RenderLineOriented(segments, chunk.Direction, chunk.Text ?? string.Empty, chunk.TimestampUtc);
            }
            else if (_options.DisplayMode == DisplayMode.Hex)
            {
                RenderBlock(segments, chunk.Direction, Codec.FormatHex(chunk.Data), chunk.TimestampUtc);
            }
            else if (_options.DisplayMode == DisplayMode.Both)
            {
                RenderBlock(segments, chunk.Direction,
                    Codec.FormatHexDump(chunk.Data, _options.HexBytesPerLine), chunk.TimestampUtc);
            }
            else
            {
                string decoded = DecoderFor(chunk.Direction).Decode(chunk.Data, chunk.Data == null ? 0 : chunk.Data.Length);
                RenderLineOriented(segments, chunk.Direction, decoded, chunk.TimestampUtc);
            }
            return segments;
        }

        // ------------------------------------------------------------------
        /// <summary>Render many chunks (full re-render / export).</summary>
        public List<RenderSegment> RenderChunks(IEnumerable<TerminalChunk> chunks)
        {
            var segments = new List<RenderSegment>();
            foreach (TerminalChunk chunk in chunks)
            {
                segments.AddRange(RenderChunk(chunk));
            }
            return segments;
        }

        /// <summary>Join segments into plain text (exporters, tests).</summary>
        public static string ToPlainText(IEnumerable<RenderSegment> segments)
        {
            var sb = new StringBuilder();
            foreach (RenderSegment segment in segments)
            {
                sb.Append(segment.Text);
                if (segment.EndLine) sb.Append('\n');
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // Line-oriented (ASCII) rendering
        // ------------------------------------------------------------------
        private void RenderLineOriented(List<RenderSegment> segments, Direction direction, string text, DateTime timestampUtc)
        {
            if (string.IsNullOrEmpty(text))
            {
                // Nothing to show for this chunk — but still record that this
                // direction has been seen so later breaks are inserted correctly.
                return;
            }

            List<string> lines = Codec.SplitLinesKeepEnds(text);
            bool lastEndedWithNewline = false;
            foreach (string line in lines)
            {
                bool hasNewline = line.Length > 0 && (line[line.Length - 1] == '\n' || line[line.Length - 1] == '\r');
                string body = hasNewline ? line.Substring(0, line.Length - TrailingTerminatorLength(line)) : line;

                if (_atLineStart && _options.ShowTimestamp)
                {
                    segments.Add(new RenderSegment(direction, FormatTimestamp(timestampUtc), true, false));
                }

                if (body.Length > 0)
                {
                    segments.Add(new RenderSegment(direction, body, false, hasNewline));
                    _atLineStart = false;
                }
                lastEndedWithNewline = hasNewline;
                if (hasNewline)
                {
                    _atLineStart = true;
                    // Edge case: a lone timestamp with no body still needs a
                    // line terminator so the next line starts on its own row.
                    if (body.Length == 0)
                    {
                        segments.Add(new RenderSegment(direction, string.Empty, false, true));
                    }
                }
            }
            // A chunk that did not end on a newline leaves the line open.
            _atLineStart = _atLineStart || lastEndedWithNewline;
        }

        private static int TrailingTerminatorLength(string line)
        {
            char last = line[line.Length - 1];
            if (last == '\n')
            {
                return (line.Length >= 2 && line[line.Length - 2] == '\r') ? 2 : 1;
            }
            return 1; // lone '\r'
        }

        // ------------------------------------------------------------------
        // Block (Hex / Hex+ASCII) rendering
        // ------------------------------------------------------------------
        private void RenderBlock(List<RenderSegment> segments, Direction direction, string block, DateTime timestampUtc)
        {
            if (string.IsNullOrEmpty(block)) return;

            string[] lines = block.Split('\n');
            bool first = true;
            foreach (string line in lines)
            {
                if (line.Length == 0) continue; // trailing newline of the block
                if (first && _atLineStart && _options.ShowTimestamp)
                {
                    segments.Add(new RenderSegment(direction, FormatTimestamp(timestampUtc), true, false));
                }
                first = false;
                segments.Add(new RenderSegment(direction, line, false, true));
                _atLineStart = true;
            }
        }

        // ------------------------------------------------------------------
        /// <summary>Format a chunk timestamp as "HH:mm:ss.fff" (local) or ISO.</summary>
        public static string FormatTimestamp(DateTime timestampUtc, bool iso = false)
        {
            DateTime local = timestampUtc.ToLocalTime();
            return iso
                ? local.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture)
                : local.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        }
    }
}
