using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Stateless seeded, linearly interpolated uniform knots. RMS is
    /// the ensemble/time-average continuous interpolation RMS. Not Gaussian,
    /// Johnson noise or a brick-wall bandlimited white-noise model.</summary>
    public static class SimulationNoise
    {
        public static double Volts(double seconds,double rms,double knotRate,uint seed)
        {
            if(!double.IsFinite(seconds)||seconds<0||!double.IsFinite(rms)||rms<0||!double.IsFinite(knotRate)||knotRate<=0)
                throw new ArgumentException("Noise needs finite nonnegative time/RMS and positive knot rate.");
            if(rms==0) return 0;
            double position=seconds*knotRate;
            if(!double.IsFinite(position)||position>=4503599627370496.0) throw new ArgumentException("Noise time exceeds knot-index precision.");
            ulong index=(ulong)Math.Floor(position); double fraction=position-Math.Floor(position);
            return rms*(3/Math.Sqrt(2))*((1-fraction)*Knot(index,seed)+fraction*Knot(index+1,seed));
        }
        private static double Knot(ulong index,uint seed)
        {
            unchecked
            {
                ulong z=index+0x9e3779b97f4a7c15UL+((ulong)seed<<32);
                z=(z^(z>>30))*0xbf58476d1ce4e5b9UL; z=(z^(z>>27))*0x94d049bb133111ebUL; z^=z>>31;
                return (((z>>11)+.5)/9007199254740992.0)*2-1;
            }
        }
    }
}
