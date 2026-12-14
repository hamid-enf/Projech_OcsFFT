using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class SpiSramHybrid
    {
        public const int ReadCommand=3;
        public const int WriteCommand=2;
        public const int WriteEnableCommand=6;
        public const int WriteDisableCommand=4;
        public const int StatusCommand=5;
        public const int Capacity=256;
        public static string Cell(int address)
        {
            if(address<0||address>=Capacity) throw new ArgumentException("Actual eight-bit SRAM address required.");
            return "spi.cell."+address;
        }
        public static string PendingCell(int address)
        {
            if(address<0||address>=Capacity) throw new ArgumentException("Bounded staged SRAM write slot required.");
            return "spi.pending."+address;
        }
        public static void Initialize(GeneralIcModel model,string id,Dictionary<string,double> memory)
        {
            double initial=model.V("initialMemoryByte");
            if(initial!=Math.Truncate(initial)) throw new ArgumentException("Integral explicit SRAM power-up fill byte required.");
            void Set(string key,double value) => memory[GeneralIcHybrid.Key(id,key)]=value;
            Set("spi.transactions",0);
            Set("spi.read-bytes",0);
            Set("spi.write-bytes",0);
            Set("spi.aborts",0);
            Set("spi.selected",0);
            Set("spi.write-enable",0);
            Set("spi.command",0);
            Set("spi.phase",0);
            Set("spi.rx-count",0);
            Set("spi.rx-word",0);
            Set("spi.tx-word",0);
            Set("spi.tx-bit",7);
            Set("spi.address",0);
            Set("spi.start-address",0);
            Set("spi.write-count",0);
            Set("spi.miso",0);
            Set("spi.miso-enable",0);
            Set("spi.last-edge",-1);
            Set("spi.last-data",0);
            Set("spi.last-select",0);
            Set("spi.last-deselect",-1);
            Set("spi.hold-until",0);
            Set("spi.accepted-bits",0);
            for(int address=0;address<Capacity;address++)
            {
                Set(Cell(address),initial);
                Set(PendingCell(address),0);
            }
        }
        public static void PowerReset(GeneralIcModel model,string id,Dictionary<string,double> memory)
        {
            double fill=model.V("initialMemoryByte");
            void Set(string key,double value) => memory[GeneralIcHybrid.Key(id,key)]=value;
            for(int address=0;address<Capacity;address++) Set(Cell(address),fill);
            Set("spi.selected",0);
            Set("spi.write-enable",0);
            Set("spi.rx-count",0);
            Set("spi.write-count",0);
            Set("spi.phase",0);
            Set("spi.miso-enable",0);
            Set("spi.hold-until",0);
            Set("spi.last-edge",-1);
        }
        public static int Commit(GeneralIcModel model,string id,double seconds,
            IReadOnlyDictionary<string,bool> before,IReadOnlyDictionary<string,bool> inputs,Dictionary<string,double> memory)
        {
            double Read(string key) => memory.TryGetValue(GeneralIcHybrid.Key(id,key),out var value)?value:0;
            void Set(string key,double value) => memory[GeneralIcHybrid.Key(id,key)]=value;
            bool I(string pin) => inputs[pin];
            bool selected=!I("CSN");
            bool clockChanged=before["SCLK"]!=I("SCLK");
            bool dataChanged=before["MOSI"]!=I("MOSI");
            bool selectChanged=before["CSN"]!=I("CSN");
            bool rising=!before["SCLK"]&&I("SCLK");
            bool falling=before["SCLK"]&&!I("SCLK");
            bool wasSelected=Read("spi.selected")!=0;
            if(!I("RESETN"))
            {
                if(wasSelected) Set("spi.aborts",Read("spi.aborts")+1);
                Set("spi.selected",0);
                Set("spi.phase",0);
                Set("spi.write-count",0);
                Set("spi.rx-count",0);
                Set("spi.write-enable",0);
                Set("spi.miso-enable",0);
                Set("spi.hold-until",0);
                return 0;
            }
            if((dataChanged||selectChanged)&&seconds<Read("spi.hold-until"))
                throw new InvalidOperationException("Represented SPI mode-zero MOSI/CS hold violation; no unresolved bit ordering is invented.");
            if(dataChanged) Set("spi.last-data",seconds);
            if(selectChanged) Set("spi.last-select",seconds);
            if(selectChanged&&I("SCLK"))
                throw new InvalidOperationException("Mode-zero CS transitions require represented idle-low SCLK.");
            if(selected&&!wasSelected)
            {
                if(I("SCLK")) throw new InvalidOperationException("SPI selection while SCLK high is unsupported.");
                double deselected=Read("spi.last-deselect");
                if(deselected>=0&&seconds-deselected<model.V("spiSelectRecoverySeconds"))
                    throw new InvalidOperationException("Represented SPI deselection recovery interval is too short.");
                Set("spi.selected",1);
                Set("spi.phase",0);
                Set("spi.command",0);
                Set("spi.rx-count",0);
                Set("spi.rx-word",0);
                Set("spi.write-count",0);
                Set("spi.tx-word",0);
                Set("spi.tx-bit",7);
                Set("spi.miso",0);
                Set("spi.miso-enable",0);
                Set("spi.last-edge",-1);
                Set("spi.last-select",seconds);
                Set("spi.last-data",seconds);
                return 0;
            }
            if(!selected&&wasSelected)
            {
                if(Read("spi.rx-count")!=0)
                    throw new InvalidOperationException("Incomplete SPI byte at CS release is refused; no partial byte is silently committed.");
                int command=(int)Read("spi.command");
                int phase=(int)Read("spi.phase");
                if(phase==0||phase==1)
                    throw new InvalidOperationException("SPI transaction ended without a complete command/address frame.");
                if(command==WriteEnableCommand) Set("spi.write-enable",1);
                if(command==WriteDisableCommand) Set("spi.write-enable",0);
                if(command==WriteCommand)
                {
                    int count=(int)Read("spi.write-count");
                    if(count==0) throw new InvalidOperationException("SRAM write command has no complete payload byte.");
                    int start=(int)Read("spi.start-address");
                    for(int slot=0;slot<count;slot++)
                    {
                        int address=(start+slot)&255;
                        Set(Cell(address),Read(PendingCell(slot)));
                    }
                    Set("spi.write-bytes",Read("spi.write-bytes")+count);
                    Set("spi.write-count",0);
                    Set("spi.write-enable",0);
                }
                Set("spi.transactions",Read("spi.transactions")+1);
                Set("spi.selected",0);
                Set("spi.miso-enable",0);
                Set("spi.last-deselect",seconds);
                Set("spi.hold-until",0);
                return 0;
            }
            if(!selected)
            {
                Set("spi.miso-enable",0);
                return 0;
            }
            if(clockChanged)
            {
                double last=Read("spi.last-edge");
                if(last>=0&&seconds-last<model.V("spiHalfPeriodSeconds"))
                    throw new InvalidOperationException("Represented SPI alternating clock edges exceed retained timing support.");
                Set("spi.last-edge",seconds);
            }
            if(rising)
            {
                if(seconds-Read("spi.last-data")<model.V("spiSetupSeconds")
                    ||seconds-Read("spi.last-select")<model.V("spiSetupSeconds"))
                    throw new InvalidOperationException("Represented mode-zero SPI setup violation, including unresolved simultaneous data/clock changes.");
                Set("spi.hold-until",seconds+model.V("spiHoldSeconds"));
                int word=(((int)Read("spi.rx-word")<<1)|(I("MOSI")?1:0))&255;
                int bits=(int)Read("spi.rx-count")+1;
                Set("spi.accepted-bits",Read("spi.accepted-bits")+1);
                Set("spi.rx-word",word);
                Set("spi.rx-count",bits);
                if(bits==8)
                {
                    AcceptByte(word);
                    Set("spi.rx-count",0);
                    Set("spi.rx-word",0);
                }
            }
            if(falling)
            {
                int phase=(int)Read("spi.phase");
                int command=(int)Read("spi.command");
                bool read=phase==2&&(command==ReadCommand||command==StatusCommand);
                if(read)
                {
                    int bit=(int)Read("spi.tx-bit");
                    if(bit<0)
                    {
                        if(command==ReadCommand)
                        {
                            int address=((int)Read("spi.address")+1)&255;
                            Set("spi.address",address);
                            Set("spi.tx-word",Read(Cell(address)));
                        }
                        else Set("spi.tx-word",Read("spi.write-enable")!=0?2:0);
                        bit=7;
                    }
                    Set("spi.miso",(((int)Read("spi.tx-word")>>bit)&1));
                    Set("spi.miso-enable",1);
                    Set("spi.tx-bit",bit-1);
                }
                else Set("spi.miso-enable",0);
            }
            return (Read("spi.miso")!=0?1:0)|(Read("spi.miso-enable")!=0?2:0);
            void AcceptByte(int word)
            {
                int phase=(int)Read("spi.phase");
                if(phase==0)
                {
                    if(word!=ReadCommand&&word!=WriteCommand&&word!=WriteEnableCommand&&word!=WriteDisableCommand&&word!=StatusCommand)
                        throw new InvalidOperationException("Unsupported exact SRAM opcode; no similar commercial command is guessed.");
                    Set("spi.command",word);
                    Set("spi.phase",word==ReadCommand||word==WriteCommand?1:2);
                    Set("spi.tx-word",Read("spi.write-enable")!=0?2:0);
                    Set("spi.tx-bit",7);
                    return;
                }
                int command=(int)Read("spi.command");
                if(phase==1)
                {
                    if(command==WriteCommand&&Read("spi.write-enable")==0)
                        throw new InvalidOperationException("SRAM write requires an independently completed WREN transaction.");
                    Set("spi.address",word);
                    Set("spi.start-address",word);
                    Set("spi.phase",2);
                    Set("spi.tx-word",Read(Cell(word)));
                    Set("spi.tx-bit",7);
                    return;
                }
                if(command==WriteCommand)
                {
                    int count=(int)Read("spi.write-count");
                    if(count>=Capacity) throw new InvalidOperationException("Bounded SRAM transaction payload exceeds 256 explicitly staged bytes.");
                    Set(PendingCell(count),word);
                    Set("spi.write-count",count+1);
                }
                else if(command==ReadCommand) Set("spi.read-bytes",Read("spi.read-bytes")+1);
                else if(command!=StatusCommand)
                    throw new InvalidOperationException("Command-only SRAM opcode received unexpected payload bytes.");
            }
        }
    }
}
