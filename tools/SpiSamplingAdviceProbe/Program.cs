// Actual encoder plan and SPI decoder; all lanes are synthetic.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
internal static class SpiSamplingAdviceProbe
{
    private static int pass, fail;
    private static void Check(bool ok, string name, string detail = "")
    { Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name+" "+detail); if(ok) pass++; else fail++; }
    private static CompiledProtocolPlan Plan(double bitRate)
    {
        return ProtocolEncoderEngine.Compile(EncoderProtocolKind.Spi,
            new List<ProtocolQueueCommand> { new ProtocolQueueCommand { Payload="A5 3C", PostGapTicks=8 } },
            bitRate, 0, 0, 0, EncoderRepeatMode.SingleShot, 1,
            new[] {0,1,2}, new[] {2,3,4}, new[] {true,true,true});
    }
    private static bool Has(DecoderResult r, string token)
    { return r.Warnings.Exists(delegate(string s) { return s.IndexOf(token, StringComparison.OrdinalIgnoreCase)>=0; }); }
    public static int Main()
    {
        var type=typeof(ProtocolEncoderEngine).Assembly.GetType("Enf.OcsFFT.Core.Signals.SpiLoopbackAdvice");
        var method=type == null ? null : type.GetMethod("Describe", BindingFlags.Public|BindingFlags.Static);
        var plan=Plan(250000); string advice=method==null ? "" : (string)method.Invoke(null,new object[]{plan});
        Check(method!=null && Math.Abs(plan.Clock.Fout-1000000)<1 && Math.Abs(plan.ActualBitRateHz-250000)<1
            && advice.Contains("10000000") && advice.Contains("8000000"),
            "250 kHz SPI plan suggests 8 and 10 MS/s using the 1 MHz DMA word rate", advice);
        Check(advice.IndexOf("coherent", StringComparison.OrdinalIgnoreCase)>=0 && advice.Contains("plan") && advice.Contains("not") && advice.Contains("limit"),
            "advice labels coherent-aliasing, plan status and hardware limits");
        var fast=Plan(1000000); string fastAdvice=method==null?"":(string)method.Invoke(null,new object[]{fast});
        Check(fastAdvice.Contains("40000000") && fastAdvice.Contains("limit"),
            "higher SPI rate retains the true recommendation even when it may exceed the hardware limit", fastAdvice);
        string absent=method==null?"missing":(string)method.Invoke(null,new object[]{null});
        Check(absent=="", "no plan gives no invented clock or recommendation");
        var huge = new CompiledProtocolPlan { Protocol=EncoderProtocolKind.Spi,
            Clock=new PwmClockSolver.PwmClockPlan { Path="exact", Fout=double.MaxValue / 8.0 } };
        string impossible=method==null?"":(string)method.Invoke(null,new object[]{huge});
        huge.Protocol=EncoderProtocolKind.Uart;
        string unrelated=method==null?"missing":(string)method.Invoke(null,new object[]{huge});
        Check(impossible.Contains("exceeds representable") && unrelated=="",
            "overflowing rates are refused and non-SPI plans receive no SPI guidance");
        var cfg=new DecoderConfig(); cfg.MapPin(SpiDecoder.SclkPin,0); cfg.MapPin(SpiDecoder.MosiPin,1); cfg.MapPin(SpiDecoder.CsPin,2);
        DecoderResult onePerDmaWord = new SpiDecoder().Decode(new LogicCapture(plan.PreviewWords, 1000000, 3), cfg);
        Check(onePerDmaWord.Error==null && Has(onePerDmaWord,"sampling is sparse") && advice.Contains("10000000"),
            "250 kHz SPI preview at 1 MS/s warns and recommends 10 MS/s from the word clock");
        var flat=new uint[80]; for(int i=0;i<flat.Length;i++)flat[i]=0; // CS active, no observed SCLK
        var decode=new SpiDecoder().Decode(new LogicCapture(flat,1000000,3),cfg);
        Check(decode.Error==null && Has(decode,"no reliable") && Has(decode,"coherent") && Has(decode,"unobserved"),
            "too few observed clocks warns of unobservable phase-coherent aliasing, not false safety");
        Console.WriteLine("SPI SAMPLING ADVICE: "+pass+" passed / "+fail+" failed (synthetic, no board/Windows)");
        return fail==0?0:1;
    }
}
