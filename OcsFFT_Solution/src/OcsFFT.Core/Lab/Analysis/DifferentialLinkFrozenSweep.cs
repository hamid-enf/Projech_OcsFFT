using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkFrozenSweepRow
    {
        public double Hertz { get; }
        public Complex DifferentialAmps { get; }
        public Complex CommonAmps { get; }
        public Complex DifferentialAdmittance { get; }
        public double AbsorbedWatts { get; }
        public double ReactiveVars { get; }
        public double KclResidual { get; }
        public double MatrixGaugeResidual { get; }
        internal DifferentialLinkFrozenSweepRow(DifferentialLinkFrozenPorts ports,double peak)
        {
            var response=ports.Excite(ports.DifferentialExcitation(peak));
            Complex a=response.Single(p=>p.Pin=="A").AmpsInto,b=response.Single(p=>p.Pin=="B").AmpsInto;
            Complex power=response.Aggregate(Complex.Zero,(sum,p)=>sum+p.AbsorbedPower);
            Hertz=ports.Frequency;
            DifferentialAmps=(a-b)*.5;
            CommonAmps=a+b;
            DifferentialAdmittance=DifferentialAmps/peak;
            AbsorbedWatts=power.Real;
            ReactiveVars=power.Imaginary;
            KclResidual=Complex.Abs(response.Aggregate(Complex.Zero,(sum,p)=>sum+p.AmpsInto));
            MatrixGaugeResidual=Math.Max(ports.MaximumRowSum,ports.MaximumColumnSum);
        }
    }
    public sealed class DifferentialLinkFrozenSweep
    {
        public string Component { get; }
        public int Endpoint { get; }
        public double DifferentialPeak { get; }
        public IReadOnlyList<DifferentialLinkFrozenSweepRow> Rows { get; }
        public DifferentialLinkFrozenSweep(PhysicalAssemblyRun run,string component,int endpoint,double firstHertz,double lastHertz,int count,double differentialPeak)
        {
            if(!double.IsFinite(firstHertz)||!double.IsFinite(lastHertz)||firstHertz<=0||lastHertz<=firstHertz||lastHertz>1e10) throw new ArgumentException("Ordered bounded positive frozen frequency range required.");
            if(count<2||count>512) throw new ArgumentException("Two to 512 separate frozen frequency points required.");
            if(!double.IsFinite(differentialPeak)||differentialPeak<=0||differentialPeak>1) throw new ArgumentException("Explicit positive separate differential peak <= 1 V required.");
            Component=component;
            Endpoint=endpoint;
            DifferentialPeak=differentialPeak;
            double logFirst=Math.Log(firstHertz),logLast=Math.Log(lastHertz);
            var rows=new List<DifferentialLinkFrozenSweepRow>();
            for(int index=0;index<count;index++)
            {
                double hz=index==0?firstHertz:index==count-1?lastHertz:Math.Exp(logFirst+(logLast-logFirst)*index/(count-1));
                var ports=new DifferentialLinkFrozenPorts(run,component,endpoint,hz);
                rows.Add(new DifferentialLinkFrozenSweepRow(ports,differentialPeak));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" SEPARATE frozen differential-port frequency sweep\n");
            text.AppendLine("Frozen retained endpoint #"+Endpoint+"; imposed differential PEAK phasor "+N(DifferentialPeak)+" V; A=+peak/2, B=-peak/2, all six other incremental port voltages explicitly zero");
            foreach(var row in Rows)
                text.AppendLine(N(row.Hertz)+" Hz | Ydiff "+N(row.DifferentialAdmittance.Real)+" + j"+N(row.DifferentialAdmittance.Imaginary)+" S | common current "+N(Complex.Abs(row.CommonAmps))+" A | P "+N(row.AbsorbedWatts)+" W | Q "+N(row.ReactiveVars)+" var");
            text.AppendLine("Maximum all-port KCL residual "+N(Rows.Max(p=>p.KclResidual))+" A; maximum matrix gauge residual "+N(Rows.Max(p=>p.MatrixGaugeResidual))+" S");
            text.AppendLine("Ydiff = ((IA-IB)/2)/(VA-VB). The measured common-current component A+B need not vanish because each port has own-return leakage. This is a separately frozen passive local eight-port law, not a driving-point impedance with free supply/control/RO nodes, not a connected cable response, and not transceiver bandwidth or timing. Weight, bits and temperature are held fixed. No transient or manufacturer evidence is created by the sweep.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("hertz,differential_peak_V,Ydiff_real_S,Ydiff_imag_S,Idiff_real_A,Idiff_imag_A,Icommon_real_A,Icommon_imag_A,absorbed_W,reactive_var,KCL_A,matrix_gauge_S\n");
            foreach(var row in Rows)
                text.AppendLine(string.Join(",",N(row.Hertz),N(DifferentialPeak),N(row.DifferentialAdmittance.Real),N(row.DifferentialAdmittance.Imaginary),N(row.DifferentialAmps.Real),N(row.DifferentialAmps.Imaginary),N(row.CommonAmps.Real),N(row.CommonAmps.Imaginary),N(row.AbsorbedWatts),N(row.ReactiveVars),N(row.KclResidual),N(row.MatrixGaugeResidual)));
            return text.ToString();
        }
    }
}
