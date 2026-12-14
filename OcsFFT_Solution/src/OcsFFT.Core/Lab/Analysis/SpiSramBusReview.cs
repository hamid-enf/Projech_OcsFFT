using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class SpiByteWitness
    {
        public int Transaction { get; }
        public int ByteIndex { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public byte Mosi { get; }
        public byte Miso { get; }
        public int? ExpectedMiso { get; }
        public bool MisoGray { get; }
        public bool InputGray { get; }
        public bool MisoMatches => !ExpectedMiso.HasValue||ExpectedMiso.Value==Miso;
        internal SpiByteWitness(int transaction,int index,double start,double end,int mosi,int miso,int? expected,bool inputGray,bool outputGray)
        {
            Transaction=transaction;
            ByteIndex=index;
            StartSeconds=start;
            EndSeconds=end;
            Mosi=(byte)mosi;
            Miso=(byte)miso;
            ExpectedMiso=expected;
            InputGray=inputGray;
            MisoGray=outputGray;
        }
    }
    public sealed class SpiCellChangeWitness
    {
        public double Seconds { get; }
        public int Address { get; }
        public byte Previous { get; }
        public byte Actual { get; }
        public byte Expected { get; }
        public bool Matches => Actual==Expected;
        internal SpiCellChangeWitness(double seconds,int address,byte before,byte actual,byte expected)
        {
            Seconds=seconds;
            Address=address;
            Previous=before;
            Actual=actual;
            Expected=expected;
        }
    }
    public sealed class SpiSramBusReview
    {
        public string Component { get; }
        public bool CompleteRun { get; }
        public IReadOnlyList<SpiByteWitness> Bytes { get; }
        public IReadOnlyList<SpiCellChangeWitness> CellChanges { get; }
        public int MemoryMismatchCount { get; }
        public int OutputMismatchCount { get; }
        public int GrayByteCount { get; }
        public int IncompleteTransactions { get; }
        public int CompletedTransactions { get; }
        public SpiSramBusReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted SPI SRAM trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual SPI SRAM construction required.");
            if(model.Function!=GeneralIcFunction.SpiSram256) throw new ArgumentException("Independent SPI SRAM review required.");
            var bytes=new List<SpiByteWitness>();
            var changes=new List<SpiCellChangeWitness>();
            var expectedMemory=Enumerable.Repeat((byte)model.V("initialMemoryByte"),256).ToArray();
            var priorActual=(byte[])expectedMemory.Clone();
            var inputState=model.DigitalInputs.ToDictionary(p=>p,p=>false,StringComparer.Ordinal);
            var frame=new List<byte>();
            bool selected=false,wel=false,misoState=false,grayInput=false,grayMiso=false;
            int bits=0,mosi=0,miso=0,transaction=0,completed=0,incomplete=0,memoryMismatches=0;
            double byteStart=0;
            int? expectedByte=null;
            for(int index=0;index<run.Samples.Count;index++)
            {
                var sample=run.Samples[index];
                double V(string pin) => sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("VSS")];
                double supply=V("VDD");
                bool Logic(string pin,bool previous,out bool gray)
                {
                    double value=V(pin);
                    gray=false;
                    if(supply<=0) return false;
                    if(value<=supply*model.V("inputLowFraction")) return false;
                    if(value>=supply*model.V("inputHighFraction")) return true;
                    gray=true;
                    return previous;
                }
                var before=new Dictionary<string,bool>(inputState,StringComparer.Ordinal);
                bool anyGray=false;
                foreach(string pin in model.DigitalInputs)
                {
                    inputState[pin]=Logic(pin,inputState[pin],out bool gray);
                    anyGray|=gray;
                }
                misoState=Logic("MISO",misoState,out bool outputGray);
                if(index==0) continue;
                bool enabled=sample.NextMemory.Get(GeneralIcHybrid.Key(component,"powered"))!=0
                    &&sample.NextMemory.Get(GeneralIcHybrid.Key(component,"shutdown"))==0;
                bool active=!inputState["CSN"];
                bool reset=!inputState["RESETN"];
                if(!enabled)
                {
                    for(int address=0;address<256;address++) expectedMemory[address]=(byte)model.V("initialMemoryByte");
                    if(selected) incomplete++;
                    selected=false;
                    wel=false;
                    frame.Clear();
                    bits=0;
                }
                else if(reset)
                {
                    if(selected) incomplete++;
                    selected=false;
                    wel=false;
                    frame.Clear();
                    bits=0;
                }
                else
                {
                    if(active&&!selected)
                    {
                        selected=true;
                        transaction++;
                        frame.Clear();
                        bits=0;
                        mosi=0;
                        miso=0;
                        grayInput=false;
                        grayMiso=false;
                    }
                    else if(!active&&selected)
                    {
                        if(bits!=0||frame.Count==0) incomplete++;
                        else
                        {
                            int command=frame[0];
                            if(command==6) wel=true;
                            if(command==4) wel=false;
                            if(command==2&&frame.Count>=3&&wel)
                            {
                                int address=frame[1];
                                for(int payload=2;payload<frame.Count;payload++)
                                    expectedMemory[(address+payload-2)&255]=frame[payload];
                                wel=false;
                            }
                            completed++;
                        }
                        selected=false;
                    }
                    else if(selected&&!before["SCLK"]&&inputState["SCLK"])
                    {
                        if(bits==0)
                        {
                            byteStart=sample.Seconds;
                            expectedByte=null;
                            if(frame.Count>=2&&frame[0]==3)
                                expectedByte=expectedMemory[(frame[1]+frame.Count-2)&255];
                            if(frame.Count>=1&&frame[0]==5) expectedByte=wel?2:0;
                        }
                        mosi=(mosi<<1)|(inputState["MOSI"]?1:0);
                        miso=(miso<<1)|(misoState?1:0);
                        grayInput|=anyGray;
                        grayMiso|=outputGray;
                        bits++;
                        if(bits==8)
                        {
                            bytes.Add(new SpiByteWitness(transaction,frame.Count,byteStart,sample.Seconds,mosi,miso,expectedByte,grayInput,grayMiso));
                            frame.Add((byte)mosi);
                            bits=0;
                            mosi=0;
                            miso=0;
                            grayInput=false;
                            grayMiso=false;
                        }
                    }
                }
                for(int address=0;address<256;address++)
                {
                    double retained=sample.NextMemory.Get(GeneralIcHybrid.Key(component,SpiSramHybrid.Cell(address)));
                    if(retained<0||retained>255||retained!=Math.Truncate(retained))
                        throw new ArgumentException("Actual retained SRAM contains a non-byte value.");
                    byte actual=(byte)retained;
                    if(actual!=expectedMemory[address]) memoryMismatches++;
                    if(actual!=priorActual[address]||actual!=expectedMemory[address])
                        changes.Add(new SpiCellChangeWitness(sample.Seconds,address,priorActual[address],actual,expectedMemory[address]));
                    priorActual[address]=actual;
                }
            }
            if(selected) incomplete++;
            Component=component;
            CompleteRun=run.IsComplete;
            Bytes=bytes.AsReadOnly();
            CellChanges=changes.AsReadOnly();
            MemoryMismatchCount=memoryMismatches;
            OutputMismatchCount=bytes.Count(p=>!p.MisoMatches);
            GrayByteCount=bytes.Count(p=>p.InputGray||p.MisoGray);
            IncompleteTransactions=incomplete;
            CompletedTransactions=completed;
        }
        public string Describe()
        {
            var text=new StringBuilder("Independent actual SPI bus / cell reconstruction / "+Component+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; completed / incomplete transactions = "+CompletedTransactions+" / "+IncompleteTransactions);
            text.AppendLine("Decoded complete bytes = "+Bytes.Count+"; actual MISO disagreements = "+OutputMismatchCount+"; gray-byte witnesses = "+GrayByteCount);
            text.AppendLine("Independently reconstructed memory mismatches = "+MemoryMismatchCount+"; actual cell-change witnesses = "+CellChanges.Count);
            foreach(var p in Bytes.Take(256))
                text.AppendLine("Transaction "+p.Transaction+" byte "+p.ByteIndex+" at "+p.EndSeconds.ToString("G12",CultureInfo.InvariantCulture)+" s: MOSI="+p.Mosi.ToString("X2",CultureInfo.InvariantCulture)+" MISO="+p.Miso.ToString("X2",CultureInfo.InvariantCulture)+" expected="+(p.ExpectedMiso.HasValue?p.ExpectedMiso.Value.ToString("X2",CultureInfo.InvariantCulture):"tri-state/don't-care")+" gray="+(p.InputGray||p.MisoGray));
            text.AppendLine("Input/output bits are independently thresholded from actual accepted bus voltages. A logical memory transaction can be correct while a finite MISO path has not settled at a represented clock edge; output disagreements remain visible and are not silently assigned the requested bit. Hidden edges and analog metastability remain unresolved.");
            return text.ToString();
        }
        public string BytesCsv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,transaction,byte_index,start_s,end_s,mosi_decimal,miso_decimal,expected_miso,matches,input_gray,miso_gray\n");
            foreach(var p in Bytes)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),p.Transaction,p.ByteIndex,N(p.StartSeconds),N(p.EndSeconds),p.Mosi,p.Miso,p.ExpectedMiso?.ToString(CultureInfo.InvariantCulture)??"",p.MisoMatches?"true":"false",p.InputGray?"true":"false",p.MisoGray?"true":"false"));
            return text.ToString();
        }
        public string CellsCsv()
        {
            var text=new StringBuilder("component,seconds,address,previous,actual,expected,matches\n");
            foreach(var p in CellChanges)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),p.Seconds.ToString("G17",CultureInfo.InvariantCulture),p.Address,p.Previous,p.Actual,p.Expected,p.Matches?"true":"false"));
            return text.ToString();
        }
    }
}
