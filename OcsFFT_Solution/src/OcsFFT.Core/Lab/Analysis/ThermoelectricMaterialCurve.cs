using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricMaterialPoint
    {
        public double Hot { get; }
        public double Cold { get; }
        public double Mean { get; }
        public double Resistance { get; }
        public double Emf { get; }
        public double HotPeltierPerAmp { get; }
        public double ColdPeltierPerAmp { get; }
        public double ConductionWatts { get; }
        public double DimensionlessZt { get; }
        public double ConditionalShortAmps { get; }
        public double ConditionalMatchedOhms { get; }
        public double ConditionalMatchedPower { get; }
        internal ThermoelectricMaterialPoint(ThermoelectricModel m,double mean,double delta)
        {
            Mean=mean;
            Hot=mean+delta*.5;
            Cold=mean-delta*.5;
            m.RequireKelvin(Hot);
            m.RequireKelvin(Cold);
            Resistance=m.Resistance(Hot,Cold);
            Emf=m.Emf(Hot,Cold);
            HotPeltierPerAmp=m.V("seebeck")*Hot;
            ColdPeltierPerAmp=m.V("seebeck")*Cold;
            ConductionWatts=m.V("conductance")*delta;
            DimensionlessZt=m.V("seebeck")*m.V("seebeck")*mean/(Resistance*m.V("conductance"));
            ConditionalShortAmps=-Emf/Resistance;
            ConditionalMatchedOhms=1/(1/Resistance+1/m.V("leakOhms"));
            double open=Emf/(1+Resistance/m.V("leakOhms"));
            ConditionalMatchedPower=open*open/(4*ConditionalMatchedOhms);
        }
    }
    public sealed class ThermoelectricMaterialCurve
    {
        public IReadOnlyList<ThermoelectricMaterialPoint> Points { get; }
        public double DeltaKelvin { get; }
        public ThermoelectricMaterialCurve(ThermoelectricModel model,double firstMean,double lastMean,double deltaKelvin,int count)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            if(!double.IsFinite(firstMean)||!double.IsFinite(lastMean)||!double.IsFinite(deltaKelvin)||firstMean>=lastMean||count<2||count>1001) throw new ArgumentException("Explicit finite bounded temperature curve required.");
            DeltaKelvin=deltaKelvin;
            Points=Array.AsReadOnly(Enumerable.Range(0,count).Select(i=>new ThermoelectricMaterialPoint(model,firstMean+(lastMean-firstMean)*i/(count-1),deltaKelvin)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate declared effective material-law curve\n");
            text.AppendLine("Explicit fixed face difference "+N(DeltaKelvin)+" K; sampled mean temperatures "+Points.Count);
            text.AppendLine("Resistance min/max "+N(Points.Min(p=>p.Resistance))+" / "+N(Points.Max(p=>p.Resistance))+" ohm; effective alpha²*T/(R*K) min/max "+N(Points.Min(p=>p.DimensionlessZt))+" / "+N(Points.Max(p=>p.DimensionlessZt)));
            text.AppendLine("Effective ZT is computed from declared lumped coefficients, not a measured material property. Short-circuit current and matched-load power are conditional fixed-face algebraic values; they can lie outside current/voltage operating support and are NOT installed or silently clipped into actual graph states. Parallel insulation changes open voltage and Thevenin resistance. This curve launches no transient solve, optimizes no geometry and infers no commercial leg material. Constant alpha implies zero Thomson coefficient even when R varies with mean temperature.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("mean_K,hot_K,cold_K,resistance_ohm,seebeck_V,hot_Pi_WpA,cold_Pi_WpA,conduction_W,effective_ZT,conditional_short_A,conditional_match_ohm,conditional_match_W\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Mean),N(p.Hot),N(p.Cold),N(p.Resistance),N(p.Emf),N(p.HotPeltierPerAmp),N(p.ColdPeltierPerAmp),N(p.ConductionWatts),N(p.DimensionlessZt),N(p.ConditionalShortAmps),N(p.ConditionalMatchedOhms),N(p.ConditionalMatchedPower)));
            return text.ToString();
        }
    }
}
