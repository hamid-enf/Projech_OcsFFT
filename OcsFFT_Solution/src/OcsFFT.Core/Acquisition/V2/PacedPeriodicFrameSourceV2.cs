using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Bounded in-process render-load source, not an ADC or counter
    /// integrity source. It repeats a prebuilt periodic signed-code waveform;
    /// full frames of at least one period reuse the same raw bytes with no
    /// per-sample synthesis or copying. Short low-rate frames use block copies. Sequence and G are still advanced for each frame. Target rate
    /// is a pacing request, not evidence that it was achieved. One reader;
    /// Stop interrupts pacing. No files, sockets or hardware are used.</summary>
    public sealed class PacedPeriodicFrameSourceV2 : IFrameSourceV2, IDisposable
    {
        public const int Period=512;
        private readonly byte[] _header,_payload;
        private readonly byte[][] _shortTiles;
        private readonly ManualResetEvent _stop;
        private readonly Stopwatch _clock=new Stopwatch();
        private readonly ulong _end,_rate;
        private readonly uint _frameSamples;
        private readonly byte _width;
        private readonly int _channels;
        private ulong _next,_sequence,_completed;
        private long _startTicks;
        private int _disposed;
        /// <summary>How far the generated synthetic G trails wall-clock pacing.
        /// It is approximate, not data loss or a physical acquisition count.</summary>
        public double PaceDebtSamples
        {
            get
            {
                long start=Volatile.Read(ref _startTicks);if(start==0)return 0;
                double expected=Math.Min((double)_end,((double)(Stopwatch.GetTimestamp()-start)/Stopwatch.Frequency)*_rate);
                return Math.Max(0,expected-Volatile.Read(ref _completed));
            }
        }
        public static short ExpectedCode(ulong index,int channel,byte width)
        {
            if(channel<0 || channel>=32 || (width!=1 && width!=2))throw new ArgumentOutOfRangeException();
            int phase=(int)((index+(ulong)(channel*128+(channel/4)*17))%Period);
            int triangular=phase<256 ? phase : 511-phase;
            int code=(triangular*240/255)-120;
            return width==1 ? (short)code : (short)(code*240);
        }
        public PacedPeriodicFrameSourceV2(ulong sampleCount,uint frameSamples,byte width,ulong rate,int channels=2)
        {
            if(channels<1 || channels>32 || sampleCount==0 || frameSamples==0 || (frameSamples>=Period && frameSamples%Period!=0) || (width!=1 && width!=2) || rate==0 ||
                (ulong)frameSamples*(uint)channels*width>int.MaxValue-FrameV2.HeaderSize)throw new ArgumentException("Invalid periodic synthetic source configuration.");
            _end=sampleCount;_frameSamples=frameSamples;_width=width;_rate=rate;_channels=channels;_stop=new ManualResetEvent(false);
            _header=new byte[FrameV2.HeaderSize];_payload=new byte[checked((int)frameSamples*channels*width)];
            _header[0]=(byte)'E';_header[1]=(byte)'N';_header[2]=(byte)'F';_header[3]=(byte)'2';
            _header[4]=2;_header[6]=width;_header[7]=FrameV2.HeaderSize;
            BinaryPrimitives.WriteUInt64LittleEndian(_header.AsSpan(8),1);
            BinaryPrimitives.WriteUInt32LittleEndian(_header.AsSpan(36),channels==32 ? uint.MaxValue : (1u<<channels)-1u);
            BinaryPrimitives.WriteUInt64LittleEndian(_header.AsSpan(40),rate);
            BinaryPrimitives.WriteUInt64LittleEndian(_header.AsSpan(48),1);
            for(int ch=0;ch<channels;ch++)for(int i=0;i<(int)frameSamples;i++)
            {
                short v=ExpectedCode((ulong)i,ch,width);int off=checked((ch*(int)frameSamples+i)*width);
                if(width==1)_payload[off]=unchecked((byte)v);
                else BinaryPrimitives.WriteInt16LittleEndian(_payload.AsSpan(off,2),v);
            }
            // Low-rate frames may be smaller than one period. A doubled tile
            // permits contiguous block copies for any phase, without a sample
            // loop per frame. Full-size frames remain completely reusable.
            if(frameSamples<Period)
            {
                _shortTiles=new byte[channels][];
                for(int ch=0;ch<channels;ch++)
                {
                    _shortTiles[ch]=new byte[Period*2*width];
                    for(int i=0;i<Period*2;i++)
                    {
                        short v=ExpectedCode((ulong)i,ch,width);int off=i*width;
                        if(width==1)_shortTiles[ch][off]=unchecked((byte)v);
                        else BinaryPrimitives.WriteInt16LittleEndian(_shortTiles[ch].AsSpan(off,2),v);
                    }
                }
            }
        }
        public bool ReadNext(out FrameV2 frame,out ReadOnlyMemory<byte> payload)
        {
            frame=default(FrameV2);payload=default(ReadOnlyMemory<byte>);
            if(Volatile.Read(ref _disposed)!=0)throw new ObjectDisposedException("PacedPeriodicFrameSourceV2");
            if(!_clock.IsRunning) {_clock.Start();Volatile.Write(ref _startTicks,Stopwatch.GetTimestamp());}
            if(_next==_end || _stop.WaitOne(0))return false;
            double due=(double)_next/_rate;
            while(true)
            {
                double left=due-_clock.Elapsed.TotalSeconds;if(left<=0)break;
                int wait=(int)Math.Min(1000.0,Math.Max(1.0,Math.Ceiling(left*1000.0)));
                if(_stop.WaitOne(wait))return false;
            }
            if(_stop.WaitOne(0))return false;
            uint count=(uint)Math.Min((ulong)_frameSamples,_end-_next);
            int planeBytes=checked((int)count*_width),length=checked(planeBytes*_channels);
            if(_shortTiles!=null)
            {
                int phase=(int)(_next%Period)*_width;
                for(int ch=0;ch<_channels;ch++)
                    _shortTiles[ch].AsSpan(phase,planeBytes).CopyTo(_payload.AsSpan(ch*planeBytes,planeBytes));
            }
            else if(count!=_frameSamples)
                for(int ch=1;ch<_channels;ch++)
                    _payload.AsSpan(checked(ch*(int)_frameSamples*_width),planeBytes).CopyTo(_payload.AsSpan(ch*planeBytes,planeBytes));
            BinaryPrimitives.WriteUInt64LittleEndian(_header.AsSpan(16),_sequence);
            BinaryPrimitives.WriteUInt64LittleEndian(_header.AsSpan(24),_next);
            BinaryPrimitives.WriteUInt32LittleEndian(_header.AsSpan(32),count);
            BinaryPrimitives.WriteUInt32LittleEndian(_header.AsSpan(64),(uint)length);
            if(!FrameV2.TryReadHeader(_header,FrameV2.HeaderSize+length,out frame))throw new InvalidOperationException("Invalid periodic frame.");
            payload=new ReadOnlyMemory<byte>(_payload,0,length);_next+=count;_sequence++;Volatile.Write(ref _completed,_next);
            return true;
        }
        public void Stop() {if(Volatile.Read(ref _disposed)==0)_stop.Set();}
        public void Dispose() {if(Interlocked.Exchange(ref _disposed,1)==0)_stop.Dispose();}
    }
}
