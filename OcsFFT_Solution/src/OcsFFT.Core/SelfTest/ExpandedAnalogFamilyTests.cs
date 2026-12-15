using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ExpandedAnalogFamilyTests
    {
        private static readonly Provenance Fixture=new Provenance(SourceKind.UserDefined,"Synthetic analog-family regression, not manufacturer qualification");
        public static void Run()
        {
            Tracks();
            if(!CircuitLabScope.AnalogOnly) DigitalIc();
            else SelfTestHost.Operation("[DEFERRED] Digital potentiometer/SPI — " + CircuitLabScope.DeferredReason);
            Lamps();
            Amplifiers();
        }
        private static void Tracks()
        {
            foreach(string id in new[] {"potentiometer.rotary.educational","potentiometer.slide.educational","potentiometer.trimmer.educational"})
            {
                var template=PartLibrary.All.Single(t=>t.Definition.Value==id);
                var value=template.NewValue();
                var model=value.Potentiometer;
                SelfTestHost.Check(template.Pins.Select(p=>p.Name).SequenceEqual(new[] {"A","W","B"}),"potentiometer terminal names and order retained");
                SelfTestHost.Check(PotentiometerJson.Write(PotentiometerJson.Read(PotentiometerJson.Write(model)))==PotentiometerJson.Write(model),"attributed track model roundtrip");
                PotentiometerPackage.ForDefinition(id).RequireEnvelope(template.Footprint);
                var point=new PotentiometerOperatingPoint(model,1,.4,0);
                Close(point.KclResidualAmps,0,1e-10,"physical potentiometer star KCL");
                Close(point.PowerResidualWatts,0,1e-10,"physical potentiometer terminal power");
                var gauge=new PotentiometerOperatingPoint(model,11,10.4,10);
                Close(gauge.TotalWatts,point.TotalWatts,1e-10,"potentiometer passive power independent of voltage gauge");
                var settings=PotentiometerFixtureSettings.Educational();
                var dc=new PotentiometerDcPoint(model,settings);
                SelfTestHost.Check(dc.LoadedGain<dc.OpenCircuitGain&&dc.OutputTheveninOhms>model.ContactOhms,"actual wiper load and finite contact modify the divider");
                Close(dc.AcGain(settings,dc.PoleHz).Magnitude,dc.LoadedGain/Math.Sqrt(2),1e-10,"linear source/track/load/C fixture pole");
                foreach(var taper in Enum.GetValues<PotentiometerTaper>())
                {
                    var shaped=new PotentiometerModel(model.Id,taper,model.Parameters);
                    Close(shaped.FractionAt(0),0,1e-12,"all tapers retain B endpoint");
                    Close(shaped.FractionAt(1),1,1e-12,"all tapers retain A endpoint");
                    SelfTestHost.Check(shaped.FractionAt(.7)>shaped.FractionAt(.3),"all allowed tapers are monotone");
                }
                foreach(var method in new[] {IntegrationMethod.BackwardEuler,IntegrationMethod.Trapezoidal})
                {
                    var run=new PotentiometerTransientFixture(model,settings).Run(1e-5,.002,method);
                    SelfTestHost.Check(run.AtOrBefore(.000505).Seconds<=.000505,"potentiometer cursor never invents an interpolated accepted state");
                    Close(run.Samples.First().WVolts,dc.WVolts,1e-8,"potentiometer RC DC initialization matches independent loaded analytic point");
                }
                Reject(()=>model.At(-.01));
                Reject(()=>model.With("trackResistance",0,Fixture));
                Reject(()=>new PartValue(ParameterSpec.Exact("R","ohm",123,Fixture),potentiometer:model));
                var owner=new ComponentInstanceId("pot-test");
                var project=new LabProject();
                project.Graph.AddComponent(owner,template.Definition,"RV1");
                project.Graph.SetPins(owner,template.Pins);
                foreach(string pin in new[] {"A","W","B"})
                {
                    var net=new NetId("pot-test."+pin);
                    project.Graph.AddNet(net,pin=="B");
                    project.Graph.Connect(PinId.Of(owner,pin),net);
                }
                project.Values.Set(owner,value);
                var restoredProject=LabProject.FromJson(project.ToJson());
                SelfTestHost.Check(restoredProject.Project!=null&&restoredProject.Project.Values.TryGet(owner,out var restoredValue)&&
                    PotentiometerJson.Write(restoredValue.Potentiometer)==PotentiometerJson.Write(model),"project schema 44 retains independent three-terminal track model");
                var elements=CircuitBuilder.Build(project.Graph,project.Values,out var report);
                SelfTestHost.Check(elements.Count==3&&report.Skipped.Count==0,"physical three-terminal track compiles atomically into exact delta, not two-terminal fallback");
            }
        }
        private static void DigitalIc()
        {
            var spec=DigitalPotentiometerSpecification.Educational();
            var ic=new DigitalPotentiometerIc(spec);
            ic.Apply(new DigitalPotentiometerPins(0,3.3,0,true,false,false));
            SelfTestHost.Check(ic.Code==spec.PowerOnCode&&ic.Powered,"digital IC has explicit volatile power-on code");
            var receipts=DigitalPotentiometerProtocol.Command(ic,0x11,42,2e-6);
            SelfTestHost.Check(ic.Code==42&&receipts.Count(r=>r.CommandCommitted)==1&&ic.CommittedCommands==1,"sixteen actual clock captures commit one code");
            int retained=ic.Code;
            Reject(()=>DigitalPotentiometerProtocol.Command(ic,0xff,0,2e-6));
            SelfTestHost.Check(ic.Code==retained&&ic.CommittedCommands==1,"invalid protocol frame is atomic across the command helper");
            var on=new DigitalPotentiometerLoadedPoint(ic,1,50,100000);
            DigitalPotentiometerProtocol.Command(ic,0x20,0,2e-6);
            var off=new DigitalPotentiometerLoadedPoint(ic,1,50,100000);
            SelfTestHost.Check(off.WVolts<on.WVolts&&ic.Code==42,"shutdown disconnects W without inventing a new wiper code or opening the track");
            DigitalPotentiometerProtocol.Command(ic,0x21,0,2e-6);
            Close(new DigitalPotentiometerLoadedPoint(ic,1,50,100000).WVolts,on.WVolts,1e-10,"wake restores retained volatile code");
            Reject(()=>ic.Inspect(4,1,0));
            var clone=ic.Clone();
            Reject(()=>clone.Apply(new DigitalPotentiometerPins(clone.Pins.Seconds,3.3,0,true,false,false)));
            ic.Apply(new DigitalPotentiometerPins(ic.Pins.Seconds+1e-4,0,0,true,false,false));
            SelfTestHost.Check(!ic.Powered&&ic.Code==spec.PowerOnCode,"power loss resets volatile state, not an EEPROM persistence claim");
            var sweep=new DigitalPotentiometerCodeSweep(spec,3.3,1,50,100000,2e-6);
            SelfTestHost.Check(sweep.Points.Count==256&&sweep.Points.Last().WVolts>sweep.Points.First().WVolts,"independent digital-code equilibria follow actual commands");
        }
        private static void Lamps()
        {
            var model=IncandescentLampModel.Educational();
            var fixture=new IncandescentLampFixture(model,293.15,.5,3,.001,.02);
            var run=fixture.Run(1e-4,.04);
            var fine=fixture.Run(5e-5,.04);
            SelfTestHost.Check(run.Samples.Max(s=>s.Kelvin)>293.15&&run.Samples.Last().Kelvin<run.Samples.Max(s=>s.Kelvin),"lamp heats electrically and cools after source removal");
            SelfTestHost.Check(run.Samples.Max(s=>Math.Abs(s.EnergyResidualJoules))<1e-8,"implicit accepted Joule input/loss/enthalpy balance");
            SelfTestHost.Check(run.Samples.Any(s=>s.Seconds==.001)&&run.Samples.Any(s=>s.Seconds==.02),"source discontinuities split thermal intervals exactly");
            SelfTestHost.Check(double.IsFinite(fine.Samples.Last().Kelvin-run.Samples.Last().Kelvin),"lamp half-step comparison is a finite difference, not a convergence certificate");
            SelfTestHost.Check(LampSpectrum.VisibleRadiantWatts(model,2500)>LampSpectrum.VisibleRadiantWatts(model,1000),"gray Planck visible radiant output follows actual filament state");
            foreach(var sample in run.Samples) Close(sample.SourceWatts,sample.JouleWatts+sample.SourceResistorWatts,1e-9,"lamp algebraic electrical power balance");
            Reject(()=>model.Resistance(model.MaximumKelvin+1));
        }
        private static void Amplifiers()
        {
            var model=OperationalAmplifierModel.Educational();
            var fixture=new OperationalAmplifierFixture(model,5,-5,50,9000,1000,1000,.01,.01,100);
            var run=fixture.Run(1e-5,.001);
            var first=run.Samples.First();
            SelfTestHost.Check(first.OutputVolts>.09&&first.OutputVolts<.101,"finite gain feedback equilibrium follows actual noninverting circuit, not open-loop label");
            SelfTestHost.Check(run.Samples.Max(s=>Math.Abs(s.CircuitPowerResidualWatts))<1e-8,"op-amp supply, input, external resistors and macro output-stage dissipation balance");
            SelfTestHost.Check(run.Samples.Max(s=>Math.Abs(s.OutputKclResidualAmps))<1e-8,"nonlinear output compliance satisfies actual external node KCL");
            SelfTestHost.Check(run.Samples.All(s=>Math.Abs(s.OutputAmps)<=model.OutputLimitAmps),"output compliance is applied to the equations");
            SelfTestHost.Check(run.Samples.All(s=>s.MacroDissipationWatts>=0),"assumed rail output stage never produces negative macro heat");
            Reject(()=>new OperationalAmplifierFixture(model,1,-1,50,9000,1000,1000,0,.1,100));
        }
        private static void Close(double actual,double expected,double tolerance,string message)
        {
            SelfTestHost.Check(Math.Abs(actual-expected)<=tolerance,message);
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try { action(); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"unsupported analog-family input refused explicitly");
        }
    }
}
