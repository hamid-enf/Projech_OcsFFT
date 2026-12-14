using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentationExcursionLimit
    {
        public string Quantity { get; }
        public double ActualEndpointVolts { get; }
        public double SupportedMinimumVolts { get; }
        public double SupportedMaximumVolts { get; }
        public double LocalPeakVolts { get; }
        public double? LinearEnvelopeScale { get; }
        public bool AlreadyOutside { get; }
        internal InstrumentationExcursionLimit(string quantity,double actual,double minimum,double maximum,Complex local)
        {
            InstrumentationComplexSystem.Finite(local);
            if(new[] {actual,minimum,maximum}.Any(v=>!double.IsFinite(v))||minimum>maximum) throw new ArgumentException("Finite ordered actual endpoint excursion support required.");
            Quantity=quantity;
            ActualEndpointVolts=actual;
            SupportedMinimumVolts=minimum;
            SupportedMaximumVolts=maximum;
            LocalPeakVolts=local.Magnitude;
            double margin=Math.Min(actual-minimum,maximum-actual);
            AlreadyOutside=margin<0;
            LinearEnvelopeScale=local.Magnitude>1e-300?Math.Max(0,margin)/local.Magnitude:AlreadyOutside?0:null;
        }
    }
    public sealed class InstrumentationLocalExcursion
    {
        public IReadOnlyList<InstrumentationExcursionLimit> Limits { get; }
        public double? TightestLinearEnvelopeScale { get; }
        public string LimitingQuantity { get; }
        public InstrumentationLocalExcursion(InstrumentationLoadedPorts loaded)
        {
            if(loaded==null) throw new ArgumentNullException(nameof(loaded));
            var point=loaded.Matrix.OperatingPoint;
            var model=point.Model;
            var response=loaded.Response;
            double positive=point.Pin("V+"),negative=point.Pin("V-"),span=positive-negative;
            var limits=new List<InstrumentationExcursionLimit>();
            void Add(string name,double actual,double minimum,double maximum,Complex local)
                => limits.Add(new InstrumentationExcursionLimit(name,actual,minimum,maximum,local));
            foreach(string pin in new[] {"IN+","IN-","RG1","RG2"})
                Add(pin,point.Pin(pin),negative+model.Value("inputHeadroom"),positive-model.Value("inputHeadroom"),response.Volts[pin]);
            Add("Actual input differential",point.Pin("IN+")-point.Pin("IN-"),-model.Value("maximumDifferential"),model.Value("maximumDifferential"),response.Volts["IN+"]-response.Volts["IN-"]);
            Add("Actual REF",point.Pin("REF"),negative,positive,response.Volts["REF"]);
            Add("Actual final OUT",point.Pin("OUT"),negative,positive,response.Volts["OUT"]);
            Add("Actual front plus output",point.PositiveFrontOutput,negative,positive,response.PositiveFrontVolts);
            Add("Actual front minus output",point.NegativeFrontOutput,negative,positive,response.NegativeFrontVolts);
            double low=model.Value("outputHeadroom"),high=span-low;
            Add("Front plus command relative V-",point.PositiveCommand,low,high,response.PositiveCommandVolts);
            Add("Front minus command relative V-",point.NegativeCommand,low,high,response.NegativeCommandVolts);
            Add("Difference command relative V-",point.DifferenceCommand,low,high,response.DifferenceCommandVolts);
            Limits=limits.AsReadOnly();
            var tightest=limits.Where(l=>l.LinearEnvelopeScale.HasValue).OrderBy(l=>l.LinearEnvelopeScale.Value).FirstOrDefault();
            TightestLinearEnvelopeScale=tightest?.LinearEnvelopeScale;
            LimitingQuantity=tightest?.Quantity;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G10",CultureInfo.InvariantCulture);
            var text=new StringBuilder("LOCAL LINEAR voltage-envelope warning / not a nonlinear acceptance certificate\n");
            text.AppendLine("Peak phasors below belong to the explicit chosen local excitation. Bounds use each actual accepted DC/frozen endpoint plus/minus that scalar sinusoidal magnitude, with the actual rails held AC-fixed.");
            foreach(var row in Limits)
            {
                text.AppendLine(row.Quantity+": actual endpoint "+N(row.ActualEndpointVolts)+" V; support ["+N(row.SupportedMinimumVolts)+", "+N(row.SupportedMaximumVolts)+"] V; normalized local peak "+N(row.LocalPeakVolts)+" V");
                text.AppendLine("  Conservative LINEAR envelope scale = "+(row.LinearEnvelopeScale.HasValue?N(row.LinearEnvelopeScale.Value):"unbounded by this zero-response voltage quantity")+"; actual endpoint already outside = "+row.AlreadyOutside);
            }
            text.AppendLine("Tightest represented linear voltage envelope = "+(TightestLinearEnvelopeScale.HasValue?N(TightestLinearEnvelopeScale.Value)+" at "+LimitingQuantity:"not bounded by this excitation's voltage responses"));
            text.AppendLine("This is only a warning against interpreting normalized local phasors as permitted full-scale inputs. Even a smaller scale does not prove small-signal fidelity, nonlinear convergence, temperature, current-compliance margin, slew headroom, recovery, distortion, SOA or manufacturer ratings. Rewire explicit MAIN sources and solve the actual nonlinear trajectory to obtain operating evidence.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("quantity,actual_endpoint_v,supported_minimum_v,supported_maximum_v,normalized_local_peak_v,linear_envelope_scale,actual_already_outside,scope\n");
            foreach(var row in Limits)
            {
                var fields=new List<string> {InstrumentationComplexSystem.Quote(row.Quantity)};
                fields.AddRange(new[] {row.ActualEndpointVolts,row.SupportedMinimumVolts,row.SupportedMaximumVolts,row.LocalPeakVolts}.Select(InstrumentationComplexSystem.Number));
                fields.Add(row.LinearEnvelopeScale.HasValue?InstrumentationComplexSystem.Number(row.LinearEnvelopeScale.Value):"");
                fields.Add(row.AlreadyOutside?"true":"false");
                fields.Add("local_linear_voltage_warning_not_nonlinear_acceptance");
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
    }
}
