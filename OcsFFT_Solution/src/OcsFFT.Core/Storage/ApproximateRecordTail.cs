using System;
using System.Collections.Generic;
using System.Threading;

namespace Enf.OcsFFT.Core.Storage
{
    /// <summary>A bounded, display-only suffix of an ENFDEEP2 file. Indices,
    /// gaps, time and capture completeness are never certified by this type.
    /// Each segment is contiguous only on the file's approximate grid.</summary>
    public sealed class ApproximateRecordTail
    {
        public sealed class Segment
        {
            public long StartIndex { get; internal set; }
            public double[] Values { get; internal set; }
            public int Offset { get; internal set; }
            public int Count { get; internal set; }
        }

        public sealed class Channel
        {
            public int Ordinal { get; internal set; }
            public Segment[] Segments { get; internal set; }
            public long TotalSamples { get; internal set; }
        }

        public Channel[] Channels { get; private set; }
        public long TotalSamples { get; private set; }
        private ApproximateRecordTail() { }

        private sealed class Buffer
        {
            public readonly double[] Values;
            public readonly long[] Indices;
            public int Count, Next;
            public long Total, End;
            public bool HasEnd;
            public Buffer(int capacity) { Values = new double[capacity]; Indices = new long[capacity]; }
        }

        /// <summary>Scans once; uses fixed circular sample/index buffers per channel. Refuses non-monotonic/negative indices and out-of-range
        /// channels rather than drawing overlaps as trustworthy data. A file
        /// without a closing trailer may still be previewed, never certified.</summary>
        public static ApproximateRecordTail Load(string path, int limitPerChannel, CancellationToken cancel)
        {
            if (limitPerChannel < 1 || limitPerChannel > 1000000) throw new ArgumentOutOfRangeException("limitPerChannel");
            const int MaxChannels = 16;
            var buffers = new Buffer[MaxChannels];
            cancel.ThrowIfCancellationRequested();
            long total = DeepRecordStream.ReadApproximateChunks(path, delegate(int ch, long start, double[] data, int count)
            {
                cancel.ThrowIfCancellationRequested();
                if (ch < 0 || ch >= MaxChannels || start < 0 || start > long.MaxValue - count)
                    throw new System.IO.InvalidDataException("Invalid channel or sample index in approximate record.");
                Buffer buffer = buffers[ch];
                if (buffer == null) buffers[ch] = buffer = new Buffer(limitPerChannel);
                if (buffer.HasEnd && start < buffer.End)
                    throw new System.IO.InvalidDataException("Overlapping or out-of-order approximate record chunks.");
                if (buffer.Total > long.MaxValue - count) throw new System.IO.InvalidDataException("Sample count overflow.");
                buffer.Total += count;
                buffer.End = start + count; buffer.HasEnd = true;
                int take = Math.Min(count, limitPerChannel);
                int sourceOffset = count - take;
                int part = Math.Min(take, limitPerChannel - buffer.Next);
                Array.Copy(data, sourceOffset, buffer.Values, buffer.Next, part);
                if (part < take) Array.Copy(data, sourceOffset + part, buffer.Values, 0, take - part);
                long first = start + sourceOffset;
                for (int i = 0; i < take; i++)
                {
                    int slot = buffer.Next + i;
                    if (slot >= limitPerChannel) slot -= limitPerChannel;
                    buffer.Indices[slot] = first + i;
                }
                buffer.Next = (buffer.Next + take) % limitPerChannel;
                buffer.Count = (int)Math.Min((long)limitPerChannel, (long)buffer.Count + take);
            });
            cancel.ThrowIfCancellationRequested();
            var channels = new List<Channel>();
            for (int i = 0; i < buffers.Length; i++)
            {
                Buffer buffer = buffers[i];
                if (buffer == null) continue;
                var samples = new double[buffer.Count];
                var segments = new List<Segment>();
                int oldest = buffer.Count == limitPerChannel ? buffer.Next : 0;
                long previous = -1;
                for (int j = 0; j < buffer.Count; j++)
                {
                    int slot = oldest + j;
                    if (slot >= limitPerChannel) slot -= limitPerChannel;
                    long index = buffer.Indices[slot];
                    samples[j] = buffer.Values[slot];
                    if (j == 0 || index != previous + 1)
                        segments.Add(new Segment { StartIndex = index, Values = samples, Offset = j, Count = 1 });
                    else segments[segments.Count - 1].Count++;
                    previous = index;
                }
                channels.Add(new Channel { Ordinal = i, Segments = segments.ToArray(), TotalSamples = buffer.Total });
            }
            return new ApproximateRecordTail { Channels = channels.ToArray(), TotalSamples = total };
        }
    }
}
