using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PeripheralIcSnapshot
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public double Seconds { get; }
        public bool HasInterval { get; }
        public int DrivenWord { get; }
        public int StoredCode { get; }
        public bool Powered { get; }
        public bool Shutdown { get; }
        public bool Busy { get; }
        public bool Fault { get; }
        public double? ConversionDue { get; }
        public double? BridgeDue { get; }
        public double SampledInput { get; }
        public double SampledReference { get; }
        public int SampledCode { get; }
        public double Apertures { get; }
        public double Completions { get; }
        public bool SpiSelected { get; }
        public bool SpiWriteEnabled { get; }
        public int SpiOpcode { get; }
        public int SpiAddress { get; }
        public int SpiReceivedBits { get; }
        public int SpiStagedBytes { get; }
        public double SpiTransactions { get; }
        public double SpiReadBytes { get; }
        public double SpiWrittenBytes { get; }
        public IReadOnlyList<byte> MemoryBytes { get; }
        public PeripheralIcSnapshot(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count)
                throw new ArgumentException("Actual retained peripheral endpoint required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Independent peripheral construction required.");
            if(!PeripheralIcDefinition.IsPeripheral(model.Function)) throw new ArgumentException("Explicit peripheral function required.");
            var sample=run.Samples[index];
            double Read(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(component,key));
            Component=component;
            Function=model.Function;
            Seconds=sample.Seconds;
            HasInterval=sample.HasIntervalReceipt;
            DrivenWord=(int)Read("driven");
            StoredCode=(int)Read("latch");
            Powered=Read("powered")!=0;
            Shutdown=Read("shutdown")!=0;
            Busy=Read("peripheral.adc-busy")!=0;
            Fault=Read("peripheral.fault")!=0;
            ConversionDue=Busy?Read("peripheral.adc-due"):null;
            BridgeDue=Read("peripheral.bridge-wait")!=0?Read("peripheral.bridge-due"):null;
            SampledInput=Read("peripheral.sampled-input");
            SampledReference=Read("peripheral.sampled-reference");
            SampledCode=(int)Read("peripheral.sampled-code");
            Apertures=Read("peripheral.apertures");
            Completions=Read("peripheral.completions");
            SpiSelected=Read("spi.selected")!=0;
            SpiWriteEnabled=Read("spi.write-enable")!=0;
            SpiOpcode=(int)Read("spi.command");
            SpiAddress=(int)Read("spi.address");
            SpiReceivedBits=(int)Read("spi.rx-count");
            SpiStagedBytes=(int)Read("spi.write-count");
            SpiTransactions=Read("spi.transactions");
            SpiReadBytes=Read("spi.read-bytes");
            SpiWrittenBytes=Read("spi.write-bytes");
            var bytes=new List<byte>();
            if(model.Function==GeneralIcFunction.SpiSram256)
                for(int address=0;address<SpiSramHybrid.Capacity;address++)
                {
                    double value=Read(SpiSramHybrid.Cell(address));
                    if(value<0||value>255||value!=Math.Truncate(value))
                        throw new ArgumentException("Actual retained SRAM cell is not an eight-bit value.");
                    bytes.Add((byte)value);
                }
            MemoryBytes=bytes.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual committed peripheral state / "+Component+" / "+Function+"\n");
            text.AppendLine("Endpoint = "+N(Seconds)+" s; has preceding accepted interval = "+HasInterval);
            text.AppendLine("Powered = "+Powered+"; shutdown = "+Shutdown+"; next driven word = "+DrivenWord+"; stored word = "+StoredCode);
            if(Function==GeneralIcFunction.ParallelAdc8)
            {
                text.AppendLine("Actual sampled AIN / VREF = "+N(SampledInput)+" / "+N(SampledReference)+" V; sampled code = "+SampledCode);
                text.AppendLine("Accepted aperture / completion counters = "+N(Apertures)+" / "+N(Completions)+"; conversion busy = "+Busy);
                text.AppendLine("Scheduled conversion completion = "+(ConversionDue.HasValue?N(ConversionDue.Value)+" s":"none"));
            }
            if(Function==GeneralIcFunction.ParallelDac8)
                text.AppendLine("Stored code is not the actual OUT voltage. Inspect actual OUT/VREF currents and branch receipts for reference droop and external-load response.");
            if(Function==GeneralIcFunction.HBridgeDriver)
            {
                text.AppendLine("Sense fault = "+Fault+"; next word coast = "+((DrivenWord&4)!=0));
                text.AppendLine("Scheduled break-before-make end = "+(BridgeDue.HasValue?N(BridgeDue.Value)+" s":"none"));
            }
            if(Function==GeneralIcFunction.ExternalRampPwm) text.AppendLine("Actual current-sense latch fault = "+Fault);
            if(Function==GeneralIcFunction.SpiSram256)
            {
                text.AppendLine("Selected = "+SpiSelected+"; write-enable latch = "+SpiWriteEnabled+"; opcode = 0x"+SpiOpcode.ToString("X2",CultureInfo.InvariantCulture));
                text.AppendLine("Actual address = "+SpiAddress+"; partial received bits = "+SpiReceivedBits+"; staged bytes = "+SpiStagedBytes);
                text.AppendLine("Completed transactions / read bytes / written bytes = "+N(SpiTransactions)+" / "+N(SpiReadBytes)+" / "+N(SpiWrittenBytes));
                for(int row=0;row<16;row++)
                    text.AppendLine((row*16).ToString("X2",CultureInfo.InvariantCulture)+": "+string.Join(" ",MemoryBytes.Skip(row*16).Take(16).Select(b=>b.ToString("X2",CultureInfo.InvariantCulture))));
            }
            text.AppendLine("This is accepted next memory, not a claim that preceding-interval electrical outputs already equal these words. Cell bits are logical storage, not electrical field-energy reservoirs or microscopic die imaging.");
            return text.ToString();
        }
        public string MemoryCsv()
        {
            if(Function!=GeneralIcFunction.SpiSram256) throw new ArgumentException("Actual SRAM endpoint required.");
            var text=new StringBuilder("component,seconds,address_decimal,address_hex,value_decimal,value_hex\n");
            for(int address=0;address<MemoryBytes.Count;address++)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),Seconds.ToString("G17",CultureInfo.InvariantCulture),address.ToString(CultureInfo.InvariantCulture),address.ToString("X2",CultureInfo.InvariantCulture),MemoryBytes[address].ToString(CultureInfo.InvariantCulture),MemoryBytes[address].ToString("X2",CultureInfo.InvariantCulture)));
            return text.ToString();
        }
    }
}
