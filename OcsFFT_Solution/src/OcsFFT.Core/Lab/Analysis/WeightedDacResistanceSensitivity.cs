using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacResistanceDerivative
    {
        public int Code { get; }
        public double Reference { get; }
        public double Output { get; }
        public double ReferencePerSourceOhm { get; }
        public double OutputPerSourceOhm { get; }
        public double ReferencePerLoadOhm { get; }
        public double OutputPerLoadOhm { get; }
        public double SourceDifferenceResidual { get; }
        public double LoadDifferenceResidual { get; }
        internal WeightedDacResistanceDerivative(WeightedDacModel model,int code,double emf,double source,double load,double kelvin,double fraction)
        {
            Code=code;
            double r=model.ChannelResistance(kelvin);
            double high=4/model.V("offOhms")+code/r;
            double low=4/model.V("offOhms")+(15-code)/r+1/model.V("signalLeakOhms")+1/load;
            double total=high+low;
            double ratio=high/total;
            double input=high*(1-ratio)+1/model.V("signalLeakOhms");
            double denominator=1+source*input;
            Reference=emf/denominator;
            Output=ratio*Reference;
            ReferencePerSourceOhm=-emf*input/(denominator*denominator);
            OutputPerSourceOhm=ratio*ReferencePerSourceOhm;
            double ratioDerivative=high/(total*total*load*load);
            double inputDerivative=-high*ratioDerivative;
            ReferencePerLoadOhm=-emf*source*inputDerivative/(denominator*denominator);
            OutputPerLoadOhm=ratioDerivative*Reference+ratio*ReferencePerLoadOhm;
            var sourcePlus=new WeightedDacCodeCurve(model,emf,source*(1+fraction),load,kelvin).Points[code];
            var sourceMinus=new WeightedDacCodeCurve(model,emf,source*(1-fraction),load,kelvin).Points[code];
            var loadPlus=new WeightedDacCodeCurve(model,emf,source,load*(1+fraction),kelvin).Points[code];
            var loadMinus=new WeightedDacCodeCurve(model,emf,source,load*(1-fraction),kelvin).Points[code];
            SourceDifferenceResidual=(sourcePlus.Output-sourceMinus.Output)/(2*source*fraction)-OutputPerSourceOhm;
            LoadDifferenceResidual=(loadPlus.Output-loadMinus.Output)/(2*load*fraction)-OutputPerLoadOhm;
        }
    }
    public sealed class WeightedDacResistanceSensitivity
    {
        public IReadOnlyList<WeightedDacResistanceDerivative> Points { get; }
        public double SourceOhms { get; }
        public double LoadOhms { get; }
        public double Fraction { get; }
        public WeightedDacResistanceSensitivity(WeightedDacModel model,double emf,double source,double load,double kelvin,double fraction)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            if(!double.IsFinite(fraction)||fraction<1e-7||fraction>.1) throw new ArgumentException("Explicit central-difference fraction from 1e-7 through .1 required.");
            if(!double.IsFinite(source)||!double.IsFinite(load)||source<=0||load<=0||source>1e15/(1+fraction)||load>1e15/(1+fraction)) throw new ArgumentException("Finite positive source and load resistances with bounded perturbations required.");
            model.RequireKelvin(kelvin);
            SourceOhms=source;
            LoadOhms=load;
            Fraction=fraction;
            Points=Array.AsReadOnly(Enumerable.Range(0,16).Select(code=>new WeightedDacResistanceDerivative(model,code,emf,source,load,kelvin,fraction)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate passive source/load differential sensitivity\n");
            text.AppendLine("Source / load "+N(SourceOhms)+" / "+N(LoadOhms)+" ohm; explicit central-difference relative perturbation "+N(Fraction));
            foreach(var point in Points)
            {
                text.AppendLine("Code "+point.Code+" | conditional VREF/OUT "+N(point.Reference)+" / "+N(point.Output)+" V");
                text.AppendLine("  Analytic dOUT/dRsource "+N(point.OutputPerSourceOhm)+" V/ohm | central-difference residual "+N(point.SourceDifferenceResidual)+" V/ohm");
                text.AppendLine("  Analytic dOUT/dRload "+N(point.OutputPerLoadOhm)+" V/ohm | central-difference residual "+N(point.LoadDifferenceResidual)+" V/ohm");
                text.AppendLine("  Analytic dVREF/dRsource / dVREF/dRload "+N(point.ReferencePerSourceOhm)+" / "+N(point.ReferencePerLoadOhm)+" V/ohm");
            }
            text.AppendLine("Derivatives differentiate the explicit two-node passive equations with frozen temperature and ideal binary gate weights. Finite source sag, external load and both signal leakages remain in the equations. Central differences use the separate algebraic code-grid evaluator, never the transient solver. Residuals are diagnostic values without automatic pass criteria; finite precision and perturbation truncation remain. These are not actual measured tolerances, Monte Carlo, commercial output impedance or calibrated INL/DNL. They cannot be applied to moving finite gate fields as a dynamic transfer function.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("code,reference_V,output_V,dreference_dsource_Vpohm,doutput_dsource_Vpohm,dreference_dload_Vpohm,doutput_dload_Vpohm,source_central_difference_residual_Vpohm,load_central_difference_residual_Vpohm\n");
            foreach(var point in Points)
            {
                text.AppendLine(string.Join(",",point.Code,N(point.Reference),N(point.Output),N(point.ReferencePerSourceOhm),N(point.OutputPerSourceOhm),N(point.ReferencePerLoadOhm),N(point.OutputPerLoadOhm),N(point.SourceDifferenceResidual),N(point.LoadDifferenceResidual)));
            }
            return text.ToString();
        }
    }
}
