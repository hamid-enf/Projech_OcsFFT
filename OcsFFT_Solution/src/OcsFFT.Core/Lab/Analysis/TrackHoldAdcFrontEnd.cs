using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class TrackHoldAdcFrontEnd
    {
        public static PhysicalAssemblyDocument Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit physically loaded track/hold front-end to educational endpoint ADC macro; no acquisition/noise/ENOB qualification");
            var d=TrackHoldDesign.Educational(TrackHoldExperiment.InputStepWhileHeld).With("duration",140e-6,evidence).With("holdFraction",.1,evidence);
            return Create(d,PeripheralIcRecipes.Adc());
        }
        public static PhysicalAssemblyDocument Create(TrackHoldDesign design,PhysicalAssemblyDocument adcGraph)
        {
            if(design==null||adcGraph==null||design.Duration!=adcGraph.Duration) throw new ArgumentException("Explicit frontend and actual ADC graph must share observation duration.");
            var adc=adcGraph.Components.SingleOrDefault(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.ParallelAdc8)??throw new ArgumentException("One actual endpoint ADC macro required.");
            if(adc.Node("AIN")!="analog-input"||adc.Node("VDD")!="supply"||adc.Node("VSS")!="0") throw new ArgumentException("This explicit recipe merger requires original ADC input/supply node contract; arbitrary graphs are not silently rewired.");
            if(!adcGraph.Components.Any(p=>p.Id=="analog-input-source")||!adcGraph.Components.Any(p=>p.Id=="supply-source")) throw new ArgumentException("Original finite ADC signal/supply sources required before deliberate replacement.");
            var frontend=TrackHoldRecipes.Create(design);
            var nodes=frontend.Nodes.ToList();
            var parts=frontend.Components.ToList();
            string Map(string node) => node=="0"?"0":node=="supply"?"supply":node=="analog-input"?"output":"adc."+node;
            foreach(var node in adcGraph.Nodes.Where(n=>n.Id!="0"&&n.Id!="supply"&&n.Id!="analog-input")) nodes.Add(new AssemblyNode(Map(node.Id),node.InitialVolts));
            foreach(var part in adcGraph.Components.Where(p=>p.Id!="analog-input-source"&&p.Id!="supply-source"))
            {
                var pose=part.Pose;
                parts.Add(new AssemblyComponent("adc."+part.Id,part.Primitive,part.Value,part.SeriesOhms,part.Length,part.Width,part.Height,part.Instrumented,part.Coupled,
                    part.Drive,part.Environment,new AssemblyPose(pose.X+.19,pose.Y,pose.Z,pose.Degrees),part.Terminals.Select(p=>new KeyValuePair<string,string>(p.Key,Map(p.Value))),part.BodyMaterial,part.LeadMaterial,part.BodyEvidence,part.Analog));
            }
            return new PhysicalAssemblyDocument("actual.track-hold.loaded-adc-front-end",Math.Min(design.Step,adcGraph.Step),design.Duration,nodes,parts);
        }
    }
    public sealed class TrackHoldAdcAperture
    {
        public double Seconds { get; }
        public double Input { get; }
        public double Hold { get; }
        public double Output { get; }
        public double Reference { get; }
        public int Code { get; }
        public double FrontEndDrop => Output-Hold;
        public double TrackError => Hold-Input;
        public int IdealInputCode { get; }
        public int IdealHoldCode { get; }
        internal TrackHoldAdcAperture(double seconds,double input,double hold,double output,double reference,int code)
        {
            Seconds=seconds;
            Input=input;
            Hold=hold;
            Output=output;
            Reference=reference;
            Code=code;
            int Quantize(double v) => v<=0?0:v>=reference?255:Math.Min(255,(int)Math.Floor(256*v/reference));
            IdealInputCode=Quantize(input);
            IdealHoldCode=Quantize(hold);
        }
    }
    public sealed class TrackHoldAdcReview
    {
        public IReadOnlyList<TrackHoldAdcAperture> Apertures { get; }
        public PeripheralConversionReview Conversion { get; }
        public TrackHoldAdcReview(PhysicalAssemblyRun run,string frontend,string converter)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var hold=run.Document.Components.Single(p=>p.Id==frontend);
            var adc=run.Document.Components.Single(p=>p.Id==converter);
            if(hold.Analog?.TrackHold==null||adc.Analog?.GeneralIc?.Function!=GeneralIcFunction.ParallelAdc8) throw new ArgumentException("Independent physical frontend and actual endpoint ADC required.");
            if(hold.Node("OUT")!=adc.Node("AIN")||hold.Node("VSS")!=adc.Node("VSS")) throw new ArgumentException("Actual shared OUT/AIN and return required; no replayed nominal waveform coupling accepted.");
            Conversion=new PeripheralConversionReview(run,converter);
            var apertures=new List<TrackHoldAdcAperture>();
            foreach(var aperture in Conversion.Apertures)
            {
                var point=run.Samples.Single(p=>p.Seconds==aperture.ApertureSeconds);
                double V(string pin) => point.NodeVolts[hold.Node(pin)]-point.NodeVolts[hold.Node("VSS")];
                apertures.Add(new TrackHoldAdcAperture(aperture.ApertureSeconds,V("IN"),V("H"),V("OUT"),aperture.Reference,aperture.RetainedCode));
            }
            Apertures=apertures.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual physical track/hold -> loaded endpoint ADC aperture chain\n");
            foreach(var a in Apertures) text.AppendLine("At "+N(a.Seconds)+" s | actual IN/H/OUT "+N(a.Input)+" / "+N(a.Hold)+" / "+N(a.Output)+" V | VREF "+N(a.Reference)+" V | actual retained code "+a.Code+" | hypothetical quantized IN/H "+a.IdealInputCode+" / "+a.IdealHoldCode);
            text.AppendLine(Conversion.Describe());
            text.AppendLine("The ADC's actual AIN load and pin capacitance are physically wired to frontend OUT in the SAME solve; nominal signal replay and hidden ideal buffers are not used. Hypothetical IN/H codes merely isolate where observed voltage differences cross code bins; they are not independent accuracy references. Physical sampling gate, hold and dielectric fields belong to frontend. ADC remains an endpoint quantizer/deadline macro without transistor comparator, aperture interpolation, noise, metastability or calibrated INL/DNL. The composition does not establish ENOB or replace missing conversion physics.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("aperture_s,IN_V,H_V,OUT_AIN_V,VREF_V,retained_code,hypothetical_IN_code,hypothetical_H_code,H_minus_IN_V,OUT_minus_H_V\n");
            foreach(var a in Apertures) text.AppendLine(string.Join(",",N(a.Seconds),N(a.Input),N(a.Hold),N(a.Output),N(a.Reference),a.Code,a.IdealInputCode,a.IdealHoldCode,N(a.TrackError),N(a.FrontEndDrop)));
            return text.ToString();
        }
    }
}
