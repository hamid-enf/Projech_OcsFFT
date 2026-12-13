using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DepletionStoragePoint
    {
        public double Voltage { get; }
        public double DifferentialFarads { get; }
        public double CapacitanceSlopeFaradsPerVolt { get; }
        public double ChargeCoulombs { get; }
        public double FieldEnergyJoules { get; }
        public double CapacitanceFraction { get; }
        internal DepletionStoragePoint(JunctionDepletionModel model,double voltage)
        {
            model.ValidateState(voltage);
            Voltage=voltage;
            double nominal=model.ZeroBiasCapacitance.Typ;
            DifferentialFarads=model.Differential(nominal,voltage);
            CapacitanceSlopeFaradsPerVolt=model.CapacitanceSlope(nominal,voltage);
            ChargeCoulombs=model.Charge(nominal,voltage);
            FieldEnergyJoules=model.Energy(nominal,voltage);
            CapacitanceFraction=DifferentialFarads/nominal;
            foreach(double x in new[]{DifferentialFarads,CapacitanceSlopeFaradsPerVolt,ChargeCoulombs,FieldEnergyJoules,CapacitanceFraction})
                if(!double.IsFinite(x)) throw new InvalidOperationException("Nonfinite depletion characteristic; no partial curve published.");
            if(DifferentialFarads<=0||ChargeCoulombs>0||FieldEnergyJoules<0)
                throw new InvalidOperationException("Depletion characteristic violates monotone reverse storage contract.");
        }
    }
    /// <summary>Explicit constitutive preview, not accepted circuit samples.</summary>
    public sealed class DepletionStorageCharacteristic
    {
        public IReadOnlyList<DepletionStoragePoint> Points { get; }
        public double MinimumVoltage { get; }
        public double MaximumVoltage { get; }
        public double ZeroBiasFarads { get; }
        public double MaximumFrequencyHz { get; }
        public string ModelDescription { get; }
        private DepletionStorageCharacteristic(JunctionDepletionModel model,double minimum,double maximum,int count)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum>=maximum)
                throw new ArgumentException("Depletion preview needs finite ordered reverse voltages.");
            model.ValidateState(minimum); model.ValidateState(maximum);
            if(count<3||count>1025) throw new ArgumentException("Depletion preview supports 3..1025 points.");
            var points=new List<DepletionStoragePoint>(count);
            for(int i=0;i<count;i++)
            {
                double voltage=i==0?minimum:i==count-1?maximum:minimum+(maximum-minimum)*i/(count-1);
                points.Add(new DepletionStoragePoint(model,voltage));
            }
            Points=new ReadOnlyCollection<DepletionStoragePoint>(points);
            MinimumVoltage=minimum; MaximumVoltage=maximum;
            ZeroBiasFarads=model.ZeroBiasCapacitance.Typ;
            MaximumFrequencyHz=model.MaximumFrequency.Typ;
            ModelDescription=model.Describe();
        }
        public static DepletionStorageCharacteristic Sample(JunctionDepletionModel model,double minimum,double maximum=0,int count=129)
        {
            return new DepletionStorageCharacteristic(model,minimum,maximum,count);
        }
        public string ToCsv()
        {
            var text=new StringBuilder("terminal_V,differential_capacitance_F,capacitance_slope_F_per_V,charge_C,field_energy_J,capacitance_over_Cj0,maximum_model_frequency_Hz\n");
            foreach(var point in Points)
            {
                text.Append(N(point.Voltage)).Append(',');
                text.Append(N(point.DifferentialFarads)).Append(',');
                text.Append(N(point.CapacitanceSlopeFaradsPerVolt)).Append(',');
                text.Append(N(point.ChargeCoulombs)).Append(',');
                text.Append(N(point.FieldEnergyJoules)).Append(',');
                text.Append(N(point.CapacitanceFraction)).Append(',');
                text.Append(N(MaximumFrequencyHz)).Append('\n');
            }
            return text.ToString();
        }
        public string Describe()
        {
            var text=new StringBuilder(ModelDescription);
            text.AppendLine();
            text.AppendLine("Constitutive samples only; no source, load, cable or probe is solved in this preview.");
            text.AppendLine("Actual transient uses differences of Q between accepted endpoints; biased AC uses dQ/dV at solved DC bias.");
            text.AppendLine("Positive forward trial continuation exists only to support Newton; an accepted forward-biased state is refused.");
            text.AppendLine("The frequency ceiling is a model validity limit, not a sampling-rate guarantee or a manufacturer's rating.");
            return text.ToString();
        }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
