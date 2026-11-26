using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawPyramidCapacityResultV2
    {
        public readonly double GigabytesPerSecond,ElapsedSeconds;
        public readonly long Bytes,CoordinatorAllocatedBytes,Frames;
        public readonly int Channels,Workers,SamplesPerChannel;
        public RawPyramidCapacityResultV2(double rate,double seconds,long bytes,long allocated,long frames,int channels,int workers,int samples)
        {GigabytesPerSecond=rate;ElapsedSeconds=seconds;Bytes=bytes;CoordinatorAllocatedBytes=allocated;Frames=frames;Channels=channels;Workers=workers;SamplesPerChannel=samples;}
        /// <summary>Comparison is limited to this isolated stage, not the entire
        /// acquisition system. A measurement above the target is not a pass.</summary>
        public string Describe(long linkBytesPerSecond)
        {
            if(linkBytesPerSecond<0)throw new ArgumentOutOfRangeException("linkBytesPerSecond");
            double target=linkBytesPerSecond*1.5/1000000000.0;
            string below=linkBytesPerSecond==0?"unknown":(GigabytesPerSecond<target?"yes":"no");
            return string.Format(CultureInfo.InvariantCulture,
                "PYRAMID_MICRO copy_plus_owned_reduction_GBps={0:F3} target_1.5x_GBps={1:F3} measured_below_target={2} channels={3} workers={4} frames={5} seconds={6:F2} coordinator_alloc_bytes={7} samples_per_channel={8} payload_bytes={9} hot_reuse=yes other_threads=unmeasured end_to_end=unverified",
                GigabytesPerSecond,target,below,Channels,Workers,Frames,ElapsedSeconds,CoordinatorAllocatedBytes,SamplesPerChannel,Frames==0?0:Bytes/Frames);
        }
    }
    /// <summary>Bounded, caller-initiated hot-cache benchmark of the actual
    /// frame-local parallel pyramid with one managed input block copy and
    /// ownership exchange. No file, network or board is accessed. It is not
    /// a measurement of native-store copy, sustained DRAM, concurrent UI,
    /// recorder, transport, physical source, or end-to-end capacity. The
    /// coordinator allocation count excludes reducer worker threads.</summary>
    public static class RawPyramidCapacityBenchmarkV2
    {
        public static RawPyramidCapacityResultV2 Run(int segmentBytes,int milliseconds,byte width,int channels,int workers)
        {
            if(segmentBytes<64 || segmentBytes>4*1024*1024 || milliseconds<10 || milliseconds>10000 ||
                (width!=1 && width!=2) || channels<1 || channels>32 || workers<1 || workers>32)
                throw new ArgumentOutOfRangeException("Invalid pyramid benchmark configuration.");
            int samples=segmentBytes/(channels*width);
            samples-=samples%64;
            if(samples<64)throw new ArgumentException("Segment must hold at least 64 samples per channel.");
            int length=checked(samples*channels*width),planeBytes=checked(samples*width);
            uint mask=channels==32?uint.MaxValue:(1u<<channels)-1u;
            var request=new FrameRequestV2(mask,width,(uint)(segmentBytes+FrameV2.HeaderSize),1000000,1);
            var descriptor=new FrameSessionDescriptorV2(request,1,0,0,0);
            byte[] input=new byte[segmentBytes],buffer=new byte[segmentBytes],header=new byte[FrameV2.HeaderSize];
            for(int ch=0;ch<channels;ch++)for(int i=0;i<samples;i++)
            {
                int offset=ch*planeBytes+i*width;
                if(width==1)input[offset]=unchecked((byte)((i*31L+ch*17)%199-99));
                else BinaryPrimitives.WriteInt16LittleEndian(input.AsSpan(offset,2),unchecked((short)((i*313L+ch*173)%60001-30000)));
            }
            header[0]=(byte)'E';header[1]=(byte)'N';header[2]=(byte)'F';header[3]=(byte)'2';header[4]=2;header[6]=width;header[7]=FrameV2.HeaderSize;
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8),1);BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(32),(uint)samples);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(36),mask);BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(40),1000000);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(48),1);BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(64),(uint)length);
            using(var reduced=new RawReducedStoreV2(descriptor,2,segmentBytes,samples,workers))
            {
                ulong seq=0,first=0;FrameV2 frame=default(FrameV2);FrameContinuityResult continuity=default(FrameContinuityResult);
                for(int warm=0;warm<8;warm++)Step(reduced,header,input,ref buffer,length,samples,continuity,ref seq,ref first,out frame);
                var watch=new Stopwatch();long frames=0,bytes=0,before=GC.GetAllocatedBytesForCurrentThread();watch.Start();
                do {
                    Step(reduced,header,input,ref buffer,length,samples,continuity,ref seq,ref first,out frame);
                    frames=checked(frames+1);bytes=checked(bytes+length);
                } while(watch.ElapsedMilliseconds<milliseconds);
                watch.Stop();long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
                double seconds=watch.Elapsed.TotalSeconds;
                Verify(reduced,frame,input,planeBytes,width,channels);
                return new RawPyramidCapacityResultV2(bytes/seconds/1000000000.0,seconds,bytes,allocated,frames,channels,Math.Min(channels,workers),samples);
            }
        }
        private static void Step(RawReducedStoreV2 reduced,byte[] header,byte[] input,ref byte[] buffer,int length,int samples,
            FrameContinuityResult continuity,ref ulong seq,ref ulong first,out FrameV2 frame)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(16),seq);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(24),first);
            if(!FrameV2.TryReadHeader(header,FrameV2.HeaderSize+input.Length,out frame))throw new InvalidOperationException("Invalid benchmark frame.");
            input.AsSpan(0,length).CopyTo(buffer);
            reduced.ConsumeOwned(frame,continuity,first,0,ref buffer,length);
            seq=checked(seq+1);first=checked(first+(uint)samples);
        }
        private static void Verify(RawReducedStoreV2 reduced,FrameV2 frame,byte[] input,int planeBytes,byte width,int channels)
        {
            var view=new RawReducedDisplayV2(frame.ChannelMask,16);
            if(!reduced.TryBuild(view,frame.Sequence,frame.Sequence,frame.FirstSample,frame.FirstSample+frame.Count,16))
                throw new InvalidOperationException("Pyramid benchmark query failed.");
            if(view.Count!=16 || view.Channels.Length!=channels)throw new InvalidOperationException("Incomplete pyramid benchmark query.");
            for(int ch=0;ch<channels;ch++)for(int i=0;i<view.Count;i++)
            {
                var b=view.Buckets[ch][i];short min=short.MaxValue,max=short.MinValue;long sum=0;ulong squares=0;
                int first=checked((int)(b.First-frame.FirstSample)),end=checked((int)(b.End-frame.FirstSample));
                if(view.Channels[ch]!=ch || first!=(long)frame.Count*i/16 || end!=(long)frame.Count*(i+1)/16)
                    throw new InvalidOperationException("Pyramid benchmark coverage failed.");
                for(int j=first;j<end;j++)
                {
                    int offset=ch*planeBytes+j*width;
                    short value=width==1?unchecked((sbyte)input[offset]):BinaryPrimitives.ReadInt16LittleEndian(input.AsSpan(offset,2));
                    if(value<min)min=value;if(value>max)max=value;sum+=value;squares+=(ulong)((long)value*value);
                }
                if(b.HasGap || b.Count!=end-first || b.Min!=min || b.Max!=max || b.Sum!=sum || b.SumSquares!=squares)
                    throw new InvalidOperationException("Pyramid benchmark verification failed.");
            }
        }
    }
}
