using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MagneticLoadedWinding
    {
        public int Winding { get; }
        public Complex CurrentRms { get; }
        public Complex TerminalVoltageRms { get; }
        public Complex? LoadOhms { get; }
        public double LoadPowerWatts { get; }
        public double CopperPowerWatts { get; }
        internal MagneticLoadedWinding(int winding,Complex amps,Complex volts,Complex? load,double resistance)
        {
            Winding=winding+1; CurrentRms=amps; TerminalVoltageRms=volts; LoadOhms=load;
            CopperPowerWatts=amps.Magnitude*amps.Magnitude*resistance;
            LoadPowerWatts=winding==0||!load.HasValue?0:amps.Magnitude*amps.Magnitude*load.Value.Real;
            if(!double.IsFinite(CopperPowerWatts)||!double.IsFinite(LoadPowerWatts)) throw new ArgumentException("Magnetic phasor power overflow.");
        }
    }
    /// <summary>Explicit isolated secondary-load fixture, Schur complement of
    /// the complete winding Z matrix. All phasors are RMS, not peak amplitude.</summary>
    public sealed class MagneticLoadedPort
    {
        public double FrequencyHz { get; }
        public Complex PrimaryDriveVoltsRms { get; }
        public Complex InputOhms { get; }
        public Complex InputComplexPowerVa { get; }
        public double CopperPowerWatts { get; }
        public double LoadPowerWatts { get; }
        public double RealPowerResidualWatts { get; }
        public double MaximumWindingResidualVolts { get; }
        public IReadOnlyList<MagneticLoadedWinding> Windings { get; }
        public string Interpretation { get; }="Separate imposed RMS source/load fixture, not the bench operating point. Each secondary has an explicit isolated passive shunt load; null means open, zero means short. Winding-current sign is dot-to-end, so secondary current delivered into a load is the negative of its winding current. Full mutual terms are retained, including secondary-to-secondary coupling. No load is attached to the bench, no current source is invented and no physical clock advances. Model has DCR/leakage only, without core loss, saturation, capacitance or insulation qualification.";
        private MagneticLoadedPort(PartValue value,double frequency,Complex drive,IReadOnlyList<Complex?> loads)
        {
            if(value?.Magnetic==null||loads==null||loads.Count!=value.Magnetic.WindingCount-1)
                throw new ArgumentException("Every secondary needs an explicit load or an explicit open.");
            var model=value.Magnetic;
            model.CheckFrequency(frequency); Check(drive,"primary RMS drive");
            if(drive.Magnitude>1e6) throw new ArgumentException("Magnetic imposed RMS drive exceeds 1e6 V numerical guard.");
            FrequencyHz=frequency; PrimaryDriveVoltsRms=drive;
            if(value.Magnetic.Transformer!=null) throw new ArgumentException("Bare RL-only preview is withheld for a transformer with terminal loss/capacitance. Use the full connected transformer fixture or project AC/transient solve.");
            int n=model.WindingCount;
            var z=new Complex[n,n];
            for(int row=0;row<n;row++)
                for(int column=0;column<n;column++)
                    z[row,column]=new Complex(row==column?model.Resistance(row).Typ:0,2*Math.PI*frequency*model.Inductance(value.Primary.Typ,row,column));
            var active=new List<int>();
            for(int i=0;i<loads.Count;i++)
            {
                if(!loads[i].HasValue) continue;
                var load=loads[i].Value; Check(load,"secondary load");
                if(load.Real<0||load.Magnitude>1e12) throw new ArgumentException("Secondary preview loads must be passive, finite and within 1e12 ohm magnitude.");
                active.Add(i+1);
            }
            // Normalize Iprimary=1 to derive the driven-port impedance. Solve
            // (Zss + Zload)*Is = -Zsp; opens are excluded, not large resistors.
            int m=active.Count;
            var matrix=new Complex[m,m]; var rhs=new Complex[m];
            for(int row=0;row<m;row++)
            {
                int r=active[row]; rhs[row]=-z[r,0];
                for(int column=0;column<m;column++) matrix[row,column]=z[r,active[column]];
                matrix[row,row]+=loads[r-1].Value;
            }
            var normalized=Solve(matrix,rhs);
            Complex input=z[0,0];
            for(int i=0;i<m;i++) input+=z[0,active[i]]*normalized[i];
            Check(input,"input impedance");
            if(input.Magnitude==0) throw new ArgumentException("Magnetic fixture input impedance is zero; ideal drive current is not determined.");
            InputOhms=input;
            var currents=new Complex[n]; currents[0]=drive/input;
            for(int i=0;i<m;i++) currents[active[i]]=normalized[i]*currents[0];
            var rows=new List<MagneticLoadedWinding>(); double copper=0,loadPower=0,residual=0;
            for(int row=0;row<n;row++)
            {
                Complex volts=Complex.Zero;
                for(int column=0;column<n;column++) volts+=z[row,column]*currents[column];
                Check(volts,"terminal phasor"); Check(currents[row],"winding phasor");
                var load=row==0?(Complex?)null:loads[row-1];
                if(row==0) residual=Math.Max(residual,(volts-drive).Magnitude);
                else if(load.HasValue) residual=Math.Max(residual,(volts+load.Value*currents[row]).Magnitude);
                else if(currents[row]!=Complex.Zero) throw new ArgumentException("Open secondary unexpectedly carries current.");
                var item=new MagneticLoadedWinding(row,currents[row],volts,load,model.Resistance(row).Typ);
                rows.Add(item); copper+=item.CopperPowerWatts; loadPower+=item.LoadPowerWatts;
            }
            Complex power=drive*Complex.Conjugate(currents[0]); Check(power,"input complex power");
            double realResidual=power.Real-copper-loadPower;
            if(!double.IsFinite(realResidual)||!double.IsFinite(residual)) throw new ArgumentException("Magnetic loaded-port balance overflow.");
            InputComplexPowerVa=power; CopperPowerWatts=copper; LoadPowerWatts=loadPower;
            RealPowerResidualWatts=realResidual; MaximumWindingResidualVolts=residual;
            Windings=new ReadOnlyCollection<MagneticLoadedWinding>(rows);
        }
        public static MagneticLoadedPort Evaluate(PartValue value,double frequency,Complex driveRms,IReadOnlyList<Complex?> loads)
        {
            return new MagneticLoadedPort(value,frequency,driveRms,loads);
        }
        private static Complex[] Solve(Complex[,] matrix,Complex[] rhs)
        {
            int n=rhs.Length; var a=(Complex[,])matrix.Clone(); var b=(Complex[])rhs.Clone();
            for(int column=0;column<n;column++)
            {
                int pivot=column; double largest=a[pivot,column].Magnitude;
                for(int row=column+1;row<n;row++)
                    if(a[row,column].Magnitude>largest) { largest=a[row,column].Magnitude; pivot=row; }
                if(largest==0||!double.IsFinite(largest)) throw new ArgumentException("Secondary load matrix is singular or unrepresentable.");
                if(pivot!=column)
                {
                    for(int j=column;j<n;j++) { var old=a[column,j]; a[column,j]=a[pivot,j]; a[pivot,j]=old; }
                    var oldRhs=b[column]; b[column]=b[pivot]; b[pivot]=oldRhs;
                }
                for(int row=column+1;row<n;row++)
                {
                    var multiplier=a[row,column]/a[column,column];
                    for(int j=column+1;j<n;j++) a[row,j]-=multiplier*a[column,j];
                    b[row]-=multiplier*b[column]; a[row,column]=Complex.Zero;
                }
            }
            var result=new Complex[n];
            for(int row=n-1;row>=0;row--)
            {
                var sum=b[row];
                for(int j=row+1;j<n;j++) sum-=a[row,j]*result[j];
                result[row]=sum/a[row,row]; Check(result[row],"secondary solve");
            }
            return result;
        }
        private static void Check(Complex value,string name)
        {
            if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)||!double.IsFinite(value.Magnitude))
                throw new ArgumentException("Nonfinite magnetic "+name);
        }
        public string Describe()
        {
            var text=new StringBuilder(Interpretation); text.AppendLine();
            text.Append("f=").Append(N(FrequencyHz)).Append(" Hz; primary drive ").Append(C(PrimaryDriveVoltsRms)).AppendLine(" V RMS");
            text.Append("Input Z=").Append(C(InputOhms)).Append(" ohm; input S=").Append(C(InputComplexPowerVa)).AppendLine(" VA");
            text.AppendLine("winding\tI_dot_to_end_RMS_A\tterminal_RMS_V\tload_ohm\tload_W\tcopper_W");
            foreach(var row in Windings)
                text.Append(row.Winding).Append('\t').Append(C(row.CurrentRms)).Append('\t').Append(C(row.TerminalVoltageRms)).Append('\t')
                    .Append(row.Winding==1?"primary source":row.LoadOhms.HasValue?C(row.LoadOhms.Value):"OPEN").Append('\t')
                    .Append(N(row.LoadPowerWatts)).Append('\t').AppendLine(N(row.CopperPowerWatts));
            text.Append("Total load ").Append(N(LoadPowerWatts)).Append(" W; copper ").Append(N(CopperPowerWatts)).Append(" W; real-power residual ").Append(N(RealPowerResidualWatts)).AppendLine(" W");
            text.Append("Maximum winding equation residual ").Append(N(MaximumWindingResidualVolts)).AppendLine(" V");
            text.AppendLine("Numerical residuals describe this idealized matrix evaluation only; they do not verify real hardware, a material fit or a bench simulation.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("winding,frequency_Hz,current_real_RMS_A,current_imag_RMS_A,voltage_real_RMS_V,voltage_imag_RMS_V,load_state,load_real_ohm,load_imag_ohm,load_W,copper_W\n");
            foreach(var row in Windings)
            {
                csv.Append(row.Winding).Append(',').Append(N(FrequencyHz)).Append(',').Append(N(row.CurrentRms.Real)).Append(',').Append(N(row.CurrentRms.Imaginary)).Append(',')
                    .Append(N(row.TerminalVoltageRms.Real)).Append(',').Append(N(row.TerminalVoltageRms.Imaginary)).Append(',');
                if(row.Winding==1) csv.Append("primary_source,,,");
                else if(row.LoadOhms.HasValue) csv.Append("connected,").Append(N(row.LoadOhms.Value.Real)).Append(',').Append(N(row.LoadOhms.Value.Imaginary)).Append(',');
                else csv.Append("open,,,");
                csv.Append(N(row.LoadPowerWatts)).Append(',').AppendLine(N(row.CopperPowerWatts));
            }
            return csv.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
        private static string C(Complex x) { return N(x.Real)+" + j("+N(x.Imaginary)+")"; }
    }
}
