using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum AcUncertaintySampling
    {
        UniformDeclaredIntervals,
        JointEndpoints
    }
    public sealed class AcUncertaintyDesign
    {
        public AcUncertaintySampling Mode { get; }
        public ulong Seed { get; }
        public int Samples { get; }
        public IReadOnlyDictionary<string,string> ParameterGroups { get; }
        internal AcUncertaintyCatalog Catalog { get; }
        private readonly List<string> _groups;
        private readonly IReadOnlyList<AcUncertaintyParameter> _parameters;
        public int GroupCount => _groups.Count;
        public AcUncertaintyDesign(AcUncertaintyCatalog catalog,AcUncertaintySampling mode,int samples,ulong seed,
            IReadOnlyDictionary<string,string> correlationGroups=null)
        {
            if(catalog==null||!Enum.IsDefined(typeof(AcUncertaintySampling),mode))
                throw new ArgumentException("Invalid AC uncertainty sampling design.");
            Catalog=catalog;
            _parameters=catalog.Parameters;
            Mode=mode;
            Seed=seed;
            var names=new Dictionary<string,string>(StringComparer.Ordinal);
            var known=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in _parameters)
                known.Add(p.Key);
            if(correlationGroups!=null)
            {
                foreach(var pair in correlationGroups)
                {
                    if(!known.Contains(pair.Key)||string.IsNullOrWhiteSpace(pair.Value)||pair.Value.Length>160)
                        throw new ArgumentException("Correlation group names an unknown parameter or empty/oversized group.");
                }
            }
            var groups=new SortedSet<string>(StringComparer.Ordinal);
            foreach(var p in _parameters)
            {
                string label=p.Key;
                bool shared=false;
                if(correlationGroups!=null&&correlationGroups.TryGetValue(p.Key,out string explicitGroup))
                {
                    shared=true;
                    label=explicitGroup;
                }
                string group=(shared?"group:":"independent:")+label;
                names.Add(p.Key,group);
                groups.Add(group);
            }
            _groups=new List<string>(groups);
            ParameterGroups=new ReadOnlyDictionary<string,string>(names);
            if(mode==AcUncertaintySampling.JointEndpoints)
            {
                if(_groups.Count>8)
                    throw new ArgumentException("Joint endpoint enumeration supports at most eight independent groups (256 combinations); no subset is silently selected.");
                Samples=_groups.Count==0?1:1<<_groups.Count;
            }
            else
            {
                if(samples<2||samples>256)
                    throw new ArgumentException("Uniform campaigns require 2..256 samples.");
                Samples=_groups.Count==0?1:samples;
            }
        }
        public IReadOnlyList<IReadOnlyDictionary<string,double>> Generate()
        {
            var rows=new List<IReadOnlyDictionary<string,double>>();
            var random=new Sequence(Seed);
            for(int sample=0;sample<Samples;sample++)
            {
                var fractions=new Dictionary<string,double>(StringComparer.Ordinal);
                for(int i=0;i<_groups.Count;i++)
                {
                    double fraction=Mode==AcUncertaintySampling.JointEndpoints?((sample&(1<<i))==0?0:1):random.NextUnit();
                    fractions.Add(_groups[i],fraction);
                }
                var assignments=new Dictionary<string,double>(StringComparer.Ordinal);
                foreach(var p in _parameters)
                {
                    double t=fractions[ParameterGroups[p.Key]];
                    double value=t==0?p.Specification.Min:t==1?p.Specification.Max:(1-t)*p.Specification.Min+t*p.Specification.Max;
                    if(!double.IsFinite(value))
                        throw new ArgumentException("Sample interpolation exceeds finite numeric support.");
                    assignments.Add(p.Key,value);
                }
                rows.Add(new ReadOnlyDictionary<string,double>(assignments));
            }
            return rows.AsReadOnly();
        }
        private sealed class Sequence
        {
            private ulong _state;
            public Sequence(ulong seed)
            {
                _state=seed;
            }
            private ulong Next()
            {
                unchecked
                {
                    _state+=0x9E3779B97F4A7C15UL;
                    ulong z=_state;
                    z=(z^(z>>30))*0xBF58476D1CE4E5B9UL;
                    z=(z^(z>>27))*0x94D049BB133111EBUL;
                    return z^(z>>31);
                }
            }
            public double NextUnit()
            {
                return (Next()>>11)*(1.0/9007199254740992.0);
            }
        }
    }
}
