using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilProjectionPoint
    {
        public double Hertz { get; }
        public Complex Coefficient { get; }
        public double Magnitude => Coefficient.Magnitude;
        internal MovingCoilProjectionPoint(double hertz,Complex coefficient)
        {
            Hertz=hertz;
            Coefficient=coefficient;
        }
    }
    public sealed class MovingCoilProjection
    {
        public IReadOnlyList<MovingCoilProjectionPoint> Points { get; }
        public MovingCoilQuantity Quantity { get; }
        public string Unit { get; }
        public double Start { get; }
        public double End { get; }
        public double Mean { get; }
        public MovingCoilProjection(PhysicalAssemblyRun run,string component,MovingCoilQuantity quantity,IEnumerable<double> hertz,int first=0,int? last=null)
        {
            if(hertz==null) throw new ArgumentNullException(nameof(hertz));
            var frequencies=hertz.ToArray();
            if(frequencies.Length<1||frequencies.Length>256||frequencies.Any(v=>!double.IsFinite(v)||v<=0||v>1e9)) throw new ArgumentException("Explicit bounded positive projection frequency inventory required.");
            var trace=new MovingCoilTrace(run,component,quantity,first,last);
            if(trace.Points.Count<2) throw new ArgumentException("At least two retained trace points required.");
            Quantity=quantity;
            Unit=trace.Unit;
            Start=trace.Points[0].Seconds;
            End=trace.Points.Last().Seconds;
            double duration=End-Start;
            if(duration<=0) throw new ArgumentException("Positive actual projection window required.");
            double sum=0;
            for(int i=1;i<trace.Points.Count;i++) sum+=(trace.Points[i].Seconds-trace.Points[i-1].Seconds)*trace.Points[i].Value;
            Mean=sum/duration;
            var points=new List<MovingCoilProjectionPoint>();
            foreach(double frequency in frequencies)
            {
                Complex integral=Complex.Zero;
                for(int i=1;i<trace.Points.Count;i++)
                {
                    var p=trace.Points[i];
                    double dt=p.Seconds-trace.Points[i-1].Seconds;
                    double phase=-2*Math.PI*frequency*(p.Seconds-Start);
                    integral+=dt*(p.Value-Mean)*Complex.FromPolarCoordinates(1,phase);
                }
                points.Add(new MovingCoilProjectionPoint(frequency,2*integral/duration));
            }
            Points=points.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual retained trace finite-window sinusoidal projections, NOT an FFT or THD certificate\n");
            text.AppendLine(Quantity+" ["+Unit+"] on ["+N(Start)+", "+N(End)+"] s; removed right-endpoint mean "+N(Mean));
            foreach(var p in Points) text.AppendLine(N(p.Hertz)+" Hz | real/imag "+N(p.Coefficient.Real)+" / "+N(p.Coefficient.Imaginary)+" | magnitude "+N(p.Magnitude)+" "+Unit);
            text.AppendLine("Uses actual nonuniform interval widths and endpoint values without resampling or invented interpolants. Coefficient is 2/window times mean-removed endpoint quadrature against exp(-j2pi*f*t). Noninteger windows, startup and source edges cause leakage; sampled magnitude is not automatically sinusoidal peak amplitude. No anti-aliasing, acoustic microphone response, calibrated distortion floor, dB SPL or harmonic attribution is inferred. Frequencies and window are explicit diagnostic choices, not solver clocks.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Hz,real,imaginary,magnitude,unit\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Hertz),N(p.Coefficient.Real),N(p.Coefficient.Imaginary),N(p.Magnitude),Unit));
            return text.ToString();
        }
    }
}
