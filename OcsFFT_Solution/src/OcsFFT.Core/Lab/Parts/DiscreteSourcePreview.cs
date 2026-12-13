using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class DiscreteSourcePreview
    {
        public IReadOnlyList<DiscreteImpedancePoint> Points { get; }
        public string Identity { get; }
        public bool Modified { get; }
        public double MinimumHz { get; }
        public double MaximumHz { get; }
        private DiscreteSourcePreview(PartValue value,double minimum,double maximum,int count)
        {
            if(value?.SourceDefinition==null||value.Passive==null)
                throw new ArgumentException("Source sweep needs an explicit source-bound R/C/L equivalent, not a forward diode model.");
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum<=0||maximum<minimum||maximum>1e9)
                throw new ArgumentException("Explicit logarithmic preview bounds must satisfy 0 < minimum <= maximum <= 1 GHz. This is a numeric budget, not validated device bandwidth.");
            if(count<2||count>512) throw new ArgumentException("Preview needs 2 to 512 declared-equivalent points.");
            Identity=value.SourceDefinition.Identity;
            Modified=!value.SourceDefinition.HasOriginalElectricalValues(value);
            MinimumHz=minimum;
            MaximumHz=maximum;
            var points=new List<DiscreteImpedancePoint>();
            double start=Math.Log(minimum),stop=Math.Log(maximum);
            for(int i=0;i<count;i++)
            {
                double frequency=i==0?minimum:i==count-1?maximum:Math.Exp(start+(stop-start)*i/(count-1));
                points.Add(DiscreteImpedancePreview.AtFrequency(value,frequency));
            }
            Points=new ReadOnlyCollection<DiscreteImpedancePoint>(points);
        }
        public static DiscreteSourcePreview Sweep(PartValue value,double minimum,double maximum,int count)
        {
            return new DiscreteSourcePreview(value,minimum,maximum,count);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine("SOURCE-ASSERTED NOMINAL EQUIVALENT — LOGARITHMIC IMPEDANCE PREVIEW");
            text.AppendLine(Identity);
            text.AppendLine(Modified?"MODIFIED current model; not the original source coefficients":"Declared source coefficients; not independently verified");
            text.Append("Explicit numeric interval: ").Append(N(MinimumHz)).Append(" .. ").Append(N(MaximumHz)).AppendLine(" Hz");
            text.AppendLine("Each point is computed from the supported nominal lumped topology. No measured curve, fit, resonance certification, thermal/bias state, clock, source or probe is substituted.");
            foreach(var point in Points)
            {
                text.Append(N(point.FrequencyHz)).Append(" Hz: ");
                if(point.OpenCircuit) text.AppendLine("open in declared equivalent");
                else if(point.ShortCircuit) text.AppendLine("exact short in declared equivalent; phase undefined");
                else text.Append("Re ").Append(N(point.Ohms.Value.Real)).Append(" ohm; Im ").Append(N(point.Ohms.Value.Imaginary))
                    .Append(" ohm; |Z| ").Append(N(point.MagnitudeOhms.Value)).Append(" ohm; phase ").Append(N(point.PhaseDegrees.Value)).AppendLine(" deg");
            }
            text.AppendLine("No interpolation is published as accepted circuit data. Actual current/voltage animation uses accepted circuit results only; this preview cannot drive it.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("frequency_hz,state,real_ohm,imaginary_ohm,magnitude_ohm,phase_deg\r\n");
            foreach(var point in Points)
            {
                text.Append(N(point.FrequencyHz)).Append(',');
                text.Append(point.OpenCircuit?"open":point.ShortCircuit?"short":"finite");
                if(point.Ohms.HasValue)
                {
                    text.Append(',').Append(N(point.Ohms.Value.Real));
                    text.Append(',').Append(N(point.Ohms.Value.Imaginary));
                    text.Append(',').Append(N(point.MagnitudeOhms.Value));
                    text.Append(',');
                    if(point.PhaseDegrees.HasValue) text.Append(N(point.PhaseDegrees.Value));
                }
                else text.Append(",,,,");
                text.Append("\r\n");
            }
            return text.ToString();
        }
        private static string N(double number)
        {
            return number.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
