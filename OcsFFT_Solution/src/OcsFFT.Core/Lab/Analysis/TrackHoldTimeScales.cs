using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldTimeScales
    {
        public double GateSeconds { get; }
        public double AbsorptionSeconds { get; }
        public double ConditionalAcquisitionSeconds { get; }
        public double ConditionalOffLeakSeconds { get; }
        public double StepOverGate { get; }
        public double SourceOhms { get; }
        public double Kelvin { get; }
        public TrackHoldTimeScales(TrackHoldModel model,double sourceOhms,double kelvin,double step)
        {
            if(model==null||!double.IsFinite(sourceOhms)||sourceOhms<=0||!double.IsFinite(step)||step<=0||step>model.V("maximumStep")) throw new ArgumentException("Explicit model, finite positive source R and supported separate step required.");
            model.RequireKelvin(kelvin);
            SourceOhms=sourceOhms;
            Kelvin=kelvin;
            GateSeconds=(model.V("gateFarads")+2*model.V("feedthroughFarads"))/(1/model.V("gateOnOhms")+1/model.V("gateOffOhms"));
            AbsorptionSeconds=model.V("absorptionOhms")*model.V("absorptionFarads");
            double hold=model.V("holdFarads")+model.V("pinFarads");
            double active=1/(1/model.V("offOhms")+1/model.ChannelResistance(kelvin));
            ConditionalAcquisitionSeconds=(sourceOhms+active)*hold;
            ConditionalOffLeakSeconds=hold/(1/model.V("offOhms")+1/model.V("signalLeakOhms"));
            StepOverGate=step/GateSeconds;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate conditional track/hold time coefficients\n");
            text.AppendLine("Explicit source R "+N(SourceOhms)+" ohm; fixed die "+N(Kelvin)+" K");
            text.AppendLine("Grounded-external-plate gate RC "+N(GateSeconds)+" s; dt/gateRC "+N(StepOverGate));
            text.AppendLine("Held-H dielectric branch R*C "+N(AbsorptionSeconds)+" s");
            text.AppendLine("Simplified fully-on source+sample-R with hold+pin C "+N(ConditionalAcquisitionSeconds)+" s");
            text.AppendLine("Simplified fully-off sample+pin leakage with hold+pin C "+N(ConditionalOffLeakSeconds)+" s");
            text.AppendLine("These are explicitly conditional scalar coefficient products, NOT eigenvalues or guaranteed settling/droop times of the actual coupled circuit. The acquisition estimate freezes gate fully on and neglects feedthrough/DA/external H loads. The off estimate assumes both leakage destinations fixed at reference and excludes external source impedance and DA. Real signal edges, gate movement, supply loading and dielectric exchange share the actual solve; changing the separate source assumption here changes no actual circuit coefficient. No trajectory is generated or substituted for a test.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("conditional_coefficient,seconds\n");
            text.AppendLine("gate_grounded_plates,"+N(GateSeconds));
            text.AppendLine("dielectric_H_fixed,"+N(AbsorptionSeconds));
            text.AppendLine("fully_on_simplified_acquisition,"+N(ConditionalAcquisitionSeconds));
            text.AppendLine("fully_off_simplified_leakage,"+N(ConditionalOffLeakSeconds));
            return text.ToString();
        }
    }
}
