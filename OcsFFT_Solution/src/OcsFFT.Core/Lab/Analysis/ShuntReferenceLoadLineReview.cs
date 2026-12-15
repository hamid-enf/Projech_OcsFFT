using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceLoadLineRow
    {
        public double JunctionVolts { get; }
        public double TerminalVolts { get; }
        public double JunctionAmps { get; }
        public double LoadAmps { get; }
        public double AvailableAmps { get; }
        public double KclResidual => AvailableAmps-LoadAmps-JunctionAmps;
        public double TerminalSiemens { get; }
        public double SmallSignalLineGain { get; }
        public double SmallSignalLoadOhms { get; }
        public double LeadHeat { get; }
        public double JunctionHeat { get; }
        public double LoadHeat { get; }
        public double BallastHeat { get; }
        public double SourceWorkRate { get; }
        public double InsulationHeat { get; }
        public double PowerIdentity { get; }
        internal ShuntReferenceLoadLineRow(ShuntReferenceModel m,double junction,double kelvin,double source,double ballast,double load)
        {
            m.RequireJunction(junction);
            m.RequireKelvin(kelvin);
            JunctionVolts=junction;
            JunctionAmps=m.ConductiveCurrent(junction,kelvin);
            double lead=m.LeadResistance(kelvin);
            TerminalVolts=junction+lead*JunctionAmps;
            m.RequireJunction(TerminalVolts);
            LoadAmps=TerminalVolts/load;
            AvailableAmps=(source-TerminalVolts)/ballast;
            double conductance=m.Conductance(junction,kelvin);
            TerminalSiemens=conductance/(1+lead*conductance)+1/m.V("pinLeakOhms");
            double total=1/ballast+1/load+TerminalSiemens;
            SmallSignalLineGain=(1/ballast)/total;
            SmallSignalLoadOhms=-1/total;
            LeadHeat=lead*JunctionAmps*JunctionAmps;
            JunctionHeat=junction*JunctionAmps;
            LoadHeat=TerminalVolts*LoadAmps;
            BallastHeat=ballast*AvailableAmps*AvailableAmps;
            SourceWorkRate=source*AvailableAmps;
            InsulationHeat=TerminalVolts*TerminalVolts/m.V("pinLeakOhms");
            PowerIdentity=SourceWorkRate-BallastHeat-LoadHeat-LeadHeat-JunctionHeat-InsulationHeat-TerminalVolts*(KclResidual-TerminalVolts/m.V("pinLeakOhms"));
        }
    }
    public sealed class ShuntReferenceLoadLineReview
    {
        public IReadOnlyList<ShuntReferenceLoadLineRow> Rows { get; }
        public double Kelvin { get; }
        public double SourceVolts { get; }
        public double BallastOhms { get; }
        public double LoadOhms { get; }
        public ShuntReferenceLoadLineReview(ShuntReferenceModel model,double kelvin,double source,double ballast,double load,IEnumerable<double> junctionVoltages)
        {
            if(model==null||junctionVoltages==null) throw new ArgumentNullException();
            if(!double.IsFinite(source)||!double.IsFinite(ballast)||!double.IsFinite(load)||ballast<=0||load<=0) throw new ArgumentException("Actual finite source, positive ballast and load required.");
            model.RequireKelvin(kelvin);
            var values=junctionVoltages.Take(1001).ToArray();
            if(values.Length<2||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Explicit bounded distinct load-line probes required.");
            Kelvin=kelvin;
            SourceVolts=source;
            BallastOhms=ballast;
            LoadOhms=load;
            Rows=Array.AsReadOnly(values.Select(v=>new ShuntReferenceLoadLineRow(model,v,kelvin,source,ballast,load)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Isothermal finite-ballast shunt-reference load-line inventory\n");
            text.AppendLine("Die "+N(Kelvin)+" K; source "+N(SourceVolts)+" V; total external source+ballast "+N(BallastOhms)+" ohm; load "+N(LoadOhms)+" ohm");
            text.AppendLine("Probe terminal range "+N(Rows.Min(p=>p.TerminalVolts))+" .. "+N(Rows.Max(p=>p.TerminalVolts))+" V");
            text.AppendLine("Minimum / maximum KCL residual before explicit terminal insulation "+N(Rows.Min(p=>p.KclResidual))+" / "+N(Rows.Max(p=>p.KclResidual))+" A");
            text.AppendLine("Maximum algebraic power identity difference "+N(Rows.Max(p=>Math.Abs(p.PowerIdentity)))+" W");
            text.AppendLine("This is a declared junction-voltage probe inventory, not a root solver or an actual retained circuit operating point. Junction conductive current fixes internal lead drop; terminal insulation is a distinct external parallel branch. KCL must subtract its current separately. Small-signal line gain and load-current transresistance are frozen-isothermal local derivatives, not transient settling, electrothermal stability, a guaranteed regulation band, precision reference grade or commercial qualification. A starved source need not reach the avalanche knee.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("junction_V,terminal_V,junction_A,load_A,available_A,KCL_before_insulation_A,terminal_S,local_line_gain,local_load_transresistance_ohm,lead_W,junction_W,load_W,ballast_W,source_W,insulation_W,power_identity_W\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.JunctionVolts),N(p.TerminalVolts),N(p.JunctionAmps),N(p.LoadAmps),N(p.AvailableAmps),N(p.KclResidual),N(p.TerminalSiemens),N(p.SmallSignalLineGain),N(p.SmallSignalLoadOhms),N(p.LeadHeat),N(p.JunctionHeat),N(p.LoadHeat),N(p.BallastHeat),N(p.SourceWorkRate),N(p.InsulationHeat),N(p.PowerIdentity)));
            return text.ToString();
        }
    }
}
