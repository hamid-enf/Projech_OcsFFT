using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public enum DeviceFamily { Bipolar, Mosfet, Igbt }
    public enum DevicePolarity { N, P }
    public sealed class DeviceParameterRule
    {
        public string Key { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public string Meaning { get; }
        public DeviceParameterRule(string key,string unit,double minimum,double maximum,string meaning)
        {
            Key=key;
            Unit=unit;
            Minimum=minimum;
            Maximum=maximum;
            Meaning=meaning;
        }
        public void Check(ParameterSpec parameter)
        {
            if(parameter==null||parameter.Name!=Key||parameter.Unit!=Unit||!parameter.IsExact)
                throw new ArgumentException("An exact attributed SI model coefficient is required: "+Key);
            DeviceRules.Range(parameter.Typ,Key,Minimum,Maximum);
            if(parameter.Validity!=null&&!parameter.Validity.Contains(parameter.Typ))
                throw new ArgumentException("Model coefficient excludes itself: "+Key);
            if(parameter.FrequencyValidity!=null)
                throw new ArgumentException("Time-domain coefficient cannot silently discard a frequency validity restriction: "+Key);
            if(parameter.Provenance==null||string.IsNullOrWhiteSpace(parameter.Provenance.Reference))
                throw new ArgumentException("An explicit reference/assumption is required: "+Key);
        }
    }
    public static class DeviceParameterRules
    {
        private static DeviceParameterRule R(string key,string unit,double min,double max,string meaning)
        {
            return new DeviceParameterRule(key,unit,min,max,meaning);
        }
        private static readonly DeviceParameterRule[] Common={
            R("temperatureK","K",200,500,"Imposed isothermal junction temperature, not ambient or a solved thermal state"),
            R("maximumAbsTerminalVolts","V",.1,2000,"Declared numerical/model terminal-difference validity; not breakdown rating"),
            R("maximumAbsCurrent","A",1e-9,1e5,"Declared model current validity; not safe operating area"),
            R("junctionSaturationA","A",1e-20,.01,"Saturation scale at imposed temperature; BJT uses reciprocal transport Is with Ies=Is/alphaF and Ics=Is/alphaR"),
            R("junctionEmission","1",.5,4,"Junction ideality factor"),
            R("junctionContinuation","1",10,60,"Dimensionless exponential-to-linear numerical continuation threshold"),
            R("junctionCapacitanceF","F",0,.01,"Constant junction capacitance approximation"),
            R("reverseLeakageS","S",0,.01,"Explicit linear leakage conductance; no hidden gmin")
        };
        private static readonly DeviceParameterRule[] Bipolar={
            R("forwardAlpha","1",.01,.999999,"Forward transport alpha, not a guaranteed hFE table value"),
            R("reverseAlpha","1",.001,.999999,"Reverse transport alpha"),
            R("forwardTransitSeconds","s",0,.01,"Forward diffusion-charge coefficient"),
            R("reverseTransitSeconds","s",0,.01,"Reverse diffusion-charge coefficient"),
            R("baseCollectorCapacitanceF","F",0,.01,"Constant base-collector depletion approximation")
        };
        private static readonly DeviceParameterRule[] Mos={
            R("thresholdVolts","V",.01,30,"Normalized enhancement-mode threshold"),
            R("channelBeta","A/V2",1e-8,1e4,"Long-channel square-law beta"),
            R("channelLambda","1/V",0,1,"Channel-length modulation coefficient"),
            R("gateSourceCapacitanceF","F",0,.01,"Constant differential gate-source capacitance"),
            R("gateDrainCapacitanceF","F",0,.01,"Constant differential gate-drain capacitance"),
            R("gateLeakageS","S",0,.001,"Explicit gate-source leakage conductance")
        };
        private static readonly DeviceParameterRule[] Igbt={
            R("thresholdVolts","V",.01,30,"Gate threshold in the explicit unidirectional IGBT macro law"),
            R("channelBeta","A/V2",1e-8,1e4,"Gate-controlled carrier injection coefficient"),
            R("kneeVolts","V",.001,10,"Forward output knee of the bipolar output macro law"),
            R("outputScaleVolts","V",.001,100,"Collector voltage scale for bounded forward conduction"),
            R("carrierLifetimeSeconds","s",1e-9,1,"Stored-carrier relaxation lifetime"),
            R("carrierCurrentScaleA","A",1e-8,1e4,"Carrier-state normalization current, not a physical capacitor"),
            R("gateSourceCapacitanceF","F",0,.01,"Constant gate-emitter capacitance"),
            R("gateDrainCapacitanceF","F",0,.01,"Constant gate-collector capacitance"),
            R("gateLeakageS","S",0,.001,"Explicit gate-emitter leakage"),
            R("antiparallelDiodeEnabled","1",0,1,"Exactly zero or one; explicit co-pack diode option, never intrinsic IGBT diode")
        };
        public static IReadOnlyList<DeviceParameterRule> For(DeviceFamily family)
        {
            DeviceRules.Named(family);
            var specific=family==DeviceFamily.Bipolar?Bipolar:family==DeviceFamily.Mosfet?Mos:Igbt;
            return Array.AsReadOnly(Common.Concat(specific).ToArray());
        }
        public static DeviceParameterRule Find(DeviceFamily family,string key)
        {
            return For(family).SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Unknown model coefficient: "+key);
        }
        public static string Limitations(DeviceFamily family)
        {
            switch(family)
            {
                case DeviceFamily.Bipolar:
                    return "Isothermal Ebers-Moll transport with explicit constant depletion and forward/reverse diffusion charge. No Early effect, avalanche, high injection, distributed base resistance, self-heating or manufacturer calibration.";
                case DeviceFamily.Mosfet:
                    return "Enhancement-mode square-law channel with source/drain reversal, explicit body diode and constant charge-conserving Cgs/Cgd/Cds. No subthreshold transport, nonlinear Coss, avalanche, velocity saturation or thermal feedback.";
                case DeviceFamily.Igbt:
                    return "Separate unidirectional gate-injection/bipolar-output macro model with a stored-carrier relaxation state and optional explicit co-pack diode. Not a MOSFET alias. Carrier state is a normalized transport state, not stored electrostatic energy. No latch-up, breakdown, reverse blocking qualification or manufacturer switching calibration.";
                default: throw new ArgumentException("Unknown device family.");
            }
        }
    }
    internal static class DeviceRules
    {
        internal static void Range(double value,string name,double minimum,double maximum)
        {
            if(!double.IsFinite(value)||value<minimum||value>maximum)
                throw new ArgumentException("Finite bounded value required: "+name+" ["+minimum.ToString("G6",CultureInfo.InvariantCulture)+", "+maximum.ToString("G6",CultureInfo.InvariantCulture)+"]");
        }
        internal static void Id(string id)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||id.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='.'&&c!='-'&&c!='_'))
                throw new ArgumentException("Explicit bounded ASCII identity required.");
        }
        internal static void Named<T>(T value) where T:struct,Enum
        {
            if(!Enum.IsDefined(typeof(T),value)) throw new ArgumentException("Unknown enumeration value.");
        }
    }
}
