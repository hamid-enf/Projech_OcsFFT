using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DielectricLocalResponse
    {
        public string Component { get; }
        public string Path { get; }
        public double ActualSeconds { get; }
        public double Hertz { get; }
        public bool ElectrothermalFeedback { get; }
        public double ActualVoltage { get; }
        public double ActualPolarization { get; }
        public double ActualKelvin { get; }
        public Complex Admittance { get; }
        public Complex PolarizationPerVolt { get; }
        public Complex KelvinPerVolt { get; }
        public Complex KelvinPerAmbientKelvin { get; }
        public Complex CurrentPerAmbientKelvin { get; }
        public Complex FastAdmittance { get; }
        public Complex RelaxationAdmittance { get; }
        public Complex RetainedLeakageAdmittance { get; }
        public bool LeakageRetained { get; }
        public Complex FrozenPoleOne { get; }
        public Complex FrozenPoleTwo { get; }
        public bool FrozenHomogeneousStateDecays => FrozenPoleOne.Real<0&&FrozenPoleTwo.Real<0;
        public double? ApparentFarads => Hertz>0?Admittance.Imaginary/(2*Math.PI*Hertz):null;
        public double? ApparentLossRatio => Admittance.Imaginary>0?Admittance.Real/Admittance.Imaginary:null;
        public double PolarizationResidualMagnitude { get; }
        public double ThermalResidualMagnitude { get; }
        public DielectricLocalResponse(PhysicalAssemblyRun run,string componentId,string pathId,int index,double hertz,bool electrothermal)
        {
            if(run==null||index<1||index>=run.Samples.Count||!run.Samples[index].HasIntervalReceipt) throw new ArgumentException("An actual accepted dielectric operating endpoint is required for local slopes.");
            var component=run.Document.Components.Single(c=>c.Id==componentId);
            var path=component.Coupled?.Dielectrics?.Paths.SingleOrDefault(p=>p.Id==pathId)??throw new ArgumentException("Existing actual dielectric path required.");
            path.RequireFrequency(hertz);
            var sample=run.Samples[index];
            double volts=sample.NodeVolts[component.Node(path.PositivePin)]-sample.NodeVolts[component.Node(path.NegativePin)];
            double polarization=sample.State(run.Layout,component,path.PolarizationKey);
            double kelvin=sample.State(run.Layout,component,path.TemperatureKey);
            path.RequireVoltage(volts);
            path.RequireVoltage(polarization);
            path.RequireTemperature(kelvin);
            Component=componentId;
            Path=pathId;
            ActualSeconds=sample.Seconds;
            Hertz=hertz;
            ActualVoltage=volts;
            ActualPolarization=polarization;
            ActualKelvin=kelvin;
            ElectrothermalFeedback=electrothermal;
            double gr=1/path.RelaxationOhms(kelvin);
            double? leakage=path.LeakageOhms(kelvin);
            double gl=leakage.HasValue?1/leakage.Value:0;
            LeakageRetained=leakage.HasValue;
            double ir=(volts-polarization)*gr,il=volts*gl;
            double pr=(volts-polarization)*ir,pl=volts*il;
            double ar=path.Value("relaxationTemperatureSlope"),al=path.Value("leakageTemperatureSlope");
            double cs=path.Value("relaxationCapacitance"),ct=path.Value("thermalCapacity"),h=path.Value("ambientConductance");
            Complex s=new Complex(0,2*Math.PI*hertz);
            Complex a=s*cs+gr,b=electrothermal?ir*ar:0,c=electrothermal?2*ir:0,d=electrothermal?s*ct+h+ar*pr+al*pl:Complex.One;
            Complex rhsU=gr,rhsT=electrothermal?2*(ir+il):0;
            Complex determinant=a*d-b*c;
            double scale=a.Magnitude*d.Magnitude+b.Magnitude*c.Magnitude;
            if(determinant.Magnitude<1e-300||determinant.Magnitude<=scale*1e-12) throw new ArgumentException("Singular/ill-conditioned frozen electrothermal dielectric response; no extra leakage/cooling is invented.");
            PolarizationPerVolt=(rhsU*d-b*rhsT)/determinant;
            KelvinPerVolt=(a*rhsT-c*rhsU)/determinant;
            Complex ambientU=electrothermal?-b*h/determinant:Complex.Zero;
            KelvinPerAmbientKelvin=electrothermal?a*h/determinant:Complex.Zero;
            CurrentPerAmbientKelvin= -gr*ambientU-(ir*ar+il*al)*KelvinPerAmbientKelvin;
            FastAdmittance=s*path.Value("fastCapacitance");
            RelaxationAdmittance=gr*(Complex.One-PolarizationPerVolt)-ir*ar*KelvinPerVolt;
            RetainedLeakageAdmittance=gl-il*al*KelvinPerVolt;
            Admittance=FastAdmittance+RelaxationAdmittance+RetainedLeakageAdmittance;
            PolarizationResidualMagnitude=(a*PolarizationPerVolt+b*KelvinPerVolt-rhsU).Magnitude;
            ThermalResidualMagnitude=(c*PolarizationPerVolt+d*KelvinPerVolt-rhsT).Magnitude;
            double a11= -gr/cs,a12=electrothermal?-ir*ar/cs:0,a21=electrothermal?-2*ir/ct:0,a22=electrothermal?-(h+ar*pr+al*pl)/ct:-h/ct;
            double trace=a11+a22,det=a11*a22-a12*a21;
            Complex root=Complex.Sqrt(new Complex(trace*trace-4*det,0));
            if(electrothermal)
            {
                FrozenPoleOne=(trace+root)*.5;
                FrozenPoleTwo=(trace-root)*.5;
            }
            else
            {
                FrozenPoleOne=new Complex(-gr/cs,0);
                FrozenPoleTwo=new Complex(-h/ct,0);
            }
            foreach(Complex value in new[] {Admittance,PolarizationPerVolt,KelvinPerVolt,KelvinPerAmbientKelvin,CurrentPerAmbientKelvin,FrozenPoleOne,FrozenPoleTwo})
                if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary)) throw new InvalidOperationException("Nonfinite frozen dielectric electrothermal response.");
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            string Z(Complex value) => N(value.Real)+(value.Imaginary<0?" - j":" + j")+N(Math.Abs(value.Imaginary));
            var text=new StringBuilder("Separate LOCAL dielectric response / "+Component+" / "+Path+"\n");
            text.AppendLine("Actual accepted source endpoint = "+N(ActualSeconds)+" s; LOCAL frequency = "+N(Hertz)+" Hz; electrothermal feedback = "+ElectrothermalFeedback);
            text.AppendLine("Actual terminal / polarization = "+N(ActualVoltage)+" / "+N(ActualPolarization)+" V; actual T = "+N(ActualKelvin)+" K");
            text.AppendLine("Complete added-path local Y = "+Z(Admittance)+" S");
            text.AppendLine("Fast C Y = "+Z(FastAdmittance)+" S; relaxation Y = "+Z(RelaxationAdmittance)+" S");
            text.AppendLine("Retained leakage Y = "+(LeakageRetained?Z(RetainedLeakageAdmittance)+" S":"Unknown / omitted, not verified zero"));
            text.AppendLine("Local polarization / terminal V = "+Z(PolarizationPerVolt));
            text.AppendLine("Local T / terminal V = "+Z(KelvinPerVolt)+" K/V");
            text.AppendLine("Local T / ambient T = "+Z(KelvinPerAmbientKelvin)+" K/K; terminal I / ambient T = "+Z(CurrentPerAmbientKelvin)+" A/K");
            text.AppendLine("Apparent Im(Y)/omega = "+(ApparentFarads.HasValue?N(ApparentFarads.Value)+" F":"unavailable at DC")+"; apparent Re(Y)/Im(Y) = "+(ApparentLossRatio.HasValue?N(ApparentLossRatio.Value):"unavailable without positive capacitive susceptance"));
            text.AppendLine("Frozen homogeneous state poles = "+Z(FrozenPoleOne)+", "+Z(FrozenPoleTwo)+" /s; both real parts negative = "+FrozenHomogeneousStateDecays);
            text.AppendLine("Local polarization / thermal linear residual magnitudes = "+N(PolarizationResidualMagnitude)+" S / "+N(ThermalResidualMagnitude)+" W/V");
            text.AppendLine("Peak exp(+j omega t) infinitesimal terminal excitation, prescribed ambient AC-fixed unless the separate ambient transfer is used. This is the ADDED dielectric path only, not the total loaded device/network. Frozen local poles do not prove nonlinear MAIN stability or between-endpoint support. Bias-powered thermal feedback can produce active incremental behavior even though retained resistors dissipate nonnegative instantaneous heat.");
            if(!ElectrothermalFeedback) text.AppendLine("With T clamped, only the polarization pole participates in this voltage admittance; the second listed negative ambient thermal pole is a decoupled reference timescale, not an additional fitted electrical pole.");
            text.AppendLine("No manufacturer CMTI, certified isolation, dielectric strength, noise, absorption spectrum outside this single declared relaxation mode, or finite-amplitude gain is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,path,actual_endpoint_s,local_hz,electrothermal,quantity,unit,real,imaginary,scope\n");
            void Row(string name,string unit,Complex value)
                => text.AppendLine(string.Join(",",new[] {Q(Component),Q(Path),N(ActualSeconds),N(Hertz),ElectrothermalFeedback?"true":"false",Q(name),Q(unit),N(value.Real),N(value.Imaginary),"local_added_path_not_MAIN_rewiring"}));
            Row("admittance","S",Admittance);
            Row("fast-admittance","S",FastAdmittance);
            Row("relaxation-admittance","S",RelaxationAdmittance);
            if(LeakageRetained) Row("retained-leakage-admittance","S",RetainedLeakageAdmittance);
            Row("polarization-per-volt","V/V",PolarizationPerVolt);
            Row("temperature-per-volt","K/V",KelvinPerVolt);
            Row("temperature-per-ambient","K/K",KelvinPerAmbientKelvin);
            Row("current-per-ambient","A/K",CurrentPerAmbientKelvin);
            Row("frozen-pole-one","1/s",FrozenPoleOne);
            Row("frozen-pole-two","1/s",FrozenPoleTwo);
            return text.ToString();
        }
    }
}
