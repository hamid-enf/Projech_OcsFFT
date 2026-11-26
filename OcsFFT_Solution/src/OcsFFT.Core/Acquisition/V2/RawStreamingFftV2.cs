using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawStreamingFftSnapshotV2
    {
        public readonly bool HasFrame,Ready;
        public readonly ulong Origin,LastEnd,First,End,Sequence,RateNumerator,RateDenominator,RateEpoch,Transforms,ThrottledFrames,Observed,SkippedPrefix,Unavailable,ExplicitGap;
        public readonly int PeakBin;
        public readonly double PeakHz,PeakCodes;
        internal RawStreamingFftSnapshotV2(bool hasFrame,bool ready,ulong origin,ulong lastEnd,ulong first,ulong end,ulong sequence,ulong num,ulong den,ulong epoch,
            ulong transforms,ulong throttled,ulong observed,ulong skipped,ulong unavailable,ulong gap,int peakBin,double peakHz,double peakCodes)
        {HasFrame=hasFrame;Ready=ready;Origin=origin;LastEnd=lastEnd;First=first;End=end;Sequence=sequence;RateNumerator=num;RateDenominator=den;RateEpoch=epoch;
         Transforms=transforms;ThrottledFrames=throttled;Observed=observed;SkippedPrefix=skipped;Unavailable=unavailable;ExplicitGap=gap;PeakBin=peakBin;PeakHz=peakHz;PeakCodes=peakCodes;}
        /// <summary>Observed grid only; not a physical source or tail witness.</summary>
        public bool GridConserved
        {
            get {
                if(LastEnd<Origin || Observed>ulong.MaxValue-SkippedPrefix || Observed+SkippedPrefix>ulong.MaxValue-Unavailable ||
                    Observed+SkippedPrefix+Unavailable>ulong.MaxValue-ExplicitGap)return false;
                return Observed+SkippedPrefix+Unavailable+ExplicitGap==LastEnd-Origin;
            }
        }
    }

    /// <summary>Bounded live-only FFT callback for an independent detached
    /// sequential consumer. Copies at most the latest N raw samples from each
    /// data frame into its private rolling byte buffer, never retains the worker
    /// payload and computes at most one FFT per frame and per throttle period.
    /// Missing grid, explicit gaps, sequence discontinuities and epoch/rate
    /// changes invalidate the published result and clear the rolling window.
    /// Intentionally skipped frame prefixes clear the rolling window but an
    /// earlier complete result may remain visible with its exact historical G.
    /// No source completeness, hard time bound or wall-clock pacing is implied.</summary>
    public sealed class RawStreamingFftV2 : IRawDetachedConsumerV2
    {
        private readonly object _gate=new object();
        private readonly FrameSessionDescriptorV2 _descriptor;
        private readonly int _planeIndex,_length;
        private readonly byte _width;
        private readonly byte[] _ring,_linear;
        private readonly RawFftAnalyzerV2 _fft;
        private readonly long _periodTicks;
        private int _write,_count,_peakBin;
        private bool _hasFrame,_ready,_hasComputed;
        private ulong _end,_sequence,_epoch,_num,_den,_resultFirst,_resultEnd,_resultSequence,_resultNum,_resultDen,_resultEpoch;
        private ulong _transforms,_throttled,_observed,_skipped,_unavailable,_gap;
        private long _lastCompute;
        private double _peakHz,_peakCodes;
        public int Length {get{return _length;}}
        public int BinCount {get{return _length/2+1;}}
        public RawStreamingFftV2(FrameSessionDescriptorV2 descriptor,int channel,int length=1024,int minimumIntervalMilliseconds=50)
        {
            var r=descriptor.Request;
            if(descriptor.StreamId==0 || (r.BytesPerSample!=1 && r.BytesPerSample!=2) || channel<0 || channel>=32 ||
                (r.ChannelMask & (1u<<channel))==0 || length<2 || length>65536 || (length & (length-1))!=0 ||
                minimumIntervalMilliseconds<0 || minimumIntervalMilliseconds>60000)
                throw new ArgumentException("Invalid streaming FFT settings.");
            _descriptor=descriptor;_length=length;_width=r.BytesPerSample;_end=descriptor.FirstSample;
            _periodTicks=checked(Stopwatch.Frequency*(long)minimumIntervalMilliseconds/1000);
            for(int i=0;i<channel;i++)if((r.ChannelMask & (1u<<i))!=0)_planeIndex++;
            _ring=new byte[length*_width];_linear=new byte[length*_width];_fft=new RawFftAnalyzerV2(length);
        }
        public void Consume(FrameV2 frame,FrameContinuityResult continuity,ulong unavailableStart,ulong unavailableCount,ReadOnlySpan<byte> payload)
        {
            lock(_gate)
            {
                if(frame.StreamId!=_descriptor.StreamId || frame.ChannelMask!=_descriptor.Request.ChannelMask || frame.BytesPerSample!=_width || frame.Count==0 ||
                    frame.FirstSample>ulong.MaxValue-frame.Count || payload.Length!=(int)frame.PayloadBytes || unavailableStart!=_end ||
                    unavailableStart>ulong.MaxValue-unavailableCount || unavailableStart+unavailableCount!=frame.FirstSample ||
                    (_hasFrame ? frame.Sequence<=_sequence : frame.Sequence<_descriptor.FirstSequence))
                    throw new InvalidDataException("Invalid streaming FFT frame or unavailable range.");
                if(unavailableCount!=0 || (_hasFrame && (_sequence==ulong.MaxValue || frame.Sequence!=_sequence+1 ||
                    frame.RateEpoch!=_epoch || frame.RateNumerator!=_num || frame.RateDenominator!=_den)))
                {_count=0;_write=0;_ready=false;}
                _unavailable=checked(_unavailable+unavailableCount);
                _hasFrame=true;_sequence=frame.Sequence;_epoch=frame.RateEpoch;_num=frame.RateNumerator;_den=frame.RateDenominator;_end=frame.FirstSample+frame.Count;
                if(frame.IsGap) {_gap=checked(_gap+frame.Count);_count=0;_write=0;_ready=false;return;}
                int planeBytes=checked((int)((ulong)frame.Count*_width));int n=(int)Math.Min((ulong)_length,(ulong)frame.Count);
                int start=checked((int)((ulong)frame.Count-(ulong)n));
                if(start!=0) {_skipped=checked(_skipped+(ulong)start);_count=0;_write=0;}
                var input=payload.Slice(checked(_planeIndex*planeBytes+start*_width),n*_width);
                int first=Math.Min(n,_length-_write);
                input.Slice(0,first*_width).CopyTo(_ring.AsSpan(_write*_width,first*_width));
                if(first<n)input.Slice(first*_width).CopyTo(_ring.AsSpan(0,(n-first)*_width));
                _write=(_write+n)%_length;_count=Math.Min(_length,_count+n);_observed=checked(_observed+(ulong)n);
                if(_count<_length)return;
                long now=Stopwatch.GetTimestamp();
                if(_hasComputed && now-_lastCompute<_periodTicks) {_throttled=checked(_throttled+1);return;}
                int tail=_length-_write;
                _ring.AsSpan(_write*_width,tail*_width).CopyTo(_linear.AsSpan(0,tail*_width));
                if(_write!=0)_ring.AsSpan(0,_write*_width).CopyTo(_linear.AsSpan(tail*_width,_write*_width));
                int peak;double hz;
                if(!_fft.TryAnalyzePlane(_linear,_width,_num,_den,out peak,out hz))throw new InvalidDataException("Invalid FFT window.");
                _peakBin=peak;_peakHz=hz;_peakCodes=double.IsNaN(hz)?double.NaN:_fft.Magnitudes[peak];_resultEnd=_end;_resultFirst=_end-(ulong)_length;
                _resultSequence=frame.Sequence;_resultNum=_num;_resultDen=_den;_resultEpoch=_epoch;
                _transforms=checked(_transforms+1);_lastCompute=now;_hasComputed=true;_ready=true;
            }
        }
        /// <summary>Try a coherent, nonblocking copy into caller-owned bins.
        /// On false, outputs are unspecified and must not be used. On success
        /// with Ready=false, no spectrum was copied. No buffer is shared after
        /// return. Historical G in a ready snapshot identifies exactly which
        /// contiguous samples were transformed.</summary>
        public bool TryCopy(double[] bins,out RawStreamingFftSnapshotV2 snapshot)
        {
            if(bins==null || bins.Length<BinCount)throw new ArgumentException("FFT bin buffer too small.");
            snapshot=default(RawStreamingFftSnapshotV2);
            if(!Monitor.TryEnter(_gate))return false;
            try
            {
                snapshot=new RawStreamingFftSnapshotV2(_hasFrame,_ready,_descriptor.FirstSample,_end,_resultFirst,_resultEnd,_resultSequence,_resultNum,_resultDen,_resultEpoch,
                    _transforms,_throttled,_observed,_skipped,_unavailable,_gap,_peakBin,_peakHz,_peakCodes);
                if(_ready)Array.Copy(_fft.Magnitudes,bins,BinCount);
                return true;
            }
            finally {Monitor.Exit(_gate);}
        }
    }
}
