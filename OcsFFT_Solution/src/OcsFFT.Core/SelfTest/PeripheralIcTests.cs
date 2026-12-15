using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class PeripheralIcTests
    {
        private sealed class Fixture
        {
            public GeneralIcModel Model { get; }
            public Dictionary<string,double> Pins { get; }
            public Dictionary<string,double> Memory { get; }=new Dictionary<string,double>();
            public double Time { get; private set; }
            public Fixture(GeneralIcFunction function)
            {
                Model=GeneralIcModel.Educational(function);
                Pins=Model.Pins.ToDictionary(p=>p,p=>0.0,StringComparer.Ordinal);
                Pins["VDD"]=5;
                if(Pins.ContainsKey("RESETN")) Pins["RESETN"]=4.5;
                if(Pins.ContainsKey("CSN")) Pins["CSN"]=4.5;
                if(Pins.ContainsKey("LOADN")) Pins["LOADN"]=4.5;
                GeneralIcHybrid.Initialize(Model,"ic",pin=>Pins[pin],Memory);
            }
            public double Read(string key) => Memory[GeneralIcHybrid.Key("ic",key)];
            public void Step(double seconds)
            {
                Time+=seconds;
                GeneralIcHybrid.Commit(Model,"ic",Time,pin=>Pins[pin],298.15,Memory);
            }
            public void Set(string pin,bool high) => Pins[pin]=high?4.5:0;
        }
        internal static GeneralIcFunction[] CoverageFunctions(bool analogPower)
        {
            return Enum.GetValues<GeneralIcFunction>()
                .Where(PeripheralIcDefinition.IsPeripheral)
                .Where(function=>IsAnalogPower(function)==analogPower).ToArray();
        }
        private static bool IsAnalogPower(GeneralIcFunction function)
        {
            return function==GeneralIcFunction.ExternalRampPwm
                ||function==GeneralIcFunction.HBridgeDriver
                ||PowerTransferDefinition.IsTransfer(function);
        }
        public static void RunAnalogPower()
        {
            Bridge();
            var functions=CoverageFunctions(true);
            NetworkReceipts(functions.Where(function=>!PowerTransferDefinition.IsTransfer(function)));
            Inventory(functions);
        }
        public static void Run()
        {
            // Compatibility entry point: full peripheral coverage remains available.
            RunAnalogPower();
            RunDigital();
        }
        public static void RunDigital()
        {
            Quantizer();
            Conversion();
            DacLatch();
            Sram();
            var functions=CoverageFunctions(false);
            NetworkReceipts(functions);
            Inventory(functions);
            var old=GeneralIcModel.Educational(GeneralIcFunction.Nand);
            SelfTestHost.Check(old.EffectiveRules.Count==GeneralIcModel.Rules.Count,"prior educational logic coefficient inventories remain unchanged");
        }
        private static void Inventory(IEnumerable<GeneralIcFunction> functions)
        {
            foreach(var function in functions)
            {
                var model=GeneralIcModel.Educational(function);
                string record=GeneralIcJson.Write(model);
                SelfTestHost.Check(record==GeneralIcJson.Write(GeneralIcJson.Read(record)),"new function preserves complete independently attributed coefficient inventory");
                SelfTestHost.Check(model.EffectiveRules.Count>GeneralIcModel.Rules.Count,"new peripheral coefficients are explicit and function-specific, not silently assigned from logic-family assumptions");
                SelfTestHost.Check(GeneralIcRecipes.Wired(function).Components.Any(p=>p.Analog?.GeneralIc?.Function==function),"each selectable peripheral has an actual independently wired starting graph");
            }
        }
        private static void Quantizer()
        {
            SelfTestHost.Check(PeripheralIcDefinition.Quantize(0,4.096)==0,"ADC lower saturation");
            SelfTestHost.Check(PeripheralIcDefinition.Quantize(2.048,4.096)==128,"ADC exact midscale bin");
            SelfTestHost.Check(PeripheralIcDefinition.Quantize(4.096,4.096)==255,"ADC upper endpoint saturates without overflowing byte storage");
            SelfTestHost.Check(PeripheralIcDefinition.Quantize(4.5,4.096)==255,"ADC overload remains explicit saturated code, not fabricated accuracy");
            Reject(()=>PeripheralIcDefinition.Quantize(1,0));
            SelfTestHost.Check(PeripheralIcDefinition.DacUnloadedFraction(255)==1,"weighted passive DAC uses code/255, independently of ADC bin convention");
        }
        private static void Conversion()
        {
            var f=new Fixture(GeneralIcFunction.ParallelAdc8);
            f.Pins["AIN"]=1;
            f.Pins["VREF"]=4;
            f.Step(10e-6);
            f.Set("START",true);
            f.Step(10e-6);
            SelfTestHost.Check(f.Read("peripheral.sampled-code")==64&&f.Read("peripheral.adc-busy")==1,"actual accepted aperture samples signal/reference into independent conversion storage");
            f.Pins["AIN"]=3;
            f.Pins["VREF"]=3.5;
            f.Step(5e-6);
            SelfTestHost.Check(f.Read("peripheral.sampled-input")==1&&f.Read("peripheral.sampled-reference")==4,"later analog pin changes do not rewrite a held ADC aperture");
            double due=f.Read("peripheral.adc-due");
            f.Step(due-f.Time);
            SelfTestHost.Check(f.Read("latch")==64&&f.Read("peripheral.adc-busy")==0,"scheduled completion transfers held code rather than resampling changing input");
            f.Set("START",false);
            f.Step(10e-6);
            f.Set("START",true);
            f.Step(10e-6);
            f.Set("RESETN",false);
            f.Step(1e-6);
            SelfTestHost.Check(f.Read("latch")==0&&f.Read("peripheral.adc-busy")==0,"reset aborts the actual pending conversion");
        }
        private static void DacLatch()
        {
            var f=new Fixture(GeneralIcFunction.ParallelDac8);
            f.Set("EN",true);
            f.Set("D7",true);
            f.Set("D0",true);
            f.Step(10e-6);
            f.Set("LOADN",false);
            f.Step(10e-6);
            SelfTestHost.Check(f.Read("latch")==129,"falling load captures actual sampled parallel DAC bus");
            f.Set("D7",false);
            f.Step(10e-6);
            SelfTestHost.Check(f.Read("latch")==129,"data-only changes do not rewrite DAC storage");
            var branches=new List<(string from,string to,double ohms,string name)>();
            PeripheralIcOutputs.DacBranches(f.Model,129|256,true,(a,b,r,n)=>branches.Add((a,b,r,n)));
            SelfTestHost.Check(branches.Count(p=>p.name.StartsWith("dac.bit.",StringComparison.Ordinal))==8,"DAC has eight actual independent resistor branches");
            SelfTestHost.Check(branches.Single(p=>p.name=="dac.bit.7").to=="VREF"&&branches.Single(p=>p.name=="dac.bit.6").to=="VSS","actual code selects branch endpoints, not a hidden ideal output voltage");
        }
        private static void Bridge()
        {
            var f=new Fixture(GeneralIcFunction.HBridgeDriver);
            f.Set("EN",true);
            f.Set("IN1",true);
            f.Step(10e-6);
            SelfTestHost.Check(((int)f.Read("driven")&4)!=0&&f.Read("peripheral.bridge-wait")==1,"direction request first commits coast and starts represented dead time");
            f.Step(f.Read("peripheral.bridge-due")-f.Time);
            f.Step(3e-6);
            SelfTestHost.Check(((int)f.Read("driven")&7)==1,"finite delayed drive follows completed dead interval");
            f.Set("IN1",false);
            f.Set("IN2",true);
            f.Step(10e-6);
            SelfTestHost.Check(((int)f.Read("driven")&4)!=0,"reversal never skips accepted coast state");
            f.Pins["CS"]=.8;
            f.Step(1e-6);
            SelfTestHost.Check(f.Read("peripheral.fault")==1,"external actual current-sense trip latches bridge fault");
            f.Set("EN",false);
            f.Step(1e-6);
            SelfTestHost.Check(f.Read("peripheral.fault")==0,"enable-low independently clears bridge fault without inventing a current clamp");
        }
        private static void Sram()
        {
            var f=new Fixture(GeneralIcFunction.SpiSram256);
            void Select() {f.Set("CSN",false);f.Step(10e-6);}
            void Release() {f.Set("CSN",true);f.Step(10e-6);}
            void Byte(int value)
            {
                for(int bit=7;bit>=0;bit--)
                {
                    f.Set("MOSI",(value&(1<<bit))!=0);
                    f.Step(3e-6);
                    f.Set("SCLK",true);
                    f.Step(5e-6);
                    f.Set("SCLK",false);
                    f.Step(5e-6);
                }
            }
            Select();Byte(6);Release();
            SelfTestHost.Check(f.Read("spi.write-enable")==1,"WREN is published only by a complete independently released transaction");
            Select();Byte(2);Byte(255);Byte(90);Byte(165);
            SelfTestHost.Check(f.Read(SpiSramHybrid.Cell(255))==0,"staged payload does not mutate authoritative SRAM before CS release");
            Release();
            SelfTestHost.Check(f.Read(SpiSramHybrid.Cell(255))==90&&f.Read(SpiSramHybrid.Cell(0))==165,"complete write publishes sequential bytes with explicit modulo-256 address wrap");
            SelfTestHost.Check(f.Read("spi.write-enable")==0&&f.Read("spi.write-count")==0,"complete write clears WEL and staged count");
            f.Set("RESETN",false);f.Step(10e-6);
            SelfTestHost.Check(f.Read(SpiSramHybrid.Cell(255))==90,"powered interface reset preserves explicitly volatile SRAM cells");
            f.Pins["VDD"]=0;f.Step(10e-6);
            SelfTestHost.Check(f.Read(SpiSramHybrid.Cell(255))==0,"power-off restores explicit volatile power-up fill, not invented nonvolatile retention");
        }
        private static void NetworkReceipts(IEnumerable<GeneralIcFunction> functions)
        {
            foreach(var function in functions)
            {
                var run=PhysicalAssemblyRun.Solve(PeripheralIcRecipes.Wired(function));
                SelfTestHost.Check(run.IsComplete,"owner-run actual peripheral recipe must complete before its result is accepted");
                var history=new GeneralIcHistory(run,"ic");
                SelfTestHost.Check(history.MaximumPinResidual<1e-8,"new actual ADC DAC SPI PWM bridge branches reproduce all accepted pin currents");
                SelfTestHost.Check(Math.Abs(history.CombinedClosure)<1e-7,"actual all-pin work closes against thermal ambient field and numerical defect accounting: "+function+"; closure_J="+history.CombinedClosure+"; max_pin_A="+history.MaximumPinResidual);
                SelfTestHost.Check(new PeripheralStateAudit(run,"ic").OutsideCount==0,"accepted peripheral words deadlines and finite coast paths satisfy retained support");
                SelfTestHost.Check(new PeripheralTimingReview(run,"ic").OutsideCount==0,"independent represented timing witnesses agree with retained support");
                if(function==GeneralIcFunction.ParallelAdc8)
                {
                    var review=new PeripheralConversionReview(run,"ic");
                    SelfTestHost.Check(review.Apertures.Count==1&&review.Completions.Count==1&&review.MismatchCount==0,"changing analog input after START does not rewrite the independently reviewed completed sample");
                    SelfTestHost.Check(new AdcCodeOccupancy(run,"ic").ApertureCount==1,"ADC occupancy counts actual apertures rather than repeated solver samples");
                }
                if(function==GeneralIcFunction.ParallelDac8)
                {
                    var review=new PeripheralDacReview(run,"ic");
                    SelfTestHost.Check(review.MaximumOutputResidual<1e-10&&review.MaximumReferenceResidual<1e-10&&review.MaximumHeatResidual<1e-10,"independent weighted-network reconstruction agrees with actual code-selected branches");
                    SelfTestHost.Check(review.Points.Any(p=>p.Enabled&&p.IntervalCode!=0&&p.ActualLoadingDroop>0),"actual finite output load produces DAC droop rather than a forced unloaded voltage");
                }
                if(function==GeneralIcFunction.SpiSram256)
                {
                    var review=new SpiSramBusReview(run,"ic");
                    SelfTestHost.Check(review.CompletedTransactions==1&&review.Bytes.Count==2&&review.MemoryMismatchCount==0,"actual finite-source SPI status transaction decodes independently without changing SRAM");
                }
                if(function==GeneralIcFunction.HBridgeDriver)
                    SelfTestHost.Check(new PeripheralPowerReview(run,"ic").CoastDuration>0,"actual bridge history retains break-before-make intervals");
            }
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            SelfTestHost.Check(rejected,"unsupported exact peripheral input is explicitly refused");
        }
    }
}
