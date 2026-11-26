using System;
using System.Buffers.Binary;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Single-owner bounded raw-code FFT for one complete window.
    /// Uses the project's FFT with a rectangular window and peak-amplitude
    /// normalization. No calibration, ENOB or physical clock claim. Buffers
    /// are reused; output is borrowed until the next call. Run off ingest/UI.
    /// The caller must reject gaps and unavailable data before analysis.</summary>
    public sealed class RawFftAnalyzerV2
    {
        private readonly double[] _samples,_re,_im,_zr,_zi,_magnitude;
        public int Length { get { return _samples.Length; } }
        public double[] Magnitudes { get { return _magnitude; } }
        public RawFftAnalyzerV2(int length)
        {
            if(length<2 || length>1048576 || !FftEngine.IsPowerOfTwo(length))throw new ArgumentOutOfRangeException("length");
            _samples=new double[length];_re=new double[length/2+1];_im=new double[length/2+1];
            _zr=new double[length/2];_zi=new double[length/2];_magnitude=new double[length/2+1];
        }
        public bool TryAnalyze(RawSampleWindowV2 window,int channelIndex,out int peakBin,out double peakHz)
        {
            peakBin=0;peakHz=double.NaN;
            if(window==null || window.Count!=Length || channelIndex<0 || channelIndex>=window.ChannelCount)return false;
            return TryAnalyzePlane(window.GetPlane(channelIndex),window.BytesPerSample,window.RateNumerator,window.RateDenominator,out peakBin,out peakHz);
        }
        /// <summary>Analyze one caller-validated, contiguous signed planar raw
        /// window. The caller must prove sample continuity and epoch; this
        /// overload cannot infer them from bytes. Output is borrowed until the
        /// next call, and this analyzer must have a single owner.</summary>
        public bool TryAnalyzePlane(ReadOnlySpan<byte> plane,byte width,ulong rateNumerator,ulong rateDenominator,out int peakBin,out double peakHz)
        {
            peakBin=0;peakHz=double.NaN;int n=Length;
            if((width!=1 && width!=2) || rateNumerator==0 || rateDenominator==0 || plane.Length!=n*width)return false;
            for(int i=0;i<n;i++)
                _samples[i]=width==1 ? unchecked((sbyte)plane[i]) : BinaryPrimitives.ReadInt16LittleEndian(plane.Slice(i*2,2));
            FftEngine.RealForward(_samples,_re,_im,_zr,_zi);
            double peak=-1;
            for(int k=0;k<_magnitude.Length;k++)
            {
                double scale=(k==0 || k==n/2)?1.0/n:2.0/n;
                double value=Math.Sqrt(_re[k]*_re[k]+_im[k]*_im[k])*scale;
                _magnitude[k]=value;
                // Exclude DC in peak search; include Nyquist.
                if(k>0 && value>peak){peak=value;peakBin=k;}
            }
            if(peak==0) {peakBin=0;return true;} // no non-DC peak; leave frequency NaN
            peakHz=(double)peakBin*rateNumerator/(rateDenominator*(double)n);
            return true;
        }
    }
}
