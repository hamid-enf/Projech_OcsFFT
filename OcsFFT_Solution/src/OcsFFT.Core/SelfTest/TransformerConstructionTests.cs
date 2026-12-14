using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class TransformerConstructionTests
    {
        private static readonly Provenance Source=new Provenance(SourceKind.UserDefined,"Synthetic transformer regression inputs, not manufacturer qualification");
        public static void Run()
        {
            foreach(string id in new[] {"transformer.power.educational","transformer.flyback.educational","transformer.audio.educational"}) Inspect(id);
            var c=TransformerPresets.Create("transformer.power.educational");
            Reject(()=>c.With(TransformerConstruction.Key(0,"turns"),1.5,Source));
            Reject(()=>c.With(TransformerConstruction.Key(0,"dot"),-1,Source));
            Reject(()=>c.With("coupling",1,Source));
            Reject(()=>c.With("coupling",0,Source));
            Reject(()=>c.With("not-a-parameter",1,Source));
            var thicker=c.With(TransformerConstruction.Key(1,"wireDiameter"),c.Value(TransformerConstruction.Key(1,"wireDiameter"))*2,Source);
            Close(thicker.Resistance(1).Typ,c.Resistance(1).Typ/4,"wire cross section controls independent secondary DCR");
            Close(thicker.Resistance(0).Typ,c.Resistance(0).Typ,"secondary wire does not change primary DCR");
            Close(thicker.Primary().Typ,c.Primary().Typ,"conductor diameter is not a hidden magnetizing coefficient");
            var gapped=c.With("coreGap",.0001,Source);
            SelfTestHost.Check(gapped.Primary().Typ<c.Primary().Typ,"positive explicit gap increases reluctance");
            var matrix=new TransformerCapacitanceMatrix(c);
            var volts=new[] {1.0,0,2,0};
            var shifted=volts.Select(v=>v+10).ToArray();
            Close(matrix.Energy(volts),matrix.Energy(shifted),"terminal capacitive energy is gauge invariant");
            Close(matrix.Charges(volts).Sum(),0,"full Maxwell terminal charge conserves");
            Reject(()=>matrix.Energy(new[] {1.0}));
            var template=PartLibrary.All.Single(t=>t.Definition.Value==c.Id.Replace(".construction",""));
            var value=template.NewValue();
            var fixture=new TransformerFixture(template,value,TransformerFixtureSettings.Educational(2),TransformerRectifierSettings.Educational(1));
            SelfTestHost.Check(fixture.Rectifier.Diodes.Count==4,"actual nonlinear four-branch bridge created");
            Reject(()=>TransformerAcEvidence.Solve(fixture,1000));
            Reject(()=>new TransformerFixture(template,value,fixture.Settings,TransformerRectifierSettings.Educational(0)));
            foreach(var method in new[] {IntegrationMethod.BackwardEuler,IntegrationMethod.Trapezoidal})
            {
                var settings=new TransformerFixtureSettings(0,.01,10,1000,0,1e-5,.002,method,new[] {1000.0,1000});
                var run=new TransformerFixture(template,value,settings).Run();
                SelfTestHost.Check(run.Samples.Count>2&&run.AtOrBefore(.000505).Seconds<=.000505,"cursor retains actual accepted state");
                SelfTestHost.Check(run.MaximumDefectIdentityResidual<1e-9,"accepted magnetic storage-method witness");
                var statistics=new TransformerWindowStatistics(run,.001,.002);
                SelfTestHost.Check(statistics.Csv().Contains("RMS"),"window statistics export contains RMS channels");
                SelfTestHost.Check(new TransformerPeriodComparison(run).Channels.Count==5,"period comparison includes B and both terminal/current channels");
                var endpoint=new TransformerProjectEndpoint(run.Fixture.PhysicalGraph,run.Fixture.PhysicalGraph.Component(run.Fixture.Owner),value,run.Fixture.Network.Elements,run.FinalPublication);
                Close(endpoint.Terminals.Sum(t=>t.EnteringAssemblyAmps),0,"all actual assembly terminal currents conserve");
                var fineSettings=new TransformerFixtureSettings(0,.01,10,1000,0,5e-6,.002,method,new[] {1000.0,1000});
                var comparison=new TransformerRefinement(run,new TransformerFixture(template,value,fineSettings).Run());
                SelfTestHost.Check(double.IsFinite(comparison.EndpointBdifference),"same retained model produces finite refinement difference, not a convergence certificate");
            }
        }
        private static void Inspect(string id)
        {
            var c=TransformerPresets.Create(id);
            var template=PartLibrary.All.Single(t=>t.Definition.Value==id);
            var value=template.NewValue();
            SelfTestHost.Check(template.Pins.Count==2*c.WindingCount,"physical terminal count is twice independent winding count");
            TransformerGeometry.RequirePackageEnvelope(c,template.Footprint);
            string json=TransformerConstructionJson.Write(c);
            var restored=TransformerConstructionJson.Read(json);
            SelfTestHost.Check(TransformerConstructionJson.Same(c,restored),"attributed construction JSON roundtrip");
            value.Magnetic.ValidatePrimary(value.Primary);
            double reluctance=(c.Value("magneticPath")/c.Value("relativePermeability")+c.Value("coreGap"))/(4e-7*Math.PI*c.Value("coreArea"));
            double turns=c.Value(TransformerConstruction.Key(0,"turns"));
            Close(c.Primary().Typ*c.Value("coupling"),turns*turns/reluctance,"shared magnetizing coefficient equals N squared over reluctance");
            var currents=Enumerable.Range(0,c.WindingCount).Select(i=>(i+1)*1e-5).ToArray();
            var inspection=new TransformerConstitutiveInspection(value,currents);
            Close(inspection.TotalEnergyJoules,inspection.MagnetizingEnergyJoules+inspection.LeakageEnergyJoules,"shared core and independent leakage partition actual matrix energy");
            Close(inspection.CoreAndGapAmpereTurns,inspection.WindingAmpereTurns,"core plus physical gap obeys Ampere law");
            SelfTestHost.Check(inspection.MinimumCholeskyPivotHenries>0,"finite leakage creates positive definite winding matrix");
            var fixture=new TransformerFixture(template,value,TransformerFixtureSettings.Educational(c.WindingCount));
            var ac=TransformerAcEvidence.Solve(fixture,1000);
            SelfTestHost.Check(Math.Abs(ac.AverageRealPowerResidualWatts)<1e-7,"entire AC fixture accounts for load, copper, source and core shunt power");
        }
        private static void Close(double actual,double expected,string message)
        {
            SelfTestHost.Check(Math.Abs(actual-expected)<1e-18+1e-9*Math.Max(Math.Abs(actual),Math.Abs(expected)),message);
        }
        private static void Reject(Action action)
        {
            bool rejected=false;
            try { action(); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"invalid or silently incomplete transformer input refused");
        }
    }
}
