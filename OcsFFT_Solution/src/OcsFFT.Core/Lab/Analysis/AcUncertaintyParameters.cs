using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcUncertaintyParameter
    {
        public string Key { get; internal set; }
        public ComponentInstanceId Owner { get; internal set; }
        public string Path { get; internal set; }
        public ParameterSpec Specification { get; internal set; }
    }
    public sealed class AcUncertaintyCircuit
    {
        public List<LabElement> Elements { get; internal set; }
        public ValueMap Values { get; internal set; }
        public List<DiodeElement> Diodes { get; internal set; }
    }
    public sealed class AcUncertaintyCatalog
    {
        private readonly List<LabElement> _elements;
        private readonly ValueMap _values=new ValueMap();
        private readonly List<DiodeElement> _diodes;
        private readonly List<AcUncertaintyParameter> _parameters=new List<AcUncertaintyParameter>();
        private readonly Dictionary<string,AcUncertaintyParameter> _byKey=new Dictionary<string,AcUncertaintyParameter>(StringComparer.Ordinal);
        public IReadOnlyList<AcUncertaintyParameter> Parameters => _parameters.AsReadOnly();
        public IReadOnlyList<string> HeldFixed { get; }
        private static string Key(ComponentInstanceId owner,string path)
        {
            return owner.Value.Length+":"+owner.Value+":"+path;
        }
        public AcUncertaintyCatalog(IList<LabElement> elements,ValueMap values,IList<DiodeElement> diodes,bool includeCoefficients=true)
        {
            if(elements==null||values==null)
                throw new ArgumentNullException();
            _elements=new List<LabElement>(elements);
            _diodes=diodes==null?new List<DiodeElement>():new List<DiodeElement>(diodes);
            var owners=new HashSet<ComponentInstanceId>();
            var held=new List<string>();
            foreach(var diode in _diodes) if(diode.Model.Extension!=null)
                foreach(var parameter in diode.Model.Extension.Parameters)
                {
                    if(parameter.Min!=parameter.Typ||parameter.Max!=parameter.Typ)
                        throw new ArgumentException("Extended junction coefficient uncertainty is not silently omitted: "+diode.Owner+" / "+parameter.Name);
                    held.Add(diode.Owner+" / fixed junction extension / "+parameter.Name);
                }
            foreach(var id in values.Ids)
            {
                PartValue v;
                if(values.TryGet(id,out v))
                    _values.Set(id,new PartValue(v.Primary,v.Source,v.SeriesResistance,v.Passive,v.SourceDefinition,v.Junction,v.Magnetic,v.Potentiometer));
            }
            foreach(var e in _elements)
            {
                if(e==null||!owners.Add(e.Owner))
                    throw new ArgumentException("Uncertainty primitives must be nonnull and uniquely owned.");
                PartValue value;
                if(_values.TryGet(e.Owner,out value))
                {
                    Match(e.Primary,value.Primary,e.Owner);
                    Match(e.Source,value.Source,e.Owner);
                    Match(e.SeriesResistance,value.SeriesResistance,e.Owner);
                }
                Add(e.Owner,"primary",e.Primary);
                Add(e.Owner,"source",e.Source);
                Add(e.Owner,"sourceRs",e.SeriesResistance);
                if(value?.Passive==null)
                    continue;
                var model=value.Passive;
                if(model.DoubleLayer!=null) held.Add(e.Owner+": double-layer construction/cell matching held fixed; no independent pore or cell-imbalance tolerance invented.");
                if(model.Oxide!=null) held.Add(e.Owner+": effective oxide geometry/C/ESR/leakage held fixed; no manufacturing pore tolerance invented.");
                if(model.Layered!=null) held.Add(e.Owner+": layered geometry and material inputs held fixed; no independent construction tolerance invented.");
                if(model.FilmRoll!=null) held.Add(e.Owner+": film roll geometry/C/ESR held fixed; no independent material/manufacturing tolerance is invented.");
                if(model.Construction!=null) held.Add(e.Owner+": constructed magnetic/conductor geometry held fixed; no independent nominal/DCR or cell material tolerance invented.");
                if(model.Winding!=null) held.Add(e.Owner+": physical winding held fixed; no independent nominal/DCR variation or manufacturing tolerance is invented.");
                if(model.Tuning!=null) held.Add(e.Owner+": static mechanical geometry/position held fixed; no independent nominal or geometry tolerance is invented.");
                if(model.Ideal)
                {
                    held.Add(e.Owner+": explicit ideal model; no nonideal coefficients activated.");
                    continue;
                }
                if(!includeCoefficients)
                {
                    held.Add(e.Owner+": passive coefficients held at typical by request.");
                    continue;
                }
                foreach(string name in PassiveModel.Keys)
                    Add(e.Owner,"passive/"+name,model[name]);
                if(model.Temperature!=null)
                    Add(e.Owner,"temperature/alpha",model.Temperature.Coefficient);
                if(model.NonlinearStorage!=null)
                {
                    Add(e.Owner,"storage/knee",model.NonlinearStorage.Knee);
                    Add(e.Owner,"storage/floor",model.NonlinearStorage.ResidualFraction);
                    held.Add(e.Owner+": nonlinear storage accepted-state maximum held fixed; sampling does not enlarge model validity.");
                }
                if(model.Thermal!=null)
                    held.Add(e.Owner+": thermal mass/mount coefficients held fixed; this campaign uses ambient-only AC, not electrothermal equilibrium.");
            }
            foreach(var d in _diodes)
            {
                if(d==null||!owners.Add(d.Owner))
                    throw new ArgumentException("Uncertainty diode ownership collides with another primitive.");
                if(includeCoefficients)
                {
                    Add(d.Owner,"diode/Is",d.Model.SaturationCurrent);
                    Add(d.Owner,"diode/n",d.Model.Emission);
                    Add(d.Owner,"diode/Rs",d.Model.SeriesResistance);
                }
                else
                    held.Add(d.Owner+": diode coefficients held at typical by request.");
            }
            _parameters.Sort((a,b)=>string.CompareOrdinal(a.Key,b.Key));
            HeldFixed=held.AsReadOnly();
        }
        private static void Match(ParameterSpec primitive,ParameterSpec declared,ComponentInstanceId owner)
        {
            if(primitive==null&&declared==null)
                return;
            if(primitive==null||declared==null||primitive.Unit!=declared.Unit||primitive.Min!=declared.Min||primitive.Typ!=declared.Typ||primitive.Max!=declared.Max)
                throw new ArgumentException("Primitive/value parameter mismatch in uncertainty snapshot: "+owner);
        }
        private void Add(ComponentInstanceId owner,string path,ParameterSpec parameter)
        {
            if(parameter==null)
                return;
            if(!double.IsFinite(parameter.Min)||!double.IsFinite(parameter.Max)||parameter.Min>parameter.Typ||parameter.Typ>parameter.Max)
                throw new ArgumentException("Uncertainty interval must be finite and ordered: "+owner+" / "+path);
            if(parameter.Min==parameter.Max)
                return;
            var item=new AcUncertaintyParameter {Key=Key(owner,path),Owner=owner,Path=path,Specification=parameter};
            if(_byKey.ContainsKey(item.Key))
                throw new ArgumentException("Duplicate uncertainty parameter key.");
            _byKey.Add(item.Key,item);
            _parameters.Add(item);
            if(_parameters.Count>128)
                throw new ArgumentException("AC uncertainty supports at most 128 varying parameters.");
        }
        private ParameterSpec Pick(ComponentInstanceId owner,string path,ParameterSpec original,IReadOnlyDictionary<string,double> assignments)
        {
            if(original==null)
                return null;
            double value;
            if(!assignments.TryGetValue(Key(owner,path),out value))
                return original;
            if(!double.IsFinite(value)||value<original.Min||value>original.Max)
                throw new ArgumentException("Sample outside declared interval: "+owner+" / "+path);
            var sampled=ParameterSpec.Exact(original.Name,original.Unit,value,original.Provenance);
            sampled.Validity=original.Validity;
            if(original.FrequencyValidity!=null)
                sampled.ValidWithinFrequency(original.FrequencyValidity.Min??0,original.FrequencyValidity.Max??double.MaxValue);
            return sampled;
        }
        private PassiveModel Model(ComponentInstanceId owner,PassiveModel original,IReadOnlyDictionary<string,double> assignments)
        {
            if(original==null)
                return null;
            var coefficients=new Dictionary<string,ParameterSpec>();
            foreach(string name in PassiveModel.Keys)
                coefficients.Add(name,Pick(owner,"passive/"+name,original[name],assignments));
            PassiveTemperatureModel temperature=null;
            if(original.Temperature!=null)
                temperature=new PassiveTemperatureModel(Pick(owner,"temperature/alpha",original.Temperature.Coefficient,assignments),original.Temperature.MinimumCelsius,original.Temperature.MaximumCelsius);
            NonlinearStorageModel storage=null;
            if(original.NonlinearStorage!=null)
            {
                var old=original.NonlinearStorage;
                storage=new NonlinearStorageModel(old.Kind,Pick(owner,"storage/knee",old.Knee,assignments),Pick(owner,"storage/floor",old.ResidualFraction,assignments),Pick(owner,"storage/maximum",old.MaximumAbsoluteState,assignments));
            }
            return new PassiveModel(original.Kind,original.Technology,original.Ideal,coefficients,original.Thermal,temperature,storage,original.LeakageAcrossPrimary,original.Tuning,original.Winding,original.FilmRoll,original.Layered,original.Oxide,original.DoubleLayer,original.Construction);
        }
        public AcUncertaintyCircuit Instantiate(IReadOnlyDictionary<string,double> assignments)
        {
            if(assignments==null)
                throw new ArgumentNullException(nameof(assignments));
            foreach(var pair in assignments)
            {
                if(!_byKey.ContainsKey(pair.Key))
                    throw new ArgumentException("Unknown uncertainty assignment: "+pair.Key);
            }
            var elements=new List<LabElement>();
            var changed=new ValueMap();
            foreach(var id in _values.Ids)
            {
                PartValue v;
                if(!_values.TryGet(id,out v))
                    continue;
                changed.Set(id,new PartValue(Pick(id,"primary",v.Primary,assignments),Pick(id,"source",v.Source,assignments),Pick(id,"sourceRs",v.SeriesResistance,assignments),Model(id,v.Passive,assignments),v.SourceDefinition,v.Junction));
            }
            foreach(var e in _elements)
                elements.Add(new LabElement(e.Owner,e.Kind,e.NetA,e.NetB,Pick(e.Owner,"primary",e.Primary,assignments),Pick(e.Owner,"source",e.Source,assignments),Pick(e.Owner,"sourceRs",e.SeriesResistance,assignments),e.RequiredStorageLaw));
            var diodes=new List<DiodeElement>();
            foreach(var d in _diodes)
            {
                var m=d.Model;
                var model=new DiodeModel(Pick(d.Owner,"diode/Is",m.SaturationCurrent,assignments),Pick(d.Owner,"diode/n",m.Emission,assignments),Pick(d.Owner,"diode/Rs",m.SeriesResistance,assignments),m.TemperatureKelvin,m.ReferenceTemperatureKelvin,m.Extension);
                diodes.Add(new DiodeElement(d.Owner,d.Anode,d.Cathode,model));
                if(_values.TryGet(d.Owner,out var originalValue))
                    changed.Set(d.Owner,new PartValue(model.SaturationCurrent,model.Emission,model.SeriesResistance,sourceDefinition:originalValue.SourceDefinition,junction:originalValue.Junction));
            }
            return new AcUncertaintyCircuit {Elements=elements,Values=changed,Diodes=diodes};
        }
        public IReadOnlyDictionary<string,double> TypicalAssignments()
        {
            var values=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var p in _parameters)
                values.Add(p.Key,p.Specification.Typ);
            return new ReadOnlyDictionary<string,double>(values);
        }
    }
}
