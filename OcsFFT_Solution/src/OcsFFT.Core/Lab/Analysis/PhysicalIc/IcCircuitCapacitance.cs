using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitCapacitance
    {
        private readonly double[,] _matrix;
        public IReadOnlyList<string> Pins { get; }
        public double StoredJoules { get; }
        public double MatrixJoules { get; }
        public double GaugeResidual { get; }
        public IcCircuitCapacitance(IcCircuitGraph graph)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            Pins=graph.Pins;
            _matrix=new double[Pins.Count,Pins.Count];
            double stored=0;
            int Index(string pin)
            {
                for(int i=0;i<Pins.Count;i++) if(Pins[i]==pin) return i;
                throw new ArgumentException("Actual capacitor terminal required.");
            }
            foreach(var capacitor in graph.Elements.Where(p=>p.Kind==IcCircuitElementKind.Capacitor))
            {
                int a=Index(capacitor.From),b=Index(capacitor.To);
                double c=capacitor.Coefficient;
                _matrix[a,a]+=c;
                _matrix[b,b]+=c;
                _matrix[a,b]-=c;
                _matrix[b,a]-=c;
                stored+=capacitor.FieldEnergy;
            }
            double energy=0,gauge=0;
            for(int row=0;row<Pins.Count;row++)
            {
                double sum=0;
                for(int column=0;column<Pins.Count;column++)
                {
                    energy+=.5*graph.Volts[Pins[row]]*_matrix[row,column]*graph.Volts[Pins[column]];
                    sum+=_matrix[row,column];
                }
                gauge=Math.Max(gauge,Math.Abs(sum));
            }
            StoredJoules=stored;
            MatrixJoules=energy;
            GaugeResidual=gauge;
        }
        public double Entry(string row,string column)
        {
            int i=-1,j=-1;
            for(int k=0;k<Pins.Count;k++)
            {
                if(Pins[k]==row) i=k;
                if(Pins[k]==column) j=k;
            }
            if(i<0||j<0) throw new ArgumentException("Existing exact capacitance matrix pins required.");
            return _matrix[i,j];
        }
        public IReadOnlyDictionary<string,double> PlateCharges(IReadOnlyDictionary<string,double> volts)
        {
            if(volts==null||volts.Count!=Pins.Count||Pins.Any(p=>!volts.ContainsKey(p))||volts.Values.Any(p=>!double.IsFinite(p))) throw new ArgumentException("Complete finite explicit pin-potential inventory required.");
            var result=Pins.ToDictionary(p=>p,p=>0.0,StringComparer.Ordinal);
            for(int row=0;row<Pins.Count;row++)
                for(int column=0;column<Pins.Count;column++) result[Pins[row]]+=_matrix[row,column]*volts[Pins[column]];
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(result);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual declared pin-capacitance Maxwell matrix\n");
            text.AppendLine("Direct field energy "+N(StoredJoules)+" J; 0.5*v^T*C*v "+N(MatrixJoules)+" J; row-sum gauge residual "+N(GaugeResidual)+" F");
            text.AppendLine("Diagonal entries sum incident capacitances; mutual entries are negative pair capacitances. All terminals, including actual VSS, remain explicit. Uniformly shifting every pin potential changes no plate charge or energy. This matrix contains ONLY declared macro pin capacitances, not package parasitic extraction, internal transistor charge, PCB coupling, substrate fields or frequency-dependent dielectric loss. A zero VDD row means the declared macro omits VDD storage, not that real hardware has none. Capacitance values are not inferred from explanatory geometry.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("row_pin,column_pin,farads\n");
            foreach(string row in Pins)
                foreach(string column in Pins) text.AppendLine(row+","+column+","+N(Entry(row,column)));
            return text.ToString();
        }
    }
}
