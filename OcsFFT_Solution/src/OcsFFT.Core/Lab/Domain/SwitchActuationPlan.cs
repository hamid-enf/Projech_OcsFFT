using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum SwitchCommandKind { Press, Release, Select, Reset, MagneticField }
    public sealed class SwitchActuationCommand
    {
        public string Id { get; }
        public double Seconds { get; }
        public SwitchCommandKind Kind { get; }
        public int Position { get; }
        public int? Pole { get; }
        public double FieldTesla { get; }
        public SwitchActuationCommand(string id,double seconds,SwitchCommandKind kind,int position=0,int? pole=null,double fieldTesla=0)
        {
            SwitchModelRules.Id(id);
            SwitchModelRules.Enum(kind);
            SwitchModelRules.Finite(seconds,"command time",double.Epsilon,1e6);
            SwitchModelRules.Finite(fieldTesla,"field",-10,10);
            if(position<0||position>15||pole.HasValue&&(pole<0||pole>7)) throw new ArgumentException("Command position/pole is outside bounded support.");
            if(kind!=SwitchCommandKind.Select&&(position!=0||pole.HasValue)) throw new ArgumentException("Only selector commands carry explicit position/pole.");
            if(kind!=SwitchCommandKind.MagneticField&&fieldTesla!=0) throw new ArgumentException("Only field commands carry a magnetic field.");
            Id=id;
            Seconds=seconds;
            Kind=kind;
            Position=position;
            Pole=pole;
            FieldTesla=fieldTesla;
        }
    }
    public sealed class SwitchBouncePattern
    {
        public IReadOnlyList<double> NormalizedToggleTimes { get; }
        public SwitchBouncePattern(IEnumerable<double> normalizedToggleTimes)
        {
            var values=InstrumentedInputs.Bounded(normalizedToggleTimes,32,nameof(normalizedToggleTimes)).ToList();
            if(values.Count>32) throw new ArgumentException("Bounce pattern supports at most 32 explicit toggles per edge.");
            double prior=0;
            foreach(double value in values)
            {
                if(!double.IsFinite(value)||value<=prior||value>=1) throw new ArgumentException("Bounce toggles must be strictly ordered normalized times inside (0,1).");
                prior=value;
            }
            NormalizedToggleTimes=values.AsReadOnly();
        }
    }
    public sealed class SwitchContactEdge
    {
        public string Id { get; }
        public string CommandId { get; }
        public string RouteId { get; }
        public double Seconds { get; }
        public bool ClosedAfter { get; }
        public bool IsBounce { get; }
        public SwitchContactEdge(string id,string commandId,string routeId,double seconds,bool closedAfter,bool isBounce)
        {
            SwitchModelRules.Id(id);
            SwitchModelRules.Id(commandId);
            SwitchModelRules.Id(routeId);
            SwitchModelRules.Finite(seconds,"contact edge time",double.Epsilon,1e6);
            Id=id;
            CommandId=commandId;
            RouteId=routeId;
            Seconds=seconds;
            ClosedAfter=closedAfter;
            IsBounce=isBounce;
        }
    }
    public sealed class SwitchMotionInterval
    {
        public string CommandId { get; internal set; }
        public double StartSeconds { get; internal set; }
        public double EndSeconds { get; internal set; }
        public double SettledSeconds { get; internal set; }
        public int Pole { get; internal set; }
        public int FromPosition { get; internal set; }
        public int ToPosition { get; internal set; }
        public double PositionAt(double seconds)
        {
            SwitchModelRules.Finite(seconds,"motion sample time",0,1e6);
            if(seconds<=StartSeconds) return FromPosition;
            if(seconds>=EndSeconds||EndSeconds==StartSeconds) return ToPosition;
            double t=(seconds-StartSeconds)/(EndSeconds-StartSeconds);
            double blend=t*t*(3-2*t);
            return FromPosition+(ToPosition-FromPosition)*blend;
        }
    }
    public sealed class SwitchActuationReceipt
    {
        public string Id { get; internal set; }
        public double Seconds { get; internal set; }
        public bool ChangesPosition { get; internal set; }
        public string Interpretation { get; internal set; }
    }
    public sealed class SwitchActuationPlan
    {
        public ContactSwitchModel Model { get; }
        public SwitchBouncePattern Bounce { get; }
        public IReadOnlyList<SwitchActuationCommand> Commands { get; }
        public IReadOnlyList<SwitchContactEdge> Edges { get; }
        public IReadOnlyList<SwitchMotionInterval> Motions { get; }
        public IReadOnlyList<SwitchActuationReceipt> Receipts { get; }
        public double EndSeconds { get; }
        public SwitchActuationPlan(ContactSwitchModel model,SwitchBouncePattern bounce,IEnumerable<SwitchActuationCommand> commands)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            Bounce=bounce??throw new ArgumentNullException(nameof(bounce));
            var commandList=InstrumentedInputs.Bounded(commands,256,nameof(commands)).ToList();
            if(commandList.Count>256||commandList.Any(c=>c==null)||commandList.Select(c=>c.Id).Distinct().Count()!=commandList.Count)
                throw new ArgumentException("Plan requires at most 256 unique nonnull commands.");
            for(int i=1;i<commandList.Count;i++)
                if(commandList[i].Seconds<=commandList[i-1].Seconds) throw new ArgumentException("Commands must be explicitly ordered at distinct increasing physical times.");
            var edges=new List<SwitchContactEdge>();
            var motions=new List<SwitchMotionInterval>();
            var receipts=new List<SwitchActuationReceipt>();
            var positions=Enumerable.Repeat(model.RestPosition,model.PoleCount).ToArray();
            double ready=0;
            bool latch=false;
            bool fieldActive=false;
            bool pressed=false;
            foreach(var command in commandList)
            {
                if(command.Seconds<ready) throw new ArgumentException("Command overlaps preceding motion/contact settling. Shorter impulses need an explicit interruptible mechanics/bounce model.");
                var target=(int[])positions.Clone();
                var receipt=new SwitchActuationReceipt {Id=command.Id,Seconds=command.Seconds};
                switch(model.Action)
                {
                    case ContactSwitchAction.Momentary:
                        RequireKind(command,SwitchCommandKind.Press,SwitchCommandKind.Release);
                        pressed=command.Kind==SwitchCommandKind.Press;
                        SetAll(target,pressed?Other(model):model.RestPosition);
                        receipt.Interpretation=pressed?"Momentary actuator pressed":"Momentary actuator released to retained rest";
                        break;
                    case ContactSwitchAction.Maintained:
                        RequireKind(command,SwitchCommandKind.Select);
                        if(command.Pole.HasValue) throw new ArgumentException("Maintained gang selector changes all poles; independent pole selection requires a bank model.");
                        SetAll(target,command.Position);
                        receipt.Interpretation="Maintained selector explicitly positioned";
                        break;
                    case ContactSwitchAction.IndependentBank:
                        RequireKind(command,SwitchCommandKind.Select);
                        if(!command.Pole.HasValue||command.Pole.Value>=model.PoleCount) throw new ArgumentException("Bank selector requires an existing explicit pole.");
                        target[command.Pole.Value]=command.Position;
                        receipt.Interpretation="Independent bank actuator changes only its retained pole";
                        break;
                    case ContactSwitchAction.PushLatch:
                        RequireKind(command,SwitchCommandKind.Press,SwitchCommandKind.Release);
                        if(command.Kind==SwitchCommandKind.Press&&!pressed) latch=!latch;
                        pressed=command.Kind==SwitchCommandKind.Press;
                        SetAll(target,latch?Other(model):model.RestPosition);
                        receipt.Interpretation="Push latch toggles only on a new press; release does not reset its contacts";
                        break;
                    case ContactSwitchAction.EmergencyLatch:
                        RequireKind(command,SwitchCommandKind.Press,SwitchCommandKind.Release,SwitchCommandKind.Reset);
                        if(command.Kind==SwitchCommandKind.Press) latch=true;
                        if(command.Kind==SwitchCommandKind.Reset) latch=false;
                        SetAll(target,latch?Other(model):model.RestPosition);
                        receipt.Interpretation="Emergency-latch model needs an explicit reset; this is not a safety-certified stop chain";
                        break;
                    case ContactSwitchAction.MagneticHysteresis:
                        RequireKind(command,SwitchCommandKind.MagneticField);
                        double magnitude=Math.Abs(command.FieldTesla);
                        if(magnitude>=model["fieldOperateTesla"].Typ) fieldActive=true;
                        else if(magnitude<=model["fieldReleaseTesla"].Typ) fieldActive=false;
                        SetAll(target,fieldActive?Other(model):model.RestPosition);
                        receipt.Interpretation="Explicit uniform-field magnitude hysteresis; no magnet geometry or field extraction";
                        break;
                    default: throw new ArgumentException("Unsupported switch action.");
                }
                foreach(int position in target)
                    if(position<0||position>=model.PositionCount) throw new ArgumentException("Selected position is outside the actual retained topology.");
                for(int pole=0;pole<positions.Length;pole++)
                {
                    if(target[pole]==positions[pole]) continue;
                    receipt.ChangesPosition=true;
                    bool returning=target[pole]==model.RestPosition;
                    double delay=model[returning?"releaseDelay":"operateDelay"].Typ;
                    double delayed=TimeAfter(command.Seconds,delay);
                    double transferred=TimeAfter(delayed,model["transferSeconds"].Typ);
                    double settled=TimeAfter(transferred,model["bounceSeconds"].Typ);
                    double motionEnd=TimeAfter(command.Seconds,model["motionSeconds"].Typ);
                    ready=Math.Max(ready,Math.Max(settled,motionEnd));
                    motions.Add(new SwitchMotionInterval {
                        CommandId=command.Id,Pole=pole,StartSeconds=command.Seconds,EndSeconds=motionEnd,SettledSeconds=settled,
                        FromPosition=positions[pole],ToPosition=target[pole]
                    });
                    foreach(var route in model.Routes.Where(r=>r.Pole==pole))
                    {
                        bool prior=route.ClosedAt(positions[pole]),next=route.ClosedAt(target[pole]);
                        if(prior==next) continue;
                        bool late=model.Transfer==ContactTransfer.BreakBeforeMake?next:!next;
                        double start=late?transferred:delayed;
                        AddEdge(edges,command,route,start,next,false);
                        bool state=next;
                        if(model["bounceSeconds"].Typ>0)
                        {
                            foreach(double fraction in bounce.NormalizedToggleTimes)
                            {
                                state=!state;
                                double offset=fraction*model["bounceSeconds"].Typ;
                                if(offset==0) throw new ArgumentException("Positive bounce interval underflows physical clock precision.");
                                AddEdge(edges,command,route,TimeAfter(start,offset),state,true);
                            }
                            if(state!=next) AddEdge(edges,command,route,TimeAfter(start,model["bounceSeconds"].Typ),next,true);
                        }
                    }
                    positions[pole]=target[pole];
                }
                receipts.Add(receipt);
            }
            if(edges.Count>4096) throw new ArgumentException("Switch contact schedule exceeds solver's bounded event budget.");
            Commands=commandList.AsReadOnly();
            Edges=edges.OrderBy(e=>e.Seconds).ThenBy(e=>e.RouteId,StringComparer.Ordinal).ToList().AsReadOnly();
            Motions=motions.AsReadOnly();
            Receipts=receipts.AsReadOnly();
            EndSeconds=Math.Max(ready,commandList.LastOrDefault()?.Seconds??0);
        }
        private static double TimeAfter(double start,double duration)
        {
            double result=start+duration;
            if(!double.IsFinite(result)||result>1e6||duration>0&&result<=start)
                throw new ArgumentException("Switch interval exceeds physical clock support or cannot advance its represented time.");
            return result;
        }
        private static int Other(ContactSwitchModel model)
        {
            if(model.PositionCount!=2) throw new ArgumentException("Momentary/latching/field actions require exactly two mechanical positions.");
            return 1-model.RestPosition;
        }
        private static void SetAll(int[] positions,int target)
        {
            for(int i=0;i<positions.Length;i++) positions[i]=target;
        }
        private static void RequireKind(SwitchActuationCommand command,params SwitchCommandKind[] allowed)
        {
            if(!allowed.Contains(command.Kind)) throw new ArgumentException("Command kind is incompatible with retained actuator action: "+command.Id);
        }
        private static void AddEdge(List<SwitchContactEdge> edges,SwitchActuationCommand command,SwitchContactRoute route,double time,bool closed,bool bounce)
        {
            if(!double.IsFinite(time)||time<=command.Seconds&&time!=command.Seconds) throw new ArgumentException("Contact event time arithmetic failed.");
            var prior=edges.LastOrDefault(e=>e.RouteId==route.Id);
            if(prior!=null&&(prior.Seconds>=time||prior.ClosedAfter==closed))
                throw new ArgumentException("One route needs distinct increasing transition clocks and alternating contact states.");
            if(edges.Count>=4096) throw new ArgumentException("Switch contact schedule exceeds solver's bounded event budget.");
            edges.Add(new SwitchContactEdge("edge."+edges.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),command.Id,route.Id,time,closed,bounce));
        }
        public bool ClosedAt(string routeId,double seconds,bool rightSided=false)
        {
            SwitchModelRules.Finite(seconds,"contact sample time",0,1e6);
            var route=Model.Routes.SingleOrDefault(r=>r.Id==routeId)??throw new ArgumentException("Unknown contact route.");
            bool state=route.ClosedAt(Model.RestPosition);
            foreach(var edge in Edges)
            {
                if(edge.Seconds>seconds||edge.Seconds==seconds&&!rightSided) break;
                if(edge.RouteId==routeId) state=edge.ClosedAfter;
            }
            return state;
        }
        public double PositionAt(int pole,double seconds)
        {
            if(pole<0||pole>=Model.PoleCount) throw new ArgumentException("Unknown pole.");
            SwitchModelRules.Finite(seconds,"mechanical sample time",0,1e6);
            double position=Model.RestPosition;
            foreach(var motion in Motions.Where(m=>m.Pole==pole))
            {
                if(seconds<motion.StartSeconds) break;
                position=motion.PositionAt(seconds);
            }
            return position;
        }
    }
}
