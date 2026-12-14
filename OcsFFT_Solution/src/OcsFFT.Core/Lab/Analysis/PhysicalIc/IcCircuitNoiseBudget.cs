using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitNoiseBudget
    {
        public IcCircuitNoise Origin { get; }
        public double RequestedFraction { get; }
        public IReadOnlyList<IcCircuitNoiseContribution> LeadingSources { get; }
        public double RetainedDensity => LeadingSources.Sum(p=>p.OutputDensity);
        public double OmittedDensity => Math.Max(0,Origin.Density-RetainedDensity);
        public double? RetainedFraction => Origin.Density>0?RetainedDensity/Origin.Density:(double?)null;
        public IcCircuitNoiseBudget(IcCircuitNoise noise,double fraction)
        {
            Origin=noise??throw new ArgumentNullException(nameof(noise));
            if(!double.IsFinite(fraction)||fraction<=0||fraction>1) throw new ArgumentException("Explicit positive cumulative variance fraction through one required.");
            if(!double.IsFinite(noise.Density)||noise.Density<0) throw new ArgumentException("Finite nonnegative spectral origin required.");
            if(noise.Contributions.Any(p=>!double.IsFinite(p.OutputDensity)||p.OutputDensity<0)) throw new ArgumentException("Finite nonnegative generator contributions required.");
            RequestedFraction=fraction;
            var leading=new List<IcCircuitNoiseContribution>();
            double cumulative=0;
            if(noise.Density>0)
                foreach(var source in noise.Contributions.OrderByDescending(p=>p.OutputDensity))
                {
                    leading.Add(source);
                    cumulative+=source.OutputDensity;
                    if(cumulative>=fraction*noise.Density) break;
                }
            LeadingSources=leading.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate frozen-resistor output-noise variance budget\n");
            text.AppendLine("Requested cumulative variance fraction "+N(RequestedFraction)+"; selected generators "+LeadingSources.Count);
            text.AppendLine("Selected/omitted density "+N(RetainedDensity)+" / "+N(OmittedDensity)+" V^2/Hz; retained fraction "+(RetainedFraction.HasValue?N(RetainedFraction.Value):"Undefined: zero total density"));
            foreach(var source in LeadingSources) text.AppendLine(source.Resistor+" | "+N(source.OutputDensity)+" V^2/Hz | fraction "+N(source.OutputDensity/Origin.Density));
            text.AppendLine("Ranking uses variance contributions, not amplitude densities: independent generator powers add, their square roots do not. This minimum leading-prefix budget is descriptive, not a circuit simplification: no resistor or generator is removed from the response calculation. Omitted power remains explicitly reported. Zero total density yields an empty budget and undefined retained fraction, not a 100-percent success. Every actual noise-model limitation, including noiseless external loads and absent shot/flicker/digital spectra, remains. Ranking at one frequency is not integrated-band dominance or a recommendation to alter a physical part without re-solving its bias/network.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("generator,output_V2_per_Hz,fraction,cumulative_fraction\n");
            double sum=0;
            foreach(var p in LeadingSources)
            {
                sum+=p.OutputDensity;
                text.AppendLine(string.Join(",",p.Resistor,N(p.OutputDensity),N(p.OutputDensity/Origin.Density),N(sum/Origin.Density)));
            }
            return text.ToString();
        }
    }
}
