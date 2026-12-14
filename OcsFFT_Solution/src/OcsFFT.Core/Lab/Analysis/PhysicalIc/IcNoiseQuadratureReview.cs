using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcNoiseQuadratureReview
    {
        public IcCircuitNoiseSweep Coarse { get; }
        public IcCircuitNoiseSweep Fine { get; }
        public double VarianceDifference => Fine.IntegratedVariance-Coarse.IntegratedVariance;
        public double RmsDifference => Fine.RmsVolts-Coarse.RmsVolts;
        public double? RelativeVarianceDifference => Fine.IntegratedVariance>0?VarianceDifference/Fine.IntegratedVariance:(double?)null;
        public IcNoiseQuadratureReview(IcCircuitGraph graph,string output,string reference,double firstHertz,double lastHertz,int coarseCount,IReadOnlyDictionary<string,double> noiselessShuntOhms)
        {
            if(coarseCount<2||coarseCount>128) throw new ArgumentException("Bounded explicit coarse spectral sample count 2..128 required.");
            Coarse=new IcCircuitNoiseSweep(graph,output,reference,firstHertz,lastHertz,coarseCount,noiselessShuntOhms);
            Fine=new IcCircuitNoiseSweep(graph,output,reference,firstHertz,lastHertz,2*coarseCount-1,noiselessShuntOhms);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate resistor-noise band quadrature grid comparison\n");
            text.AppendLine("Coarse/fine log-grid samples "+Coarse.Samples.Count+" / "+Fine.Samples.Count);
            text.AppendLine("Coarse/fine variance "+N(Coarse.IntegratedVariance)+" / "+N(Fine.IntegratedVariance)+" V^2; difference "+N(VarianceDifference)+" V^2");
            text.AppendLine("Coarse/fine RMS "+N(Coarse.RmsVolts)+" / "+N(Fine.RmsVolts)+" V; difference "+N(RmsDifference)+" V");
            text.AppendLine("Relative variance difference "+(RelativeVarianceDifference.HasValue?N(RelativeVarianceDifference.Value):"Undefined: zero fine-grid variance"));
            text.AppendLine("Both grids use identical endpoint coefficients, explicit loads, band and linear-frequency trapezoid rule; the finer logarithmic grid inserts one frequency between each coarse pair. This compares only spectral quadrature resolution, not actual transient step refinement, noise-model accuracy or full-band convergence. No asymptotic order, exact variance error bound or hardware SNR is inferred. Frozen-equivalent resistor and noiseless-load limitations remain unchanged. These local frequency calculations do not execute or replace the actual transient solver.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("grid,frequencies,variance_V2,RMS_V\n");
            text.AppendLine(string.Join(",","coarse",Coarse.Samples.Count,N(Coarse.IntegratedVariance),N(Coarse.RmsVolts)));
            text.AppendLine(string.Join(",","fine",Fine.Samples.Count,N(Fine.IntegratedVariance),N(Fine.RmsVolts)));
            return text.ToString();
        }
    }
}
