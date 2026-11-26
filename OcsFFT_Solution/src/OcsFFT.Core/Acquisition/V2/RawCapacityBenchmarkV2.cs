using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawCapacityResultV2
    {
        public readonly double IngestAndStoreGbps,ReducerGbps;
        public readonly long IngestBytes,ReducerBytes,IngestAllocatedBytes,ReducerAllocatedBytes;
        public readonly int ProcessorCount;
        public readonly string Runtime;
        public readonly bool Avx2;
        public RawCapacityResultV2(double ingest,double reducer,long ingestBytes,long reducerBytes,long ingestAlloc,long reducerAlloc, bool avx2)
        { IngestAndStoreGbps=ingest;ReducerGbps=reducer;IngestBytes=ingestBytes;ReducerBytes=reducerBytes;
          IngestAllocatedBytes=ingestAlloc;ReducerAllocatedBytes=reducerAlloc;ProcessorCount=Environment.ProcessorCount;Runtime=RuntimeInformation.FrameworkDescription;Avx2=avx2; }
        public RawCapacityResultV2(double ingest,double reducer,long ingestBytes,long reducerBytes,long ingestAlloc,long reducerAlloc)
            : this(ingest,reducer,ingestBytes,reducerBytes,ingestAlloc,reducerAlloc, System.Runtime.Intrinsics.X86.Avx2.IsSupported) {}
        /// <summary>Only measured stages are compared; UNKNOWN is not a pass.
        /// linkBytesPerSecond is the selected raw input, not advertised PHY speed.</summary>
        public string Describe(long linkBytesPerSecond)
        {
            if(linkBytesPerSecond<0) throw new ArgumentOutOfRangeException("linkBytesPerSecond");
            double target=linkBytesPerSecond*1.5/1000000000.0;
            bool weak=linkBytesPerSecond>0 && (IngestAndStoreGbps<target || ReducerGbps<target);
            string avx2Note = Avx2 ? "avx2=on" : "avx2=off_scalar_fallback";
            string reducerNote = ReducerGbps >= 8.0 ? "reducer_8GBps=pass" : "reducer_8GBps=below_target";
            return string.Format(CultureInfo.InvariantCulture,
                "CAPACITY runtime={0} cpus={1} {2} ingest_store_GBps={3:F3} reducer_GBps={4:F3} {5} display=unknown recorder=unknown target_1.5x_GBps={6:F3} measured_below_target={7} overall=unverified allocations_thread_ingest={8} allocations_thread_reducer={9}",
                Runtime,ProcessorCount,avx2Note,IngestAndStoreGbps,ReducerGbps,reducerNote,target,linkBytesPerSecond==0?"unknown":(weak?"yes":"no"),IngestAllocatedBytes,ReducerAllocatedBytes);
        }
    }
    /// <summary>Optional bounded in-memory microbenchmark, no files/network.
    /// Exercises actual header parse+native-store copy and one channel's 64-code
    /// reducer independently. Tests hot reuse, not end-to-end sustained DRAM,
    /// parallel scaling, display, disk, transport or physical ADC performance.
    /// Call on a dedicated thread with consent to consume CPU and RAM; do not
    /// represent UNKNOWN stages as passed or run concurrently with acquisition.</summary>
    public static class RawCapacityBenchmarkV2
    {
        private sealed class ReducerVisitor : IRawSegmentVisitorV2
        {
            public readonly RawBlockStatsV2[] Blocks;
            public bool Valid=true;
            public ReducerVisitor(int count) { Blocks=new RawBlockStatsV2[(count+63)/64]; }
            public void Visit(FrameV2 frame, FrameContinuityResult continuity, ReadOnlySpan<byte> payload)
            { int written; Valid &= RawBlockReducerV2.Reduce(frame,payload,0,Blocks,out written)==RawReduceResultV2.Reduced && written==Blocks.Length; }
        }
        public static RawCapacityResultV2 Run(int bytesPerFrame, int millisecondsPerStage, byte bytesPerSample=1)
        {
            if(bytesPerFrame<64 || bytesPerFrame>16*1024*1024 || millisecondsPerStage<10 || millisecondsPerStage>10000 ||
                (bytesPerSample!=1 && bytesPerSample!=2) || bytesPerFrame%bytesPerSample!=0)
                throw new ArgumentOutOfRangeException("bytesPerFrame");
            int samples=bytesPerFrame/bytesPerSample; var payload=new byte[bytesPerFrame]; for(int i=0;i<bytesPerFrame;i++)payload[i]=unchecked((byte)(i*31));
            byte[] h=new byte[FrameV2.HeaderSize];h[0]=(byte)'E';h[1]=(byte)'N';h[2]=(byte)'F';h[3]=(byte)'2';h[4]=2;h[6]=bytesPerSample;h[7]=72;
            BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(8),1);BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(32),(uint)samples);
            BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(36),1);BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(40),1000000);
            BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(48),1);BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(64),(uint)bytesPerFrame);
            using(var store=new RawSegmentStoreV2(2,bytesPerFrame))
            {
                FrameV2 frame; ulong sequence=0,first=0; FrameContinuityResult continuity=default(FrameContinuityResult);
                for(int i=0;i<8;i++) {
                    BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(16),sequence++);BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(24),first);first+=(uint)samples;
                    if(!FrameV2.TryReadHeader(h,bytesPerFrame+72,out frame) || store.TryPublish(frame,continuity,payload)!=SegmentPublishResult.Published) throw new InvalidOperationException("Benchmark warmup failed.");
                }
                var watch=new Stopwatch();long bytes=0, before=GC.GetAllocatedBytesForCurrentThread(); watch.Start();
                do {
                    BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(16),sequence++);BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(24),first);first+=(uint)samples;
                    if(!FrameV2.TryReadHeader(h,bytesPerFrame+72,out frame) || store.TryPublish(frame,continuity,payload)!=SegmentPublishResult.Published) throw new InvalidOperationException("Benchmark ingest failed.");
                    bytes=checked(bytes+bytesPerFrame);
                } while(watch.ElapsedMilliseconds<millisecondsPerStage);
                watch.Stop();long ingestAlloc=GC.GetAllocatedBytesForCurrentThread()-before;double ingest=bytes/watch.Elapsed.TotalSeconds/1000000000.0;
                var reducer=new ReducerVisitor(samples);ulong last=sequence-1;
                for(int i=0;i<8;i++) if(store.TryVisit(last,reducer)!=SegmentReadResult.Read || !reducer.Valid)throw new InvalidOperationException("Benchmark reducer warmup failed.");
                long folded=0;watch.Reset();before=GC.GetAllocatedBytesForCurrentThread();watch.Start();
                do { if(store.TryVisit(last,reducer)!=SegmentReadResult.Read || !reducer.Valid)throw new InvalidOperationException("Benchmark reducer failed.");folded=checked(folded+bytesPerFrame); }
                while(watch.ElapsedMilliseconds<millisecondsPerStage);
                watch.Stop();long reduceAlloc=GC.GetAllocatedBytesForCurrentThread()-before;double reduced=folded/watch.Elapsed.TotalSeconds/1000000000.0;
                return new RawCapacityResultV2(ingest,reduced,bytes,folded,ingestAlloc,reduceAlloc, Avx2.IsSupported);
            }
        }
    }
}
