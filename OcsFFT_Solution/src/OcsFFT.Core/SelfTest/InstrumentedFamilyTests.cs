using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class InstrumentedFamilyTests
    {
        private static readonly Provenance Evidence=new Provenance(SourceKind.UserDefined,"Synthetic physical fixture regression; not manufacturer verification");
        public static void Run()
        {
            foreach(var family in Enum.GetValues<InstrumentedFamily>()) Roundtrip(family);
            TemperatureLaws();
            OpticalLaw();
            HallLaw();
            ConnectorLaw();
            RegulatorLaw();
            BuckLaw();
            AmplifierLaws();
            foreach(var family in Enum.GetValues<InstrumentedFamily>()) AcceptedHistory(family);
            Characterization();
        }
        private static void Roundtrip(InstrumentedFamily family)
        {
            var e=InstrumentedExperiment.Educational(family);
            string text=InstrumentedJson.Write(e);
            var copy=InstrumentedJson.Read(text);
            SelfTestHost.Check(InstrumentedJson.Write(copy)==text,"complete attributed model/fixture/package/pin/path record is deterministic");
            SelfTestHost.Check(copy.Package.Family==copy.Family,"physical family and terminal-law contract agree explicitly");
            SelfTestHost.Check(copy.Model.Export().All(p=>p.Provenance.Source==SourceKind.UserDefined),"educational assumptions never acquire datasheet/manufacturer provenance");
            Reject(()=>InstrumentedJson.Read(text.Replace("\"version\": 1","\"version\": 99")));
            Reject(()=>InstrumentedJson.Read(text.Replace("\"version\": 1","\"version\": 1, \"version\": 1")));
            Reject(()=>InstrumentedJson.Read(text.Replace("\"law\":","\"unexpected\":0, \"law\":")));
            Reject(()=>InstrumentedJson.Read(text.Replace("\"family\": \""+family+"\"","\"family\": \"0\"")));
            var omitted=e.Model.Export().Skip(1);
            Reject(()=>new InstrumentedExperiment(e.Id,e.Family,omitted,e.Fixture.Export(),e.Package,e.Connector?.Paths));
            var notExact=e.Model.Export().Select((p,i)=>i==0?ParameterSpec.Symmetric(p.Name,p.Unit,p.Typ,1,Evidence):p);
            Reject(()=>new InstrumentedExperiment(e.Id,e.Family,notExact,e.Fixture.Export(),e.Package,e.Connector?.Paths));
        }
        private static void TemperatureLaws()
        {
            var ntc=InstrumentedExperiment.Educational(InstrumentedFamily.NtcThermistor).Temperature;
            Close(ntc.Resistance(298.15),10000,1e-9,"NTC reference resistance is exact at its attributed reference temperature");
            SelfTestHost.Check(ntc.Resistance(330)<ntc.Resistance(298.15),"NTC temperature coefficient is physically negative");
            var rtd=InstrumentedExperiment.Educational(InstrumentedFamily.PlatinumRtd).Temperature;
            Close(rtd.Resistance(273.15),100,1e-12,"RTD zero-Celsius resistance uses Kelvin/Celsius conversion exactly");
            SelfTestHost.Check(rtd.Resistance(330)>rtd.Resistance(298.15),"platinum RTD has an independent positive-temperature law");
            foreach(var model in new[] {ntc,rtd})
                foreach(double t in new[] {240.0,273.15,298.15,330.0,440.0})
                {
                    Close(model.IndicatedKelvin(model.Resistance(t)),t,1e-8,"same-law inverse resistance roundtrip, not independent calibration");
                    double h=1e-4,numerical=(model.Resistance(t+h)-model.Resistance(t-h))/(2*h);
                    Close(numerical,model.Derivative(t),1e-5*Math.Max(1,Math.Abs(numerical)),"material temperature derivative matches independent centered difference");
                }
            Reject(()=>ntc.Resistance(100));
            Reject(()=>rtd.IndicatedKelvin(-1));
        }
        private static void OpticalLaw()
        {
            var m=InstrumentedExperiment.Educational(InstrumentedFamily.Photodiode).Photodiode;
            double dark=m.ConductiveCurrent(-5,0),light=m.ConductiveCurrent(-5,m.PhotoTarget(1e-5));
            SelfTestHost.Check(light<dark,"illumination drives negative anode-to-cathode photocurrent");
            double collected=m.CollectedCurrent(0,1e-5,1e-6);
            SelfTestHost.Check(collected>0&&collected<m.PhotoTarget(1e-5),"collection state is dynamic, not instantaneous decorative delay");
            SelfTestHost.Check(m.CollectedCurrent(collected,0,1e-6)<collected,"collected carrier current decays after light removal");
            Reject(()=>m.PhotoTarget(-1));
            Reject(()=>m.ConductiveCurrent(-100,0));
            double v=-1,h=1e-5;
            Close((m.ConductiveCurrent(v+h,0)-m.ConductiveCurrent(v-h,0))/(2*h),m.Conductance(v),1e-12,"junction derivative includes shunt leakage");
        }
        private static void HallLaw()
        {
            var m=InstrumentedExperiment.Educational(InstrumentedFamily.HallVoltageSensor).Hall;
            Close(m.Target(0,5),2.5,1e-12,"Hall zero-field ratiometric offset");
            Close(m.Target(.01,5)/m.Target(.01,4),1.25,1e-12,"unclipped Hall source scales with actual supply");
            SelfTestHost.Check(m.Target(-.02,5)<m.Target(.02,5),"Hall field polarity is retained");
            double next=m.Advance(2.5,.02,5,1e-6);
            SelfTestHost.Check(next>2.5&&next<m.Target(.02,5),"Hall response stores its own internal state");
            Reject(()=>m.Target(1,5));
            Reject(()=>m.Target(0,1));
        }
        private static void ConnectorLaw()
        {
            var e=InstrumentedExperiment.Educational(InstrumentedFamily.MatedConnector);
            var m=e.Connector;
            double depth=m.Inputs["fullEngagement"];
            SelfTestHost.Check(m.Paths.Count==3&&e.Package.Pins.Count==6,"three independent paths require six explicit terminals");
            SelfTestHost.Check(m.Resistance(0,298.15,depth,true)!=m.Resistance(1,298.15,depth,true),"sharing a housing never shares individual contact coefficients");
            SelfTestHost.Check(m.Resistance(0,350,depth,true)>m.Resistance(0,298.15,depth,true),"contact metal warms into higher actual resistance");
            SelfTestHost.Check(!m.Engaged(false,.0018)&&m.Engaged(true,.0018),"insertion versus withdrawal uses explicit contact hysteresis");
            SelfTestHost.Check(m.Resistance(0,298.15,0,false)>1e6,"unmated path retains finite explicit insulation leakage");
            Close(InstrumentedPowerRun.ConnectorDepth(e,e.Fixture["on"]),0,0,"prescribed insertion begins without an unphysical position jump");
            Close(InstrumentedPowerRun.ConnectorDepth(e,e.Fixture["on"]+e.Fixture["rampSeconds"]),depth,1e-12,"prescribed insertion reaches configured full depth");
            Reject(()=>m.Current(0,1000,.001,298.15,depth,true));
        }
        private static void RegulatorLaw()
        {
            var m=InstrumentedExperiment.Educational(InstrumentedFamily.LinearRegulator).Regulator;
            SelfTestHost.Check(m.PassCurrent(5,0,false)==m.Inputs["currentLimit"],"uncharged output capacitor draws actual current-limited pass current");
            Close(m.PassCurrent(5,0,true),0,0,"thermal shutdown blocks the pass stage");
            Close(m.PassCurrent(0,3,false),0,0,"charged output never gets an invented reverse pass current");
            SelfTestHost.Check(m.AvailableTarget(3)<m.AvailableTarget(5),"dropout responds to actual input headroom");
            SelfTestHost.Check(!m.NextShutdown(false,410)&&m.NextShutdown(true,410),"thermal restart is distinct from shutdown threshold");
            SelfTestHost.Check(m.NextShutdown(false,430)&&!m.NextShutdown(true,390),"temperature actually triggers shutdown and restart");
            Reject(()=>m.PassCurrent(-1,0,false));
        }
        private static void BuckLaw()
        {
            var m=InstrumentedExperiment.Educational(InstrumentedFamily.SynchronousBuck).Buck;
            var control=m.SampleControl(0,0,12);
            SelfTestHost.Check(control.AppliedDuty>m.Inputs["targetV"]/12,"startup sampled error affects actual PWM duty, not an averaged output shortcut");
            var saturated=m.SampleControl(0,-30,4);
            SelfTestHost.Check(saturated.Limited&&saturated.IntegratorDuty==0,"conditional antiwindup blocks further positive integration at upper duty saturation");
            SelfTestHost.Check(m.PathResistance(true)!=m.PathResistance(false),"two synchronous switch paths have independent actual on resistances");
            Close(m.MagneticEnergy(-1),m.MagneticEnergy(1),0,"negative synchronous current retains positive magnetic energy");
            Reject(()=>m.RequireState(100,3,298.15));
            Reject(()=>m.SampleControl(0,0,1));
            var e=InstrumentedExperiment.Educational(InstrumentedFamily.SynchronousBuck);
            var run=e.Solve();
            SelfTestHost.Check(run.Samples.Any(s=>s["high-phase"]==0)&&run.Samples.Any(s=>s["high-phase"]==1),"actual separate high and low switching intervals are retained");
            SelfTestHost.Check(run.Samples.Any(s=>s["magnetic-energy"]>0)&&run.Samples.Any(s=>s["capacitor-energy"]>0),"PWM charges actual magnetic and capacitive reservoirs");
            SelfTestHost.Check(run.Samples.Max(s=>Math.Abs(s["electrical-residual"]))<1e-7,"switched source/load/metal/field/C history energy balance");
            SelfTestHost.Check(run.Samples.Max(s=>Math.Abs(s["thermal-residual"]))<1e-7,"combined-construction Joule heat drives actual thermal state");
        }
        private static void AmplifierLaws()
        {
            var instrumentation=InstrumentedExperiment.Educational(InstrumentedFamily.InstrumentationAmplifier).Amplifier;
            var fast=InstrumentedExperiment.Educational(InstrumentedFamily.HighSpeedAmplifier).Amplifier;
            Close(instrumentation.Gain,11,1e-12,"instrumentation gain uses separate external gain-resistor contract");
            SelfTestHost.Check(instrumentation.SecondTau==0&&fast.SecondTau>0,"high-speed two-pole law is not instrumentation bandwidth relabeling");
            double first=fast.NextFirst(0,4,1e-9);
            SelfTestHost.Check(first<=fast.Inputs["slewRate"]*1e-9,"accepted first-pole update obeys explicit slew bound");
            SelfTestHost.Check(fast.NextSecond(0,first,1e-9)<first,"independent second pole stores state");
            Close(fast.OutputCurrent(4,0),fast.Inputs["currentLimit"],1e-12,"finite loaded output stage actually limits current");
            Reject(()=>instrumentation.Target(4.9,0,0,-5,5));
            Reject(()=>fast.Target(.1,-2,0,-5,5));
        }
        private static void AcceptedHistory(InstrumentedFamily family)
        {
            var e=InstrumentedExperiment.Educational(family);
            var run=e.Solve();
            SelfTestHost.Check(run.Samples.Count>=2&&run.Samples.First().Seconds==0&&run.Samples.Last().Seconds==e.Fixture["duration"],"complete bounded history reaches exact configured duration");
            SelfTestHost.Check(run.Channels.All(c=>run.Samples.All(s=>double.IsFinite(s[c.Key]))),"all accepted named channels are finite and dimensionally declared");
            SelfTestHost.Check(InstrumentedInspection.Inspect(run).All(r=>r.Observations>0),"independent equation receipts exclude unadvanced initial state");
            SelfTestHost.Check(run.Statistics().Count==run.Channels.Count,"statistics retain every declared accepted-history channel");
            SelfTestHost.Check(run.Csv().Contains("time_s,mode"),"accepted-history CSV names time and hybrid mode");
            if(e.Temperature!=null) SelfTestHost.Check(run.Samples.Last()["temperature"]>e.Fixture["ambientLow"],"thermal storage and self heating affect the actual sensor state");
            if(e.Connector!=null) SelfTestHost.Check(run.Samples.Any(s=>s["engaged"]==1)&&run.Samples.Last()["engaged"]==0,"actual prescribed moving-half travel makes and releases contacts");
            if(e.Regulator!=null) SelfTestHost.Check(run.Samples.Max(s=>s["output"])>1&&run.Samples.Last()["output"]<run.Samples.Max(s=>s["output"]),"actual output capacitor charges and discharges into the load");
            var fine=e.Solve(smallerStep:e.Fixture["step"]*.5);
            SelfTestHost.Check(run.Compare(fine).Contains("no convergence"),"refinement comparison is not reported as an accuracy pass");
            Reject(()=>run.Compare(InstrumentedExperiment.Educational(family).Solve()));
        }
        private static void Characterization()
        {
            foreach(var family in new[] {InstrumentedFamily.NtcThermistor,InstrumentedFamily.PlatinumRtd,InstrumentedFamily.Photodiode,InstrumentedFamily.HallVoltageSensor,InstrumentedFamily.InstrumentationAmplifier,InstrumentedFamily.HighSpeedAmplifier})
            {
                var e=InstrumentedExperiment.Educational(family);
                var points=InstrumentedCharacterization.Sweep(e,1,1e6,21);
                SelfTestHost.Check(points.Count==21&&points.Last().Hertz==1e6,"log sweep retains exact end and deterministic requested count");
                SelfTestHost.Check(points.All(p=>double.IsFinite(p.Magnitude)&&double.IsFinite(p.PhaseDegrees)),"local analytical response remains finite");
            }
            foreach(var family in new[] {InstrumentedFamily.LinearRegulator,InstrumentedFamily.MatedConnector})
                SelfTestHost.Check(InstrumentedCharacterization.DcReport(InstrumentedExperiment.Educational(family)).Length>100,"power/contact DC analysis labels its equilibrium assumptions");
        }
        private static void Close(double actual,double expected,double tolerance,string message) => SelfTestHost.Check(Math.Abs(actual-expected)<=tolerance,message);
        private static void Reject(Action action)
        {
            bool refused=false;
            try { action(); } catch(ArgumentException) { refused=true; } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"unsupported or malformed physical construction is explicitly refused");
        }
    }
}
