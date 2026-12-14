using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitResistance
    {
        public string From { get; }
        public string To { get; }
        public double Ohms { get; }
        public IReadOnlyDictionary<string,double> UnitAmpVolts { get; }
        public double JoulePower { get; }
        public double ResidualAmps { get; }
        public IcCircuitResistance(IcCircuitGraph graph,string from,string to)
        {
            if(graph==null||from==to||!graph.Pins.Contains(from)||!graph.Pins.Contains(to)) throw new ArgumentException("Existing distinct frozen-circuit resistance terminals required.");
            var edges=graph.Elements.Where(p=>p.Kind==IcCircuitElementKind.Resistor).ToArray();
            var reachable=new HashSet<string>(StringComparer.Ordinal) {to};
            bool added;
            do
            {
                added=false;
                foreach(var edge in edges)
                {
                    if(reachable.Contains(edge.From)&&reachable.Add(edge.To)) added=true;
                    if(reachable.Contains(edge.To)&&reachable.Add(edge.From)) added=true;
                }
            } while(added);
            if(!reachable.Contains(from)) throw new ArgumentException("No finite resistive path between explicit terminals; infinite resistance is not replaced by hidden grounding.");
            var pins=graph.Pins.Where(p=>p!=to&&reachable.Contains(p)).ToArray();
            var matrix=new Complex[pins.Length,pins.Length];
            foreach(var edge in edges.Where(p=>reachable.Contains(p.From)&&reachable.Contains(p.To)))
            {
                int a=Array.IndexOf(pins,edge.From),b=Array.IndexOf(pins,edge.To);
                double g=1/edge.Coefficient;
                if(a>=0) matrix[a,a]+=g;
                if(b>=0) matrix[b,b]+=g;
                if(a>=0&&b>=0) {matrix[a,b]-=g;matrix[b,a]-=g;}
            }
            var rhs=new Complex[pins.Length];
            rhs[Array.IndexOf(pins,from)]=Complex.One;
            var solution=IcCircuitLinearAlgebra.Solve(matrix,rhs);
            var volts=pins.Select((pin,index)=>(pin,index)).ToDictionary(p=>p.pin,p=>solution[p.index].Real,StringComparer.Ordinal);
            volts.Add(to,0);
            Ohms=volts[from];
            double power=0;
            foreach(var edge in edges.Where(p=>reachable.Contains(p.From)&&reachable.Contains(p.To)))
            {
                double delta=volts[edge.From]-volts[edge.To];
                power+=delta*delta/edge.Coefficient;
            }
            JoulePower=power;
            ResidualAmps=IcCircuitLinearAlgebra.MaximumResidual(matrix,solution,rhs);
            UnitAmpVolts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(volts);
            From=from;
            To=to;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate frozen-resistor effective resistance\n");
            text.AppendLine(From+" to "+To+": "+N(Ohms)+" ohm; unit-amp Joule power "+N(JoulePower)+" W; algebraic residual "+N(ResidualAmps)+" A");
            foreach(var pin in UnitAmpVolts) text.AppendLine(pin.Key+" | unit-current response "+N(pin.Value)+" V");
            text.AppendLine("Only the connected finite resistor subgraph is solved, with the explicit receiving terminal as reference. Other disconnected components are omitted, not silently grounded. Capacitors open and ideal bias-current incremental derivative vanishes. All retained resistor coefficients are frozen, including nonlinear rectifier equivalent resistance; this is not its differential input resistance or an actual 1 A operating point. Unit excitation is a linear normalization only and is never installed into the actual graph. No heating or support claim is made for that hypothetical current.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,unit_amp_response_V\n");
            foreach(var pin in UnitAmpVolts) text.AppendLine(pin.Key+","+N(pin.Value));
            return text.ToString();
        }
    }
}
