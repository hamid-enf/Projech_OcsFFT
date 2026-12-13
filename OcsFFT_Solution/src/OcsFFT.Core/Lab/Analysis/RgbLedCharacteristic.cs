using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RgbLedCharacteristicRow
    {
        public string Channel { get; }
        public double JunctionVolts { get; }
        public double CurrentAmps { get; }
        public double DifferentialSiemens { get; }
        public double ElectricalPowerWatts { get; }
        internal RgbLedCharacteristicRow(int channel,double voltage,DiodeModel model)
        {
            model.CheckValidity(voltage);
            double conductance;
            double current=model.Current(voltage,out conductance);
            if(!double.IsFinite(current)||!double.IsFinite(conductance)||conductance<0||!double.IsFinite(current*voltage))
                throw new ArgumentException("Nonfinite RGB constitutive curve sample.");
            Channel=RgbLedModel.ColorPin(channel); JunctionVolts=voltage;
            CurrentAmps=current; DifferentialSiemens=conductance; ElectricalPowerWatts=current*voltage;
        }
    }
    public sealed class RgbLedLoadPoint
    {
        public string Channel { get; }
        public double AppliedForwardVolts { get; }
        public double ExternalResistanceOhms { get; }
        public double JunctionVolts { get; }
        public double ForwardCurrentAmps { get; }
        public double ResistorPowerWatts { get; }
        public double JunctionElectricalPowerWatts { get; }
        public double KvlResidualVolts { get; }
        public double IncrementalInputSiemens { get; }
        public bool AboveDisplayReference => ForwardCurrentAmps>.02;
        internal RgbLedLoadPoint(int channel,double supply,double resistance,DiodeModel model)
        {
            if(!double.IsFinite(supply)||supply<0||supply>100||!double.IsFinite(resistance)||resistance<=0||resistance>1e9)
                throw new ArgumentException("Load preview needs 0 ≤ forward drive ≤ 100 V and 0 < external R ≤ 1e9 ohm.");
            // Monotone scalar solve for supply = junction + I(junction)*R.
            // External R is separate from the model's intrinsic series R.
            // Numerical roots never become simulated bench operating points.
            double low=0,high=Math.Min(supply,model.Extension.MaximumVoltage.Typ);
            double upper=Residual(high,supply,resistance,model);
            if(upper<0) throw new ArgumentException("Load root exceeds the declared RGB forward-voltage interval.");
            for(int iteration=0;iteration<160;iteration++)
            {
                double middle=low+(high-low)*.5;
                if(middle==low||middle==high) break;
                if(Residual(middle,supply,resistance,model)>0) high=middle; else low=middle;
            }
            double voltage=low+(high-low)*.5;
            model.CheckValidity(voltage);
            double g,current=model.Current(voltage,out g);
            double mismatch=voltage+current*resistance-supply;
            if(!double.IsFinite(mismatch)||Math.Abs(mismatch)>1e-8*Math.Max(1,supply))
                throw new ArgumentException("RGB load preview did not meet its numerical KVL residual guard.");
            Channel=RgbLedModel.ColorPin(channel); AppliedForwardVolts=supply;
            ExternalResistanceOhms=resistance; JunctionVolts=voltage; ForwardCurrentAmps=current;
            ResistorPowerWatts=current*current*resistance; JunctionElectricalPowerWatts=voltage*current;
            KvlResidualVolts=mismatch; IncrementalInputSiemens=g/(1+resistance*g);
            if(!double.IsFinite(ResistorPowerWatts)||!double.IsFinite(JunctionElectricalPowerWatts)||!double.IsFinite(IncrementalInputSiemens))
                throw new ArgumentException("RGB load preview arithmetic overflow.");
        }
        private static double Residual(double voltage,double supply,double resistance,DiodeModel model)
        {
            double current=model.Current(voltage,out _);
            double result=voltage+current*resistance-supply;
            if(!double.IsFinite(result)) throw new ArgumentException("RGB load residual overflow.");
            return result;
        }
    }
    /// <summary>Explicit imposed-voltage and three-resistor educational fixture.
    /// Does not read or alter the bench, local datums, accepted state or clock.</summary>
    public sealed class RgbLedCharacteristic
    {
        public bool CommonAnode { get; }
        public double TemperatureKelvin { get; }
        public double PreviewMaximumVolts { get; }
        public IReadOnlyList<RgbLedCharacteristicRow> Rows { get; }
        public IReadOnlyList<RgbLedLoadPoint> LoadPoints { get; }
        public double CommonTerminalCurrentAmps { get; }
        public string Interpretation { get; }="CONSTITUTIVE / SEPARATE IDEAL FIXTURE PREVIEW — not an accepted bench solve. Each color has its own external resistor and imposed forward drive. Applied voltage is common-minus-color for common anode and color-minus-common for common cathode. Internal Rs is additional to the external resistor. Three ideal drives share a common terminal without adding thermal, optical or mutual electrical coupling. Electrical power is not an optical power or heat partition. No reverse breakdown, diffusion capacitance, recovery, luminous calibration, temperature calibration, current rating or manufacturer qualification is established.";
        private RgbLedCharacteristic(PartValue value,double maximum,double temperature,double[] drive,double[] resistance,int intervals)
        {
            var rgb=value?.Junction?.Rgb;
            if(rgb==null||!double.IsFinite(maximum)||maximum<=0||maximum>5||!double.IsFinite(temperature)||temperature<250||temperature>400
                ||drive==null||resistance==null||drive.Length!=3||resistance.Length!=3||intervals<2||intervals>1000)
                throw new ArgumentException("RGB preview needs three explicit loads, a finite 0..5 V range, 250..400 K and 2..1000 intervals.");
            CommonAnode=rgb.CommonAnode; PreviewMaximumVolts=maximum; TemperatureKelvin=temperature;
            var rows=new List<RgbLedCharacteristicRow>(); var loads=new List<RgbLedLoadPoint>();
            double total=0;
            for(int channel=0;channel<3;channel++)
            {
                var model=rgb.Junction(value,channel,temperature);
                for(int sample=0;sample<=intervals;sample++)
                    rows.Add(new RgbLedCharacteristicRow(channel,maximum*sample/intervals,model));
                var load=new RgbLedLoadPoint(channel,drive[channel],resistance[channel],model);
                loads.Add(load); total+=load.ForwardCurrentAmps;
            }
            if(!double.IsFinite(total)) throw new ArgumentException("RGB fixture common-current overflow.");
            CommonTerminalCurrentAmps=(CommonAnode?1:-1)*total;
            Rows=new ReadOnlyCollection<RgbLedCharacteristicRow>(rows);
            LoadPoints=new ReadOnlyCollection<RgbLedLoadPoint>(loads);
        }
        public static RgbLedCharacteristic Create(PartValue value,double maximum,double temperature,double[] drive,double[] resistance,int intervals=80)
        {
            return new RgbLedCharacteristic(value,maximum,temperature,drive,resistance,intervals);
        }
        public string Describe()
        {
            var text=new StringBuilder(Interpretation);
            text.AppendLine(); text.Append(CommonAnode?"Common anode":"Common cathode").Append(" · ").Append(N(TemperatureKelvin)).AppendLine(" K");
            text.AppendLine("INDEPENDENT SERIES-RESISTOR FIXTURE ROOTS");
            text.AppendLine("channel\tdrive_V\texternal_R_ohm\tjunction_V\tcurrent_A\tresistor_W\tjunction_electrical_W\tKVL_residual_V");
            foreach(var row in LoadPoints)
            {
                text.Append(row.Channel).Append('\t').Append(N(row.AppliedForwardVolts)).Append('\t').Append(N(row.ExternalResistanceOhms)).Append('\t');
                text.Append(N(row.JunctionVolts)).Append('\t').Append(N(row.ForwardCurrentAmps)).Append('\t').Append(N(row.ResistorPowerWatts)).Append('\t');
                text.Append(N(row.JunctionElectricalPowerWatts)).Append('\t').AppendLine(N(row.KvlResidualVolts));
                if(row.AboveDisplayReference) text.AppendLine("  Above 20 mA display reference; that reference is NOT a safe operating limit.");
            }
            text.Append("Current entering shared terminal: ").Append(N(CommonTerminalCurrentAmps)).AppendLine(" A");
            text.AppendLine("INDEPENDENT IMPOSED JUNCTION VOLTAGES");
            text.AppendLine("channel\tjunction_V\tcurrent_A\tdI_dV_S\telectrical_W");
            foreach(var row in Rows)
                text.Append(row.Channel).Append('\t').Append(N(row.JunctionVolts)).Append('\t').Append(N(row.CurrentAmps)).Append('\t')
                    .Append(N(row.DifferentialSiemens)).Append('\t').AppendLine(N(row.ElectricalPowerWatts));
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("kind,channel,common_anode,temperature_K,imposed_V,external_R_ohm,junction_V,current_A,differential_input_S,resistor_W,junction_electrical_W,KVL_residual_V\n");
            foreach(var row in Rows)
                csv.Append("constitutive,").Append(row.Channel).Append(',').Append(CommonAnode?"true":"false").Append(',').Append(N(TemperatureKelvin))
                    .Append(",,,").Append(N(row.JunctionVolts)).Append(',').Append(N(row.CurrentAmps)).Append(',').Append(N(row.DifferentialSiemens))
                    .Append(",,").Append(N(row.ElectricalPowerWatts)).AppendLine(",");
            foreach(var row in LoadPoints)
                csv.Append("separate_ideal_fixture,").Append(row.Channel).Append(',').Append(CommonAnode?"true":"false").Append(',').Append(N(TemperatureKelvin)).Append(',')
                    .Append(N(row.AppliedForwardVolts)).Append(',').Append(N(row.ExternalResistanceOhms)).Append(',').Append(N(row.JunctionVolts)).Append(',')
                    .Append(N(row.ForwardCurrentAmps)).Append(',').Append(N(row.IncrementalInputSiemens)).Append(',').Append(N(row.ResistorPowerWatts)).Append(',')
                    .Append(N(row.JunctionElectricalPowerWatts)).Append(',').AppendLine(N(row.KvlResidualVolts));
            return csv.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
