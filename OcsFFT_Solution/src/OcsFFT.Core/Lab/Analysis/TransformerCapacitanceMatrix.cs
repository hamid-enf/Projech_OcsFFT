using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerCapacitanceMatrix
    {
        private readonly double[,] _matrix;
        private readonly List<(int A,int B,double Farads)> _pairs=new List<(int,int,double)>();
        public IReadOnlyList<string> Terminals { get; }
        public int Order => Terminals.Count;
        public TransformerCapacitanceMatrix(TransformerConstruction construction)
        {
            if(construction==null) throw new ArgumentNullException(nameof(construction));
            var terminals=new List<string>();
            for(int winding=0;winding<construction.WindingCount;winding++)
            {
                terminals.Add("w"+(winding+1)+".dot");
                terminals.Add("w"+(winding+1)+".end");
            }
            Terminals=terminals.AsReadOnly();
            _matrix=new double[Order,Order];
            for(int winding=0;winding<construction.WindingCount;winding++)
            {
                Add(winding*2,winding*2+1,construction.Value(TransformerConstruction.Key(winding,"selfCapacitance")));
                if(winding>0) Add(0,winding*2,construction.Value("interwindingCapacitance"));
            }
            for(int row=0;row<Order;row++)
            {
                double sum=0,scale=0;
                for(int column=0;column<Order;column++)
                {
                    sum+=_matrix[row,column];
                    scale+=Math.Abs(_matrix[row,column]);
                    if(_matrix[row,column]!=_matrix[column,row]) throw new InvalidOperationException("Terminal capacitance matrix is not reciprocal.");
                }
                if(Math.Abs(sum)>1e-24+1e-12*scale) throw new InvalidOperationException("Transformer terminal capacitance matrix has a hidden datum connection.");
            }
        }
        private void Add(int a,int b,double capacitance)
        {
            if(capacitance==0) return;
            _matrix[a,a]+=capacitance;
            _matrix[b,b]+=capacitance;
            _matrix[a,b]-=capacitance;
            _matrix[b,a]-=capacitance;
            _pairs.Add((a,b,capacitance));
        }
        public double Entry(int row,int column) => _matrix[row,column];
        public IReadOnlyList<double> Charges(IReadOnlyList<double> terminalVolts)
        {
            Validate(terminalVolts);
            var charge=new double[Order];
            for(int row=0;row<Order;row++)
                for(int column=0;column<Order;column++) charge[row]+=_matrix[row,column]*terminalVolts[column];
            double scale=charge.Sum(q=>Math.Abs(q));
            if(charge.Any(q=>!double.IsFinite(q))||Math.Abs(charge.Sum())>1e-24+scale*1e-12)
                throw new InvalidOperationException("Transformer terminal capacitive charge does not conserve.");
            return Array.AsReadOnly(charge);
        }
        public double Energy(IReadOnlyList<double> terminalVolts)
        {
            Validate(terminalVolts);
            var charge=Charges(terminalVolts);
            double matrixEnergy=0,pairEnergy=0;
            for(int terminal=0;terminal<Order;terminal++) matrixEnergy+=.5*terminalVolts[terminal]*charge[terminal];
            foreach(var pair in _pairs)
            {
                double voltage=terminalVolts[pair.A]-terminalVolts[pair.B];
                pairEnergy+=.5*pair.Farads*voltage*voltage;
            }
            if(!double.IsFinite(pairEnergy)||pairEnergy<0||Math.Abs(matrixEnergy-pairEnergy)>1e-20+pairEnergy*1e-10)
                throw new InvalidOperationException("Transformer terminal pair-energy and matrix-energy identities disagree.");
            return pairEnergy;
        }
        private void Validate(IReadOnlyList<double> voltage)
        {
            if(voltage==null||voltage.Count!=Order||voltage.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e6))
                throw new ArgumentException("Complete finite bounded terminal-voltage vector in dot/end order required.");
        }
        public string Csv()
        {
            var text=new StringBuilder("# Maxwell terminal capacitance matrix. Diagonal/off-diagonal entries are not independent capacitors; no implicit ground or insulation rating.\nrow_terminal,column_terminal,farads\n");
            for(int row=0;row<Order;row++)
                for(int column=0;column<Order;column++)
                    text.Append(Terminals[row]).Append(',').Append(Terminals[column]).Append(',').Append(_matrix[row,column].ToString("G17",CultureInfo.InvariantCulture)).AppendLine();
            return text.ToString();
        }
        public string Describe()
        {
            return "Terminal capacitance matrix: "+Order+" explicit dot/end nodes; "+_pairs.Count+" positive physical pair capacitors. Row sums vanish, so a uniform voltage translation does not charge the model. Interwinding capacitance couples displacement current but does not create a DC conductive connection. This lumped network does not model distributed winding resonances, shields, creepage, breakdown or safety isolation.";
        }
    }
}
