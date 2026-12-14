using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyPassiveStamp
    {
        public static void Apply(AssemblyEvaluation x,AssemblyUnknownLayout layout,AssemblyComponent part,AssemblyInterval interval)
        {
            double volts=x.Voltage(part,"P","N");
            double previous=layout.Pin(interval.Previous,part,"P")-layout.Pin(interval.Previous,part,"N");
            double value=part.Value.Typ;
            double current;
            switch(part.Primitive.Value)
            {
                case AssemblyPrimitive.Resistor:
                    current=volts/value;
                    x.Observe(part,"joule","W",volts*current);
                    break;
                case AssemblyPrimitive.Capacitor:
                    current=value*(volts-previous)/interval.Step;
                    x.Observe(part,"stored","J",.5*value*volts*volts);
                    x.Observe(part,"method-defect","J",.5*value*Math.Pow(volts-previous,2));
                    break;
                case AssemblyPrimitive.Inductor:
                    double oldCurrent=interval.Memory.Get(part.Id+".inductor-current");
                    current=(volts+value*oldCurrent/interval.Step)/(part.SeriesOhms+value/interval.Step);
                    x.Observe(part,"inductor-current","A",current);
                    x.Observe(part,"stored","J",.5*value*current*current);
                    x.Observe(part,"joule","W",part.SeriesOhms*current*current);
                    x.Observe(part,"method-defect","J",.5*value*Math.Pow(current-oldCurrent,2));
                    break;
                case AssemblyPrimitive.VoltageDriver:
                    double emf=part.Drive.At(interval.Midpoint);
                    if(Math.Abs(emf)>value) throw new InvalidOperationException("Driver exceeds its explicit attributed voltage envelope.");
                    current=(volts-emf)/part.SeriesOhms;
                    x.Observe(part,"emf","V",emf);
                    x.Observe(part,"source-work-rate","W",-emf*current);
                    x.Observe(part,"joule","W",part.SeriesOhms*current*current);
                    break;
                default:
                    throw new ArgumentException("Unknown primitive constitutive law.");
            }
            x.Pair(part,"P","N",current);
            x.Observe(part,"voltage","V",volts);
            x.Observe(part,"current","A",current);
        }
    }
}
