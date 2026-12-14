using System;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PowerTransferBranches
    {
        public static double RectifierCurrent(GeneralIcModel model,double volts,double kelvin)
        {
            double knee=PowerTransferDefinition.Knee(model,kelvin);
            double ohms=PowerTransferDefinition.Resistance(model,kelvin);
            return volts/model.V("offOhms")+Math.Max(0,volts-knee)/ohms;
        }
        public static void Stamp(GeneralIcModel model,int word,bool enabled,double kelvin,Func<string,double> voltage,Action<string,string,double,string> resistor)
        {
            if(model.Function==GeneralIcFunction.FloatingPowerSwitch)
            {
                double r=enabled&&(word&1)!=0?PowerTransferDefinition.Resistance(model,kelvin):model.V("offOhms");
                resistor("P","N",r,"power.P-N");
            }
            if(model.Function==GeneralIcFunction.PiecewisePowerRectifier)
            {
                double v=voltage("A")-voltage("K");
                double knee=PowerTransferDefinition.Knee(model,kelvin);
                double conductance=1/model.V("offOhms");
                if(v>knee) conductance+=(1-knee/v)/PowerTransferDefinition.Resistance(model,kelvin);
                double equivalent=1/conductance;
                resistor("A","K",equivalent,"rectifier.A-K");
            }
        }
        public static void Reconstruct(GeneralIcModel model,int word,bool enabled,double kelvin,Func<string,double> voltage,Action<string,string,double,string> resistor)
        {
            if(model.Function==GeneralIcFunction.FloatingPowerSwitch)
            {
                bool closed=enabled&&(word&1)!=0;
                double factor=1+model.V("switchAlpha")*(kelvin-model.V("referenceKelvin"));
                double ohms=closed?model.V("powerOnOhms")*factor:model.V("offOhms");
                resistor("P","N",ohms,"power.P-N");
            }
            if(model.Function==GeneralIcFunction.PiecewisePowerRectifier)
            {
                double difference=voltage("A")-voltage("K");
                double knee=Math.Max(0,model.V("rectifierKneeVolts")+model.V("rectifierKneeAlpha")*(kelvin-model.V("referenceKelvin")));
                double slope=model.V("rectifierSlopeOhms")*(1+model.V("switchAlpha")*(kelvin-model.V("referenceKelvin")));
                double forward=difference>knee?(difference-knee)/slope:0;
                double conductance=1/model.V("offOhms")+(difference==0?0:forward/difference);
                resistor("A","K",1/conductance,"rectifier.A-K");
            }
        }
        public static bool LocalDerivatives(GeneralIcModel model,GeneralIcInterval point,GeneralIcBranchReceipt branch,out double conductance,out double temperatureCurrent)
        {
            conductance=1/branch.Ohms;
            temperatureCurrent=0;
            if(branch.Name=="power.P-N"&&model.Function==GeneralIcFunction.FloatingPowerSwitch)
            {
                if(point.IntervalEnabled&&(point.DrivenWord&1)!=0)
                {
                    double factor=1+model.V("switchAlpha")*(point.Kelvin-model.V("referenceKelvin"));
                    temperatureCurrent=-branch.Amps*model.V("switchAlpha")/factor;
                }
                return true;
            }
            if(branch.Name!="rectifier.A-K"||model.Function!=GeneralIcFunction.PiecewisePowerRectifier) return false;
            double knee=PowerTransferDefinition.Knee(model,point.Kelvin);
            if(Math.Abs(branch.Voltage-knee)<1e-10)
                throw new ArgumentException("Rectifier local derivative at its exact piecewise knee is not unique; no finite smooth derivative is invented.");
            double r=PowerTransferDefinition.Resistance(model,point.Kelvin);
            bool forward=branch.Voltage>knee;
            conductance=1/model.V("offOhms")+(forward?1/r:0);
            if(forward)
            {
                double rawKnee=model.V("rectifierKneeVolts")+model.V("rectifierKneeAlpha")*(point.Kelvin-model.V("referenceKelvin"));
                if(Math.Abs(rawKnee)<1e-10) throw new ArgumentException("Temperature derivative at the clamped zero-knee corner is not unique.");
                double dKnee=rawKnee>0?model.V("rectifierKneeAlpha"):0;
                double factor=1+model.V("switchAlpha")*(point.Kelvin-model.V("referenceKelvin"));
                temperatureCurrent=-dKnee/r-(branch.Voltage-knee)*model.V("switchAlpha")/(r*factor);
            }
            return true;
        }
    }
}
