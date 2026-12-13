using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Quasi-static single-population PN injection charge. Transit
    /// time is an electrical model coefficient, not a specified recovery time.</summary>
    public sealed class JunctionDiffusionModel
    {
        public ParameterSpec TransitTime { get; }
        public ParameterSpec BaseCapacitance { get; }
        public ParameterSpec MinimumVoltage { get; }
        public ParameterSpec MaximumVoltage { get; }
        public ParameterSpec MaximumFrequency { get; }
        public IEnumerable<ParameterSpec> Parameters => new[]{TransitTime,BaseCapacitance,MinimumVoltage,MaximumVoltage,MaximumFrequency};
        public JunctionDiffusionModel(ParameterSpec transitTime,ParameterSpec baseCapacitance,ParameterSpec minimumVoltage,ParameterSpec maximumVoltage,ParameterSpec maximumFrequency)
        {
            Check(transitTime,"TT","s",1e-15,1);
            Check(baseCapacitance,"Cbase","F",1e-18,1);
            Check(minimumVoltage,"VdiffMin","V",-1e6,-1e-9);
            Check(maximumVoltage,"VdiffMax","V",1e-9,100);
            Check(maximumFrequency,"FdiffMax","Hz",1e-9,1e15);
            TransitTime=transitTime; BaseCapacitance=baseCapacitance;
            MinimumVoltage=minimumVoltage; MaximumVoltage=maximumVoltage; MaximumFrequency=maximumFrequency;
        }
        private static void Check(ParameterSpec p,string name,string unit,double minimum,double maximum)
        {
            if(p==null||p.Name!=name||p.Unit!=unit||!double.IsFinite(p.Min)||!double.IsFinite(p.Typ)||!double.IsFinite(p.Max)
                ||p.Min<minimum||p.Max>maximum||p.Min>p.Typ||p.Typ>p.Max||p.Validity!=null&&!p.Validity.Contains(p.Typ))
                throw new ArgumentException("Invalid attributed diffusion-charge coefficient: "+name);
        }
        public static JunctionDiffusionModel Educational(double seconds,double farads,string basis)
        {
            var p=new Provenance(SourceKind.Estimated,"Educational quasi-static PN diffusion-charge model; no manufacturer calibration. "+basis,null,100);
            return new JunctionDiffusionModel(ParameterSpec.Exact("TT","s",seconds,p),ParameterSpec.Exact("Cbase","F",farads,p),
                ParameterSpec.Exact("VdiffMin","V",-20,p),ParameterSpec.Exact("VdiffMax","V",1.2,p),ParameterSpec.Exact("FdiffMax","Hz",1e9,p));
        }
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>MaximumFrequency.Typ)
                throw new InvalidOperationException("Diffusion charge is outside its declared frequency interval.");
            foreach(var p in Parameters)
            {
                if(p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new InvalidOperationException("Diffusion coefficient outside declared value interval: "+p.Name);
                if(frequency>0&&p.FrequencyValidity!=null&&!p.FrequencyValidity.Contains(frequency)) throw new InvalidOperationException("Diffusion coefficient outside declared frequency interval: "+p.Name);
            }
        }
        public bool SameCoefficients(JunctionDiffusionModel other)
        {
            return other!=null&&TransitTime.Typ==other.TransitTime.Typ&&BaseCapacitance.Typ==other.BaseCapacitance.Typ
                &&MinimumVoltage.Typ==other.MinimumVoltage.Typ&&MaximumVoltage.Typ==other.MaximumVoltage.Typ&&MaximumFrequency.Typ==other.MaximumFrequency.Typ;
        }
        public string Describe()
        {
            return "Quasi-static PN diffusion charge: TT="+N(TransitTime.Typ)+" s; constant background C="+N(BaseCapacitance.Typ)
                +" F. Q(V)=Cbase*V+TT*I_S(T)*(exp(V/(n*Vt))-1), zero-referenced at V=0."
                +" Terminal current is conduction plus dQ/dt. Reverse charge extraction depends on the actual external circuit, not a preset recovery-time animation."
                +" Accepted forward voltages must remain below the underlying exponential law's numerical-continuation knee. Requires explicit zero internal Rs; use external resistance."
                +" This is not a spatial transport, high-level-injection, PIN conductivity-modulation, avalanche, trapping, snappy-recovery, lifetime-distribution or manufacturer-qualified model. TT is NOT trr.";
        }
        private static string N(double value) { return value.ToString("G9",CultureInfo.InvariantCulture); }
    }
}
