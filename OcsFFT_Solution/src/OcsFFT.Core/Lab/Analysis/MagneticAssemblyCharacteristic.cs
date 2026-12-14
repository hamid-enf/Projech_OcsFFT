using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Imposed-current constitutive matrix, not an assumed excitation
    /// for the user's circuit. Current derivatives determine induced voltages.</summary>
    public sealed class MagneticAssemblyCharacteristic
    {
        public MagneticAssemblyModel Model { get; }
        public double PrimaryHenries { get; }
        public double FrequencyHz { get; }
        public double[] Currents { get; }
        public double[] FluxLinkages { get; }
        public double[] CurrentDerivatives { get; }
        public double[] InducedVolts { get; }
        public double FieldEnergyJoules { get; }
        public double CopperPowerWatts { get; }
        private MagneticAssemblyCharacteristic(PartValue value,double frequency,double[] current,double[] derivative)
        {
            if(value?.Magnetic==null||current==null||derivative==null||current.Length!=value.Magnetic.WindingCount||derivative.Length!=current.Length
                ||!double.IsFinite(frequency)||frequency<0||frequency>1e9) throw new ArgumentException("Magnetic preview requires complete current/derivative vectors and 0..1e9 Hz.");
            if(value.Magnetic.Transformer!=null) throw new ArgumentException("Bare RL-only preview is withheld for a transformer with terminal loss/capacitance. Use the full connected transformer fixture or project AC/transient solve.");
            value.Magnetic.CheckFrequency(frequency);
            Model=value.Magnetic; PrimaryHenries=value.Primary.Typ; FrequencyHz=frequency;
            Currents=(double[])current.Clone(); CurrentDerivatives=(double[])derivative.Clone();
            FieldEnergyJoules=Model.Energy(PrimaryHenries,current); FluxLinkages=Model.Flux(PrimaryHenries,current);
            InducedVolts=new double[current.Length]; double copper=0;
            for(int row=0;row<current.Length;row++)
            {
                if(!double.IsFinite(derivative[row])) throw new ArgumentException("Nonfinite imposed winding current derivative.");
                copper+=current[row]*current[row]*Model.Resistance(row).Typ;
                for(int column=0;column<current.Length;column++) InducedVolts[row]+=Model.Inductance(PrimaryHenries,row,column)*derivative[column];
                if(!double.IsFinite(InducedVolts[row])) throw new ArgumentException("Induced-voltage preview overflow.");
            }
            if(!double.IsFinite(copper)) throw new ArgumentException("Copper-power preview overflow.");
            CopperPowerWatts=copper;
        }
        public static MagneticAssemblyCharacteristic Create(PartValue value,double frequency,double[] current,double[] derivative)
        {
            return new MagneticAssemblyCharacteristic(value,frequency,current,derivative);
        }
        public string Describe()
        {
            var text=new StringBuilder(Model.Describe()); text.AppendLine();
            text.AppendLine("IMPOSED CURRENT STATE — NOT A SOLVED BENCH BIAS OR WAVEFORM");
            text.AppendLine("winding\tcurrent_A\tdI_dt_A_per_s\tflux_linkage_Wb_turn\tinduced_V\tcopper_drop_V");
            for(int i=0;i<Currents.Length;i++)
                text.Append(i+1).Append('\t').Append(N(Currents[i])).Append('\t').Append(N(CurrentDerivatives[i])).Append('\t').Append(N(FluxLinkages[i]))
                    .Append('\t').Append(N(InducedVolts[i])).Append('\t').AppendLine(N(Currents[i]*Model.Resistance(i).Typ));
            text.Append("Shared field energy ").Append(N(FieldEnergyJoules)).Append(" J; copper electrical dissipation ").Append(N(CopperPowerWatts)).AppendLine(" W");
            text.AppendLine("INDUCTANCE MATRIX [H] — dot-to-end winding orientation");
            for(int i=0;i<Currents.Length;i++)
            {
                for(int j=0;j<Currents.Length;j++) text.Append(N(Model.Inductance(PrimaryHenries,i,j))).Append('\t');
                text.AppendLine();
            }
            if(Currents.Length==2&&Model.TurnsRatio.Typ==1)
            {
                double self=PrimaryHenries,mutual=Model.Inductance(self,0,1);
                text.Append("Equal-turn common-direction eigenvalue L+M = ").Append(N(self+mutual)).AppendLine(" H per winding");
                text.Append("Equal-turn opposite-direction eigenvalue L-M = ").Append(N(self-mutual)).AppendLine(" H per winding");
                text.AppendLine("These are per-winding modal coefficients. A series-aiding two-winding port has 2(L+M), not L+M. Reversing one winding swaps the mode interpretation.");
            }
            text.AppendLine("PHASOR IMPEDANCE MATRIX [ohm], at the explicitly selected frequency; no parasitic capacitance or core-loss branch");
            for(int i=0;i<Currents.Length;i++)
            {
                for(int j=0;j<Currents.Length;j++) text.Append(i==j?N(Model.Resistance(i).Typ):"0").Append(" + j").Append(N(2*Math.PI*FrequencyHz*Model.Inductance(PrimaryHenries,i,j))).Append('\t');
                text.AppendLine();
            }
            text.AppendLine("This matrix is not a transfer ratio with a hidden secondary load. Galvanic separation is a topology fact, not an insulation or mains-safety rating. Shared field energy cannot be uniquely assigned as independent winding-local energy.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("row_winding,column_winding,L_H,Zreal_ohm,Zimag_ohm,frequency_Hz\n");
            for(int i=0;i<Currents.Length;i++) for(int j=0;j<Currents.Length;j++)
                csv.Append(i+1).Append(',').Append(j+1).Append(',').Append(N(Model.Inductance(PrimaryHenries,i,j))).Append(',')
                    .Append(i==j?N(Model.Resistance(i).Typ):"0").Append(',').Append(N(2*Math.PI*FrequencyHz*Model.Inductance(PrimaryHenries,i,j))).Append(',').AppendLine(N(FrequencyHz));
            return csv.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
