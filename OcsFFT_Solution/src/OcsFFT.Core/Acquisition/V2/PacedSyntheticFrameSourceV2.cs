using System;
using System.Diagnostics;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Finite synthetic counter source paced to wall-clock rate for an
    /// interactive preview. Not a device emulator, throughput benchmark, or
    /// evidence of sustained hardware performance. One reading thread; Stop is
    /// safe from another thread and interrupts pacing. Owns no files/sockets.</summary>
    public sealed class PacedSyntheticFrameSourceV2 : IFrameSourceV2, IDisposable
    {
        private readonly SyntheticFrameSourceV2 _source;
        private readonly ManualResetEvent _stop=new ManualResetEvent(false);
        private readonly Stopwatch _clock=Stopwatch.StartNew();
        private readonly ulong _first,_num,_den;
        private ulong _next;
        private int _disposed;
        public PacedSyntheticFrameSourceV2(ulong streamId,ulong firstSequence,ulong firstSample,ulong count,uint frameSamples,uint mask,byte width,ulong num,ulong den)
        {
            _source=new SyntheticFrameSourceV2(streamId,firstSequence,firstSample,count,frameSamples,mask,width,num,den);
            _first=firstSample;_next=firstSample;_num=num;_den=den;
        }
        public bool ReadNext(out FrameV2 frame,out ReadOnlyMemory<byte> payload)
        {
            frame=default(FrameV2);payload=default(ReadOnlyMemory<byte>);
            if(Volatile.Read(ref _disposed)!=0)throw new ObjectDisposedException("PacedSyntheticFrameSourceV2");
            double dueSeconds=(double)(_next-_first)*(double)_den/(double)_num;
            while(true)
            {
                double left=dueSeconds-_clock.Elapsed.TotalSeconds;
                if(left<=0)break;
                int wait=(int)Math.Min(1000.0,Math.Max(1.0,Math.Ceiling(left*1000.0)));
                if(_stop.WaitOne(wait))return false;
            }
            if(_stop.WaitOne(0))return false;
            bool has=_source.ReadNext(out frame,out payload);
            if(has)_next=frame.FirstSample+frame.Count;
            return has;
        }
        /// <summary>Stop first, join the reading thread, then Dispose.</summary>
        public void Stop() { if(Volatile.Read(ref _disposed)==0)_stop.Set(); }
        public void Dispose() { if(Interlocked.Exchange(ref _disposed,1)==0)_stop.Dispose(); }
    }
}
