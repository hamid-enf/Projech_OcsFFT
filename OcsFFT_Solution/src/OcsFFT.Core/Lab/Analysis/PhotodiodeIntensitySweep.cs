using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotodiodeIntensityPoint
    {
        public double IrradianceScale { get; internal set; }
        public double TransmittedWatts { get; internal set; }
        public double PhotocurrentAmps { get; internal set; }
        public double AnodeCurrentAmps { get; internal set; }
        public double TerminalConductance { get; internal set; }
        public double CurrentDerivativePerScale { get; internal set; }
        public double JunctionToTerminalFactor { get; internal set; }
        public double ImposedVoltage { get; internal set; }
        public double DeliveredElectricalWatts { get; internal set; }
        public double? NetConversionFraction { get; internal set; }
        public double DarkSubtractedCurrentAmps { get; internal set; }
        public double PhotocurrentCompressionFraction { get; internal set; }
    }
    /// <summary>Conditional stationary intensity sweep at imposed terminal V.
    /// It accounts for internal-Rs attenuation without calling it saturation.</summary>
    public sealed class PhotodiodeIntensitySweep
    {
        public IReadOnlyList<PhotodiodeIntensityPoint> Points { get; }
        public double TemperatureKelvin { get; }
        public double ImposedVoltage { get; }
        public double DarkAnodeCurrentAmps { get; }
        private PhotodiodeIntensitySweep(PartTemplate template,PartValue value,double temperature,double voltage,double maximumScale,int count,CancellationToken cancellation)
        {
            if(template==null||value?.Junction?.Illumination==null)
                throw new ArgumentException("Intensity sweep requires an explicitly configured spectral photodiode.");
            if(!double.IsFinite(voltage)||!double.IsFinite(maximumScale)||maximumScale<=0||maximumScale>1e6||count<3||count>1025)
                throw new ArgumentException("Intensity sweep needs finite imposed voltage, positive bounded maximum scale and 3 .. 1025 samples.");
            var optical=value.Junction.Illumination;
            optical.ValidatePackage(template.Definition.Value,template.Footprint);
            value.Junction.CheckVoltage(voltage);
            value.Junction.Depletion?.ValidateState(voltage);
            var provenance=new Provenance(SourceKind.UserDefined,"Conditional stationary optical intensity sweep at imposed V, not accepted simulation history");
            var darkOptical=optical.AtIrradianceScale(0,provenance);
            var dark=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,temperature,extension:value.Junction.WithIllumination(darkOptical));
            dark.CheckValidity(voltage);
            DarkAnodeCurrentAmps=dark.Current(voltage,out _);
            TemperatureKelvin=temperature;
            ImposedVoltage=voltage;
            var rows=new List<PhotodiodeIntensityPoint>();
            for(int i=0;i<count;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double scale=i==count-1?maximumScale:maximumScale*i/(count-1);
                var settings=optical.AtIrradianceScale(scale,provenance);
                var extension=value.Junction.WithIllumination(settings);
                var model=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,temperature,extension:extension);
                model.CheckValidity(voltage);
                double current=model.Current(voltage,out double conductance);
                double resistance=value.SeriesResistance?.Typ??0;
                // g_terminal = gj / (1+Rs*gj). Hence 1-Rs*g_terminal
                // is the local attenuation of a junction current source.
                double factor=1-resistance*conductance;
                if(!double.IsFinite(factor)||factor< -1e-10||factor>1+1e-10)
                    throw new InvalidOperationException("Monotone photodiode Rs attenuation is outside its physical interval.");
                factor=Math.Clamp(factor,0,1);
                double photocurrent=settings.TotalPhotocurrent();
                double power=-voltage*current;
                double opticalPower=settings.TotalTransmittedPower();
                double difference=DarkAnodeCurrentAmps-current;
                rows.Add(new PhotodiodeIntensityPoint
                {
                    IrradianceScale=scale,
                    TransmittedWatts=opticalPower,
                    PhotocurrentAmps=photocurrent,
                    AnodeCurrentAmps=current,
                    TerminalConductance=conductance,
                    CurrentDerivativePerScale=-optical.TotalPhotocurrent()*factor,
                    JunctionToTerminalFactor=factor,
                    ImposedVoltage=voltage,
                    DeliveredElectricalWatts=power,
                    NetConversionFraction=opticalPower>0&&power>=0?(double?)(power/opticalPower):null,
                    DarkSubtractedCurrentAmps=difference,
                    PhotocurrentCompressionFraction=photocurrent>0?1-difference/photocurrent:0
                });
            }
            Points=rows.AsReadOnly();
        }
        public static PhotodiodeIntensitySweep Create(PartTemplate template,PartValue value,double temperature,double voltage,
            double maximumScale=2,int count=101,CancellationToken cancellation=default(CancellationToken))
        {
            return new PhotodiodeIntensitySweep(template,value,temperature,voltage,maximumScale,count,cancellation);
        }
        public string Describe()
        {
            var text=new StringBuilder("CONDITIONAL STATIONARY INTENSITY SWEEP\n");
            text.Append("Imposed terminal voltage ").Append(N(ImposedVoltage)).Append(" V; temperature ").Append(N(TemperatureKelvin)).AppendLine(" K");
            text.Append("Dark anode current ").Append(N(DarkAnodeCurrentAmps)).AppendLine(" A");
            text.AppendLine("All supplied spectral irradiances scale together; wavelength, QE, transmission, area and direction stay fixed. The current ceiling is enforced at every point. Dark subtraction is computed from the same dark diode at the same imposed V and T.");
            text.AppendLine("dI_terminal/dScale = -Iphoto_at_scale_one/(1+Rs*gj). The reported local derivative is not an optical modulation transfer function. A reduction from ideal photocurrent due to internal-Rs operating-point feedback is labeled compression, not a carrier saturation or high-field law. Values may be unresolvable near numerical current cancellation; no precision guarantee is implied.");
            text.AppendLine("This is a family of independently imposed stationary states, not a time sweep, load-line solve, adaptive brightness animation, accepted current trajectory or optical-noise calculation. Reverse electrical source power is not called photovoltaic conversion.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var text=new StringBuilder("# conditional stationary intensity sweep, not accepted electrical history\nscale,imposed_V,transmitted_W,photocurrent_A,anode_A,g_S,dI_dScale_A,junction_terminal_factor,delivered_W,net_conversion_fraction,dark_subtracted_A,compression_fraction\n");
            foreach(var p in Points)
            {
                text.Append(N(p.IrradianceScale)).Append(',').Append(N(p.ImposedVoltage)).Append(',').Append(N(p.TransmittedWatts)).Append(',')
                    .Append(N(p.PhotocurrentAmps)).Append(',').Append(N(p.AnodeCurrentAmps)).Append(',').Append(N(p.TerminalConductance)).Append(',')
                    .Append(N(p.CurrentDerivativePerScale)).Append(',').Append(N(p.JunctionToTerminalFactor)).Append(',').Append(N(p.DeliveredElectricalWatts)).Append(',')
                    .Append(p.NetConversionFraction.HasValue?N(p.NetConversionFraction.Value):"").Append(',').Append(N(p.DarkSubtractedCurrentAmps)).Append(',')
                    .Append(N(p.PhotocurrentCompressionFraction)).AppendLine();
            }
            return text.ToString();
        }
        private static string N(double value)
        {
            if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite stationary optical intensity output.");
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
