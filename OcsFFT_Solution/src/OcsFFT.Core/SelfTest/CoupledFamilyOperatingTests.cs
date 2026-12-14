using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class CoupledFamilyOperatingTests
    {
        private static readonly Provenance Source=new Provenance(SourceKind.UserDefined,"Synthetic coupled-family operating regression, not manufacturer validation");
        public static void Run()
        {
            foreach(var family in Enum.GetValues<CoupledDeviceFamily>()) Records(family);
            Relay();
            Thyristors();
            Optocoupler();
            Fuse();
            Clock();
        }
        private static void Records(CoupledDeviceFamily family)
        {
            var experiment=CoupledFamilyExperiment.Educational(family);
            string text=CoupledFamilyJson.Write(experiment);
            var copy=CoupledFamilyJson.Read(text);
            SelfTestHost.Check(CoupledFamilyJson.Write(copy)==text,"complete independent package/model/fixture attributed roundtrip");
            SelfTestHost.Check(copy.Package.Pins.Select(p=>p.Id).SequenceEqual(IsolatedFamilyPackage.PinNames(family)),"complete explicit physical pin contract retained");
            SelfTestHost.Check(copy.Package.MaximumSpan>=copy.Package.Length,"view bounds include actual body and exposed terminal coordinates");
            Reject(()=>CoupledFamilyJson.Read(text.Replace("\"version\": 1","\"version\": 100")));
            Reject(()=>CoupledFamilyJson.Read(text.Replace("\"version\": 1","\"version\": 1, \"version\": 1")));
            Reject(()=>CoupledFamilyJson.Read(text.Replace("\"law\":","\"unexpected\":0,\"law\":")));
            if(family==CoupledDeviceFamily.Diac)
            {
                SelfTestHost.Check(copy.Package.Pins.Count==2,"DIAC never receives a phantom gate pin");
                SelfTestHost.Check(!copy.ModelInputs.Any(p=>p.Name.StartsWith("gate",StringComparison.Ordinal))&&!copy.FixtureInputs.Any(p=>p.Name.StartsWith("gate",StringComparison.Ordinal)),
                    "DIAC schema has no unused imaginary gate coefficients or source");
            }
        }
        private static void Relay()
        {
            var experiment=CoupledFamilyExperiment.Educational(CoupledDeviceFamily.Relay);
            var run=experiment.Solve();
            var model=experiment.Relay;
            SelfTestHost.Check(run.Relay.Samples.Any(s=>s.PositionMetres>0),"armature moves under actual coil field force, not prescribed delay");
            SelfTestHost.Check(run.Relay.Samples.Any(s=>s.ContactChanged&&s.NormallyOpenClosed),"computed armature closes normally-open contact");
            SelfTestHost.Check(run.Relay.Samples.All(s=>s.PositionMetres>=0&&s.PositionMetres<=model.Value("travel")),"unilateral stops retain bounded physical travel");
            SelfTestHost.Check(run.Relay.Samples.Last().CoilAmps<run.Relay.Samples.Max(s=>s.CoilAmps),"explicit zero-volt source loop permits coil discharge after turnoff");
            SelfTestHost.Check(run.Relay.Samples.Max(s=>Math.Abs(s.FluxEquationResidualVolts))<1e-6,"actual linkage derivative includes winding voltage and imposed source R");
            double position=model.Value("travel")*.4,lambda=1e-4,h=1e-8;
            double numericalForce=-(model.MagneticEnergy(lambda,position+h)-model.MagneticEnergy(lambda,position-h))/(2*h);
            Close(numericalForce,model.Force(lambda),1e-8,"magnetic force follows negative spatial derivative of field energy at fixed linkage");
            SelfTestHost.Check(CoupledConstitutiveInspection.Describe(run).Contains("motional"),"accepted relay law inspection includes actual variable-L voltage");
            SelfTestHost.Check(CoupledTransitionLedger.Create(run).Count>0,"accepted relay transfer receipts retained");
            var fine=experiment.Solve(smallerStep:experiment.StepSeconds*.5);
            SelfTestHost.Check(new CoupledRunComparison(run,fine).Channels.Count>=5,"refinement retains actual model and compares physical channels");
            Reject(()=>new CoupledRunComparison(run,CoupledFamilyExperiment.Educational(CoupledDeviceFamily.Relay).Solve()));
            var bad=model.Parameters.Select(p=>p.Name=="travel"?ParameterSpec.Exact(p.Name,p.Unit,model.Value("restGap"),Source):p);
            Reject(()=>new RelayConstruction("bad-gap",bad));
        }
        private static void Thyristors()
        {
            foreach(var family in new[] {CoupledDeviceFamily.Scr,CoupledDeviceFamily.Triac,CoupledDeviceFamily.Diac})
            {
                var experiment=CoupledFamilyExperiment.Educational(family);
                var run=experiment.Solve();
                SelfTestHost.Check(run.Thyristor.Samples.Any(s=>s.Mode==ThyristorMode.Latched||s.Mode==ThyristorMode.GateConducting),"actual gate/breakover switches main circuit");
                SelfTestHost.Check(run.Thyristor.Samples.Max(s=>Math.Abs(s.CumulativeMainEnergyResidualJoules))<1e-7,"source/load/device/snubber capacitor and real snubber-R heat balance");
                SelfTestHost.Check(run.Thyristor.Samples.Max(s=>Math.Abs(s.KclResidualAmps))<1e-7,"main KCL includes actual series-RC snubber current");
                SelfTestHost.Check(run.Thyristor.Samples.Any(s=>s.SnubberResistorWatts>0),"snubber resistor is actually in the equations, not a decorative setting");
                SelfTestHost.Check(CoupledConstitutiveInspection.Describe(run).Contains("series snubber R"),"independent snubber voltage/heat witness available");
                if(family==CoupledDeviceFamily.Scr)
                {
                    SelfTestHost.Check(run.Thyristor.Samples.All(s=>s.ConductionDirection==1),"SCR is never treated as a bilateral TRIAC");
                    Close(experiment.Thyristor.MainCurrent(-10,ThyristorMode.Latched,1),-10/experiment.Thyristor.Value("offOhms"),1e-12,"reverse SCR remains leakage-only");
                }
                if(family==CoupledDeviceFamily.Diac) SelfTestHost.Check(run.Thyristor.Samples.All(s=>s.GateAmps==0),"two-terminal DIAC has exactly zero nonexistent gate current");
            }
        }
        private static void Optocoupler()
        {
            var experiment=CoupledFamilyExperiment.Educational(CoupledDeviceFamily.PhototransistorOptocoupler);
            var run=experiment.Solve();
            var samples=run.Optocoupler.Samples;
            SelfTestHost.Check(samples.All(s=>s.BaseChargeCoulombs>=0),"implicit photo-base charge remains nonnegative");
            SelfTestHost.Check(samples.Min(s=>s.CollectorVolts)<samples.First().CollectorVolts,"real optical drive changes the independent loaded collector circuit");
            SelfTestHost.Check(samples.Any(s=>s.Seconds>experiment.OptocouplerFixture.TurnOffSeconds&&s.LedAmps==0&&s.BaseChargeCoulombs>0),"photo-base storage produces an actual turnoff tail");
            SelfTestHost.Check(samples.Where(s=>s.LedAmps==0).All(s=>!s.InstantaneousCurrentTransfer.HasValue),"LED-off CTR is Unknown, not division by zero or guessed zero gain");
            SelfTestHost.Check(samples.Max(s=>Math.Abs(s.CumulativeCollectorEnergyResidualJoules))<1e-7,"collector source/load/C energy identity");
            var dark=experiment.ModelInputs.Select(p=>p.Name=="opticalCoupling"?ParameterSpec.Exact(p.Name,p.Unit,0,Source):p);
            var isolated=new CoupledFamilyExperiment("opto-zero-coupling",experiment.Family,dark,experiment.FixtureInputs,experiment.Package).Solve();
            SelfTestHost.Check(isolated.Optocoupler.Samples.All(s=>s.BaseChargeCoulombs==0),"zero optical coupling removes photo-base drive without a hidden galvanic input/output connection");
            Reject(()=>experiment.Optocoupler.LedCurrent(-1,470));
        }
        private static void Fuse()
        {
            var experiment=CoupledFamilyExperiment.Educational(CoupledDeviceFamily.Fuse);
            var run=experiment.Solve();
            var samples=run.Fuse.Samples;
            var opened=samples.FirstOrDefault(s=>s.OpenedThisStep);
            SelfTestHost.Check(opened!=null,"Joule-heated effective link reaches assumed sensible plus latent melting threshold");
            if(opened!=null)
            {
                SelfTestHost.Check(opened.NextStateAmps<Math.Abs(opened.IntervalAmps)*1e-3,"interval conduction and separate post-opening leakage are distinct");
                SelfTestHost.Check(samples.Where(s=>s.Seconds>=opened.Seconds).All(s=>s.Opened),"cooling never electrically resets a blown link");
            }
            SelfTestHost.Check(samples.Max(s=>Math.Abs(s.EnergyResidualJoules))<1e-7,"fuse Joule/cooling/enthalpy balance includes latent heat");
            double midpoint=(experiment.Fuse.StartMeltingJoules+experiment.Fuse.FinishMeltingJoules)*.5;
            Close(experiment.Fuse.Kelvin(midpoint),experiment.Fuse.Value("meltingKelvin"),1e-10,"latent phase change holds the temperature plateau");
            Close(experiment.Fuse.MeltFraction(midpoint),.5,1e-10,"latent enthalpy maps to explicit melt fraction");
            SelfTestHost.Check(CoupledTransitionLedger.Csv(run).Contains("irreversible-link-opening"),"opening receipt is independently exportable");
        }
        private static void Clock()
        {
            Reject(()=>CoupledTimeGrid.RequireRun(1e-12,1e-6,10000));
            Reject(()=>CoupledTimeGrid.RequirePulse(1e-12,1e-6));
            double next=CoupledTimeGrid.Next(.3-1e-16,.3,1e-4);
            Close(next,.3,0,"rounding-sized final sliver reaches exact configured end");
            Close(CoupledTimeGrid.Next(0,.1,.01,.005),.005,0,"known source pulse edge splits actual integration interval");
        }
        private static void Close(double actual,double expected,double tolerance,string message)
        {
            SelfTestHost.Check(Math.Abs(actual-expected)<=tolerance,message);
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try { action(); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"unsupported/malformed coupled experiment refused explicitly");
        }
    }
}
