using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldLoadedResponse
    {
        public IReadOnlyDictionary<string,Complex> Volts { get; }
        public IReadOnlyDictionary<string,Complex> IntoDevice { get; }
        public double MaximumKcl { get; }
        public TrackHoldLocalResponse Origin { get; }
        public TrackHoldLoadedResponse(TrackHoldLocalResponse local,IEnumerable<GeneralIcLocalTermination> terminations)
        {
            Origin=local??throw new ArgumentNullException(nameof(local));
            var pins=local.Pins.Where(p=>p!="VSS").ToArray();
            var terms=terminations?.ToArray()??throw new ArgumentNullException(nameof(terminations));
            if(terms.Length!=pins.Length||terms.Any(t=>t==null)||terms.Select(t=>t.Pin).Distinct(StringComparer.Ordinal).Count()!=pins.Length||pins.Any(p=>!terms.Any(t=>t.Pin==p))) throw new ArgumentException("Every non-VSS local terminal needs exactly one explicit open/finite source termination.");
            var matrix=new Complex[pins.Length,pins.Length];
            var rhs=new Complex[pins.Length];
            for(int row=0;row<pins.Length;row++)
            {
                for(int column=0;column<pins.Length;column++) matrix[row,column]=local.Entry(pins[row],pins[column]);
                var term=terms.Single(t=>t.Pin==pins[row]);
                if(term.IsOpen) continue;
                matrix[row,row]+=1/term.Ohms.Value;
                rhs[row]+=term.Source/term.Ohms.Value;
            }
            var solution=IcCircuitLinearAlgebra.Solve(matrix,rhs);
            var volts=pins.Select((pin,index)=>(pin,index)).ToDictionary(p=>p.pin,p=>solution[p.index],StringComparer.Ordinal);
            volts.Add("VSS",Complex.Zero);
            Volts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,Complex>(volts);
            IntoDevice=local.Currents(volts);
            double maximum=0;
            foreach(var term in terms)
            {
                Complex load=term.IsOpen?Complex.Zero:(volts[term.Pin]-term.Source)/term.Ohms.Value;
                maximum=Math.Max(maximum,Complex.Abs(IntoDevice[term.Pin]+load));
            }
            MaximumKcl=maximum;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Origin.Describe());
            text.AppendLine("Separate explicit finite Thevenin loads; VSS incremental reference; max nonreference KCL "+N(MaximumKcl)+" A");
            foreach(var pin in Volts) text.AppendLine(pin.Key+" | peak V "+N(pin.Value.Real)+" + j"+N(pin.Value.Imaginary)+" | into-device A "+N(IntoDevice[pin.Key].Real)+" + j"+N(IntoDevice[pin.Key].Imaginary));
            text.AppendLine("These are explicit separate infinitesimal loads, not a guessed extraction of the actual source programs. Command/temperature remain frozen. No local result is inserted into the actual trajectory or energy ledger.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,peak_V_real,peak_V_imag,into_A_real,into_A_imag\n");
            foreach(var p in Volts) text.AppendLine(string.Join(",",p.Key,N(p.Value.Real),N(p.Value.Imaginary),N(IntoDevice[p.Key].Real),N(IntoDevice[p.Key].Imaginary)));
            return text.ToString();
        }
    }
}
