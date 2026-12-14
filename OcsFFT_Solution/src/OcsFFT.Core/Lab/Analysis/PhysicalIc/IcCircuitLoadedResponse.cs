using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitLoadedResponse
    {
        public IReadOnlyDictionary<string,Complex> Volts { get; }
        public IReadOnlyDictionary<string,Complex> IntoDevice { get; }
        public IReadOnlyDictionary<string,Complex> IntoTermination { get; }
        public string Reference { get; }
        public double Hertz { get; }
        public double MaximumKcl { get; }
        public double DeviceRealPower { get; }
        public double ResistorRealPower { get; }
        public double TerminationHeat { get; }
        public double SourcesDelivered { get; }
        public double PowerClosure => SourcesDelivered-TerminationHeat-DeviceRealPower;
        public IcCircuitLoadedResponse(IcCircuitGraph graph,string reference,double hertz,IEnumerable<GeneralIcLocalTermination> terminations)
        {
            if(graph==null||!graph.Pins.Contains(reference)) throw new ArgumentException("Actual circuit graph and exact explicit reference required.");
            var pins=graph.Pins.Where(p=>p!=reference).ToArray();
            var terms=terminations?.ToArray()??throw new ArgumentNullException(nameof(terminations));
            if(terms.Length!=pins.Length||terms.Any(t=>t==null)||terms.Select(t=>t.Pin).Distinct(StringComparer.Ordinal).Count()!=pins.Length||pins.Any(p=>!terms.Any(t=>t.Pin==p))) throw new ArgumentException("Every nonreference pin requires exactly one explicit open/finite source termination.");
            var y=new IcCircuitAdmittance(graph,hertz);
            var matrix=new Complex[pins.Length,pins.Length];
            var rhs=new Complex[pins.Length];
            for(int row=0;row<pins.Length;row++)
            {
                for(int column=0;column<pins.Length;column++) matrix[row,column]=y.Entry(pins[row],pins[column]);
                var term=terms.Single(t=>t.Pin==pins[row]);
                if(term.IsOpen) continue;
                double g=1/term.Ohms.Value;
                matrix[row,row]+=g;
                rhs[row]+=g*term.Source;
            }
            var solution=IcCircuitLinearAlgebra.Solve(matrix,rhs);
            var volts=pins.Select((pin,index)=>(pin,index)).ToDictionary(p=>p.pin,p=>solution[p.index],StringComparer.Ordinal);
            volts.Add(reference,Complex.Zero);
            var currents=y.Currents(volts);
            var termination=graph.Pins.ToDictionary(p=>p,p=>Complex.Zero,StringComparer.Ordinal);
            double heat=0,source=0;
            foreach(var term in terms.Where(t=>!t.IsOpen))
            {
                Complex amps=(volts[term.Pin]-term.Source)/term.Ohms.Value;
                termination[term.Pin]=amps;
                termination[reference]-=amps;
                heat+=.5*amps.Magnitude*amps.Magnitude*term.Ohms.Value;
                source-=.5*(term.Source*Complex.Conjugate(amps)).Real;
            }
            double device=graph.Pins.Sum(p=>.5*(volts[p]*Complex.Conjugate(currents[p])).Real);
            double resistorHeat=0;
            foreach(var branch in graph.Elements.Where(e=>e.Kind==IcCircuitElementKind.Resistor))
            {
                Complex delta=volts[branch.From]-volts[branch.To];
                resistorHeat+=.5*delta.Magnitude*delta.Magnitude/branch.Coefficient;
            }
            Volts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(volts);
            IntoDevice=currents;
            IntoTermination=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(termination);
            Reference=reference;
            Hertz=hertz;
            MaximumKcl=graph.Pins.Max(p=>Complex.Abs(currents[p]+termination[p]));
            DeviceRealPower=device;
            ResistorRealPower=resistorHeat;
            TerminationHeat=heat;
            SourcesDelivered=source;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate explicitly terminated frozen-coefficient response\n");
            text.AppendLine("Reference "+Reference+"; "+N(Hertz)+" Hz; maximum all-terminal KCL "+N(MaximumKcl)+" A");
            foreach(var pin in Volts) text.AppendLine(pin.Key+" | V "+N(pin.Value.Real)+" + j"+N(pin.Value.Imaginary)+" | into-device A "+N(IntoDevice[pin.Key].Real)+" + j"+N(IntoDevice[pin.Key].Imaginary));
            text.AppendLine("Device / resistor real power "+N(DeviceRealPower)+" / "+N(ResistorRealPower)+" W; terminations "+N(TerminationHeat)+" W; source delivered "+N(SourcesDelivered)+" W; closure "+N(PowerClosure)+" W");
            text.AppendLine("Peak infinitesimal phasors use 0.5*V*conj(I). All sources/loads are caller-explicit, with no hidden default pin grounding except the named reference. This passive frozen-equivalent network does not perturb actual memory, source programs, endpoint temperature or accepted fields. Nonlinear rectifier slopes, thermal feedback and sampled logic transfer are not included. These separate incremental powers must not be added to the actual transient energy ledger.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,peak_V_real,peak_V_imag,device_A_real,device_A_imag,termination_A_real,termination_A_imag\n");
            foreach(var pin in Volts) text.AppendLine(string.Join(",",pin.Key,N(pin.Value.Real),N(pin.Value.Imaginary),N(IntoDevice[pin.Key].Real),N(IntoDevice[pin.Key].Imaginary),N(IntoTermination[pin.Key].Real),N(IntoTermination[pin.Key].Imaginary)));
            return text.ToString();
        }
    }
}
