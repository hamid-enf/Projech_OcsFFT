using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PotentiometerFixtureSettings
    {
        public double SourceVolts { get; }
        public double SourceOhms { get; }
        public double LoadOhms { get; }
        public double OutputFarads { get; }
        public double FrequencyHz { get; }
        public double AcPeakVolts { get; }
        public PotentiometerFixtureSettings(double sourceVolts,double sourceOhms,double loadOhms,double outputFarads,double frequencyHz,double acPeakVolts)
        {
            Bound(sourceVolts,-1000,1000);
            Bound(sourceOhms,.0001,1e9);
            Bound(loadOhms,.001,1e12);
            Bound(outputFarads,1e-12,.1);
            Bound(frequencyHz,.01,1e8);
            Bound(acPeakVolts,0,1000);
            SourceVolts=sourceVolts;
            SourceOhms=sourceOhms;
            LoadOhms=loadOhms;
            OutputFarads=outputFarads;
            FrequencyHz=frequencyHz;
            AcPeakVolts=acPeakVolts;
        }
        private static void Bound(double value,double minimum,double maximum)
        {
            if(!double.IsFinite(value)||value<minimum||value>maximum) throw new ArgumentException("Finite bounded explicit potentiometer fixture input required.");
        }
        public double DriveAt(double seconds)
        {
            return SourceVolts+AcPeakVolts*Math.Sin(2*Math.PI*FrequencyHz*seconds);
        }
        public static PotentiometerFixtureSettings Educational()
        {
            return new PotentiometerFixtureSettings(1,50,100000,1e-8,1000,.1);
        }
    }
    public sealed class PotentiometerDcPoint
    {
        public double Position { get; }
        public double AVolts { get; }
        public double WVolts { get; }
        public double SourceAmps { get; }
        public double LoadAmps { get; }
        public double SourceResistorWatts { get; }
        public double LoadWatts { get; }
        public double SourceWatts { get; }
        public double PowerResidualWatts { get; }
        public double OpenCircuitGain { get; }
        public double LoadedGain { get; }
        public double OutputTheveninOhms { get; }
        public double LoadedOutputOhms { get; }
        public double PoleHz { get; }
        public double JohnsonVoltsPerRootHz { get; }
        public double EquilibriumNoiseVoltsRms { get; }
        public PotentiometerOperatingPoint Physical { get; }
        public PotentiometerDcPoint(PotentiometerModel model,PotentiometerFixtureSettings settings)
        {
            if(model==null||settings==null) throw new ArgumentNullException();
            Position=model.Position;
            double upper=model.UpperOhms+settings.SourceOhms,lower=model.LowerOhms;
            OpenCircuitGain=lower/(upper+lower);
            OutputTheveninOhms=model.ContactOhms+Parallel(upper,lower);
            LoadedOutputOhms=Parallel(OutputTheveninOhms,settings.LoadOhms);
            LoadedGain=OpenCircuitGain*settings.LoadOhms/(OutputTheveninOhms+settings.LoadOhms);
            WVolts=settings.SourceVolts*LoadedGain;
            LoadAmps=WVolts/settings.LoadOhms;
            double tap=WVolts+LoadAmps*model.ContactOhms;
            SourceAmps=(settings.SourceVolts-tap)/upper;
            AVolts=settings.SourceVolts-SourceAmps*settings.SourceOhms;
            Physical=new PotentiometerOperatingPoint(model,AVolts,WVolts,0);
            SourceResistorWatts=SourceAmps*SourceAmps*settings.SourceOhms;
            LoadWatts=WVolts*LoadAmps;
            SourceWatts=settings.SourceVolts*SourceAmps;
            PowerResidualWatts=SourceWatts-Physical.TotalWatts-LoadWatts-SourceResistorWatts;
            PoleHz=1/(2*Math.PI*LoadedOutputOhms*settings.OutputFarads);
            double kelvin=model.Value("ambientCelsius")+273.15;
            JohnsonVoltsPerRootHz=Math.Sqrt(4*1.380649e-23*kelvin*LoadedOutputOhms);
            EquilibriumNoiseVoltsRms=Math.Sqrt(1.380649e-23*kelvin/settings.OutputFarads);
            if(Math.Abs(PowerResidualWatts)>1e-12+1e-8*Math.Abs(SourceWatts)) throw new InvalidOperationException("Loaded potentiometer fixture DC real-power balance failed.");
        }
        private static double Parallel(double a,double b) => 1/(1/a+1/b);
        public Complex AcGain(PotentiometerFixtureSettings settings,double frequencyHz)
        {
            if(settings==null||!double.IsFinite(frequencyHz)||frequencyHz<=0||frequencyHz>1e9) throw new ArgumentException("Positive finite fixture AC frequency required.");
            return LoadedGain/new Complex(1,2*Math.PI*frequencyHz*LoadedOutputOhms*settings.OutputFarads);
        }
        public string Describe()
        {
            return "Loaded DC fixture: A="+N(AVolts)+" V; W="+N(WVolts)+" V; source I="+N(SourceAmps)+" A; load I="+N(LoadAmps)+
                " A. Open-circuit / loaded gains "+N(OpenCircuitGain)+" / "+N(LoadedGain)+"; un-loaded output Thevenin resistance "+N(OutputTheveninOhms)+
                " ohm; loaded output resistance "+N(LoadedOutputOhms)+" ohm; one-pole frequency "+N(PoleHz)+" Hz.\nSource work rate "+N(SourceWatts)+
                " W; source-R heat "+N(SourceResistorWatts)+" W; load heat "+N(LoadWatts)+" W; power residual "+N(PowerResidualWatts)+" W.\n"+Physical.Describe()+
                "\nEquilibrium Johnson output density "+N(JohnsonVoltsPerRootHz)+" V/sqrt(Hz); integrated one-pole kT/C RMS "+N(EquilibriumNoiseVoltsRms)+
                " V. Noise assumes source R, track, contact and load share the imposed ambient T and are ideal white thermal resistors. No excess sliding/contact noise or sampled stochastic waveform is synthesized.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    public static class PotentiometerCharacterization
    {
        public static string SweepCsv(PotentiometerModel model,PotentiometerFixtureSettings settings,int count,CancellationToken cancellation=default(CancellationToken))
        {
            if(model==null||settings==null||count<2||count>2001) throw new ArgumentException("Bounded potentiometer static sweep required.");
            var text=new StringBuilder("# Independent static positions, not a moving-contact transient. Noise assumes every resistor at imposed ambient temperature.\nposition,track_fraction,A_V,W_V,source_A,load_A,upper_W,lower_W,contact_W,loaded_gain,thevenin_ohm,pole_Hz,voltage_utilization,wiper_utilization,track_utilization,power_residual_W\n");
            for(int index=0;index<count;index++)
            {
                cancellation.ThrowIfCancellationRequested();
                double position=(double)index/(count-1);
                var at=model.At(position);
                var point=new PotentiometerDcPoint(at,settings);
                text.Append(string.Join(",",new[] {position,at.Fraction,point.AVolts,point.WVolts,point.SourceAmps,point.LoadAmps,point.Physical.UpperTrackWatts,
                    point.Physical.LowerTrackWatts,point.Physical.WiperWatts,point.LoadedGain,point.OutputTheveninOhms,point.PoleHz,point.Physical.VoltageUtilization,
                    point.Physical.WiperUtilization,point.Physical.TrackUtilization,point.PowerResidualWatts}.Select(N))).AppendLine();
            }
            return text.ToString();
        }
        public static string AcCsv(PotentiometerModel model,PotentiometerFixtureSettings settings,double firstHz,double lastHz,int count)
        {
            if(!double.IsFinite(firstHz)||!double.IsFinite(lastHz)||firstHz<=0||lastHz<=firstHz||lastHz>1e9||count<2||count>2001)
                throw new ArgumentException("Bounded logarithmic potentiometer fixture frequency sweep required.");
            var point=new PotentiometerDcPoint(model,settings);
            var text=new StringBuilder("# Analytic full linear three-resistor track plus source R, load R and output C fixture.\nfrequency_Hz,gain_real,gain_imaginary,gain_magnitude,gain_dB,phase_radians,output_peak_V\n");
            for(int index=0;index<count;index++)
            {
                double hz=firstHz*Math.Pow(lastHz/firstHz,(double)index/(count-1));
                var gain=point.AcGain(settings,hz);
                text.Append(string.Join(",",new[] {hz,gain.Real,gain.Imaginary,gain.Magnitude,20*Math.Log10(gain.Magnitude),gain.Phase,gain.Magnitude*settings.AcPeakVolts}.Select(N))).AppendLine();
            }
            return text.ToString();
        }
        public static string Sensitivity(PotentiometerModel model,PotentiometerFixtureSettings settings)
        {
            var point=new PotentiometerDcPoint(model,settings);
            double h=1e-5,low=Math.Max(0,model.Position-h),high=Math.Min(1,model.Position+h);
            var a=new PotentiometerDcPoint(model.At(low),settings);
            var b=new PotentiometerDcPoint(model.At(high),settings);
            double derivative=(b.LoadedGain-a.LoadedGain)/(high-low);
            return point.Describe()+"\nLocal finite-position-difference loaded gain sensitivity "+N(derivative)+
                " per mechanical fraction; exact taper derivative "+N(model.FractionDerivativeAt(model.Position))+" per fraction. Endpoints use a one-sided difference. This is not mechanical backlash, tolerance or uncertainty propagation.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
