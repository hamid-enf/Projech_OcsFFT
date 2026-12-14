using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public sealed class DeviceDefinition
    {
        private readonly Dictionary<string,ParameterSpec> _parameters;
        public string Id { get; }
        public string Name { get; }
        public DeviceFamily Family { get; }
        public DevicePolarity Polarity { get; }
        public IReadOnlyList<string> TerminalNames { get; }
        public IReadOnlyList<ParameterSpec> Parameters => _parameters.Values.Select(Copy).ToList().AsReadOnly();
        public int AuxiliaryCount => Family==DeviceFamily.Igbt?1:0;
        public double Sign => Polarity==DevicePolarity.N?1:-1;
        public DeviceDefinition(string id,string name,DeviceFamily family,DevicePolarity polarity,IEnumerable<ParameterSpec> parameters)
        {
            DeviceRules.Id(id);
            DeviceRules.Named(family);
            DeviceRules.Named(polarity);
            if(string.IsNullOrWhiteSpace(name)||name.Length>200) throw new ArgumentException("Bounded explicit model name required.");
            if(family==DeviceFamily.Igbt&&polarity!=DevicePolarity.N)
                throw new ArgumentException("This IGBT macro supports N-channel gate injection only; P-channel behavior is not fabricated.");
            var list=parameters?.ToList()??throw new ArgumentNullException(nameof(parameters));
            var rules=DeviceParameterRules.For(family);
            if(list.Count!=rules.Count||list.Any(p=>p==null)||list.Select(p=>p.Name).Distinct().Count()!=list.Count)
                throw new ArgumentException("Complete distinct model coefficient inventory required.");
            _parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var rule in rules)
            {
                var parameter=list.SingleOrDefault(p=>p.Name==rule.Key);
                rule.Check(parameter);
                _parameters.Add(rule.Key,Copy(parameter));
            }
            if(family==DeviceFamily.Igbt&&Value("antiparallelDiodeEnabled")!=0&&Value("antiparallelDiodeEnabled")!=1)
                throw new ArgumentException("Co-pack diode option must be explicitly zero or one.");
            Id=id;
            Name=name;
            Family=family;
            Polarity=polarity;
            TerminalNames=Array.AsReadOnly(family==DeviceFamily.Bipolar?new[] {"collector","base","emitter"}:
                family==DeviceFamily.Mosfet?new[] {"drain","gate","source"}:new[] {"collector","gate","emitter"});
        }
        public double Value(string key)
        {
            return _parameters.TryGetValue(key,out var value)?value.Typ:throw new ArgumentException("Coefficient is not part of this model: "+key);
        }
        public ParameterSpec Parameter(string key)
        {
            return _parameters.TryGetValue(key,out var value)?Copy(value):throw new ArgumentException("Unknown model coefficient.");
        }
        public DeviceDefinition With(string key,double value,Provenance provenance)
        {
            var rule=DeviceParameterRules.Find(Family,key);
            var replacement=ParameterSpec.Exact(key,rule.Unit,value,provenance);
            rule.Check(replacement);
            var parameters=Parameters.Where(p=>p.Name!=key).Concat(new[] {replacement});
            return new DeviceDefinition(Id,Name,Family,Polarity,parameters);
        }
        private static ParameterSpec Copy(ParameterSpec parameter)
        {
            var copy=ParameterSpec.Exact(parameter.Name,parameter.Unit,parameter.Typ,parameter.Provenance);
            if(parameter.Validity!=null) copy.ValidWithin(parameter.Validity.Min,parameter.Validity.Max);
            return copy;
        }
        public string Describe()
        {
            var text=new StringBuilder(Name+"\n"+Family+" / "+Polarity+"; "+Id+"\n");
            text.AppendLine(DeviceParameterRules.Limitations(Family));
            text.AppendLine("Every coefficient is exact within this explicit model, not a guaranteed measured device value. Manufacturer ratings and calibrated parameter extraction are not supplied.");
            foreach(var rule in DeviceParameterRules.For(Family))
            {
                var parameter=Parameter(rule.Key);
                text.Append(parameter).Append("; ").Append(rule.Meaning).Append("; ").AppendLine(parameter.Provenance.ToString());
            }
            return text.ToString();
        }
    }
    public static class EducationalDevices
    {
        public static DeviceDefinition Create(DeviceFamily family,DevicePolarity polarity)
        {
            DeviceRules.Named(family);
            DeviceRules.Named(polarity);
            var values=new Dictionary<string,double>(StringComparer.Ordinal) {
                {"temperatureK",298.15},{"maximumAbsTerminalVolts",100},{"maximumAbsCurrent",100},
                {"junctionSaturationA",1e-14},{"junctionEmission",1},{"junctionContinuation",35},
                {"junctionCapacitanceF",1e-10},{"reverseLeakageS",1e-9}
            };
            if(family==DeviceFamily.Bipolar)
            {
                values.Add("forwardAlpha",.99);
                values.Add("reverseAlpha",.5);
                values.Add("forwardTransitSeconds",1e-8);
                values.Add("reverseTransitSeconds",2e-8);
                values.Add("baseCollectorCapacitanceF",2e-11);
            }
            else
            {
                values.Add("thresholdVolts",3);
                values.Add("channelBeta",.1);
                values.Add("gateSourceCapacitanceF",1e-9);
                values.Add("gateDrainCapacitanceF",1e-10);
                values.Add("gateLeakageS",1e-10);
                if(family==DeviceFamily.Mosfet) values.Add("channelLambda",.01);
                else
                {
                    values.Add("kneeVolts",.6);
                    values.Add("outputScaleVolts",.3);
                    values.Add("carrierLifetimeSeconds",2e-5);
                    values.Add("carrierCurrentScaleA",1);
                    values.Add("antiparallelDiodeEnabled",0);
                }
            }
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit educational model assumptions; no manufacturer part number or calibrated ratings");
            var parameters=DeviceParameterRules.For(family).Select(rule=>ParameterSpec.Exact(rule.Key,rule.Unit,values[rule.Key],provenance));
            return new DeviceDefinition("educational."+family.ToString().ToLowerInvariant()+"."+polarity.ToString().ToLowerInvariant(),
                "Educational "+polarity+" "+family,family,polarity,parameters);
        }
    }
}
