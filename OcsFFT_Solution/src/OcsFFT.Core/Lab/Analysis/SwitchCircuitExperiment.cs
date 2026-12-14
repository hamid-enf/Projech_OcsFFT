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
    public enum SwitchExperimentLoad { ResistorCapacitor, ResistorInductor }
    public sealed class SwitchExperimentSettings
    {
        public SwitchExperimentLoad Load { get; }
        public double SupplyVolts { get; }
        public double SourceResistance { get; }
        public double LoadResistance { get; }
        public double StorageValue { get; }
        public double BleederResistance { get; }
        public double AmbientCelsius { get; }
        public double StepSeconds { get; }
        public double DurationSeconds { get; }
        public IntegrationMethod Method { get; }
        public SwitchExperimentSettings(SwitchExperimentLoad load,double supplyVolts,double sourceResistance,double loadResistance,double storageValue,
            double bleederResistance,double ambientCelsius,double stepSeconds,double durationSeconds,IntegrationMethod method)
        {
            SwitchModelRules.Enum(load);
            SwitchModelRules.Enum(method);
            SwitchModelRules.Finite(supplyVolts,"supply voltage",-1000,1000);
            SwitchModelRules.Finite(sourceResistance,"source resistance",1e-4,1e6);
            SwitchModelRules.Finite(loadResistance,"load resistance",1e-4,1e9);
            SwitchModelRules.Finite(storageValue,"C or L",1e-12,1000);
            SwitchModelRules.Finite(bleederResistance,"storage bleeder",1e-4,1e12);
            SwitchModelRules.Finite(ambientCelsius,"imposed ambient",-200,1000);
            SwitchModelRules.Finite(stepSeconds,"maximum integration step",1e-9,1);
            SwitchModelRules.Finite(durationSeconds,"duration",stepSeconds,60);
            if(Math.Ceiling(durationSeconds/stepSeconds)>18000)
                throw new ArgumentException("Switch experiment supports at most 18000 nominal steps plus exact event boundaries.");
            Load=load;
            SupplyVolts=supplyVolts;
            SourceResistance=sourceResistance;
            LoadResistance=loadResistance;
            StorageValue=storageValue;
            BleederResistance=bleederResistance;
            AmbientCelsius=ambientCelsius;
            StepSeconds=stepSeconds;
            DurationSeconds=durationSeconds;
            Method=method;
        }
    }
    public sealed class SwitchCircuitContactBinding
    {
        public string RouteId { get; }
        public ComponentInstanceId Primitive { get; }
        public ComponentInstanceId StoragePrimitive { get; }
        public NetId Common { get; }
        public NetId Throw { get; }
        public SwitchCircuitContactBinding(string routeId,ComponentInstanceId primitive,ComponentInstanceId storagePrimitive,NetId common,NetId contactThrow)
        {
            RouteId=routeId;
            Primitive=primitive;
            StoragePrimitive=storagePrimitive;
            Common=common;
            Throw=contactThrow;
        }
    }
    public sealed class SwitchCircuitCompilation
    {
        public SwitchActuationPlan Plan { get; }
        public SwitchExperimentSettings Settings { get; }
        public CircuitGraph Graph { get; }
        public IReadOnlyList<LabElement> Elements { get; }
        public IReadOnlyList<TransientScheduledChange> Changes { get; }
        public IReadOnlyList<SwitchCircuitContactBinding> Contacts { get; }
        public ComponentInstanceId SourceId { get; }
        public SwitchCircuitCompilation(SwitchActuationPlan plan,SwitchExperimentSettings settings)
        {
            Plan=plan??throw new ArgumentNullException(nameof(plan));
            Settings=settings??throw new ArgumentNullException(nameof(settings));
            if(plan.EndSeconds>=settings.DurationSeconds) throw new ArgumentException("Experiment must continue beyond all mechanical/contact settling boundaries.");
            new SwitchPlanAudit(plan,settings.DurationSeconds);
            plan.Model.Resistance(true,settings.AmbientCelsius);
            plan.Model.Resistance(false,settings.AmbientCelsius);
            var graph=new CircuitGraph();
            var ground=new NetId("switch-experiment.ground");
            var supply=new NetId("switch-experiment.supply");
            graph.AddNet(ground,true);
            graph.AddNet(supply,false);
            var elements=new List<LabElement>();
            var bindings=new List<SwitchCircuitContactBinding>();
            SourceId=new ComponentInstanceId("switch-experiment.source");
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit connected switch characterization circuit; not a manufacturer ratings test or thermal/arc qualification");
            var voltage=ParameterSpec.Exact("V","V",settings.SupplyVolts,provenance);
            var sourceR=ParameterSpec.Exact("Rs","ohm",settings.SourceResistance,provenance);
            elements.Add(new LabElement(SourceId,ElementKind.VoltageSource,supply,ground,null,voltage,sourceR));
            foreach(var route in plan.Model.Routes)
            {
                var contactNet=new NetId("switch-experiment."+route.Id+".throw");
                var storageNet=new NetId("switch-experiment."+route.Id+".storage");
                graph.AddNet(contactNet,false);
                graph.AddNet(storageNet,false);
                var contactId=new ComponentInstanceId("switch-contact."+route.Id);
                var storageId=new ComponentInstanceId("switch-storage."+route.Id);
                var binding=new SwitchCircuitContactBinding(route.Id,contactId,storageId,supply,contactNet);
                bindings.Add(binding);
                bool initiallyClosed=route.ClosedAt(plan.Model.RestPosition);
                elements.Add(ContactElement(binding,initiallyClosed));
                elements.Add(new LabElement(new ComponentInstanceId("switch-load."+route.Id),ElementKind.Resistor,contactNet,storageNet,
                    ParameterSpec.Exact("Rload","ohm",settings.LoadResistance,provenance)));
                bool capacitive=settings.Load==SwitchExperimentLoad.ResistorCapacitor;
                elements.Add(new LabElement(storageId,capacitive?ElementKind.Capacitor:ElementKind.Inductor,storageNet,ground,
                    ParameterSpec.Exact(capacitive?"C":"L",capacitive?"F":"H",settings.StorageValue,provenance)));
                elements.Add(new LabElement(new ComponentInstanceId("switch-bleeder."+route.Id),ElementKind.Resistor,storageNet,ground,
                    ParameterSpec.Exact("Rbleed","ohm",settings.BleederResistance,provenance)));
            }
            var changes=new List<TransientScheduledChange>();
            foreach(var edge in plan.Edges)
            {
                var binding=bindings.Single(b=>b.RouteId==edge.RouteId);
                changes.Add(new TransientScheduledChange("switch-event."+edge.Id,edge.Seconds,ContactElement(binding,edge.ClosedAfter),
                    "Explicit "+(edge.IsBounce?"bounce":"transfer")+" contact "+edge.RouteId+" -> "+(edge.ClosedAfter?"closed":"finite-open")));
            }
            int dimension=graph.Nets.Count+elements.Count(e=>e.Kind==ElementKind.VoltageSource||e.Kind==ElementKind.Inductor);
            double estimatedSteps=Math.Ceiling(settings.DurationSeconds/settings.StepSeconds)+changes.Count+1;
            if(dimension>100||estimatedSteps*dimension*dimension*dimension>1.5e8)
                throw new ArgumentException("Connected switch experiment exceeds the bounded dense-solver workload; reduce poles/throws/duration or increase step size.");
            Graph=graph;
            Elements=elements.AsReadOnly();
            Contacts=bindings.AsReadOnly();
            Changes=changes.AsReadOnly();
            HistoryCapacity();
        }
        private LabElement ContactElement(SwitchCircuitContactBinding binding,bool closed)
        {
            double resistance=Plan.Model.Resistance(closed,Settings.AmbientCelsius);
            var p=ParameterSpec.Exact("Rcontact","ohm",resistance,new Provenance(SourceKind.UserDefined,
                "Explicit switch contact state and imposed ambient, from retained contact plan; no ideal topology replacement"));
            return new LabElement(binding.Primitive,ElementKind.Resistor,binding.Common,binding.Throw,p);
        }
        private int HistoryCapacity()
        {
            int capacity=checked((int)Math.Ceiling(Settings.DurationSeconds/Settings.StepSeconds)+Changes.Select(c=>c.TimeSeconds).Distinct().Count()+3);
            if(capacity>20001||capacity*(long)Elements.Count>2000000)
                throw new ArgumentException("Switch history exceeds the solver sample/element budget; reduce topology or duration.");
            return Math.Max(2,capacity);
        }
        public TransientSession CreateSession()
        {
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>> {{SourceId,t=>Settings.SupplyVolts}};
            var session=new TransientSession(Elements.ToList(),Graph,drives,Settings.StepSeconds,Settings.DurationSeconds,Settings.Method,null,HistoryCapacity());
            if(Changes.Count>0) session.ScheduleChanges(Changes);
            return session;
        }
        public SwitchCircuitRun Run(CancellationToken cancellation=default(CancellationToken))
        {
            var session=CreateSession();
            session.Play();
            while(session.State==SimulationRunState.Running)
            {
                cancellation.ThrowIfCancellationRequested();
                session.Advance(256,cancellation);
            }
            if(session.State!=SimulationRunState.Completed)
                throw new InvalidOperationException("Switch experiment did not complete: "+session.State);
            return new SwitchCircuitRun(this,session.Snapshot());
        }
    }
    public sealed class SwitchCircuitSample
    {
        public double Seconds { get; internal set; }
        public string RouteId { get; internal set; }
        public bool Closed { get; internal set; }
        public double ResistanceOhms { get; internal set; }
        public double ContactVolts { get; internal set; }
        public double CompatibleContactAmps { get; internal set; }
        public double CompatibleContactWatts { get; internal set; }
        public double StorageVolts { get; internal set; }
        public double ActuatorPosition { get; internal set; }
    }
    public sealed class SwitchCircuitRun
    {
        public SwitchCircuitCompilation Compilation { get; }
        public TransientResult Accepted { get; }
        public IReadOnlyList<SwitchCircuitSample> Samples { get; }
        public IReadOnlyList<SwitchAcceptedContact> EndpointContacts { get; }
        public SwitchCircuitRun(SwitchCircuitCompilation compilation,TransientResult accepted)
        {
            Compilation=compilation??throw new ArgumentNullException(nameof(compilation));
            Accepted=accepted??throw new ArgumentNullException(nameof(accepted));
            if(!accepted.Ok) throw new InvalidOperationException("Switch circuit solve refused: "+accepted.FailureDetail);
            if(accepted.Time==null||accepted.Time.Length==0) throw new ArgumentException("Accepted switch run has no physical time publication.");
            if(!accepted.RetainsEveryAcceptedStep||accepted.Time[0]!=0||accepted.Time[accepted.Time.Length-1]!=compilation.Settings.DurationSeconds)
                throw new ArgumentException("Switch evidence requires the full accepted history from initialization through the requested endpoint.");
            var samples=new List<SwitchCircuitSample>();
            foreach(var binding in compilation.Contacts)
            {
                var contact=accepted.Voltage(binding.Primitive);
                var storage=accepted.Voltage(binding.StoragePrimitive);
                if(contact.Length!=accepted.Time.Length||storage.Length!=accepted.Time.Length)
                    throw new ArgumentException("Switch circuit trace lengths do not match accepted physical time history.");
                int pole=compilation.Plan.Model.Routes.Single(r=>r.Id==binding.RouteId).Pole;
                for(int i=0;i<accepted.Time.Length;i++)
                {
                    double time=accepted.Time[i];
                    bool closed=compilation.Plan.ClosedAt(binding.RouteId,time);
                    double resistance=compilation.Plan.Model.Resistance(closed,compilation.Settings.AmbientCelsius);
                    double current=contact[i]/resistance;
                    double power=contact[i]*current;
                    if(!double.IsFinite(current)||!double.IsFinite(power)||power<0) throw new ArgumentException("Switch trace constitutive arithmetic is invalid.");
                    samples.Add(new SwitchCircuitSample {
                        Seconds=time,RouteId=binding.RouteId,Closed=closed,ResistanceOhms=resistance,ContactVolts=contact[i],
                        CompatibleContactAmps=current,CompatibleContactWatts=power,StorageVolts=storage[i],ActuatorPosition=compilation.Plan.PositionAt(pole,time)
                    });
                }
            }
            Samples=samples.OrderBy(s=>s.Seconds).ThenBy(s=>s.RouteId,StringComparer.Ordinal).ToList().AsReadOnly();
            EndpointContacts=SwitchAcceptedContact.Inspect(compilation,accepted);
        }
        public string Report()
        {
            var text=new StringBuilder(Compilation.Plan.Model.Describe());
            text.AppendLine("CONNECTED FINITE-CONTACT SWITCH CHARACTERIZATION CIRCUIT");
            text.AppendLine("Every retained throw has an explicit series load R, a C or L to ground and a parallel bleeder. Pole commons share the explicitly supplied source. This is an isolated workbench circuit, not the user's project or a manufacturer test fixture.");
            text.Append("Accepted samples ").Append(Accepted.Time.Length).Append("; event receipts ").Append(Accepted.ScheduledEventReceipts.Length).Append("; pending changes ").Append(Accepted.PendingScheduledChanges).AppendLine();
            text.Append("Source-delivered energy ").Append(N(Accepted.EnergySupplied)).Append(" J; all-resistor dissipation ").Append(N(Accepted.EnergyDissipated)).Append(" J; final storage ").Append(N(Accepted.EnergyStored)).AppendLine(" J");
            text.Append("Initial storage ").Append(N(Accepted.InitialEnergyStored)).Append(" J; solver energy imbalance ").Append(N(Accepted.EnergyImbalance)).AppendLine(" J");
            text.AppendLine("These are the existing solver's ledger values, not an invented per-contact wear or arc-energy integral. Trace contact I=V/R is constitutively reconstructed under the scheduled left-sided law; endpoint contacts are independently checked against actual accepted branch publications.");
            text.AppendLine("At an exact event boundary the sample is left-sided; a receipt identifies the first later accepted sample using the replacement law. Capacitor voltage and inductor current remain solver states, not reinitialized switch values.");
            foreach(var endpoint in EndpointContacts) text.AppendLine(endpoint.Describe());
            text.AppendLine(new SwitchTraceMetrics(this).Report());
            return text.ToString();
        }
        public string SamplesCsv()
        {
            var text=new StringBuilder("# Connected workbench circuit, not a project run. Left-sided event boundary samples. Contact I/P reconstructed from accepted V and retained scheduled R.\ntime_s,route,closed,R_ohm,contact_V,compatible_contact_A,compatible_contact_W,storage_V,actuator_position\n");
            foreach(var s in Samples)
                text.Append(N(s.Seconds)).Append(',').Append(s.RouteId).Append(',').Append(s.Closed?"true":"false").Append(',').Append(N(s.ResistanceOhms)).Append(',')
                    .Append(N(s.ContactVolts)).Append(',').Append(N(s.CompatibleContactAmps)).Append(',').Append(N(s.CompatibleContactWatts)).Append(',').Append(N(s.StorageVolts)).Append(',').Append(N(s.ActuatorPosition)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
