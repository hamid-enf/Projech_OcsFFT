using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class AssemblyQuantity
    {
        public string Unit { get; }
        public double Value { get; }
        public AssemblyQuantity(string unit,double value)
        {
            if(unit==null||!double.IsFinite(value)) throw new InvalidOperationException("Finite dimensioned assembly observation required.");
            Unit=unit;
            Value=value;
        }
    }
    internal sealed class AssemblyEvaluation
    {
        private readonly AssemblyUnknownLayout _layout;
        private readonly double[] _vector;
        private readonly bool[] _written;
        private readonly bool _retainObservations;
        private readonly Dictionary<string,double> _currents=new Dictionary<string,double>(StringComparer.Ordinal);
        private readonly Dictionary<string,AssemblyQuantity> _observations=new Dictionary<string,AssemblyQuantity>(StringComparer.Ordinal);
        public double[] Residual { get; }
        public bool Strict { get; }
        public IReadOnlyDictionary<string,double> Currents => _currents;
        public IReadOnlyDictionary<string,AssemblyQuantity> Observations => _observations;
        public double ReferenceCurrent { get; private set; }
        public AssemblyEvaluation(AssemblyUnknownLayout layout,double[] vector,bool strict,bool retainObservations=true)
        {
            if(strict&&!retainObservations) throw new ArgumentException("Accepted assembly evaluation requires complete observations.");
            _retainObservations=retainObservations;
            _layout=layout;
            _vector=vector;
            Strict=strict;
            Residual=new double[layout.Count];
            _written=new bool[layout.Count];
            foreach(var node in layout.Document.Nodes.Where(n=>n.Id!="0")) _written[layout.Index("node."+node.Id)]=true;
            foreach(var part in layout.Document.Components)
                foreach(string pin in part.PinIds) _currents.Add(part.Id+":"+pin,0);
        }
        public double Pin(AssemblyComponent part,string pin) => _layout.Pin(_vector,part,pin);
        public double Voltage(AssemblyComponent part,string plus,string minus) => Pin(part,plus)-Pin(part,minus);
        public double State(AssemblyComponent part,string key) => _layout.State(_vector,part,key);
        public void Equation(AssemblyComponent part,string key,double value)
        {
            int index=_layout.Index(part.Id+"."+key);
            if(_written[index]) throw new InvalidOperationException("An internal state equation was stamped twice.");
            if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite coupled state residual.");
            Residual[index]=value;
            _written[index]=true;
        }
        public void Current(AssemblyComponent part,string pin,double intoDevice)
        {
            if(!double.IsFinite(intoDevice)) throw new InvalidOperationException("Nonfinite physical terminal current.");
            string node=part.Node(pin);
            _currents[part.Id+":"+pin]+=intoDevice;
            if(node=="0") ReferenceCurrent+=intoDevice;
            else Residual[_layout.Index("node."+node)]+=intoDevice;
        }
        public void Pair(AssemblyComponent part,string plus,string minus,double current)
        {
            Current(part,plus,current);
            Current(part,minus,-current);
        }
        public void Observe(AssemblyComponent part,string key,string unit,double value)
        {
            // Newton/Jacobian probes need the same equations, terminal currents and
            // finite-value checks, but must not allocate a full discarded receipt.
            // Accepted strict evaluations always retain the complete inventory.
            if(unit==null||!double.IsFinite(value)) throw new InvalidOperationException("Finite dimensioned assembly observation required.");
            if(!_retainObservations) return;
            if(!_observations.TryAdd(part.Id+"."+key,new AssemblyQuantity(unit,value))) throw new InvalidOperationException("Duplicate assembly observation identity.");
        }
        public void Validate()
        {
            if(_written.Any(w=>!w)) throw new InvalidOperationException("Incomplete coupled equation inventory.");
            foreach(var part in _layout.Document.Components)
            {
                double sum=0,power=0,scale=0;
                foreach(string pin in part.PinIds)
                {
                    double current=_currents[part.Id+":"+pin];
                    sum+=current;
                    scale+=Math.Abs(current);
                    power+=Pin(part,pin)*current;
                }
                if(part.Infrastructure==null&&Math.Abs(sum)>1e-12+scale*1e-12) throw new InvalidOperationException("Component terminal currents do not conserve charge: "+part.Id);
                if(part.Infrastructure!=null&&Strict&&Math.Abs(sum)>1e-6+scale*1e-10) throw new InvalidOperationException("Accepted infrastructure interface exceeds internal KCL residual budget.");
                Observe(part,"terminal-power","W",power);
            }
        }
        public double Norm()
        {
            double norm=0;
            for(int index=0;index<Residual.Length;index++) norm=Math.Max(norm,Math.Abs(Residual[index])/_layout.Variables[index].ResidualScale);
            return norm;
        }
    }
    internal static class AssemblyDeviceStamps
    {
        public static AssemblyEvaluation Evaluate(AssemblyUnknownLayout layout,double[] vector,AssemblyInterval interval,bool strict,bool retainObservations=true)
        {
            var evaluation=new AssemblyEvaluation(layout,vector,strict,retainObservations);
            foreach(var part in layout.Document.Components)
            {
                if(part.Infrastructure!=null) AssemblyInfrastructureStamp.Apply(evaluation,layout,part,interval);
                else if(part.Primitive.HasValue) AssemblyPassiveStamp.Apply(evaluation,layout,part,interval);
                else if(part.Instrumented!=null) AssemblyInstrumentedStamp.Apply(evaluation,layout,part,interval);
                else if(part.Analog!=null) AssemblyAnalogStamp.Apply(evaluation,layout,part,interval);
                else AssemblyIsolatedStamp.Apply(evaluation,layout,part,interval);
            }
            evaluation.Validate();
            return evaluation;
        }
    }
}
