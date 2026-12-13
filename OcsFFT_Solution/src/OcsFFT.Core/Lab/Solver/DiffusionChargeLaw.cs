using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Fixed-temperature constitutive binding using precisely the
    /// same Is(T), nVt and exponential continuation as the conduction model.</summary>
    public sealed class DiffusionChargeLaw
    {
        public JunctionDiffusionModel Model { get; }
        public DiodeModel Conduction { get; }
        public double TemperatureKelvin => Conduction.TemperatureKelvin;
        public double VoltageScale => Conduction.Nvt;
        public double SaturationAmps { get; }
        public double AcceptedForwardCeiling => Math.Min(Model.MaximumVoltage.Typ,Conduction.CriticalVoltage);
        public IEnumerable<ParameterSpec> Parameters
        {
            get
            {
                foreach(var p in Model.Parameters) yield return p;
                yield return Conduction.SaturationCurrent; yield return Conduction.Emission;
            }
        }
        public DiffusionChargeLaw(JunctionDiffusionModel model,DiodeModel conduction)
        {
            if(model==null||conduction==null||conduction.Extension?.Diffusion!=model||conduction.SeriesResistance?.Typ!=0)
                throw new ArgumentException("Diffusion charge must bind its actual zero-Rs conduction model.");
            if(conduction.Extension.HasBreakdown||conduction.Extension.SymmetricBreakdown||conduction.Extension.Photocurrent.Max!=0||conduction.Extension.Depletion!=null||conduction.Extension.Rgb!=null)
                throw new ArgumentException("Diffusion currently excludes simultaneous breakdown, optical, reverse-depletion and RGB laws.");
            Model=model; Conduction=conduction; SaturationAmps=conduction.SaturationCurrentAt(conduction.TemperatureKelvin);
            if(!double.IsFinite(SaturationAmps)||SaturationAmps<=0||!double.IsFinite(VoltageScale)||VoltageScale<=0||AcceptedForwardCeiling<=0)
                throw new ArgumentException("Diffusion binding has no finite positive injection scale or forward interval.");
            foreach(var parameter in new[]{conduction.SaturationCurrent,conduction.Emission})
            {
                if(!double.IsFinite(parameter.Min)||!double.IsFinite(parameter.Typ)||!double.IsFinite(parameter.Max)
                    ||parameter.Min<=0||parameter.Min>parameter.Typ||parameter.Typ>parameter.Max
                    ||parameter.Validity!=null&&!parameter.Validity.Contains(parameter.Typ))
                    throw new ArgumentException("Diffusion conduction has invalid attributed coefficient bounds: "+parameter.Name);
            }
            CheckFrequency(0);
        }
        private void CheckNominal(double nominal,double voltage)
        {
            if(!double.IsFinite(voltage)||nominal!=Model.BaseCapacitance.Typ)
                throw new ArgumentException("Diffusion charge requires its exact attributed background capacitance and finite voltage; no nominal scaling bypass.");
        }
        public void CheckFrequency(double frequency)
        {
            Model.CheckFrequency(frequency); Conduction.Extension.CheckFrequency(frequency);
            foreach(var p in new[]{Conduction.SaturationCurrent,Conduction.Emission})
                if(p.FrequencyValidity!=null&&frequency>0&&!p.FrequencyValidity.Contains(frequency))
                    throw new InvalidOperationException("Diffusion conduction coefficient outside its frequency interval: "+p.Name);
        }
        public void ValidateState(double voltage)
        {
            if(!double.IsFinite(voltage)||voltage<Model.MinimumVoltage.Typ||voltage>AcceptedForwardCeiling)
                throw new InvalidOperationException("Diffusion state is outside its reverse/true-exponential forward interval; numerical forward continuation is not accepted physics.");
            Conduction.Extension.CheckVoltage(voltage);
        }
        public double Differential(double nominal,double voltage)
        {
            CheckNominal(nominal,voltage);
            Conduction.Current(voltage,out double g);
            return Finite(nominal+Model.TransitTime.Typ*g);
        }
        public double Charge(double nominal,double voltage)
        {
            CheckNominal(nominal,voltage);
            return Finite(nominal*voltage+Model.TransitTime.Typ*Conduction.Current(voltage,out _));
        }
        public double StoredCarrierCharge(double voltage)
        {
            ValidateState(voltage);
            // Absolute mobile charge is positive; its zero-bias offset cancels
            // from dQ/dt. This is distinct from signed zero-referenced Q(V).
            return Finite(Model.TransitTime.Typ*SaturationAmps*Math.Exp(voltage/VoltageScale));
        }
        public double DifferentialSlope(double voltage)
        {
            ValidateState(voltage);
            return Finite(Model.TransitTime.Typ*SaturationAmps*Math.Exp(voltage/VoltageScale)/(VoltageScale*VoltageScale));
        }
        public double Energy(double nominal,double voltage)
        {
            CheckNominal(nominal,voltage); ValidateState(voltage);
            double x=voltage/VoltageScale;
            // Integral_0^x t*exp(t) dt. A power series avoids subtracting two
            // nearly equal O(1) terms when physical energy is tiny.
            double integral;
            if(Math.Abs(x)<.01)
            {
                double term=x*x*.5; integral=term;
                for(int n=1;n<=14;n++)
                {
                    term*=x*(n+1.0)/(n*(n+2.0)); integral+=term;
                }
            }
            else integral=Math.Exp(x)*(x-1)+1;
            double energy=Finite(.5*nominal*voltage*voltage+Model.TransitTime.Typ*SaturationAmps*VoltageScale*integral);
            if(energy<0) throw new InvalidOperationException("Diffusion constitutive electrical storage became negative.");
            return energy;
        }
        public bool Matches(PartValue value)
        {
            return value?.Junction?.Diffusion!=null&&Model.SameCoefficients(value.Junction.Diffusion)
                &&Conduction.SaturationCurrent.Typ==value.Primary.Typ&&Conduction.Emission.Typ==value.Source.Typ&&value.SeriesResistance?.Typ==0;
        }
        private static double Finite(double value)
        {
            if(!double.IsFinite(value)) throw new InvalidOperationException("Diffusion constitutive evaluation overflow; candidate not accepted.");
            return value;
        }
    }
}
