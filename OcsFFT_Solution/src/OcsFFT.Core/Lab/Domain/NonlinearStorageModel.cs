using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Reversible monotone Q(V) or flux(I), not C(V)*V or L(I)*I.
    /// Explicit educational curve; no hysteresis, aging, breakdown or loss law.</summary>
    public sealed class NonlinearStorageModel
    {
        public JunctionDepletionModel Depletion { get; private set; }
        public DiffusionChargeLaw Diffusion { get; private set; }
        public ParameterSpec IntrinsicNominal => Depletion?.ZeroBiasCapacitance??Diffusion?.Model.BaseCapacitance;
        public ElementKind Kind { get; }
        public ParameterSpec Knee { get; }
        public ParameterSpec ResidualFraction { get; }
        public ParameterSpec MaximumAbsoluteState { get; }
        public IEnumerable<ParameterSpec> Parameters { get { return Diffusion!=null?Diffusion.Parameters:Depletion!=null?Depletion.Parameters:new[]{Knee,ResidualFraction,MaximumAbsoluteState}; } }
        public NonlinearStorageModel(ElementKind kind,ParameterSpec knee,ParameterSpec residualFraction,ParameterSpec maximumAbsoluteState)
        {
            if(kind!=ElementKind.Capacitor&&kind!=ElementKind.Inductor) throw new ArgumentException("Nonlinear storage requires C or L.");
            string unit=kind==ElementKind.Capacitor?"V":"A";
            Check(knee,unit); Check(residualFraction,"1"); Check(maximumAbsoluteState,unit);
            if(residualFraction.Min<1e-4||residualFraction.Max>1||maximumAbsoluteState.Min<knee.Max
                ||maximumAbsoluteState.Max>1e6||maximumAbsoluteState.Max/knee.Min>100)
                throw new ArgumentException("Storage curve requires residual fraction 0.0001..1 and knee <= maximum state <= 100*knee (maximum 1e6 V/A).");
            Kind=kind; Knee=knee; ResidualFraction=residualFraction; MaximumAbsoluteState=maximumAbsoluteState;
            foreach(var p in Parameters) if(p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new ArgumentException("Nonlinear curve coefficient is outside its declared value validity.");
        }
        private static void Check(ParameterSpec p,string unit)
        {
            if(p==null||p.Unit!=unit||!double.IsFinite(p.Min)||!double.IsFinite(p.Typ)||!double.IsFinite(p.Max)
                ||p.Min<=0||p.Min>p.Typ||p.Typ>p.Max) throw new ArgumentException("Invalid attributed nonlinear storage parameter ("+unit+").");
        }
        public static NonlinearStorageModel ForDepletion(JunctionDepletionModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var provenance=model.ZeroBiasCapacitance.Provenance;
            double maximum=Math.Abs(model.MinimumVoltage.Typ);
            var result=new NonlinearStorageModel(ElementKind.Capacitor,
                ParameterSpec.Exact("knee","V",maximum,provenance),ParameterSpec.Exact("residualFraction","1",1,provenance),
                ParameterSpec.Exact("maximumAbsoluteState","V",maximum,provenance));
            result.Depletion=model;
            return result;
        }
        public static NonlinearStorageModel ForDiffusion(DiffusionChargeLaw law)
        {
            if(law==null) throw new ArgumentNullException(nameof(law));
            var p=law.Model.BaseCapacitance.Provenance;
            double maximum=Math.Max(Math.Abs(law.Model.MinimumVoltage.Typ),law.Model.MaximumVoltage.Typ);
            var result=new NonlinearStorageModel(ElementKind.Capacitor,ParameterSpec.Exact("knee","V",maximum,p),
                ParameterSpec.Exact("residualFraction","1",1,p),ParameterSpec.Exact("maximumAbsoluteState","V",maximum,p));
            result.Diffusion=law; return result;
        }
        public void CheckFrequency(double frequencyHz)
        {
            if(!double.IsFinite(frequencyHz)||frequencyHz<0) throw new ArgumentException("Frequency must be finite and nonnegative.");
            Depletion?.CheckFrequency(frequencyHz); Diffusion?.CheckFrequency(frequencyHz);
            foreach(var p in Parameters) if(p.FrequencyValidity!=null&&frequencyHz>0&&!p.FrequencyValidity.Contains(frequencyHz))
                throw new InvalidOperationException("Nonlinear storage coefficient "+p.Name+" is outside its declared frequency validity.");
        }
        public void ValidateState(double state)
        {
            if(Diffusion!=null) { Diffusion.ValidateState(state); return; }
            if(Depletion!=null) { Depletion.ValidateState(state); return; }
            if(!double.IsFinite(state)||Math.Abs(state)>MaximumAbsoluteState.Typ*(1+1e-9))
                throw new InvalidOperationException((Kind==ElementKind.Capacitor?"Capacitor dielectric-bias voltage":"Inductor saturation current")+" exceeds the declared model interval; no breakdown/damage/extrapolation law is implemented.");
        }
        private static void CheckEvaluation(double nominal,double state)
        {
            if(!double.IsFinite(nominal)||nominal<=0||!double.IsFinite(state)) throw new ArgumentException("Nonlinear storage needs positive finite nominal C/L and finite state.");
        }
        /// <summary>Typical differential dQ/dV or dFlux/dI. Newton trial
        /// evaluations can be outside the declared accepted-state interval.</summary>
        public double Differential(double nominal,double state)
        {
            if(Diffusion!=null) return Diffusion.Differential(nominal,state);
            if(Depletion!=null) return Depletion.Differential(nominal,state);
            CheckEvaluation(nominal,state); double u=state/Knee.Typ,f=ResidualFraction.Typ;
            return nominal*(f+(1-f)/(1+u*u));
        }
        public double Storage(double nominal,double state)
        {
            if(Diffusion!=null) return Diffusion.Charge(nominal,state);
            if(Depletion!=null) return Depletion.Charge(nominal,state);
            CheckEvaluation(nominal,state); double f=ResidualFraction.Typ;
            return nominal*(f*state+(1-f)*Knee.Typ*Math.Atan(state/Knee.Typ));
        }
        /// <summary>Stored field energy integral x*dStorage(x), joules.
        /// NOT half of differential C/L times state squared.</summary>
        public double Energy(double nominal,double state)
        {
            if(Diffusion!=null) return Diffusion.Energy(nominal,state);
            if(Depletion!=null) return Depletion.Energy(nominal,state);
            CheckEvaluation(nominal,state); ValidateState(state);
            double u=state/Knee.Typ,z=u*u;
            double log=z<1e-5?z*(1-z/2+z*z/3-z*z*z/4):Math.Log(1+z);
            double energy=nominal*.5*(ResidualFraction.Typ*state*state+(1-ResidualFraction.Typ)*Knee.Typ*Knee.Typ*log);
            if(!double.IsFinite(energy)) throw new InvalidOperationException("Nonlinear field energy exceeds supported finite range.");
            return energy;
        }
    }
}
