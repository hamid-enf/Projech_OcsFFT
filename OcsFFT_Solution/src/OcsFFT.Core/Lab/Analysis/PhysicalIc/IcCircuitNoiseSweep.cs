using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitNoiseSweep
    {
        public IReadOnlyList<IcCircuitNoise> Samples { get; }
        public double IntegratedVariance { get; }
        public double RmsVolts => Math.Sqrt(IntegratedVariance);
        public IcCircuitNoiseSweep(IcCircuitGraph graph,string output,string reference,double firstHertz,double lastHertz,int count,IReadOnlyDictionary<string,double> noiselessShuntOhms)
        {
            if(!double.IsFinite(firstHertz)||!double.IsFinite(lastHertz)||firstHertz<=0||lastHertz<=firstHertz||lastHertz>1e10||count<2||count>512) throw new ArgumentException("Bounded positive logarithmic noise grid required, 2..512 frequencies.");
            var rows=new List<IcCircuitNoise>();
            for(int index=0;index<count;index++)
            {
                double frequency=index==0?firstHertz:index==count-1?lastHertz:Math.Exp(Math.Log(firstHertz)+(Math.Log(lastHertz)-Math.Log(firstHertz))*index/(count-1));
                rows.Add(new IcCircuitNoise(graph,output,reference,frequency,noiselessShuntOhms));
            }
            double variance=0;
            for(int index=1;index<rows.Count;index++) variance+=(rows[index].Hertz-rows[index-1].Hertz)*.5*(rows[index].Density+rows[index-1].Density);
            Samples=rows.AsReadOnly();
            IntegratedVariance=variance;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate resistor-only noise spectral quadrature\n");
            text.AppendLine("Frequency samples "+Samples.Count+"; observed band "+N(Samples[0].Hertz)+" .. "+N(Samples.Last().Hertz)+" Hz");
            text.AppendLine("Linear-frequency trapezoid variance "+N(IntegratedVariance)+" V^2; RMS "+N(RmsVolts)+" V");
            foreach(var row in Samples) text.AppendLine(N(row.Hertz)+" Hz | "+N(row.Density)+" V^2/Hz | "+N(row.AmplitudeDensity)+" V/sqrt(Hz)");
            text.AppendLine("Quadrature uses the actual linear-frequency widths even though grid points are logarithmic. It is band-limited and omits all out-of-band power. Grid refinement is not performed automatically; no exact integration or error bound is asserted. All frozen-resistor/noiseless-load limitations of each sample apply. There is no claim of hardware noise, ADC ENOB, clock jitter or bit-error probability. No random runtime waveform is synthesized.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("hertz,one_sided_V2_per_Hz,V_per_sqrt_Hz,max_linear_residual\n");
            foreach(var row in Samples) text.AppendLine(string.Join(",",N(row.Hertz),N(row.Density),N(row.AmplitudeDensity),N(row.MaximumSolveResidual)));
            return text.ToString();
        }
    }
}
