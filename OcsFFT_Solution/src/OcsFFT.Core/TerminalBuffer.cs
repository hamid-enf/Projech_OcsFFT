// =====================================================================
// ENF OcsFFT — Core / TerminalBuffer.cs
// ---------------------------------------------------------------------------
// The chunk store that is the *source of truth* for the terminal — not the
// RichTextBox. It stores (direction, bytes, timestamp) chunks, so switching
// to hex, toggling timestamps or exporting to CSV re-renders from real data
// rather than scraping the widget. Ported from
// serial_console/core/terminal_buffer.py.
//
// Two independent flood guards apply downstream of this store:
//   * a byte budget (the 1–50 MB user setting) enforced here, and
//   * a hard paragraph cap on the widget itself (TerminalView).
// The display adapts; the capture never does.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Text;

namespace Enf.OcsFFT.Core
{
    /// <summary>Origin + payload of one terminal entry.</summary>
    public sealed class TerminalChunk
    {
        public Direction Direction;
        /// <summary>Raw bytes (RX/TX). Null for local text chunks.</summary>
        public byte[] Data;
        /// <summary>Local text (INFO/ERROR). Null for byte chunks.</summary>
        public string Text;
        /// <summary>UTC capture time.</summary>
        public DateTime TimestampUtc;

        /// <summary>R111 (S17d3-01): the buffer's monotonic append
        /// stamp — a reader keeps the last version it saw and fetches
        /// ONLY the newer chunks (the O(new) read; the old full-
        /// snapshot-and-redecode loop paid the whole history every
        /// poll).</summary>
        public long Version;

        public long ByteLength
        {
            get { return Data == null ? 0 : Data.Length; }
        }
    }

    /// <summary>Thread-safe, byte-budgeted chunk store.</summary>
    public sealed class TerminalBuffer
    {
        /// <summary>
        /// Floor for ByteBudget: the user setting range is 1-50 MB, and a
        /// budget below this floor is clamped up (a tiny budget would drop
        /// whole chunks on every append and make the terminal useless).
        /// </summary>
        public const long MinimumByteBudget = 64 * 1024;

        private readonly object _lock = new object();
        private readonly List<TerminalChunk> _chunks = new List<TerminalChunk>(256);
        private long _bytes;
        private long _byteBudget = 5L * 1024 * 1024;
        private long _droppedChunks;
        private long _droppedBytes;

        public long ByteBudget
        {
            get { lock (_lock) { return _byteBudget; } }
            set
            {
                lock (_lock)
                {
                    _byteBudget = Math.Max(MinimumByteBudget, value);
                    TrimLocked();
                }
            }
        }

        public long TotalBytes
        {
            get { lock (_lock) { return _bytes; } }
        }

        public int ChunkCount
        {
            get { lock (_lock) { return _chunks.Count; } }
        }

        public long DroppedChunks
        {
            get { lock (_lock) { return _droppedChunks; } }
        }

        public long DroppedBytes
        {
            get { lock (_lock) { return _droppedBytes; } }
        }


        /// <summary>Append a byte-carrying chunk (RX or TX). Returns the chunk.</summary>
        public TerminalChunk Append(Direction direction, byte[] data, int count)
        {
            if (data == null || count <= 0) return null;
            var copy = new byte[count];
            Buffer.BlockCopy(data, 0, copy, 0, count);
            var chunk = new TerminalChunk
            {
                Direction = direction,
                Data = copy,
                TimestampUtc = DateTime.UtcNow
            };
            lock (_lock)
            {
                chunk.Version = ++_version;
                _chunks.Add(chunk);
                _bytes += count;
                TrimLocked();
            }
            return chunk;
        }

        /// <summary>Append a local text chunk (INFO or ERROR).</summary>
        public TerminalChunk AppendText(Direction direction, string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var chunk = new TerminalChunk
            {
                Direction = direction,
                Text = text,
                TimestampUtc = DateTime.UtcNow
            };
            lock (_lock)
            {
                chunk.Version = ++_version;
                _chunks.Add(chunk);
            }
            return chunk;
        }

        public void Clear()
        {
            lock (_lock)
            {
                _chunks.Clear();
                _bytes = 0;
                _droppedChunks = 0;
                _droppedBytes = 0;
            }
        }

        /// <summary>
        /// Copy the current chunks under the lock. The caller receives live
        /// references; treat them as immutable.
        /// </summary>
        private long _version;   // R111: the monotonic append stamp

        /// <summary>R111 (S17d3-01): the cursored read — only the
        /// chunks stamped ABOVE afterVersion, in order, with the new
        /// high-water mark. A reader that keeps its cursor pays work
        /// proportional to the NEW chunks, never the history (head
        /// trims do not disturb it — versions only grow).</summary>
        public List<TerminalChunk> SnapshotAfterVersion(long afterVersion, out long newVersion)
        {
            var fresh = new List<TerminalChunk>();
            lock (_lock)
            {
                for (int i = _chunks.Count - 1; i >= 0; i--)
                {
                    if (_chunks[i].Version <= afterVersion) break;   // ordered: nothing older follows
                    fresh.Add(_chunks[i]);
                }
                fresh.Reverse();
                newVersion = _version;
            }
            return fresh;
        }

        public List<TerminalChunk> Snapshot()
        {
            lock (_lock)
            {
                return new List<TerminalChunk>(_chunks);
            }
        }

        /// <summary>
        /// The newest chunks, spending at most <paramref name="maxBytes"/> of
        /// byte payload — used for bounded re-renders of huge sessions.
        /// Also returns how many old chunks were skipped.
        /// </summary>
        public List<TerminalChunk> Tail(long maxBytes, out long skippedBytes)
        {
            lock (_lock)
            {
                var tail = new List<TerminalChunk>();
                long budget = maxBytes;
                long skipped = 0;
                for (int i = _chunks.Count - 1; i >= 0; i--)
                {
                    TerminalChunk c = _chunks[i];
                    long len = c.Data == null ? c.Text == null ? 0 : Encoding.UTF8.GetByteCount(c.Text) : c.Data.Length;
                    if (budget < 0) // already spent everything
                    {
                        skipped += len;
                        continue;
                    }
                    tail.Add(c);
                    budget -= len;
                }
                tail.Reverse();
                skippedBytes = skipped;
                return tail;
            }
        }

        /// <summary>All raw RX/TX bytes concatenated, in order (for binary export).</summary>
        public byte[] ToRawBytes()
        {
            lock (_lock)
            {
                long total = 0;
                foreach (TerminalChunk c in _chunks)
                {
                    if (c.Data != null) total += c.Data.Length;
                }
                if (total == 0) return new byte[0];
                if (total > int.MaxValue) total = int.MaxValue;

                var raw = new byte[total];
                int offset = 0;
                foreach (TerminalChunk c in _chunks)
                {
                    if (c.Data == null) continue;
                    int take = (int)Math.Min(c.Data.Length, total - offset);
                    if (take <= 0) break;
                    Buffer.BlockCopy(c.Data, 0, raw, offset, take);
                    offset += take;
                }
                return raw;
            }
        }

        /// <summary>Drop whole chunks from the oldest end until under budget.</summary>
        private void TrimLocked()
        {
            int dropFrom = 0;
            long bytes = _bytes;
            while (dropFrom < _chunks.Count && bytes > _byteBudget)
            {
                TerminalChunk c = _chunks[dropFrom];
                long len = c.Data == null ? 0 : c.Data.Length;
                bytes -= len;
                _droppedBytes += len;
                dropFrom++;
            }
            if (dropFrom > 0)
            {
                _chunks.RemoveRange(0, dropFrom);
                _droppedChunks += dropFrom;
                _bytes = bytes;
            }
        }
    }
}
