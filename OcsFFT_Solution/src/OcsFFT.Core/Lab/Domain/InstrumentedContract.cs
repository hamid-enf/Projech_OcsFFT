using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum InstrumentedFamily
    {
        NtcThermistor,
        PlatinumRtd,
        Photodiode,
        HallVoltageSensor,
        MatedConnector,
        LinearRegulator,
        SynchronousBuck,
        InstrumentationAmplifier,
        HighSpeedAmplifier
    }
    public sealed class InstrumentedRule
    {
        public string Key { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double EducationalValue { get; }
        public string Meaning { get; }
        public InstrumentedRule(string key,string unit,double minimum,double maximum,double value,string meaning)
        {
            if(string.IsNullOrWhiteSpace(key)||unit==null||string.IsNullOrWhiteSpace(meaning)) throw new ArgumentException("Named dimensional law input required.");
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||!double.IsFinite(value)||minimum>value||value>maximum) throw new ArgumentException("Finite ordered input bounds required.");
            Key=key;
            Unit=unit;
            Minimum=minimum;
            Maximum=maximum;
            EducationalValue=value;
            Meaning=meaning;
        }
    }
    public sealed class InstrumentedInputs
    {
        private readonly Dictionary<string,ParameterSpec> _values;
        private readonly InstrumentedRule[] _rules;
        public string Id { get; }
        public IReadOnlyList<InstrumentedRule> Rules { get; }
        public InstrumentedInputs(string id,IEnumerable<InstrumentedRule> rules,IEnumerable<ParameterSpec> values)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>120) throw new ArgumentException("Bounded model identity required.");
            Id=id;
            _rules=Bounded(rules,100,nameof(rules));
            var list=Bounded(values,100,nameof(values));
            if(_rules.Length==0||_rules.Length>100||_rules.Any(r=>r==null)||_rules.Select(r=>r.Key).Distinct(StringComparer.Ordinal).Count()!=_rules.Length) throw new ArgumentException("Unique bounded dimensional law inventory required.");
            if(list.Length!=_rules.Length||list.Any(p=>p==null)||list.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=list.Length) throw new ArgumentException("Exact complete attributed input inventory required.");
            _values=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var rule in _rules)
            {
                var p=list.SingleOrDefault(v=>v.Name==rule.Key);
                if(p==null||!p.IsExact||p.Unit!=rule.Unit||!double.IsFinite(p.Typ)||p.Typ<rule.Minimum||p.Typ>rule.Maximum) throw new ArgumentException("Input outside declared law contract: "+rule.Key);
                if(string.IsNullOrWhiteSpace(p.Provenance?.Reference)||p.FrequencyValidity!=null||p.Validity!=null&&!p.Validity.Contains(p.Typ)) throw new ArgumentException("Exact attributed, supported scalar input required: "+rule.Key);
                _values.Add(p.Name,Clone(p));
            }
            Rules=Array.AsReadOnly(_rules);
        }
        internal static T[] Bounded<T>(IEnumerable<T> source,int maximum,string name)
        {
            if(source==null) throw new ArgumentNullException(name);
            var values=new List<T>();
            foreach(var value in source)
            {
                if(values.Count==maximum) throw new ArgumentException("Input inventory exceeds its supported budget.",name);
                values.Add(value);
            }
            return values.ToArray();
        }
        private static ParameterSpec Clone(ParameterSpec p)
        {
            return p.Clone();
        }
        public double this[string key] => _values.TryGetValue(key,out var value)?value.Typ:throw new ArgumentException("No such coefficient in this independent law: "+key);
        public IReadOnlyList<ParameterSpec> Export() => Array.AsReadOnly(_rules.Select(r=>Clone(_values[r.Key])).ToArray());
        public static IEnumerable<ParameterSpec> Educational(IEnumerable<InstrumentedRule> rules)
        {
            var source=new Provenance(SourceKind.UserDefined,"Educational assumed construction; not a manufacturer part, calibrated sensor, or certified connector/regulator");
            var bounded=Bounded(rules,100,nameof(rules));
            if(bounded.Any(r=>r==null)) throw new ArgumentException("Educational rules cannot contain null.");
            return bounded.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,source)).ToArray();
        }
        public static InstrumentedRule Rule(string key,string unit,double lo,double hi,double value,string meaning) => new InstrumentedRule(key,unit,lo,hi,value,meaning);
        public static void Finite(double value,string name)
        {
            if(!double.IsFinite(value)) throw new ArgumentException("Finite "+name+" required.");
        }
        public static void Range(double value,double lo,double hi,string name)
        {
            if(!double.IsFinite(value)||value<lo||value>hi) throw new ArgumentException(name+" outside explicit support.");
        }
    }
    public static class InstrumentedIdentity
    {
        public static string StableId(InstrumentedFamily family)
        {
            return family switch {
                InstrumentedFamily.NtcThermistor=>"physical.sensor.ntc",
                InstrumentedFamily.PlatinumRtd=>"physical.sensor.platinum-rtd",
                InstrumentedFamily.Photodiode=>"physical.sensor.photodiode",
                InstrumentedFamily.HallVoltageSensor=>"physical.sensor.hall-voltage",
                InstrumentedFamily.MatedConnector=>"physical.connector.mated-pair",
                InstrumentedFamily.LinearRegulator=>"physical.power.linear-regulator",
                InstrumentedFamily.SynchronousBuck=>"physical.power.synchronous-buck",
                InstrumentedFamily.InstrumentationAmplifier=>"physical.amplifier.instrumentation",
                InstrumentedFamily.HighSpeedAmplifier=>"physical.amplifier.high-speed",
                _=>throw new ArgumentException("Unknown instrumented family.")
            };
        }
        public static string Description(InstrumentedFamily family)
        {
            return family switch {
                InstrumentedFamily.NtcThermistor=>"NTC bead · electrothermal beta-law resistance",
                InstrumentedFamily.PlatinumRtd=>"Platinum RTD · Callendar–Van Dusen resistance",
                InstrumentedFamily.Photodiode=>"Photodiode · radiant current / junction capacitance",
                InstrumentedFamily.HallVoltageSensor=>"Hall sensor · signed B / ratiometric powered output",
                InstrumentedFamily.MatedConnector=>"Mated connector · individual paths / engagement / heating",
                InstrumentedFamily.LinearRegulator=>"Linear regulator · dropout / current limit / thermal shutdown",
                InstrumentedFamily.SynchronousBuck=>"Synchronous buck · actual PWM / inductor / capacitor / sampled PI",
                InstrumentedFamily.InstrumentationAmplifier=>"Instrumentation amplifier · two inputs / CMRR / loading",
                InstrumentedFamily.HighSpeedAmplifier=>"High-speed voltage amplifier · two poles / slew / output RC",
                _=>throw new ArgumentException("Unknown instrumented family.")
            };
        }
    }
}
