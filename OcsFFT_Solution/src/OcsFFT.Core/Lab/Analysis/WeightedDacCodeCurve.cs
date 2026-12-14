using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacCodePoint
    {
        public int Code { get; }
        public double Reference { get; }
        public double Output { get; }
        public double ReferenceCurrent { get; }
        public double LadderHeat { get; }
        public double LoadHeat { get; }
        public double SourceHeat { get; }
        public double SourcePower { get; }
        public double Closure => SourcePower-LadderHeat-LoadHeat-SourceHeat;
        internal WeightedDacCodePoint(WeightedDacModel m,int code,double emf,double sourceOhms,double loadOhms,double kelvin)
        {
            Code=code;
            double resistance=m.ChannelResistance(kelvin);
            double high=4/m.V("offOhms")+code/resistance;
            double low=4/m.V("offOhms")+(15-code)/resistance+1/m.V("signalLeakOhms")+1/loadOhms;
            double ratio=high/(high+low);
            double loadConductance=high*(1-ratio)+1/m.V("signalLeakOhms");
            Reference=emf/(1+sourceOhms*loadConductance);
            Output=ratio*Reference;
            ReferenceCurrent=(emf-Reference)/sourceOhms;
            LadderHeat=high*(Reference-Output)*(Reference-Output)+(low-1/loadOhms)*Output*Output+Reference*Reference/m.V("signalLeakOhms");
            LoadHeat=Output*Output/loadOhms;
            SourceHeat=ReferenceCurrent*ReferenceCurrent*sourceOhms;
            SourcePower=emf*ReferenceCurrent;
        }
    }
    public sealed class WeightedDacCodeCurve
    {
        public IReadOnlyList<WeightedDacCodePoint> Points { get; }
        public WeightedDacCodeCurve(WeightedDacModel model,double referenceEmf,double sourceOhms,double loadOhms,double kelvin)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            foreach(double value in new[] {referenceEmf,sourceOhms,loadOhms})
                if(!double.IsFinite(value)||value<=0) throw new ArgumentException("Explicit finite positive reference EMF/source R/load R required.");
            model.RequireKelvin(kelvin);
            if(referenceEmf>model.V("maximumSupply")+model.V("signalOverVolts")||sourceOhms>1e15||loadOhms>1e15) throw new ArgumentException("Bounded separate resistor-grid assumptions required.");
            Points=Array.AsReadOnly(Enumerable.Range(0,16).Select(code=>new WeightedDacCodePoint(model,code,referenceEmf,sourceOhms,loadOhms,kelvin)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate fully-settled binary-gate resistor code grid\n");
            foreach(var p in Points) text.AppendLine("Code "+p.Code+" | conditional VREF/OUT "+N(p.Reference)+" / "+N(p.Output)+" V | reference current "+N(p.ReferenceCurrent)+" A | resistor network power residual "+N(p.Closure)+" W");
            text.AppendLine("This solves only the two-node passive reference/OUT resistor network with explicitly idealized binary gate weights and enabled state. It does not force the actual finite gate dividers to those weights, rerun the transient or establish settling. In the ideal no-load/no-leak/no-reference-sag limit this topology gives code/15*VREF, NOT code/16: it has no dummy termination. This endpoint-inclusive normalization must not be relabelled a commercial DAC transfer or used for fabricated INL/DNL. Gate-driver/logic bias supply power is outside this separate passive subnetwork. Reference/load leakage and finite source/load error remain explicit.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("code,reference_V,output_V,reference_A,ladder_heat_W,load_heat_W,source_heat_W,source_delivered_W,closure_W\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",p.Code,N(p.Reference),N(p.Output),N(p.ReferenceCurrent),N(p.LadderHeat),N(p.LoadHeat),N(p.SourceHeat),N(p.SourcePower),N(p.Closure)));
            return text.ToString();
        }
    }
}
