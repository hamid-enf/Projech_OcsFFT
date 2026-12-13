using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class JunctionOperatingSample
    {
        public double TerminalVoltage { get; }
        public double JunctionVoltage { get; }
        public double Current { get; }
        public double Conductance { get; }
        public double? DifferentialResistance { get; }
        public double TerminalPower { get; }
        public double SeriesLoss { get; }
        public double JunctionElectricalPower { get; }
        public double SeriesVoltage { get; }
        public bool NumericalContinuation { get; }
        public bool DeliversElectricalPower { get { return TerminalPower<0; } }
        internal JunctionOperatingSample(DiodeModel model,double terminal)
        {
            model.CheckValidity(terminal);
            TerminalVoltage=terminal;
            Current=model.Current(terminal,out double conductance);
            Conductance=conductance;
            double resistance=model.SeriesResistance?.Typ??0;
            SeriesVoltage=resistance*Current;
            JunctionVoltage=terminal-SeriesVoltage;
            TerminalPower=terminal*Current;
            SeriesLoss=resistance*Current*Current;
            JunctionElectricalPower=JunctionVoltage*Current;
            DifferentialResistance=conductance>0?1/conductance:(double?)null;
            if(DifferentialResistance.HasValue&&!double.IsFinite(DifferentialResistance.Value)) DifferentialResistance=null;
            var extension=model.Extension;
            NumericalContinuation=extension?.SymmetricBreakdown!=true&&JunctionVoltage>model.CriticalVoltage;
            if(extension?.HasBreakdown==true)
            {
                NumericalContinuation|=extension.IsNumericalBreakdownContinuation(JunctionVoltage,model.TemperatureKelvin,model.ReferenceTemperatureKelvin);
            }
            foreach(double number in new[]{TerminalVoltage,JunctionVoltage,Current,Conductance,TerminalPower,SeriesLoss,JunctionElectricalPower,SeriesVoltage})
                if(!double.IsFinite(number)) throw new InvalidOperationException("Operating sweep arithmetic is nonfinite; no partial curve published.");
            if(Conductance<0||SeriesLoss<0) throw new InvalidOperationException("Monotone junction law produced negative conductance or series dissipation.");
        }
    }
    public sealed class JunctionOperatingSweep
    {
        public IReadOnlyList<JunctionOperatingSample> Samples { get; }
        public double TemperatureKelvin { get; }
        public double MinimumVoltage { get; }
        public double MaximumVoltage { get; }
        public double PeakAbsoluteCurrent { get; }
        public double PeakSeriesLoss { get; }
        public double PeakAbsorbedTerminalPower { get; }
        public double PeakDeliveredTerminalPower { get; }
        public int ContinuationSamples { get; }
        public bool HasImposedOpticalDrive { get; }
        public bool SymmetricClamp { get; }
        public string Basis { get; }
        private JunctionOperatingSweep(PartValue value,double minimum,double maximum,double kelvin,int count)
        {
            if(value?.Primary==null||value.Source==null||value.SeriesResistance==null)
                throw new ArgumentException("Sweep needs explicit Is, emission factor and series resistance.");
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum>=maximum)
                throw new ArgumentException("Sweep requires finite ordered voltage endpoints.");
            if(!double.IsFinite(kelvin)||kelvin<200||kelvin>500)
                throw new ArgumentException("Sweep numeric temperature interval is 200..500 K, not a device rating.");
            if(count<3||count>1025) throw new ArgumentException("Sweep requires 3..1025 samples.");
            if(value.Junction==null&&(minimum< -5||maximum>5))
                throw new ArgumentException("Legacy forward-only sweep is restricted to ±5 V; this is not a reverse rating.");
            if(value.Junction!=null)
            {
                value.Junction.CheckVoltage(minimum);
                value.Junction.CheckVoltage(maximum);
            }
            var model=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,kelvin,extension:value.Junction);
            var samples=new List<JunctionOperatingSample>(count);
            double current=0,loss=0,absorbed=0,delivered=0;
            int continuation=0;
            for(int i=0;i<count;i++)
            {
                double voltage=i==0?minimum:i==count-1?maximum:minimum+(maximum-minimum)*i/(count-1);
                var sample=new JunctionOperatingSample(model,voltage);
                samples.Add(sample);
                current=Math.Max(current,Math.Abs(sample.Current));
                loss=Math.Max(loss,sample.SeriesLoss);
                absorbed=Math.Max(absorbed,sample.TerminalPower);
                delivered=Math.Max(delivered,-sample.TerminalPower);
                if(sample.NumericalContinuation) continuation++;
            }
            Samples=new ReadOnlyCollection<JunctionOperatingSample>(samples);
            TemperatureKelvin=kelvin; MinimumVoltage=minimum; MaximumVoltage=maximum;
            PeakAbsoluteCurrent=current; PeakSeriesLoss=loss;
            PeakAbsorbedTerminalPower=absorbed; PeakDeliveredTerminalPower=delivered;
            ContinuationSamples=continuation;
            HasImposedOpticalDrive=value.Junction?.HasOpticalDrive==true;
            SymmetricClamp=value.Junction?.SymmetricBreakdown==true;
            Basis=value.Junction?.Basis??"Forward PN law; no inferred breakdown/charge/optical model";
        }
        public static JunctionOperatingSweep Create(PartValue value,double minimum,double maximum,double kelvin=300,int count=161)
        {
            return new JunctionOperatingSweep(value,minimum,maximum,kelvin,count);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine("EXPLICIT JUNCTION CONDUCTION / ELECTRICAL POWER LEDGER");
            text.AppendLine(Basis);
            text.AppendLine("Terminal interval: "+N(MinimumVoltage)+" .. "+N(MaximumVoltage)+" V at "+N(TemperatureKelvin)+" K");
            text.AppendLine("Peak |I|: "+N(PeakAbsoluteCurrent)+" A; series I²R: "+N(PeakSeriesLoss)+" W");
            text.AppendLine("Peak absorbed terminal power: "+N(PeakAbsorbedTerminalPower)+" W");
            text.AppendLine("Peak delivered terminal power: "+N(PeakDeliveredTerminalPower)+" W");
            text.AppendLine("Numerical continuation samples: "+ContinuationSamples+" / "+Samples.Count);
            if(HasImposedOpticalDrive)
                text.AppendLine("Imposed photocurrent can deliver electrical power. Junction V×I is NOT heat: incident/escaped optical energy is not solved.");
            else text.AppendLine("This is an electrical power partition only, not junction temperature, thermal equilibrium or pulse-energy qualification.");
            if(SymmetricClamp) text.AppendLine("Symmetric conduction replaces the PN forward law; terminals have no cathode/anode polarity.");
            text.AppendLine("No wavelength response, recovery, depletion/diffusion storage, damage threshold, SOA or manufacturer validation is inferred.");
            text.AppendLine("A sampled peak is not a certified extremum between samples or a device rating.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var text=new StringBuilder("terminal_V,junction_V,current_A,conductance_S,differential_resistance_ohm,series_V,terminal_power_W,series_loss_W,junction_electrical_power_W,numeric_continuation,temperature_K\n");
            foreach(var sample in Samples)
            {
                text.Append(N(sample.TerminalVoltage)).Append(',');
                text.Append(N(sample.JunctionVoltage)).Append(',');
                text.Append(N(sample.Current)).Append(',');
                text.Append(N(sample.Conductance)).Append(',');
                if(sample.DifferentialResistance.HasValue) text.Append(N(sample.DifferentialResistance.Value));
                text.Append(',').Append(N(sample.SeriesVoltage)).Append(',');
                text.Append(N(sample.TerminalPower)).Append(',');
                text.Append(N(sample.SeriesLoss)).Append(',');
                text.Append(N(sample.JunctionElectricalPower)).Append(',');
                text.Append(sample.NumericalContinuation?"true":"false").Append(',');
                text.Append(N(TemperatureKelvin)).Append('\n');
            }
            return text.ToString();
        }
        private static string N(double number) { return number.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
