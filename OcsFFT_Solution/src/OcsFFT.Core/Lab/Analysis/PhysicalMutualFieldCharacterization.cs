using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalMutualPort
    {
        public string Winding { get; }
        public string DotPin { get; }
        public string EndPin { get; }
        public double CopperOhms { get; }
        internal PhysicalMutualPort(string winding,string dotPin,string endPin,double copperOhms)
        {
            Winding=winding;
            DotPin=dotPin;
            EndPin=endPin;
            CopperOhms=copperOhms;
        }
    }
    public sealed class PhysicalMutualFieldCharacterization
    {
        public string Component { get; }
        public string Field { get; }
        public double Hertz { get; }
        public IReadOnlyList<PhysicalMutualPort> Ports { get; }
        private readonly Complex[,] _impedance;
        public Complex Impedance(int responseWinding,int drivenCurrentWinding)
        {
            if(responseWinding<0||drivenCurrentWinding<0||responseWinding>=Ports.Count||drivenCurrentWinding>=Ports.Count) throw new ArgumentOutOfRangeException(nameof(responseWinding));
            return _impedance[responseWinding,drivenCurrentWinding];
        }
        public PhysicalMutualFieldCharacterization(AssemblyComponent component,string fieldId,double hertz)
        {
            if(component?.Infrastructure==null||!double.IsFinite(hertz)||hertz<0||hertz>1e9) throw new ArgumentException("Actual independent coupled winding network and explicit nonnegative characterization frequency <=1 GHz numerical envelope required.");
            var network=component.Infrastructure;
            var field=network.MutualFields.SingleOrDefault(f=>f.Id==fieldId)??throw new ArgumentException("Exact actual retained mutual-field identity required.");
            if(network.MutualFields.Count!=1||network.Branches.Count!=field.Windings.Count*2) throw new ArgumentException("This analytic terminal matrix requires exactly one original shared field with its separate series copper paths. No parallel/capacitive/other branches may be silently dropped.");
            var ports=new List<PhysicalMutualPort>();
            var used=new HashSet<string>(StringComparer.Ordinal);
            foreach(string winding in field.Windings)
            {
                var branch=network.Branches.Single(b=>b.Id==winding);
                var copper=network.Branches.SingleOrDefault(b=>b.Kind==InfrastructureBranchKind.Resistance&&b.Negative==branch.Positive)??throw new ArgumentException("Complete explicitly oriented series winding copper path required.");
                var dot=network.Nodes.Single(n=>n.Id==copper.Positive);
                var end=network.Nodes.Single(n=>n.Id==branch.Negative);
                var internalNode=network.Nodes.Single(n=>n.Id==branch.Positive);
                if(dot.Pin==null||end.Pin==null||internalNode.Pin!=null||network.Branches.Count(b=>b.Positive==internalNode.Id||b.Negative==internalNode.Id)!=2)
                    throw new ArgumentException("Unambiguous independent winding dot/copper/field/end topology required; no grounded or loaded internal node reduction is guessed.");
                if(!used.Add(copper.Id)||!used.Add(branch.Id)) throw new ArgumentException("Shared copper paths cannot be counted as independent winding impedances.");
                ports.Add(new PhysicalMutualPort(winding,dot.Pin,end.Pin,copper.Value));
            }
            if(network.Pins.Count!=ports.Count*2||ports.SelectMany(p=>new[] {p.DotPin,p.EndPin}).Distinct(StringComparer.Ordinal).Count()!=network.Pins.Count)
                throw new ArgumentException("All isolated winding ports must remain explicit; common-ended/autotransformer reductions are not assumed.");
            Component=component.Id;
            Field=field.Id;
            Hertz=hertz;
            Ports=ports.AsReadOnly();
            _impedance=new Complex[ports.Count,ports.Count];
            for(int row=0;row<ports.Count;row++)
                for(int column=0;column<ports.Count;column++)
                    _impedance[row,column]=new Complex(row==column?ports[row].CopperOhms:0,2*Math.PI*hertz*field.Inductance(row,column));
        }
        public IReadOnlyList<Complex> VoltagesForCurrents(IReadOnlyList<Complex> currents)
        {
            if(currents==null||currents.Count!=Ports.Count||currents.Any(i=>!Finite(i))) throw new ArgumentException("Every actual winding current phasor must be explicitly supplied.");
            var voltage=new Complex[Ports.Count];
            for(int row=0;row<Ports.Count;row++)
            {
                for(int column=0;column<Ports.Count;column++) voltage[row]+=_impedance[row,column]*currents[column];
                if(!Finite(voltage[row])) throw new InvalidOperationException("Actual retained mutual matrix exceeds finite phasor support.");
            }
            return Array.AsReadOnly(voltage);
        }
        public PhysicalMutualLoadedResponse Loaded(int drivenWinding,double sourceOhms,IReadOnlyList<double?> loadOhms)
        {
            return new PhysicalMutualLoadedResponse(this,drivenWinding,sourceOhms,loadOhms);
        }
        public string Describe()
        {
            var text=new StringBuilder("Independent retained complete isolated-winding impedance matrix\n");
            text.Append(Component).Append('/').Append(Field).Append(" | ").Append(N(Hertz)).AppendLine(" Hz");
            text.AppendLine("V(dot-end)=Z * I(entering dot); peak phasors. Copper is explicit series resistance. Mutual signs come only from original dot orientation.");
            for(int row=0;row<Ports.Count;row++)
            {
                text.Append("Port ").Append(row+1).Append(" ").Append(Ports[row].DotPin).Append(" → ").AppendLine(Ports[row].EndPin);
                for(int column=0;column<Ports.Count;column++) text.Append("  Z[").Append(row+1).Append(',').Append(column+1).Append("] = ").Append(C(_impedance[row,column])).AppendLine(" ohm");
            }
            text.AppendLine("The 1 GHz cap is a numerical envelope, not physical bandwidth qualification. This linear local construction matrix is not the complete main circuit's AC response, a manufacturer trace, saturation/hysteresis prediction or safety-isolation certificate. No fixed driven winding is imposed; driving any actual winding changes the relevant response.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,field,frequency_Hz,response_winding,current_winding,Z_real_ohm,Z_imag_ohm,response_dot,response_end,current_dot,current_end\n");
            for(int row=0;row<Ports.Count;row++)
                for(int column=0;column<Ports.Count;column++)
                    text.Append(Q(Component)).Append(',').Append(Q(Field)).Append(',').Append(N(Hertz)).Append(',').Append(row+1).Append(',').Append(column+1).Append(',').Append(N(_impedance[row,column].Real)).Append(',').Append(N(_impedance[row,column].Imaginary)).Append(',').Append(Q(Ports[row].DotPin)).Append(',').Append(Q(Ports[row].EndPin)).Append(',').Append(Q(Ports[column].DotPin)).Append(',').Append(Q(Ports[column].EndPin)).AppendLine();
            return text.ToString();
        }
        internal static bool Finite(Complex value) => double.IsFinite(value.Real)&&double.IsFinite(value.Imaginary);
        internal static string C(Complex value) => N(value.Real)+(value.Imaginary<0?" - ":" + ")+N(Math.Abs(value.Imaginary))+"j";
        internal static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        internal static string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
    }
    public sealed class PhysicalMutualLoadedResponse
    {
        public int DrivenWinding { get; }
        public double SourceOhms { get; }
        public IReadOnlyList<double?> LoadOhms { get; }
        public IReadOnlyList<Complex> Currents { get; }
        public IReadOnlyList<Complex> Voltages { get; }
        public double InputWatts { get; }
        public double SourceLossWatts { get; }
        public double CopperLossWatts { get; }
        public double LoadWatts { get; }
        public double PowerResidual { get; }
        public double MaximumEquationResidual { get; }
        internal PhysicalMutualLoadedResponse(PhysicalMutualFieldCharacterization matrix,int drivenWinding,double sourceOhms,IReadOnlyList<double?> loadOhms)
        {
            if(drivenWinding<0||drivenWinding>=matrix.Ports.Count||!double.IsFinite(sourceOhms)||sourceOhms<=0||sourceOhms>1e12||loadOhms==null||loadOhms.Count!=matrix.Ports.Count)
                throw new ArgumentException("Explicit actual driven winding, positive finite source resistance and complete independent termination inventory required.");
            if(loadOhms[drivenWinding].HasValue) throw new ArgumentException("Driven port termination is its explicit source impedance; an additional hidden parallel load is not inserted.");
            foreach(var load in loadOhms)
                if(load.HasValue&&(!double.IsFinite(load.Value)||load.Value<=0||load.Value>1e12)) throw new ArgumentException("Every receiving load must be explicitly open or finite positive resistance <=1e12 ohm.");
            int count=matrix.Ports.Count;
            var equations=new Complex[count,count];
            var rhs=new Complex[count];
            for(int row=0;row<count;row++)
            {
                if(row!=drivenWinding&&!loadOhms[row].HasValue)
                {
                    equations[row,row]=1;
                    continue;
                }
                for(int column=0;column<count;column++) equations[row,column]=matrix.Impedance(row,column);
                equations[row,row]+=row==drivenWinding?sourceOhms:loadOhms[row].Value;
                rhs[row]=row==drivenWinding?Complex.One:Complex.Zero;
            }
            var currents=Solve(equations,rhs);
            var volts=matrix.VoltagesForCurrents(currents);
            double residual=0,copper=0,loads=0;
            for(int row=0;row<count;row++)
            {
                Complex error=row==drivenWinding?volts[row]+sourceOhms*currents[row]-Complex.One:loadOhms[row].HasValue?volts[row]+loadOhms[row].Value*currents[row]:currents[row];
                residual=Math.Max(residual,error.Magnitude);
                copper+=.5*matrix.Ports[row].CopperOhms*currents[row].Magnitude*currents[row].Magnitude;
                if(row!=drivenWinding&&loadOhms[row].HasValue) loads+=.5*loadOhms[row].Value*currents[row].Magnitude*currents[row].Magnitude;
            }
            double input=.5*currents[drivenWinding].Real;
            double sourceLoss=.5*sourceOhms*currents[drivenWinding].Magnitude*currents[drivenWinding].Magnitude;
            double powerResidual=input-sourceLoss-copper-loads;
            if(!double.IsFinite(powerResidual)||residual>1e-8||Math.Abs(powerResidual)>1e-12+1e-8*Math.Max(Math.Abs(input),sourceLoss+copper+loads))
                throw new InvalidOperationException("Loaded complete winding response failed independently reconstructed termination/power closure; no partial response is published.");
            DrivenWinding=drivenWinding;
            SourceOhms=sourceOhms;
            LoadOhms=Array.AsReadOnly(loadOhms.ToArray());
            Currents=Array.AsReadOnly(currents);
            Voltages=volts;
            InputWatts=input;
            SourceLossWatts=sourceLoss;
            CopperLossWatts=copper;
            LoadWatts=loads;
            PowerResidual=powerResidual;
            MaximumEquationResidual=residual;
        }
        private static Complex[] Solve(Complex[,] matrix,Complex[] rhs)
        {
            int count=rhs.Length;
            var a=(Complex[,])matrix.Clone();
            var b=(Complex[])rhs.Clone();
            for(int row=0;row<count;row++)
            {
                double scale=Enumerable.Range(0,count).Max(c=>a[row,c].Magnitude);
                if(!double.IsFinite(scale)||scale==0) throw new InvalidOperationException("Singular explicit winding termination equation.");
                for(int column=0;column<count;column++) a[row,column]/=scale;
                b[row]/=scale;
            }
            for(int column=0;column<count;column++)
            {
                int pivot=column;
                for(int row=column+1;row<count;row++) if(a[row,column].Magnitude>a[pivot,column].Magnitude) pivot=row;
                if(a[pivot,column].Magnitude<1e-13) throw new InvalidOperationException("Ill-conditioned winding characterization; no hidden shunt or regularization.");
                if(pivot!=column)
                {
                    for(int k=column;k<count;k++) (a[column,k],a[pivot,k])=(a[pivot,k],a[column,k]);
                    (b[column],b[pivot])=(b[pivot],b[column]);
                }
                for(int row=column+1;row<count;row++)
                {
                    Complex factor=a[row,column]/a[column,column];
                    for(int k=column;k<count;k++) a[row,k]-=factor*a[column,k];
                    b[row]-=factor*b[column];
                }
            }
            var result=new Complex[count];
            for(int row=count-1;row>=0;row--)
            {
                Complex sum=b[row];
                for(int column=row+1;column<count;column++) sum-=a[row,column]*result[column];
                result[row]=sum/a[row,row];
                if(!PhysicalMutualFieldCharacterization.Finite(result[row])) throw new InvalidOperationException("Nonfinite winding current phasor.");
            }
            return result;
        }
        public string Describe()
        {
            var text=new StringBuilder("Explicit LOCAL characterization terminations — does not alter or replace MAIN wiring\n");
            text.Append("Driven actual winding: ").Append(DrivenWinding+1).Append("; peak source emf 1 V; source resistance ").Append(PhysicalMutualFieldCharacterization.N(SourceOhms)).AppendLine(" ohm");
            for(int index=0;index<Currents.Count;index++)
            {
                text.Append("Winding ").Append(index+1).Append(" | ").Append(index==DrivenWinding?"source":LoadOhms[index].HasValue?PhysicalMutualFieldCharacterization.N(LoadOhms[index].Value)+" ohm load":"explicit open").Append(" | V(dot-end) ").Append(PhysicalMutualFieldCharacterization.C(Voltages[index])).Append(" V | I(into dot) ").Append(PhysicalMutualFieldCharacterization.C(Currents[index])).AppendLine(" A");
            }
            text.Append("Source power ").Append(PhysicalMutualFieldCharacterization.N(InputWatts)).Append(" W; source resistor ").Append(PhysicalMutualFieldCharacterization.N(SourceLossWatts)).Append(" W; winding copper ").Append(PhysicalMutualFieldCharacterization.N(CopperLossWatts)).Append(" W; loads ").Append(PhysicalMutualFieldCharacterization.N(LoadWatts)).AppendLine(" W");
            text.Append("Power residual ").Append(PhysicalMutualFieldCharacterization.N(PowerResidual)).Append(" W; maximum reconstructed equation residual ").AppendLine(PhysicalMutualFieldCharacterization.N(MaximumEquationResidual));
            text.AppendLine("No receiving winding is silently grounded, shorted or omitted. Its differential load completes only that isolated port. Common-mode potentials are deliberately undetermined in this local port characterization.");
            return text.ToString();
        }
    }
}
