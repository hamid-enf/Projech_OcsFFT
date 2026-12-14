using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerFixtureSettings
    {
        public int DrivenWinding { get; }
        public double SourceVoltsRms { get; }
        public double SourceResistanceOhms { get; }
        public double FrequencyHz { get; }
        public double OffsetVolts { get; }
        public double MaximumStepSeconds { get; }
        public double DurationSeconds { get; }
        public IntegrationMethod Method { get; }
        public IReadOnlyList<double> LoadOhms { get; }
        public TransformerFixtureSettings(int driven,double rms,double sourceResistance,double frequency,double offset,double step,double duration,IntegrationMethod method,IEnumerable<double> loads)
        {
            var list=loads?.ToList()??throw new ArgumentNullException(nameof(loads));
            if(list.Count<2||list.Count>3||driven<0||driven>=list.Count||!Enum.IsDefined(typeof(IntegrationMethod),method))
                throw new ArgumentException("Explicit two/three winding fixture with an existing driven port required.");
            Finite(rms,"source RMS",1e-6,1000);
            Finite(sourceResistance,"source R",1e-4,1e6);
            Finite(frequency,"source frequency",1,1e6);
            Finite(offset,"source offset",-1000,1000);
            Finite(step,"maximum step",1e-10,1/frequency/8);
            Finite(duration,"duration",step,10);
            foreach(double load in list) Finite(load,"explicit winding load",.001,1e12);
            if(Math.Ceiling(duration/step)>12000) throw new ArgumentException("Transformer fixture supports at most 12000 accepted nominal steps.");
            DrivenWinding=driven;
            SourceVoltsRms=rms;
            SourceResistanceOhms=sourceResistance;
            FrequencyHz=frequency;
            OffsetVolts=offset;
            MaximumStepSeconds=step;
            DurationSeconds=duration;
            Method=method;
            LoadOhms=list.AsReadOnly();
        }
        private static void Finite(double value,string name,double min,double max)
        {
            if(!double.IsFinite(value)||value<min||value>max) throw new ArgumentException("Finite bounded transformer fixture input required: "+name);
        }
        public double DriveAt(double seconds) => OffsetVolts+Math.Sqrt(2)*SourceVoltsRms*Math.Sin(2*Math.PI*FrequencyHz*seconds);
        public static TransformerFixtureSettings Educational(int windingCount)
        {
            return new TransformerFixtureSettings(0,.1,10,1000,0,1e-5,.003,IntegrationMethod.BackwardEuler,Enumerable.Repeat(1000.0,windingCount));
        }
    }
    public sealed class TransformerFixture
    {
        public PartTemplate Template { get; }
        public PartValue Value { get; }
        public TransformerFixtureSettings Settings { get; }
        public CircuitGraph PhysicalGraph { get; }
        public PassiveNetwork Network { get; }
        public TransformerRectifierLoad Rectifier { get; }
        public MagneticAssemblyBinding Binding { get; }
        public ComponentInstanceId Owner { get; }=new ComponentInstanceId("transformer-fixture.part");
        public ComponentInstanceId Source { get; }=new ComponentInstanceId("transformer-fixture.source");
        public IReadOnlyList<NetId> Dots { get; }
        public IReadOnlyList<NetId> Ends { get; }
        public TransformerFixture(PartTemplate template,PartValue value,TransformerFixtureSettings settings,TransformerRectifierSettings rectifier=null)
        {
            if(template==null||value?.Magnetic?.Transformer==null||settings==null||settings.LoadOhms.Count!=value.Magnetic.WindingCount)
                throw new ArgumentException("Complete project-placeable transformer definition, construction and fixture required.");
            if(rectifier!=null&&(rectifier.Winding>=value.Magnetic.WindingCount||rectifier.Winding==settings.DrivenWinding))
                throw new ArgumentException("Bridge load requires an existing non-driven winding.");
            value.Magnetic.ValidatePrimary(value.Primary);
            TransformerGeometry.RequirePackageEnvelope(value.Magnetic.Transformer,template.Footprint);
            Template=template;
            Value=value;
            Settings=settings;
            var graph=new CircuitGraph();
            graph.AddComponent(Owner,template.Definition,"T1");
            graph.SetPins(Owner,template.Pins);
            var ground=new NetId("transformer-fixture.reference");
            graph.AddNet(ground,true);
            var dots=new List<NetId>();
            var ends=new List<NetId>();
            for(int i=0;i<value.Magnetic.WindingCount;i++)
            {
                var dot=new NetId("transformer-fixture.w"+(i+1));
                graph.AddNet(dot,false);
                dots.Add(dot);
                ends.Add(ground);
                graph.Connect(PinId.Of(Owner,MagneticCircuitCompiler.Pin(i,true)),dot);
                graph.Connect(PinId.Of(Owner,MagneticCircuitCompiler.Pin(i,false)),ground);
            }
            var values=new ValueMap();
            values.Set(Owner,value);
            var raw=CircuitBuilder.Build(graph,values,out var report);
            if(report.Skipped.Count!=0) throw new ArgumentException("Project transformer compiler refused fixture: "+string.Join("; ",report.Skipped));
            var network=PassiveNetwork.Compile(graph,raw,values,value.Magnetic.Transformer.Value("windingCelsius"));
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit grounded-return transformer fixture, not a manufacturer ratings or isolation test");
            network.Elements.Add(new LabElement(Source,ElementKind.VoltageSource,dots[settings.DrivenWinding],ground,null,
                ParameterSpec.Exact("V","V",settings.OffsetVolts,provenance),ParameterSpec.Exact("Rs","ohm",settings.SourceResistanceOhms,provenance)));
            for(int i=0;i<dots.Count;i++)
                if(i!=settings.DrivenWinding&&(rectifier==null||i!=rectifier.Winding))
                    network.Elements.Add(new LabElement(new ComponentInstanceId("transformer-fixture.load"+i),ElementKind.Resistor,dots[i],ground,
                        ParameterSpec.Exact("R","ohm",settings.LoadOhms[i],provenance)));
            if(rectifier!=null) Rectifier=new TransformerRectifierLoad(rectifier,network,dots[rectifier.Winding],ends[rectifier.Winding],ground);
            PhysicalGraph=graph;
            Network=network;
            Binding=MagneticAssemblyBinding.Create(graph,graph.Component(Owner),value,network.Elements);
            Dots=dots.AsReadOnly();
            Ends=ends.AsReadOnly();
        }
        public TransformerFixtureRun Run(CancellationToken cancellation=default(CancellationToken))
        {
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>> {{Source,Settings.DriveAt}};
            var session=new TransientSession(Network.Elements,Network.Graph,drives,Settings.MaximumStepSeconds,Settings.DurationSeconds,Settings.Method,Rectifier?.Diodes.ToList(),2);
            var samples=new List<TransformerFixtureSample>();
            var before=session.Snapshot();
            if(!before.Ok) throw new InvalidOperationException("Transformer fixture DC initialization refused: "+before.FailureDetail);
            samples.Add(TransformerFixtureSample.Create(this,before,null));
            session.Play();
            int count=0;
            while(session.State==SimulationRunState.Running)
            {
                cancellation.ThrowIfCancellationRequested();
                if(++count>12000) throw new InvalidOperationException("Transformer accepted sample budget exhausted; no partial result published.");
                session.Advance(1,cancellation);
                var after=session.Snapshot();
                if(!after.Ok) throw new InvalidOperationException("Transformer fixture refused: "+after.FailureDetail);
                var witness=MagneticStepWitness.Create(Binding,before,after);
                samples.Add(TransformerFixtureSample.Create(this,after,witness));
                before=after;
            }
            if(session.State!=SimulationRunState.Completed) throw new InvalidOperationException("Transformer fixture did not complete.");
            return new TransformerFixtureRun(this,samples,before);
        }
    }
    public sealed class TransformerFixtureSample
    {
        public TransformerRectifierSample Rectifier { get; private set; }
        public double Seconds { get; private set; }
        public IReadOnlyList<MagneticWindingEvidence> Windings { get; private set; }
        public double CoreFluxDensityTesla { get; private set; }
        public double SharedMagneticJoules { get; private set; }
        public double CopperWatts { get; private set; }
        public double TerminalCoreLossWatts { get; private set; }
        public double ElectricFieldJoules { get; private set; }
        public double? MaximumFluxEquationResidual { get; private set; }
        public double? MagneticMethodDefectJoules { get; private set; }
        public double? MagneticDefectIdentityResidual { get; private set; }
        internal static TransformerFixtureSample Create(TransformerFixture fixture,TransientResult accepted,MagneticStepWitness witness)
        {
            var magnetic=fixture.Binding.Endpoint(accepted);
            var construction=fixture.Value.Magnetic.Transformer;
            double density=construction.CoreFluxDensity(fixture.Value.Primary.Typ,magnetic.Windings.Select(w=>w.CurrentAmps).ToArray());
            construction.RequireLinearState(fixture.Value.Primary.Typ,magnetic.Windings.Select(w=>w.CurrentAmps).ToArray());
            var terminal=accepted.BranchStates.Where(s=>s.Owner.Value.StartsWith("$transformer."+fixture.Owner.Value+".",StringComparison.Ordinal)).ToList();
            var voltageVector=magnetic.Windings.SelectMany(w=>new[] {w.TerminalVolts,0.0}).ToArray();
            double matrixEnergy=new TransformerCapacitanceMatrix(construction).Energy(voltageVector);
            double branchEnergy=terminal.Where(s=>s.Kind==ElementKind.Capacitor).Sum(s=>s.StoredEnergyJoules);
            if(Math.Abs(matrixEnergy-branchEnergy)>1e-18+1e-8*matrixEnergy) throw new ArgumentException("Transformer accepted terminal capacitances disagree with the full energy matrix.");
            var loss=terminal.Single(s=>s.Owner==TransformerTerminalNetwork.Id(fixture.Owner,"core-loss"));
            return new TransformerFixtureSample {
                Rectifier=fixture.Rectifier?.Inspect(accepted),Seconds=accepted.Time.Last(),Windings=magnetic.Windings,CoreFluxDensityTesla=density,SharedMagneticJoules=magnetic.SharedFieldEnergyJoules,
                CopperWatts=magnetic.CopperDissipationWatts,TerminalCoreLossWatts=loss.AbsorbedPowerWatts,ElectricFieldJoules=terminal.Where(s=>s.Kind==ElementKind.Capacitor).Sum(s=>s.StoredEnergyJoules),
                MaximumFluxEquationResidual=witness?.MaximumFluxEquationResidual,MagneticMethodDefectJoules=witness?.NumericalStorageDefectJoules,
                MagneticDefectIdentityResidual=witness?.DefectIdentityResidualJoules
            };
        }
    }
}
