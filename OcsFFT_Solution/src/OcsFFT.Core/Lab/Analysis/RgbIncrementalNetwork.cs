using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RgbIncrementalTerminal
    {
        public string Pin { get; }
        public double PerturbationVolts { get; }
        public double CurrentEnteringAmps { get; }
        internal RgbIncrementalTerminal(string pin,double volts,double amps)
        {
            Pin=pin; PerturbationVolts=volts; CurrentEnteringAmps=amps;
        }
    }
    /// <summary>Four-terminal incremental conductance at explicit independent
    /// channel biases. Not a solved bias point, charge law or RF macromodel.</summary>
    public sealed class RgbIncrementalNetwork
    {
        private readonly double[,] _matrix=new double[4,4];
        private readonly double[] _bias=new double[3];
        private readonly double[] _conductance=new double[3];
        private static readonly string[] Names={"red","common","green","blue"};
        public bool CommonAnode { get; }
        public double TemperatureKelvin { get; }
        public double CommonConductanceSiemens { get; }
        public double[,] ConductanceMatrix => (double[,])_matrix.Clone();
        public IReadOnlyList<double> BiasVolts => Array.AsReadOnly((double[])_bias.Clone());
        public IReadOnlyList<double> ChannelConductance => Array.AsReadOnly((double[])_conductance.Clone());
        private RgbIncrementalNetwork(PartValue value,double[] forwardBias,double kelvin)
        {
            if(value?.Junction?.Rgb==null||forwardBias==null||forwardBias.Length!=3||!double.IsFinite(kelvin)||kelvin<=0)
                throw new ArgumentException("RGB tangent requires three explicit forward-oriented bias voltages and absolute temperature.");
            var rgb=value.Junction.Rgb; CommonAnode=rgb.CommonAnode; TemperatureKelvin=kelvin;
            double total=0;
            for(int channel=0;channel<3;channel++)
            {
                double bias=forwardBias[channel];
                if(!double.IsFinite(bias)) throw new ArgumentException("RGB tangent bias must be finite.");
                var model=rgb.Junction(value,channel,kelvin); model.CheckValidity(bias);
                model.Current(bias,out double g);
                if(!double.IsFinite(g)||g<0) throw new ArgumentException("RGB tangent must have finite nonnegative differential conductance.");
                _bias[channel]=bias; _conductance[channel]=g; total+=g;
                int color=channel==0?0:channel+1;
                _matrix[color,color]+=g; _matrix[1,1]+=g;
                _matrix[color,1]-=g; _matrix[1,color]-=g;
            }
            if(!double.IsFinite(total)) throw new ArgumentException("RGB common tangent conductance overflow.");
            CommonConductanceSiemens=total;
            // KCL and gauge invariance are structural properties. No artificial
            // shunt to earth regularizes this deliberately singular terminal map.
            for(int row=0;row<4;row++)
            {
                double sum=0;
                for(int column=0;column<4;column++) sum+=_matrix[row,column];
                if(Math.Abs(sum)>1e-14*Math.Max(1,total)) throw new ArgumentException("RGB tangent row does not conserve current.");
            }
        }
        public static RgbIncrementalNetwork AtBias(PartValue value,double[] forwardBias,double kelvin=300)
        {
            return new RgbIncrementalNetwork(value,forwardBias,kelvin);
        }
        public IReadOnlyList<RgbIncrementalTerminal> Apply(double[] terminalPerturbation)
        {
            if(terminalPerturbation==null||terminalPerturbation.Length!=4)
                throw new ArgumentException("Four terminal perturbations must follow red/common/green/blue order.");
            foreach(double value in terminalPerturbation)
                if(!double.IsFinite(value)) throw new ArgumentException("RGB terminal perturbation must be finite.");
            var result=new List<RgbIncrementalTerminal>();
            for(int row=0;row<4;row++)
            {
                // Differences rather than raw matrix products make a uniform
                // potential shift exactly invisible, including large offsets.
                double current=0;
                if(row==1)
                {
                    for(int channel=0;channel<3;channel++)
                    {
                        int color=channel==0?0:channel+1;
                        current+=_conductance[channel]*(terminalPerturbation[1]-terminalPerturbation[color]);
                    }
                }
                else
                {
                    int channel=row==0?0:row-1;
                    current=_conductance[channel]*(terminalPerturbation[row]-terminalPerturbation[1]);
                }
                if(!double.IsFinite(current)) throw new ArgumentException("RGB incremental terminal-current overflow.");
                result.Add(new RgbIncrementalTerminal(Names[row],terminalPerturbation[row],current));
            }
            return new ReadOnlyCollection<RgbIncrementalTerminal>(result);
        }
        public IReadOnlyList<RgbIncrementalTerminal> ApplyWithSeriesResistors(double[] terminalPerturbation,double[] externalOhms)
        {
            if(externalOhms==null||externalOhms.Length!=3)
                throw new ArgumentException("Three explicit external color resistances are required.");
            // Reuse input/overflow validation without altering the intrinsic map.
            Apply(terminalPerturbation);
            var currents=new double[4];
            for(int channel=0;channel<3;channel++)
            {
                double resistance=externalOhms[channel];
                if(!double.IsFinite(resistance)||resistance<0||resistance>1e9)
                    throw new ArgumentException("RGB external series resistance must be finite and within 0..1e9 ohm.");
                double g=_conductance[channel];
                double effective=g==0?0:resistance==0?g:1/(1/g+resistance);
                int color=channel==0?0:channel+1;
                double current=effective*(terminalPerturbation[color]-terminalPerturbation[1]);
                if(!double.IsFinite(current)) throw new ArgumentException("RGB external load tangent current overflow.");
                currents[color]=current; currents[1]-=current;
            }
            if(!double.IsFinite(currents[1])) throw new ArgumentException("RGB external load common-current overflow.");
            var result=new List<RgbIncrementalTerminal>();
            for(int pin=0;pin<4;pin++) result.Add(new RgbIncrementalTerminal(Names[pin],terminalPerturbation[pin],currents[pin]));
            return new ReadOnlyCollection<RgbIncrementalTerminal>(result);
        }
        public double IncrementalAbsorbedPower(double[] terminalPerturbation)
        {
            Apply(terminalPerturbation);
            double power=0;
            for(int channel=0;channel<3;channel++)
            {
                int color=channel==0?0:channel+1;
                double dv=terminalPerturbation[color]-terminalPerturbation[1];
                power+=_conductance[channel]*dv*dv;
            }
            if(!double.IsFinite(power)) throw new ArgumentException("RGB incremental quadratic power overflow.");
            return power;
        }
        public string Describe()
        {
            var text=new StringBuilder("FOUR-TERMINAL DIFFERENTIAL CONDUCTANCE [S]\n");
            text.AppendLine("Explicit imposed bias; not the bench's solved operating point. Fixed-temperature memoryless tangent only: no diffusion/depletion capacitance, package inductance, frequency response, optical or thermal coupling.");
            text.Append("Topology: ").Append(CommonAnode?"common anode":"common cathode").Append("; temperature ").Append(N(TemperatureKelvin)).AppendLine(" K");
            for(int i=0;i<3;i++)
                text.Append(RgbLedModel.ColorPin(i)).Append(" forward bias ").Append(N(_bias[i])).Append(" V; dI/dV ").Append(N(_conductance[i])).AppendLine(" S");
            text.AppendLine("row/column\tred\tcommon\tgreen\tblue");
            for(int row=0;row<4;row++)
            {
                text.Append(Names[row]);
                for(int column=0;column<4;column++) text.Append('\t').Append(N(_matrix[row,column]));
                text.AppendLine();
            }
            text.AppendLine("Currents enter all four terminals. Matrix is singular by gauge invariance; no earth bond is invented. Opposite common-terminal polarity changes the DC bias orientation, not the passive incremental stamp at matching forward biases.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("row_pin,column_pin,differential_S,temperature_K,common_anode,red_bias_V,green_bias_V,blue_bias_V\n");
            for(int row=0;row<4;row++)
                for(int column=0;column<4;column++)
                    csv.Append(Names[row]).Append(',').Append(Names[column]).Append(',').Append(N(_matrix[row,column])).Append(',').Append(N(TemperatureKelvin))
                        .Append(',').Append(CommonAnode?"true":"false").Append(',').Append(N(_bias[0])).Append(',').Append(N(_bias[1])).Append(',').AppendLine(N(_bias[2]));
            return csv.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
