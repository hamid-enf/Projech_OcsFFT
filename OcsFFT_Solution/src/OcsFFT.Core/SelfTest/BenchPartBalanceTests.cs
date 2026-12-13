using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchPartBalanceTests
    {
        internal static void Run()
        {
            var disc=PartLibrary.Find(new ComponentDefinitionId("capacitor.ceramic.x7r"));
            var can=PartLibrary.Find(new ComponentDefinitionId("capacitor.electrolytic.generic"));
            var coil=PartLibrary.Find(new ComponentDefinitionId("inductor.wirewound"));
            SelfTestHost.Check(disc.Footprint.Style==FootprintStyle.RadialDisc&&disc.Footprint.BodyHeightM==disc.Footprint.BodyLengthM
                &&disc.Footprint.BodyWidthM<disc.Footprint.BodyHeightM&&disc.Pins[0].Name=="1"&&disc.Pins[1].Name=="2",
                "balanced ceramic package: upright disc diameter/thickness envelope and non-polarized ordered leads");
            SelfTestHost.Check(can.Footprint.Style==FootprintStyle.RadialCan&&can.Pins[0].Name=="positive"&&can.Pins[1].Name=="negative"
                &&can.Footprint.BodyHeightM>can.Footprint.BodyWidthM,
                "balanced electrolytic package: tall can and positive/negative identity agree with negative-side stripe");
            SelfTestHost.Check(coil.Footprint.Style==FootprintStyle.Axial&&PassiveModel.Estimated(coil)["seriesR"].Typ>0,
                "balanced wound inductor: axial package and finite winding resistance, not ideal lossless coil");
            var led=PartLibrary.Find(new ComponentDefinitionId("led.red.generic")); var value=led.NewValue();
            var model=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,298.15);
            var off=LedOperatingObservation.AtVoltage(model,0);
            var dc=LedOperatingObservation.AtVoltage(model,2.5);
            var reverse=LedOperatingObservation.AtVoltage(model,-2.5);
            SelfTestHost.Check(off.DisplayLevel==0&&dc.MeanForwardAmps>0&&dc.DisplayLevel>0&&reverse.DisplayLevel==0&&reverse.ReverseBiasObserved,
                "red LED observation: solved forward current produces light mapping; zero/reverse current does not invent light");
            var ac=LedOperatingObservation.FromSamples(model,new[]{0.0,1.0,2.0},new[]{2.5,-2.5,2.5});
            SelfTestHost.Check(Math.Abs(ac.MeanForwardAmps-dc.MeanForwardAmps*.5)<1e-12&&ac.ReverseBiasObserved&&ac.PeakForwardAmps==dc.PeakForwardAmps,
                "red LED AC observation: time-weighted positive current, not final-sample sign or absolute reverse current");
            var constant=LedOperatingObservation.FromSamples(model,new[]{0.0,.001,.003},new[]{2.5,2.5,2.5});
            SelfTestHost.Check(Math.Abs(constant.MeanForwardAmps-dc.MeanForwardAmps)<1e-12,
                "red LED observation: steady transient and DC readout agree on current/brightness mapping");
            bool refused=false;
            try { LedOperatingObservation.FromSamples(model,new[]{0.0,0.0},new[]{1.0,2.0}); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"red LED observation: nonmonotonic sampled time is refused instead of fabricated duty");
        }
    }
}
