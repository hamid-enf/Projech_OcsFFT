using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Reverse-biased two-terminal depletion storage. No diffusion
    /// charge, recovery, avalanche multiplication or manufacturer calibration.</summary>
    public sealed class JunctionDepletionModel
    {
        public ParameterSpec ZeroBiasCapacitance { get; }
        public ParameterSpec JunctionPotential { get; }
        public ParameterSpec Grading { get; }
        public ParameterSpec MinimumVoltage { get; }
        public ParameterSpec MaximumFrequency { get; }
        public IEnumerable<ParameterSpec> Parameters
        {
            get { return new[]{ZeroBiasCapacitance,JunctionPotential,Grading,MinimumVoltage,MaximumFrequency}; }
        }
        public JunctionDepletionModel(ParameterSpec zeroBiasCapacitance,ParameterSpec junctionPotential,
            ParameterSpec grading,ParameterSpec minimumVoltage,ParameterSpec maximumFrequency)
        {
            Check(zeroBiasCapacitance,"Cj0","F"); Check(junctionPotential,"Vj","V");
            Check(grading,"M","1"); Check(minimumVoltage,"VreverseMin","V"); Check(maximumFrequency,"FchargeMax","Hz");
            if(zeroBiasCapacitance.Min<=0||zeroBiasCapacitance.Max>1||junctionPotential.Min<=0||junctionPotential.Max>1e4
                ||grading.Min<0||grading.Max>.95||minimumVoltage.Max>=0||minimumVoltage.Min< -1e6
                ||maximumFrequency.Min<=0||maximumFrequency.Max>1e15)
                throw new ArgumentException("Depletion storage needs Cj0 in (0,1] F, positive Vj <= 1e4 V, M in [0,.95], negative reverse limit and positive frequency <= 1e15 Hz.");
            ZeroBiasCapacitance=zeroBiasCapacitance; JunctionPotential=junctionPotential; Grading=grading;
            MinimumVoltage=minimumVoltage; MaximumFrequency=maximumFrequency;
        }
        private static void Check(ParameterSpec p,string name,string unit)
        {
            if(p==null||p.Name!=name||p.Unit!=unit||!double.IsFinite(p.Min)||!double.IsFinite(p.Typ)||!double.IsFinite(p.Max)
                ||p.Min>p.Typ||p.Typ>p.Max||(p.Validity!=null&&!p.Validity.Contains(p.Typ)))
                throw new ArgumentException("Invalid attributed depletion coefficient: "+name+" ["+unit+"].");
        }
        public static JunctionDepletionModel Educational(double farads,double potential,double grading,double minimum,double frequency,string basis)
        {
            var p=new Provenance(SourceKind.Estimated,"Educational reverse depletion storage; not a commercial device fit. "+basis,null,100);
            return new JunctionDepletionModel(ParameterSpec.Exact("Cj0","F",farads,p),ParameterSpec.Exact("Vj","V",potential,p),
                ParameterSpec.Exact("M","1",grading,p),ParameterSpec.Exact("VreverseMin","V",minimum,p),ParameterSpec.Exact("FchargeMax","Hz",frequency,p));
        }
        public void ValidateState(double voltage)
        {
            if(!double.IsFinite(voltage)||voltage<MinimumVoltage.Typ||voltage>0)
                throw new InvalidOperationException("Depletion storage only accepts the explicit reverse interval ending at zero. No forward injection/recovery or extrapolated breakdown is implemented.");
        }
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>MaximumFrequency.Typ)
                throw new InvalidOperationException("Depletion storage frequency exceeds the explicit model interval.");
            foreach(var p in Parameters)
            {
                if(p.Validity!=null&&!p.Validity.Contains(p.Typ))
                    throw new InvalidOperationException("Depletion coefficient is outside its attributed value interval: "+p.Name);
                if(frequency>0&&p.FrequencyValidity!=null&&!p.FrequencyValidity.Contains(frequency))
                    throw new InvalidOperationException("Depletion coefficient is outside its attributed frequency interval: "+p.Name);
            }
        }
        private static void CheckEvaluation(double nominal,double voltage)
        {
            if(!double.IsFinite(nominal)||nominal<=0||!double.IsFinite(voltage))
                throw new ArgumentException("Depletion law requires positive finite Cj0 and finite terminal voltage.");
        }
        // Avoid cancellation near zero, including Cj0 in the pF range.
        private static double LogOnePlus(double x)
        {
            if(Math.Abs(x)>1e-4) return Math.Log(1+x);
            double power=x,sum=0;
            for(int i=1;i<=12;i++) { sum+=(i%2==1?1:-1)*power/i; power*=x; }
            return sum;
        }
        private static double ExpMinusOne(double x)
        {
            if(Math.Abs(x)>1e-4) return Math.Exp(x)-1;
            double term=x,sum=x;
            for(int i=2;i<=12;i++) { term*=x/i; sum+=term; }
            return sum;
        }
        private static double Finite(double value)
        {
            if(!double.IsFinite(value)) throw new InvalidOperationException("Depletion constitutive arithmetic overflow; no clipped value is published.");
            return value;
        }
        public double Differential(double nominal,double voltage)
        {
            CheckEvaluation(nominal,voltage);
            if(voltage>0) return Finite(nominal*(1+Grading.Typ*voltage/JunctionPotential.Typ));
            return Finite(nominal*Math.Exp(-Grading.Typ*LogOnePlus(-voltage/JunctionPotential.Typ)));
        }
        public double CapacitanceSlope(double nominal,double voltage)
        {
            CheckEvaluation(nominal,voltage);
            double slope=voltage>0?nominal*Grading.Typ/JunctionPotential.Typ:
                Differential(nominal,voltage)*Grading.Typ/(JunctionPotential.Typ-voltage);
            return Finite(slope);
        }
        public double Charge(double nominal,double voltage)
        {
            CheckEvaluation(nominal,voltage);
            if(voltage>0) return Finite(nominal*(voltage+.5*Grading.Typ/JunctionPotential.Typ*voltage*voltage));
            double power=1-Grading.Typ;
            return Finite(-nominal*JunctionPotential.Typ*ExpMinusOne(power*LogOnePlus(-voltage/JunctionPotential.Typ))/power);
        }
        public double Energy(double nominal,double voltage)
        {
            CheckEvaluation(nominal,voltage); ValidateState(voltage);
            double x=-voltage/JunctionPotential.Typ,m=Grading.Typ;
            double integral;
            if(x<1e-3)
            {
                // Integral_0^x t*(1+t)^(-m) dt. Both energy and
                // derivative remain meaningful near the zero-energy datum.
                double coefficient=1,power=x*x;
                integral=power/2;
                for(int n=1;n<=12;n++)
                {
                    coefficient*=(-m-(n-1))/n; power*=x;
                    integral+=coefficient*power/(n+2);
                }
            }
            else
            {
                double log=LogOnePlus(x);
                integral=ExpMinusOne((2-m)*log)/(2-m)-ExpMinusOne((1-m)*log)/(1-m);
            }
            double energy=Finite(nominal*JunctionPotential.Typ*JunctionPotential.Typ*integral);
            if(energy<0) throw new InvalidOperationException("Depletion field energy became negative.");
            return energy;
        }
        public string Describe()
        {
            return "Reverse depletion Q(V): Cj0="+N(ZeroBiasCapacitance.Typ)+" F; Vj="+N(JunctionPotential.Typ)
                +" V; M="+N(Grading.Typ)+"; interval ["+N(MinimumVoltage.Typ)+", 0] V; frequency <= "+N(MaximumFrequency.Typ)
                +" Hz. C(V)=Cj0*(1-V/Vj)^(-M); charge and field energy are its integrals, not C(V)*V and C(V)*V²/2."
                +" Requires zero internal Rs; use an explicit external resistor for package resistance. No diffusion storage, PIN carrier lifetime, reverse recovery or commercial qualification.";
        }
        private static string N(double x) { return x.ToString("G9",CultureInfo.InvariantCulture); }
    }
}
