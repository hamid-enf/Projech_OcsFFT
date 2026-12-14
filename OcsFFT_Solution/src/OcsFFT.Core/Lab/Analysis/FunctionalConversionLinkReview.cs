using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FunctionalConversionLinkWitness
    {
        public double Seconds { get; }
        public int BusWord { get; }
        public int GrayBits { get; }
        public int AdcDrivenWord { get; }
        public int AdcCommittedWord { get; }
        public int DacInputWord { get; }
        public int DacLatch { get; }
        public bool Capture { get; }
        public bool ResetActive { get; }
        public bool DacPowered { get; }
        public bool InputMatches => BusWord==DacInputWord;
        public bool? CaptureMatches => Capture?DacLatch==BusWord:null;
        internal FunctionalConversionLinkWitness(PhysicalAssemblyRun run,AssemblyComponent adc,AssemblyComponent dac,int index)
        {
            var sample=run.Samples[index];
            var prior=run.Samples[index-1];
            var model=dac.Analog.GeneralIc;
            double rail=sample.NodeVolts[dac.Node("VDD")]-sample.NodeVolts[dac.Node("VSS")];
            int word=0,gray=0;
            for(int bit=0;bit<8;bit++)
            {
                string pin="D"+bit;
                bool previous=prior.NextMemory.Get(GeneralIcHybrid.Key(dac.Id,"input."+pin))!=0;
                double value=sample.NodeVolts[dac.Node(pin)]-sample.NodeVolts[dac.Node("VSS")];
                bool high=GeneralIcHybrid.Logic(value,rail,model.V("inputLowFraction"),model.V("inputHighFraction"),previous,out bool ambiguous);
                if(high) word|=1<<bit;
                if(ambiguous) gray++;
            }
            double M(PhysicalAssemblySnapshot s,string suffix) => s.NextMemory.Get(GeneralIcHybrid.Key(dac.Id,suffix));
            Seconds=sample.Seconds;
            BusWord=word;
            GrayBits=gray;
            DacInputWord=(int)M(sample,"peripheral.dac-input-word");
            DacLatch=(int)M(sample,"latch")&255;
            DacPowered=M(sample,"powered")!=0&&M(sample,"shutdown")==0;
            ResetActive=M(sample,"input.RESETN")==0;
            Capture=M(sample,"peripheral.dac-captures")>M(prior,"peripheral.dac-captures");
            AdcDrivenWord=(int)prior.NextMemory.Get(GeneralIcHybrid.Key(adc.Id,"driven"))&255;
            AdcCommittedWord=(int)sample.NextMemory.Get(GeneralIcHybrid.Key(adc.Id,"latch"))&255;
        }
    }
    public sealed class FunctionalConversionLinkReview
    {
        public string Adc { get; }
        public string Dac { get; }
        public IReadOnlyList<FunctionalConversionLinkWitness> Points { get; }
        public int InputMismatchCount { get; }
        public int CaptureMismatchCount { get; }
        public int Captures { get; }
        public int GrayEndpoints { get; }
        public FunctionalConversionLinkReview(PhysicalAssemblyRun run,string adcId,string dacId)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual converter link trajectory required.");
            var adc=run.Document.Components.Single(p=>p.Id==adcId);
            var dac=run.Document.Components.Single(p=>p.Id==dacId);
            if(adc.Analog?.GeneralIc?.Function!=GeneralIcFunction.ParallelAdc8||dac.Analog?.GeneralIc?.Function!=GeneralIcFunction.ParallelDac8)
                throw new ArgumentException("Explicit supported independent ADC and DAC constructions required.");
            for(int bit=0;bit<8;bit++)
                if(adc.Node("Q"+bit)!=dac.Node("D"+bit))
                    throw new ArgumentException("Selected converters do not directly share corresponding actual bit nodes; no bus adapter or ideal copying is inferred.");
            var rows=Enumerable.Range(1,run.Samples.Count-1).Select(i=>new FunctionalConversionLinkWitness(run,adc,dac,i)).ToArray();
            Adc=adcId;
            Dac=dacId;
            Points=Array.AsReadOnly(rows);
            InputMismatchCount=rows.Count(p=>p.DacPowered&&!p.InputMatches);
            CaptureMismatchCount=rows.Count(p=>p.CaptureMatches==false);
            Captures=rows.Count(p=>p.Capture);
            GrayEndpoints=rows.Count(p=>p.GrayBits>0);
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual finite electrical parallel converter link\n");
            text.AppendLine(Adc+" Q0..Q7 -> "+Dac+" D0..D7: exact node identity checked, no hidden digital bus copy.");
            text.AppendLine("Accepted captures = "+Captures+"; independent bus input-word mismatches = "+InputMismatchCount+"; captured-word mismatches = "+CaptureMismatchCount+"; gray endpoints = "+GrayEndpoints);
            foreach(var p in Points.Where(p=>p.Capture||p.GrayBits>0||p.DacPowered&&!p.InputMatches))
                text.AppendLine(p.Seconds.ToString("G17",CultureInfo.InvariantCulture)+" s | bus "+p.BusWord+" | ADC interval-driven "+p.AdcDrivenWord+" / committed "+p.AdcCommittedWord+" | DAC observed input "+p.DacInputWord+" / latch "+p.DacLatch+" | capture "+p.Capture+" | gray bits "+p.GrayBits);
            text.AppendLine("Actual voltage thresholds and prior sampled DAC bit memory reconstruct the bus. An ADC committed word can differ from its interval-driven word due to inertial output delay; finite output resistance and actual bus capacitance can delay threshold crossings further. Therefore equality with an ideal ADC integer is not required. DAC LOADN captures real sampled pins; setup/hold rejection still belongs to the actual model. This is not converter calibration, INL/DNL, metastability, analog accuracy or timing certification.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("seconds,bus_word,gray_bits,adc_interval_driven,adc_committed,dac_input,dac_latch,capture,reset_active,dac_powered,input_matches,capture_matches\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",p.Seconds.ToString("G17",CultureInfo.InvariantCulture),p.BusWord,p.GrayBits,p.AdcDrivenWord,p.AdcCommittedWord,p.DacInputWord,p.DacLatch,
                    p.Capture?"true":"false",p.ResetActive?"true":"false",p.DacPowered?"true":"false",p.InputMatches?"true":"false",p.CaptureMatches.HasValue?(p.CaptureMatches.Value?"true":"false"):""));
            return text.ToString();
        }
    }
}
