using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerAcWinding
    {
        public int Winding { get; internal set; }
        public Complex TerminalPeakVolts { get; internal set; }
        public Complex WindingPeakAmps { get; internal set; }
        public Complex LoadPeakAmps { get; internal set; }
        public double CopperAverageWatts { get; internal set; }
        public double LoadAverageWatts { get; internal set; }
        public double MagnitudeVoltsRms => TerminalPeakVolts.Magnitude/Math.Sqrt(2);
    }
    public sealed class TransformerAcEvidence
    {
        public double FrequencyHz { get; }
        public IReadOnlyList<TransformerAcWinding> Windings { get; }
        public Complex SourceDeliveredAverageVA { get; }
        public double AllResistorAverageWatts { get; }
        public double AverageRealPowerResidualWatts { get; }
        public double CorePeakFluxDensityTesla { get; }
        public double MaximumAlgebraicResidual { get; }
        private TransformerAcEvidence(TransformerFixture fixture,double frequency)
        {
            var settings=fixture.Settings;
            var excitations=new Dictionary<ComponentInstanceId,AcExcitation> {{fixture.Source,new AcExcitation(Math.Sqrt(2)*settings.SourceVoltsRms,0)}};
            var system=AcAnalysis.Assemble(fixture.Network.Elements,fixture.Network.Graph,frequency,out _,out string detail,excitations);
            if(system==null) throw new InvalidOperationException("Full transformer AC assembly refused: "+detail);
            AcAnalysis.SolveComplex(system,out var real,out var imaginary);
            var vector=Enumerable.Range(0,real.Length).Select(i=>new Complex(real[i],imaginary[i])).ToArray();
            var windingCurrents=new Complex[fixture.Value.Magnetic.WindingCount];
            var rows=new List<TransformerAcWinding>();
            double resistors=0;
            foreach(var element in fixture.Network.Elements)
            {
                if(element.Kind!=ElementKind.Resistor) continue;
                var drop=Voltage(system,vector,element.NetA)-Voltage(system,vector,element.NetB);
                resistors+=drop.Magnitude*drop.Magnitude/(2*element.Primary.Typ);
            }
            int sourceRow=BranchRow(system,fixture.Source);
            var sourceCurrent=vector[sourceRow];
            var emf=new Complex(Math.Sqrt(2)*settings.SourceVoltsRms,0);
            SourceDeliveredAverageVA=-.5*emf*Complex.Conjugate(sourceCurrent);
            resistors+=sourceCurrent.Magnitude*sourceCurrent.Magnitude*settings.SourceResistanceOhms*.5;
            for(int i=0;i<windingCurrents.Length;i++)
            {
                var terminal=Voltage(system,vector,fixture.Dots[i])-Voltage(system,vector,fixture.Ends[i]);
                var windingCurrent=vector[BranchRow(system,MagneticWinding.Id(fixture.Owner,i))];
                windingCurrents[i]=windingCurrent;
                bool driven=i==settings.DrivenWinding;
                var loadCurrent=driven?Complex.Zero:terminal/settings.LoadOhms[i];
                rows.Add(new TransformerAcWinding {
                    Winding=i+1,TerminalPeakVolts=terminal,WindingPeakAmps=windingCurrent,LoadPeakAmps=loadCurrent,
                    CopperAverageWatts=.5*windingCurrent.Magnitude*windingCurrent.Magnitude*fixture.Value.Magnetic.Resistance(i).Typ,
                    LoadAverageWatts=driven?0:.5*terminal.Magnitude*terminal.Magnitude/settings.LoadOhms[i]
                });
            }
            Complex normalized=Complex.Zero;
            for(int i=0;i<windingCurrents.Length;i++) normalized+=fixture.Value.Magnetic.DotSign(i)*fixture.Value.Magnetic.Ratio(i)*windingCurrents[i];
            var construction=fixture.Value.Magnetic.Transformer;
            CorePeakFluxDensityTesla=fixture.Value.Magnetic.Coupling.Typ*fixture.Value.Primary.Typ*normalized.Magnitude/
                (construction.Value(TransformerConstruction.Key(0,"turns"))*construction.Value("coreArea"));
            if(CorePeakFluxDensityTesla>construction.Value("maximumAbsFluxDensity")) throw new InvalidOperationException("Full AC solution exceeds declared linear core B validity; saturation waveform is not supplied.");
            double residual=0;
            for(int row=0;row<system.Order;row++)
            {
                var sum=-new Complex(system.BReal[row],system.BImaginary[row]);
                for(int column=0;column<system.Order;column++)
                    sum+=new Complex(system.Real[row*system.Order+column],system.Imaginary[row*system.Order+column])*vector[column];
                residual=Math.Max(residual,sum.Magnitude);
            }
            FrequencyHz=frequency;
            Windings=rows.AsReadOnly();
            AllResistorAverageWatts=resistors;
            AverageRealPowerResidualWatts=SourceDeliveredAverageVA.Real-resistors;
            MaximumAlgebraicResidual=residual;
            if(!double.IsFinite(residual)||!double.IsFinite(AverageRealPowerResidualWatts)) throw new InvalidOperationException("Nonfinite transformer AC evidence.");
            if(Math.Abs(AverageRealPowerResidualWatts)>1e-10+1e-7*Math.Max(Math.Abs(SourceDeliveredAverageVA.Real),resistors))
                throw new InvalidOperationException("Full transformer AC real-power balance does not close.");
        }
        private static Complex Voltage(AcSystem system,Complex[] values,NetId node)
        {
            for(int i=0;i<system.NodeRows;i++) if(system.RowNet[i]==node) return values[i];
            if(system.ReferenceDomains!=null)
            {
                // The fixture declares one common grounded return; absence
                // from node rows is permitted only for that explicit datum.
                foreach(var row in system.RowNet) if(row==node) throw new ArgumentException("Unexpected transformer AC row contract.");
            }
            if(node.Value!="transformer-fixture.reference") throw new ArgumentException("Missing nonreference transformer AC node: "+node);
            return Complex.Zero;
        }
        private static int BranchRow(AcSystem system,ComponentInstanceId owner)
        {
            for(int row=system.NodeRows;row<system.Order;row++) if(system.RowLabels[row]=="branch:"+owner) return row;
            throw new ArgumentException("Missing transformer AC current unknown: "+owner);
        }
        public static TransformerAcEvidence Solve(TransformerFixture fixture,double frequencyHz)
        {
            if(fixture==null||!double.IsFinite(frequencyHz)||frequencyHz<=0||frequencyHz>1e8) throw new ArgumentException("Full transformer fixture and finite positive AC frequency required.");
            if(fixture.Rectifier!=null) throw new ArgumentException("Linear AC fixture withholds a nonlinear bridge load; use the connected transient solve or a fully biased nonlinear AC project analysis.");
            if(fixture.Settings.OffsetVolts!=0) throw new ArgumentException("AC fixture withholds a nonzero DC core bias; use transient/DC evidence instead of silently ignoring bias.");
            return new TransformerAcEvidence(fixture,frequencyHz);
        }
        public string Describe()
        {
            var text=new StringBuilder("FULL COMPILED TRANSFORMER AC EVIDENCE\n");
            text.Append("Frequency ").Append(N(FrequencyHz)).Append(" Hz; core peak |B| ").Append(N(CorePeakFluxDensityTesla)).AppendLine(" T");
            text.Append("Source delivered ").Append(N(SourceDeliveredAverageVA.Real)).Append(" W + j").Append(N(SourceDeliveredAverageVA.Imaginary)).Append(" var; all resistor heat ")
                .Append(N(AllResistorAverageWatts)).Append(" W; real-power residual ").Append(N(AverageRealPowerResidualWatts)).AppendLine(" W");
            text.Append("Maximum complex matrix residual ").Append(N(MaximumAlgebraicResidual)).AppendLine(" (row equation units)");
            text.AppendLine("Peak complex phasors are used internally; real average power is one-half Re(Vpk*conj(Ipk)). All winding DCR, source R, core shunt loss and winding/interwinding capacitive paths are present. No bare ideal turns-ratio substitution.");
            return text.ToString();
        }
        public static string SweepCsv(TransformerFixture fixture,double start,double stop,int points,CancellationToken cancellation=default(CancellationToken))
        {
            if(!double.IsFinite(start)||!double.IsFinite(stop)||start<=0||stop<=start||points<2||points>301) throw new ArgumentException("Bounded logarithmic transformer sweep required.");
            var text=new StringBuilder("# Full grounded-return fixture; peak phasors except explicitly RMS voltage and average powers.\nfrequency_Hz,winding,V_rms,V_peak_real,V_peak_imag,I_peak_real,I_peak_imag,copper_W,load_W,source_W,core_B_peak_T,power_residual_W\n");
            for(int index=0;index<points;index++)
            {
                cancellation.ThrowIfCancellationRequested();
                double frequency=index==points-1?stop:Math.Exp(Math.Log(start)+(Math.Log(stop)-Math.Log(start))*index/(points-1));
                var point=Solve(fixture,frequency);
                foreach(var winding in point.Windings)
                    text.Append(N(frequency)).Append(',').Append(winding.Winding).Append(',').Append(N(winding.MagnitudeVoltsRms)).Append(',')
                        .Append(N(winding.TerminalPeakVolts.Real)).Append(',').Append(N(winding.TerminalPeakVolts.Imaginary)).Append(',').Append(N(winding.WindingPeakAmps.Real)).Append(',')
                        .Append(N(winding.WindingPeakAmps.Imaginary)).Append(',').Append(N(winding.CopperAverageWatts)).Append(',').Append(N(winding.LoadAverageWatts)).Append(',')
                        .Append(N(point.SourceDeliveredAverageVA.Real)).Append(',').Append(N(point.CorePeakFluxDensityTesla)).Append(',').Append(N(point.AverageRealPowerResidualWatts)).AppendLine();
            }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
