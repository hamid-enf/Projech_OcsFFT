using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PeripheralIcHybrid
    {
        public static void Initialize(GeneralIcModel model,string id,Dictionary<string,double> memory)
        {
            if(!PeripheralIcDefinition.IsPeripheral(model.Function)) return;
            void Set(string key,double value) => memory[GeneralIcHybrid.Key(id,key)]=value;
            Set("peripheral.apertures",0);
            Set("peripheral.completions",0);
            Set("peripheral.reset-count",0);
            Set("peripheral.last-aperture",-1);
            Set("peripheral.sampled-input",0);
            Set("peripheral.sampled-reference",0);
            Set("peripheral.sampled-code",0);
            Set("peripheral.adc-busy",0);
            Set("peripheral.adc-due",0);
            Set("peripheral.dac-captures",0);
            Set("peripheral.dac-input-word",0);
            Set("peripheral.fault",0);
            Set("peripheral.bridge-target",4);
            Set("peripheral.bridge-word",4);
            Set("peripheral.bridge-wait",0);
            Set("peripheral.bridge-due",0);
            Set("peripheral.bridge-transitions",0);
            Set("peripheral.pwm-decisions",0);
            Set("peripheral.power-resets",0);
            Set("peripheral.was-enabled",1);
            if(model.Function==GeneralIcFunction.SpiSram256) SpiSramHybrid.Initialize(model,id,memory);
        }
        public static void Disable(GeneralIcModel model,string id,Dictionary<string,double> memory)
        {
            if(!PeripheralIcDefinition.IsPeripheral(model.Function)) return;
            double Read(string key) => memory.TryGetValue(GeneralIcHybrid.Key(id,key),out var value)?value:0;
            void Set(string key,double value) => memory[GeneralIcHybrid.Key(id,key)]=value;
            bool first=Read("peripheral.was-enabled")!=0;
            Set("peripheral.was-enabled",0);
            if(first) Set("peripheral.power-resets",Read("peripheral.power-resets")+1);
            Set("peripheral.adc-busy",0);
            Set("peripheral.bridge-wait",0);
            Set("peripheral.bridge-target",4);
            Set("peripheral.bridge-word",4);
            Set("peripheral.fault",0);
            Set("latch",0);
            if(first&&model.Function==GeneralIcFunction.SpiSram256) SpiSramHybrid.PowerReset(model,id,memory);
        }
        public static double? NextEvent(AssemblyMemory memory,string id,double seconds)
        {
            double? result=null;
            void Include(string active,string deadline)
            {
                if(memory.Get(GeneralIcHybrid.Key(id,active))==0) return;
                double due=memory.Get(GeneralIcHybrid.Key(id,deadline));
                if(due>seconds&&(!result.HasValue||due<result.Value)) result=due;
            }
            Include("peripheral.adc-busy","peripheral.adc-due");
            Include("peripheral.bridge-wait","peripheral.bridge-due");
            return result;
        }
        public static int Commit(GeneralIcModel model,string id,double seconds,Func<string,double> voltage,
            IReadOnlyDictionary<string,bool> before,IReadOnlyDictionary<string,bool> inputs,Dictionary<string,double> memory)
        {
            double Read(string key) => memory.TryGetValue(GeneralIcHybrid.Key(id,key),out var value)?value:0;
            void Set(string key,double value) => memory[GeneralIcHybrid.Key(id,key)]=value;
            bool I(string pin) => inputs[pin];
            bool Rising(string pin) => !before[pin]&&I(pin);
            bool Falling(string pin) => before[pin]&&!I(pin);
            Set("peripheral.was-enabled",1);
            int latch=(int)Read("latch");
            switch(model.Function)
            {
                case GeneralIcFunction.FloatingPowerSwitch:
                    latch=I("EN")?1:0;
                    Set("latch",latch);
                    return latch;
                case GeneralIcFunction.PiecewisePowerRectifier:
                    return 0;
                case GeneralIcFunction.ParallelAdc8:
                    if(!I("RESETN"))
                    {
                        if(Read("peripheral.adc-busy")!=0||latch!=0)
                            Set("peripheral.reset-count",Read("peripheral.reset-count")+1);
                        Set("peripheral.adc-busy",0);
                        Set("latch",0);
                        return I("OEN")?512:0;
                    }
                    if(Read("peripheral.adc-busy")!=0&&Read("peripheral.adc-due")<=seconds)
                    {
                        latch=(int)Read("peripheral.sampled-code");
                        Set("latch",latch);
                        Set("peripheral.adc-busy",0);
                        Set("peripheral.completions",Read("peripheral.completions")+1);
                    }
                    if(Rising("START"))
                    {
                        if(Read("peripheral.adc-busy")!=0)
                            throw new InvalidOperationException("ADC START while conversion is busy is unsupported; the active sample is not silently overwritten.");
                        double previous=Read("peripheral.last-aperture");
                        if(previous>=0&&seconds-previous<model.V("acquisitionSeconds"))
                            throw new InvalidOperationException("Actual represented ADC aperture spacing violates retained acquisition-time support.");
                        double reference=voltage("VREF");
                        if(reference<model.V("referenceMinimum"))
                            throw new InvalidOperationException("Actual ADC reference is below independently retained aperture support.");
                        double signal=voltage("AIN");
                        int code=PeripheralIcDefinition.Quantize(signal,reference);
                        Set("peripheral.last-aperture",seconds);
                        Set("peripheral.sampled-input",signal);
                        Set("peripheral.sampled-reference",reference);
                        Set("peripheral.sampled-code",code);
                        Set("peripheral.adc-busy",1);
                        Set("peripheral.adc-due",seconds+model.V("conversionSeconds"));
                        Set("peripheral.apertures",Read("peripheral.apertures")+1);
                    }
                    return latch|(Read("peripheral.adc-busy")!=0?256:0)|(I("OEN")?512:0);
                case GeneralIcFunction.ParallelDac8:
                    int input=0;
                    for(int bit=0;bit<8;bit++) if(I("D"+bit)) input|=1<<bit;
                    Set("peripheral.dac-input-word",input);
                    bool changed=false;
                    for(int bit=0;bit<8;bit++) if(before["D"+bit]!=I("D"+bit)) changed=true;
                    if(changed)
                    {
                        if(I("RESETN")&&seconds<Read("hold-until"))
                            throw new InvalidOperationException("Actual represented DAC input hold time is unsupported.");
                        Set("last-data",seconds);
                    }
                    if(!I("RESETN"))
                    {
                        latch=0;
                        Set("hold-until",0);
                    }
                    else
                    {
                        if(Falling("LOADN"))
                        {
                            if(seconds-Read("last-data")<model.V("setupTime"))
                                throw new InvalidOperationException("Actual represented DAC data/load setup time is unsupported.");
                            latch=input;
                            Set("hold-until",seconds+model.V("holdTime"));
                            Set("peripheral.dac-captures",Read("peripheral.dac-captures")+1);
                        }
                    }
                    Set("latch",latch);
                    return latch|(I("EN")?256:0);
                case GeneralIcFunction.SpiSram256:
                    return SpiSramHybrid.Commit(model,id,seconds,before,inputs,memory);
                case GeneralIcFunction.ExternalRampPwm:
                    bool fault=Read("peripheral.fault")!=0;
                    if(!I("RESETN")) fault=false;
                    else if(voltage("CS")>=model.V("currentSenseLimit")) fault=true;
                    Set("peripheral.fault",fault?1:0);
                    double error=voltage("DEMAND")-voltage("RAMP")-model.V("pwmOffset");
                    double half=model.V("pwmHysteresis")*.5;
                    if(!I("EN")||!I("RESETN")||fault) latch=0;
                    else if(error>half) latch=1;
                    else if(error< -half) latch=0;
                    Set("latch",latch);
                    Set("peripheral.pwm-decisions",Read("peripheral.pwm-decisions")+1);
                    return latch|(fault?2:0);
                case GeneralIcFunction.HBridgeDriver:
                    bool trip=Read("peripheral.fault")!=0;
                    if(!I("EN")) trip=false;
                    else if(voltage("CS")>=model.V("bridgeSenseLimit")) trip=true;
                    Set("peripheral.fault",trip?1:0);
                    int command=!I("EN")||trip?4:(I("IN1")?1:0)|(I("IN2")?2:0);
                    int oldTarget=(int)Read("peripheral.bridge-target");
                    if(command!=oldTarget)
                    {
                        Set("driven",4);
                        Set("requested",4);
                        Set("pending",0);
                        Set("peripheral.bridge-target",command);
                        Set("peripheral.bridge-word",4);
                        Set("peripheral.bridge-wait",command==4?0:1);
                        Set("peripheral.bridge-due",seconds+model.V("bridgeDeadSeconds"));
                        Set("peripheral.bridge-transitions",Read("peripheral.bridge-transitions")+1);
                    }
                    if(command==4)
                    {
                        Set("peripheral.bridge-word",4);
                        Set("peripheral.bridge-wait",0);
                    }
                    else if(Read("peripheral.bridge-wait")!=0&&Read("peripheral.bridge-due")<=seconds)
                    {
                        Set("peripheral.bridge-word",command);
                        Set("peripheral.bridge-wait",0);
                    }
                    latch=(int)Read("peripheral.bridge-word")|(trip?8:0);
                    Set("latch",latch);
                    return latch;
                default:
                    throw new ArgumentException("An explicit peripheral hybrid contract is required.");
            }
        }
    }
}
