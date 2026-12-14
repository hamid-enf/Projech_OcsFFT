using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacLawPoint
    {
        public double GateVolts { get; }
        public double Weight { get; }
        public double Siemens { get; }
        public double Ohms => 1/Siemens;
        public double GateDerivative { get; }
        public double TemperatureDerivative { get; }
        public bool DerivativeCorner { get; }
        internal WeightedDacLawPoint(WeightedDacModel model,double gate,double kelvin)
        {
            GateVolts=gate;
            double threshold=model.V("gateThreshold"),full=model.V("gateFull"),span=full-threshold;
            Weight=Math.Clamp((gate-threshold)/span,0,1);
            double r=model.V("onOhms")*(1+model.V("channelAlpha")*(kelvin-model.V("referenceKelvin")));
            Siemens=1/model.V("offOhms")+Weight*Weight/r;
            DerivativeCorner=gate==full;
            GateDerivative=gate>threshold&&gate<full?2*Weight/(span*r):0;
            TemperatureDerivative=-Weight*Weight*model.V("onOhms")*model.V("channelAlpha")/(r*r);
        }
    }
    public sealed class WeightedDacLawCurve
    {
        public double Kelvin { get; }
        public IReadOnlyList<WeightedDacLawPoint> Points { get; }
        public WeightedDacLawCurve(WeightedDacModel model,double kelvin,double minimumGate,double maximumGate,int count)
        {
            if(model==null||count<2||count>2048||!double.IsFinite(minimumGate)||!double.IsFinite(maximumGate)||minimumGate>=maximumGate||minimumGate< -model.V("maximumGateVolts")||maximumGate>model.V("maximumGateVolts")) throw new ArgumentException("Explicit supported bounded gate-law grid required.");
            model.RequireKelvin(kelvin);
            Kelvin=kelvin;
            var rows=new List<WeightedDacLawPoint>();
            for(int index=0;index<count;index++) rows.Add(new WeightedDacLawPoint(model,minimumGate+(maximumGate-minimumGate)*index/(count-1),kelvin));
            Points=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate weighted-dac constitutive channel law curve at "+N(Kelvin)+" K\n");
            foreach(var row in Points) text.AppendLine("Gate "+N(row.GateVolts)+" V | weight "+N(row.Weight)+" | conductance "+N(row.Siemens)+" S | effective path resistance "+N(row.Ohms)+" ohm | dG/dgate "+(row.DerivativeCorner?"NotUnique at full-conduction corner":N(row.GateDerivative))+" S/V | dG/dT "+N(row.TemperatureDerivative)+" S/K");
            text.AppendLine("The law is explicitly 1/Roff + clipped-weight squared/Ron(T), not an interpolated commercial on-resistance curve. Effective resistance includes parallel off leakage. This sweep does not solve any graph, charge gate fields, commit command memory or establish transient settling. Gate threshold has continuous zero slope; full-conduction clipping has unequal one-sided slopes, so that derivative is not assigned a misleading unique value.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("gate_V,weight,path_S,path_ohm,dG_dgate_S_per_V,dG_dT_S_per_K,derivative_corner\n");
            foreach(var row in Points) text.AppendLine(string.Join(",",N(row.GateVolts),N(row.Weight),N(row.Siemens),N(row.Ohms),row.DerivativeCorner?"":N(row.GateDerivative),N(row.TemperatureDerivative),row.DerivativeCorner?"1":"0"));
            return text.ToString();
        }
    }
}
