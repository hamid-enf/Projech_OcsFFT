using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldResponseSweepRow
    {
        public double Hertz { get; }
        public Complex OutputAmps { get; }
        public double MagnitudeSiemens => Complex.Abs(OutputAmps);
        public double PhaseDegrees => Math.Atan2(OutputAmps.Imaginary,OutputAmps.Real)*180/Math.PI;
        public double ExternalCurrentSum { get; }
        public double IncrementalRealPower { get; }
        internal TrackHoldResponseSweepRow(double hertz,Complex output,double sum,double power)
        {
            Hertz=hertz;
            OutputAmps=output;
            ExternalCurrentSum=sum;
            IncrementalRealPower=power;
        }
    }
    public sealed class TrackHoldResponseSweep
    {
        public string Excitation { get; }
        public string Response { get; }
        public int Endpoint { get; }
        public IReadOnlyList<TrackHoldResponseSweepRow> Rows { get; }
        public TrackHoldResponseSweep(PhysicalAssemblyRun run,string component,int endpoint,string excitation,string response,double startHertz,double endHertz,int count)
        {
            if(count<2||count>512||!double.IsFinite(startHertz)||!double.IsFinite(endHertz)||startHertz<=0||endHertz<=startHertz||endHertz>1e10) throw new ArgumentException("Explicit bounded logarithmic positive sweep required, 2..512 rows.");
            Endpoint=endpoint;
            Excitation=excitation;
            Response=response;
            var rows=new List<TrackHoldResponseSweepRow>();
            for(int index=0;index<count;index++)
            {
                double fraction=index/(double)(count-1);
                double hertz=Math.Exp(Math.Log(startHertz)+fraction*(Math.Log(endHertz)-Math.Log(startHertz)));
                var local=new TrackHoldLocalResponse(run,component,endpoint,hertz);
                if(!local.Pins.Contains(excitation)||!local.Pins.Contains(response)) throw new ArgumentException("Actual six-port excitation and response identities required.");
                var volts=local.Pins.ToDictionary(p=>p,p=>p==excitation?Complex.One:Complex.Zero);
                var phasors=local.Currents(volts);
                Complex sum=phasors.Values.Aggregate(Complex.Zero,(value,p)=>value+p);
                rows.Add(new TrackHoldResponseSweepRow(hertz,phasors[response],Complex.Abs(sum),phasors.Sum(p=>.5*(volts[p.Key]*Complex.Conjugate(p.Value)).Real)));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate frozen-bias track/hold multi-frequency transadmittance sweep\n");
            text.AppendLine("Coefficient origin actual endpoint #"+Endpoint+"; unit peak excitation "+Excitation+" to absolute reference with every other external pin held at zero incremental V; response current into "+Response);
            foreach(var row in Rows) text.AppendLine(N(row.Hertz)+" Hz | "+N(row.MagnitudeSiemens)+" S | "+N(row.PhaseDegrees)+" deg | all-pin current sum "+N(row.ExternalCurrentSum)+" A | incremental real power "+N(row.IncrementalRealPower)+" W");
            text.AppendLine("This is a grounded-port transadmittance, not a source/load voltage gain, S-parameter, dB insertion loss, bandwidth assertion or Fourier transform of the transient. Finite gate C/R remains frequency dependent; sampled command and temperature are frozen. Phase at zero amplitude is only a numerical convention and must not be unwrapped into a claimed delay. Every row is a separate linear response calculation, never an extra accepted trajectory endpoint.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("hertz,real_S,imaginary_S,magnitude_S,phase_deg,all_pin_sum_A,incremental_real_W\n");
            foreach(var row in Rows) text.AppendLine(string.Join(",",N(row.Hertz),N(row.OutputAmps.Real),N(row.OutputAmps.Imaginary),N(row.MagnitudeSiemens),N(row.PhaseDegrees),N(row.ExternalCurrentSum),N(row.IncrementalRealPower)));
            return text.ToString();
        }
    }
}
