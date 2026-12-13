using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Lumped intrinsic-region charge control with an independent
    /// one-species excess-carrier charge. Not a spatial drift-diffusion mesh.</summary>
    public sealed class PinCarrierModel
    {
        public ParameterSpec Lifetime { get; }
        public ParameterSpec IntrinsicWidth { get; }
        public ParameterSpec MobilitySum { get; }
        public ParameterSpec EquilibriumCharge { get; }
        public ParameterSpec ExtractionCharge { get; }
        public ParameterSpec ChargeScale { get; }
        public ParameterSpec MaximumCharge { get; }
        public ParameterSpec ContactResistance { get; }
        public ParameterSpec SeedConductance { get; }
        public ParameterSpec LeakageConductance { get; }
        public ParameterSpec MinimumVoltage { get; }
        public ParameterSpec MaximumVoltage { get; }
        public ParameterSpec MaximumFrequency { get; }
        public ParameterSpec MaximumField { get; }
        public IEnumerable<ParameterSpec> Parameters => new[]{Lifetime,IntrinsicWidth,MobilitySum,EquilibriumCharge,ExtractionCharge,ChargeScale,
            MaximumCharge,ContactResistance,SeedConductance,LeakageConductance,MinimumVoltage,MaximumVoltage,MaximumFrequency,MaximumField};
        public PinCarrierModel(ParameterSpec lifetime,ParameterSpec width,ParameterSpec mobility,ParameterSpec equilibrium,ParameterSpec extraction,
            ParameterSpec scale,ParameterSpec maximumCharge,ParameterSpec contact,ParameterSpec seed,ParameterSpec leakage,ParameterSpec minimumVoltage,
            ParameterSpec maximumVoltage,ParameterSpec maximumFrequency,ParameterSpec maximumField)
        {
            Check(lifetime,"tauPIN","s",1e-12,10);
            Check(width,"WiPIN","m",1e-9,.1);
            Check(mobility,"muPIN","m2/(V*s)",1e-8,100);
            Check(equilibrium,"QeqPIN","C",1e-24,1);
            Check(extraction,"QcutPIN","C",1e-24,1);
            Check(scale,"QscalePIN","C",1e-24,1);
            Check(maximumCharge,"QmaxPIN","C",1e-24,100);
            Check(contact,"RcPIN","ohm",0,1e9);
            Check(seed,"GseedPIN","S",1e-18,1e6);
            Check(leakage,"GleakPIN","S",0,1e6);
            Check(minimumVoltage,"VminPIN","V",-1e6,-1e-9);
            Check(maximumVoltage,"VmaxPIN","V",1e-9,1e6);
            Check(maximumFrequency,"FmaxPIN","Hz",1e-9,1e15);
            Check(maximumField,"EmaxPIN","V/m",1,1e9);
            if(maximumCharge.Min<scale.Max||maximumCharge.Max/scale.Min>1e6)
                throw new ArgumentException("PIN charge scale must fit its entire maximum-charge interval within a million normalized units.");
            Lifetime=lifetime; IntrinsicWidth=width; MobilitySum=mobility; EquilibriumCharge=equilibrium; ExtractionCharge=extraction;
            ChargeScale=scale; MaximumCharge=maximumCharge; ContactResistance=contact; SeedConductance=seed; LeakageConductance=leakage;
            MinimumVoltage=minimumVoltage; MaximumVoltage=maximumVoltage; MaximumFrequency=maximumFrequency; MaximumField=maximumField;
        }
        private static void Check(ParameterSpec p,string name,string unit,double minimum,double maximum)
        {
            if(p==null||p.Name!=name||p.Unit!=unit||!double.IsFinite(p.Min)||!double.IsFinite(p.Typ)||!double.IsFinite(p.Max)
                ||p.Min<minimum||p.Max>maximum||p.Min>p.Typ||p.Typ>p.Max||p.Validity!=null&&!p.Validity.Contains(p.Typ))
                throw new ArgumentException("Invalid attributed PIN carrier coefficient: "+name);
        }
        public static PinCarrierModel FromParameters(IEnumerable<ParameterSpec> parameters)
        {
            if(parameters==null) throw new ArgumentNullException(nameof(parameters));
            var map=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var p in parameters)
                if(p==null||!map.TryAdd(p.Name,p)) throw new ArgumentException("Null/duplicate PIN coefficient.");
            string[] names={"tauPIN","WiPIN","muPIN","QeqPIN","QcutPIN","QscalePIN","QmaxPIN","RcPIN","GseedPIN","GleakPIN","VminPIN","VmaxPIN","FmaxPIN","EmaxPIN"};
            if(map.Count!=names.Length) throw new ArgumentException("Unknown/missing PIN carrier coefficient.");
            foreach(var name in names) if(!map.ContainsKey(name)) throw new ArgumentException("Missing PIN carrier coefficient: "+name);
            return new PinCarrierModel(map[names[0]],map[names[1]],map[names[2]],map[names[3]],map[names[4]],map[names[5]],map[names[6]],
                map[names[7]],map[names[8]],map[names[9]],map[names[10]],map[names[11]],map[names[12]],map[names[13]]);
        }
        public static PinCarrierModel Educational()
        {
            var p=new Provenance(SourceKind.Estimated,"Educational lumped PIN intrinsic-region carrier model; not a calibrated device or spatial transport solution",null,100);
            ParameterSpec P(string name,string unit,double value) => ParameterSpec.Exact(name,unit,value,p);
            return new PinCarrierModel(P("tauPIN","s",2e-6),P("WiPIN","m",40e-6),P("muPIN","m2/(V*s)",.12),
                P("QeqPIN","C",1e-15),P("QcutPIN","C",1e-14),P("QscalePIN","C",1e-9),P("QmaxPIN","C",1e-5),
                P("RcPIN","ohm",.5),P("GseedPIN","S",1e-7),P("GleakPIN","S",1e-9),P("VminPIN","V",-20),P("VmaxPIN","V",5),P("FmaxPIN","Hz",1e8),P("EmaxPIN","V/m",1e5));
        }
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>MaximumFrequency.Typ)
                throw new InvalidOperationException("PIN excitation is outside the explicit lumped-model frequency interval.");
            foreach(var p in Parameters)
            {
                if(p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new InvalidOperationException("PIN coefficient outside attributed value interval: "+p.Name);
                if(frequency>0&&p.FrequencyValidity!=null&&!p.FrequencyValidity.Contains(frequency)) throw new InvalidOperationException("PIN coefficient outside attributed frequency interval: "+p.Name);
            }
        }
        public void Validate(double voltage,double charge)
        {
            if(!double.IsFinite(voltage)||voltage<MinimumVoltage.Typ||voltage>MaximumVoltage.Typ||!double.IsFinite(charge)||charge<0||charge>MaximumCharge.Typ)
                throw new InvalidOperationException("PIN terminal voltage or independent carrier charge is outside its supported interval.");
        }
        public bool SameCoefficients(PinCarrierModel other)
        {
            if(other==null) return false;
            using(var a=Parameters.GetEnumerator()) using(var b=other.Parameters.GetEnumerator())
                while(a.MoveNext()) if(!b.MoveNext()||a.Current.Name!=b.Current.Name||a.Current.Typ!=b.Current.Typ) return false;
            return true;
        }
        public string Describe()
        {
            return "Independent lumped PIN carrier charge Q >= 0, with dQ/dt=Itransport-Q/tau. Intrinsic-region conductance G=Gseed+(mu_n+mu_p)*Q/Wi^2; contact resistance is explicit. "
                +"The charge-dependent junction potential is nVt*ln(1+Q/Qeq). For reverse transport, Q/(Q+Qcut) smoothly removes extraction as the stored population vanishes. "
                +"Terminal current is transport plus explicit ohmic leakage. At fixed Q the terminal response is resistive; Q evolves independently and is not replaced by a Q(V) capacitor. "
                +"Lifetime="+Lifetime.Typ.ToString("G9",CultureInfo.InvariantCulture)+" s; intrinsic width="+IntrinsicWidth.Typ.ToString("G9",CultureInfo.InvariantCulture)+" m. "
                +"Qeq, seed conductance and extraction regularization are explicit educational coefficients. No Is-based calibration, prescribed trr, avalanche, trapping, self-heating, velocity saturation, distributed carrier profile, field-dependent mobility, depletion capacitance or manufacturer qualification is inferred. "
                +"Accepted intrinsic voltage-drop/width field estimates must not exceed explicit EmaxPIN; this is a model-validity limit, not breakdown strength. Valid only as a low-field, uniform-population charge-control approximation; Wi affects bulk conductivity, not certified mechanical dimensions. BE integration only. Electrical carrier free-energy storage and recombination dissipation are tracked separately from the internal numerical state capacitor.";
        }
    }
}
