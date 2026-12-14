using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PotentiometerTransientSample
    {
        public double Seconds { get; internal set; }
        public double AVolts { get; internal set; }
        public double WVolts { get; internal set; }
        public double SourceVolts { get; internal set; }
        public double SourceAmps { get; internal set; }
        public double CapacitorJoules { get; internal set; }
        public double? CapacitorAmps { get; internal set; }
        public double LoadAmps { get; internal set; }
        public PotentiometerOperatingPoint Physical { get; internal set; }
    }
    public sealed class PotentiometerTransientFixture
    {
        public PotentiometerModel Model { get; }
        public PotentiometerFixtureSettings Settings { get; }
        public CircuitGraph Graph { get; }=new CircuitGraph();
        public List<LabElement> Elements { get; }=new List<LabElement>();
        public ComponentInstanceId Owner { get; }=new ComponentInstanceId("pot-fixture.part");
        public ComponentInstanceId Source { get; }=new ComponentInstanceId("pot-fixture.source");
        public ComponentInstanceId Load { get; }=new ComponentInstanceId("pot-fixture.load");
        public ComponentInstanceId Cap { get; }=new ComponentInstanceId("pot-fixture.cap");
        public NetId A { get; }=new NetId("pot-fixture.A");
        public NetId W { get; }=new NetId("pot-fixture.W");
        public NetId B { get; }=new NetId("pot-fixture.reference");
        public PotentiometerTransientFixture(PotentiometerModel model,PotentiometerFixtureSettings settings)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            Settings=settings??throw new ArgumentNullException(nameof(settings));
            Graph.AddNet(A,false);
            Graph.AddNet(W,false);
            Graph.AddNet(B,true);
            Elements.AddRange(PotentiometerNetwork.Create(Owner,model,A,W,B));
            var p=new Provenance(SourceKind.UserDefined,"Explicit grounded-return potentiometer RC characterization fixture, not project rewiring");
            Elements.Add(new LabElement(Source,ElementKind.VoltageSource,A,B,null,ParameterSpec.Exact("V","V",settings.SourceVolts,p),ParameterSpec.Exact("Rs","ohm",settings.SourceOhms,p)));
            Elements.Add(new LabElement(Load,ElementKind.Resistor,W,B,ParameterSpec.Exact("R","ohm",settings.LoadOhms,p)));
            Elements.Add(new LabElement(Cap,ElementKind.Capacitor,W,B,ParameterSpec.Exact("C","F",settings.OutputFarads,p)));
        }
        public PotentiometerTransientRun Run(double step,double duration,IntegrationMethod method,CancellationToken cancellation=default(CancellationToken))
        {
            if(!double.IsFinite(step)||!double.IsFinite(duration)||step<=0||step>1/Settings.FrequencyHz/16||duration<step||duration>100
                ||Math.Ceiling(duration/step)>12000||!Enum.IsDefined(typeof(IntegrationMethod),method))
                throw new ArgumentException("Potentiometer fixture requires finite positive step <= source period/16 and at most 12000 steps.");
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>> {{Source,Settings.DriveAt}};
            var session=new TransientSession(Elements,Graph,drives,step,duration,method,null,2);
            var samples=new List<PotentiometerTransientSample>();
            samples.Add(Inspect(session.Snapshot()));
            session.Play();
            int count=0;
            while(session.State==SimulationRunState.Running)
            {
                cancellation.ThrowIfCancellationRequested();
                if(++count>12000) throw new InvalidOperationException("Potentiometer accepted sample budget exhausted.");
                session.Advance(1,cancellation);
                samples.Add(Inspect(session.Snapshot()));
            }
            if(session.State!=SimulationRunState.Completed) throw new InvalidOperationException("Potentiometer fixture did not complete; partial history not published.");
            return new PotentiometerTransientRun(this,method,samples);
        }
        private PotentiometerTransientSample Inspect(TransientResult accepted)
        {
            if(accepted?.Ok!=true) throw new InvalidOperationException("Potentiometer fixture refused: "+accepted?.FailureDetail);
            var physical=PotentiometerNetwork.Inspect(Owner,Model,A,W,B,accepted);
            var states=accepted.BranchStates.ToDictionary(s=>s.Owner);
            var source=states[Source];
            var load=states[Load];
            var cap=states[Cap];
            double t=accepted.Time.Last();
            if(cap.IsCurrentDetermined)
            {
                double residual=physical.WAmps+load.CurrentAtoBAmps+cap.CurrentAtoBAmps;
                if(Math.Abs(residual)>1e-10+1e-7*(Math.Abs(load.CurrentAtoBAmps)+Math.Abs(cap.CurrentAtoBAmps)+Math.Abs(physical.WAmps)))
                    throw new InvalidOperationException("Accepted potentiometer external W node KCL failed.");
            }
            return new PotentiometerTransientSample {
                Seconds=t,AVolts=source.VoltageAminusB,WVolts=load.VoltageAminusB,SourceVolts=Settings.DriveAt(t),SourceAmps=-source.CurrentAtoBAmps,
                CapacitorJoules=cap.StoredEnergyJoules,CapacitorAmps=cap.IsCurrentDetermined?(double?)cap.CurrentAtoBAmps:null,LoadAmps=load.CurrentAtoBAmps,Physical=physical
            };
        }
    }
    public sealed class PotentiometerTransientRun
    {
        public PotentiometerTransientFixture Fixture { get; }
        public IntegrationMethod Method { get; }
        public IReadOnlyList<PotentiometerTransientSample> Samples { get; }
        internal PotentiometerTransientRun(PotentiometerTransientFixture fixture,IntegrationMethod method,List<PotentiometerTransientSample> samples)
        {
            if(fixture==null||samples==null||samples.Count<2||samples[0].Seconds!=0) throw new ArgumentException("Complete accepted potentiometer run required.");
            for(int i=1;i<samples.Count;i++) if(samples[i].Seconds<=samples[i-1].Seconds) throw new ArgumentException("Accepted potentiometer time must increase.");
            Fixture=fixture;
            Method=method;
            Samples=samples.AsReadOnly();
        }
        public PotentiometerTransientSample AtOrBefore(double seconds)
        {
            if(!double.IsFinite(seconds)||seconds<0||seconds>Samples.Last().Seconds) throw new ArgumentException("Cursor must lie inside accepted run.");
            int low=0,high=Samples.Count-1;
            while(low<high)
            {
                int middle=(low+high+1)/2;
                if(Samples[middle].Seconds<=seconds) low=middle; else high=middle-1;
            }
            return Samples[low];
        }
        public string Csv()
        {
            var text=new StringBuilder("# Fixed prescribed position; actual accepted solver history. Capacitor startup current may be unknown.\ntime_s,A_V,W_V,source_emf_V,source_A,load_A,cap_A,cap_J,upper_track_W,lower_track_W,contact_W,physical_KCL_A,physical_power_residual_W,within_declared_boundaries\n");
            foreach(var s in Samples)
                text.Append(N(s.Seconds)).Append(',').Append(N(s.AVolts)).Append(',').Append(N(s.WVolts)).Append(',').Append(N(s.SourceVolts)).Append(',')
                    .Append(N(s.SourceAmps)).Append(',').Append(N(s.LoadAmps)).Append(',').Append(s.CapacitorAmps.HasValue?N(s.CapacitorAmps.Value):"").Append(',')
                    .Append(N(s.CapacitorJoules)).Append(',').Append(N(s.Physical.UpperTrackWatts)).Append(',').Append(N(s.Physical.LowerTrackWatts)).Append(',')
                    .Append(N(s.Physical.WiperWatts)).Append(',').Append(N(s.Physical.KclResidualAmps)).Append(',').Append(N(s.Physical.PowerResidualWatts)).Append(',')
                    .Append(s.Physical.WithinDeclaredBoundaries?"true":"false").AppendLine();
            return text.ToString();
        }
        public string Describe()
        {
            return "Actual accepted potentiometer RC run, "+Method+"; "+Samples.Count+" samples; end t="+N(Samples.Last().Seconds)+
                " s. Peak sampled |W|="+N(Samples.Max(s=>Math.Abs(s.WVolts)))+" V; maximum stored output electric field="+N(Samples.Max(s=>s.CapacitorJoules))+
                " J. Samples outside assumed operating boundaries="+Samples.Count(s=>!s.Physical.WithinDeclaredBoundaries)+
                ". Startup is the solver DC equilibrium, not an invented zero-voltage capacitor state. Static actuator position remains fixed throughout. Cursor selects accepted states; sample extrema do not certify continuous-time maxima.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
