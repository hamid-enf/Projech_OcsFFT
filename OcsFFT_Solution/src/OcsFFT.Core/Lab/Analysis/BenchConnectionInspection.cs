using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum BenchConnectionSeverity { Information, Warning, Error }

    public sealed class BenchConnectionFinding
    {
        public BenchConnectionSeverity Severity { get; }
        public string Object { get; }
        public string Detail { get; }
        public string Action { get; }
        internal BenchConnectionFinding(BenchConnectionSeverity severity,string owner,string detail,string action)
        {
            Severity=severity;
            Object=owner;
            Detail=detail;
            Action=action;
        }
    }

    /// <summary>Immutable, source-document-only inspection. No solver call,
    /// state advance, acquisition or inference of voltage from wire colour.</summary>
    public sealed class BenchConnectionReport
    {
        public IReadOnlyList<BenchConnectionFinding> Findings { get; }
        public int Errors { get; }
        public int Warnings { get; }
        public string Summary { get; }
        internal BenchConnectionReport(List<BenchConnectionFinding> findings)
        {
            Findings=Array.AsReadOnly(findings.ToArray());
            foreach(var finding in findings)
            {
                if(finding.Severity==BenchConnectionSeverity.Error) Errors++;
                if(finding.Severity==BenchConnectionSeverity.Warning) Warnings++;
            }
            Summary=Errors+" connection error(s), "+Warnings+" warning(s). Static document inspection only; not compilation, convergence, waveform, accuracy or readiness evidence.";
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine("BENCH CONNECTION INSPECTION");
            text.AppendLine(Summary);
            text.AppendLine("Continuity below means only assigned logical nets, breadboard strips and explicit jumpers. It is not zero resistance or a solved voltage. Components, source impedance, receiver loading and earth bonds are not collapsed into continuity.");
            foreach(var finding in Findings)
            {
                text.AppendLine();
                text.Append('[').Append(finding.Severity).Append("] ").AppendLine(finding.Object);
                text.AppendLine(finding.Detail);
                if(!string.IsNullOrEmpty(finding.Action)) text.Append("Next: ").AppendLine(finding.Action);
            }
            return text.ToString();
        }
    }

    public static class BenchConnectionInspection
    {
        public static BenchConnectionReport Inspect(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            var inspection=new Inspection(project);
            inspection.Run();
            return inspection.Report();
        }

        private sealed class Inspection
        {
            private readonly LabProject _project;
            private readonly List<BenchConnectionFinding> _findings=new List<BenchConnectionFinding>();
            private readonly Dictionary<string,string> _parents=new Dictionary<string,string>(StringComparer.Ordinal);
            private readonly Dictionary<BreadboardContactLocation,string> _owners=new Dictionary<BreadboardContactLocation,string>();
            private int _activeOutputs;
            internal Inspection(LabProject project) { _project=project; }
            internal BenchConnectionReport Report() { return new BenchConnectionReport(_findings); }
            private void Add(BenchConnectionSeverity severity,string owner,string detail,string action="")
            {
                _findings.Add(new BenchConnectionFinding(severity,owner,detail,action));
            }
            private string Root(string key)
            {
                if(!_parents.TryGetValue(key,out var parent))
                {
                    _parents.Add(key,key);
                    return key;
                }
                string root=parent;
                while(_parents[root]!=root) root=_parents[root];
                while(parent!=root)
                {
                    _parents[key]=root;
                    key=parent;
                    parent=_parents[key];
                }
                return root;
            }
            private void Join(string a,string b)
            {
                a=Root(a);
                b=Root(b);
                if(a!=b) _parents[b]=a;
            }
            private string Copper(BreadboardContactLocation hole)
            {
                // Delimited length-prefixed board identity prevents custom
                // identifiers containing dots from aliasing another board.
                string board=hole.BoardId.Value;
                BreadboardInstance instance;
                if(!_project.Breadboards.TryGet(hole.BoardId,out instance)) return null;
                string strip=instance.ElectricalProfile.EffectiveStripId(hole).Value;
                return "copper:"+board.Length+":"+board+":"+strip;
            }
            private static string Logical(NetId net) { return "net:"+net.Value; }
            private bool Location(BreadboardContactLocation hole,string owner)
            {
                BreadboardInstance board;
                double x,y;
                if(!_project.Breadboards.TryGet(hole.BoardId,out board)
                    ||!board.Definition.TryGetHolePosition(hole,out x,out y))
                {
                    Add(BenchConnectionSeverity.Error,owner,"Physical endpoint does not identify a hole: "+hole,"Reconnect it to an existing board hole.");
                    return false;
                }
                if(_owners.TryGetValue(hole,out var previous))
                {
                    Add(BenchConnectionSeverity.Error,owner,"Hole "+hole+" is already occupied by "+previous+".","Move one endpoint to a free hole on the intended strip.");
                    return false;
                }
                _owners.Add(hole,owner);
                Root(Copper(hole));
                return true;
            }
            private bool Same(BreadboardContactLocation? a,BreadboardContactLocation? b)
            {
                if(!a.HasValue||!b.HasValue) return false;
                string first=Copper(a.Value),second=Copper(b.Value);
                return first!=null&&second!=null&&Root(first)==Root(second);
            }
            internal void Run()
            {
                if(_project.Graph==null||_project.Breadboards==null||_project.BreadboardSeats==null)
                {
                    Add(BenchConnectionSeverity.Error,"document","Graph, board workspace or seating map is missing.","Restore a valid project before checking instruments.");
                    return;
                }
                foreach(var problem in _project.Graph.Validate())
                {
                    // A bench may intentionally acquire its numerical datum
                    // from a connected instrument rather than a graph marker.
                    if(problem.Detail!=null&&problem.Detail.StartsWith("no ground net",StringComparison.Ordinal)) continue;
                    Add(problem.Severity=="error"?BenchConnectionSeverity.Error:BenchConnectionSeverity.Warning,
                        problem.Object,problem.Detail,problem.Remedy);
                }
                foreach(var net in _project.Graph.Nets) Root(Logical(net.Id));
                foreach(var seat in _project.BreadboardSeats.Seats)
                {
                    if(!Location(seat.Location,seat.Pin.ToString())) continue;
                    NetId net=_project.Graph.NetOf(seat.Pin);
                    if(net.IsEmpty)
                        Add(BenchConnectionSeverity.Error,seat.Pin.ToString(),"Seated lead has no logical terminal net.","Reinsert or reconnect the lead; drawing a body is not electrical connectivity.");
                    else Join(Logical(net),Copper(seat.Location));
                }
                foreach(var jumper in _project.Breadboards.Jumpers)
                {
                    bool start=Location(jumper.Start,jumper.Id+" start");
                    bool end=Location(jumper.End,jumper.Id+" end");
                    if(start&&end) Join(Copper(jumper.Start),Copper(jumper.End));
                }
                Parts();
                Supplies();
                Generators();
                Scope();
                if(_activeOutputs==0)
                    Add(BenchConnectionSeverity.Warning,"drive","No fully connected enabled bench source output was found.","Enable/connect a PSU or generator, or intentionally use a graph source or a source-free stored-energy experiment. Graph sources are not counted here.");
                Add(BenchConnectionSeverity.Information,"reference",_project.Graph.Ground==null
                    ?"No explicit graph ground. The compiler may select an instrument return/independent-island numerical datum; no earth bond is inferred."
                    :"Explicit graph reference: "+_project.Graph.Ground.Id+". A reference is a voltage datum, not a wire to every instrument return.");
            }
            private void Parts()
            {
                foreach(var part in _project.Graph.Components)
                {
                    var template=PartLibrary.Find(part.Definition);
                    if(template==null||template.Pins.Count!=2) continue;
                    var first=PinId.Of(part.Id,template.Pins[0].Name);
                    var second=PinId.Of(part.Id,template.Pins[1].Name);
                    BreadboardContactLocation a,b;
                    bool seatedA=_project.BreadboardSeats.TryGet(first,out a);
                    bool seatedB=_project.BreadboardSeats.TryGet(second,out b);
                    if(seatedA!=seatedB)
                        Add(BenchConnectionSeverity.Warning,part.Id.ToString(),"Only one lead is physically seated. A logical connection elsewhere may exist; no missing wire is invented.","Inspect both lead holes and intended logical wiring.");
                    if(seatedA&&seatedB&&Same(a,b))
                        Add(BenchConnectionSeverity.Warning,part.Id.ToString(),"Both leads share strip/jumper continuity outside the part. The component may be bypassed; finite copper resistance still exists.","Inspect jumper endpoints and strip segmentation before expecting a component voltage.");
                    PartValue value;
                    if(_project.Values==null||!_project.Values.TryGet(part.Id,out value))
                        Add(BenchConnectionSeverity.Warning,part.Id.ToString(),"No saved component value; the circuit builder may use a library default.","Set and save the intended value before a quantitative comparison.");
                    if(!seatedA&&!seatedB)
                        Add(BenchConnectionSeverity.Information,part.Id.ToString(),"Not physically seated. Any logical graph connections remain independent of the rendered position.");
                }
            }
            private void Output(string owner,bool enabled,BreadboardContactLocation? positive,BreadboardContactLocation? negative)
            {
                bool p=positive.HasValue,n=negative.HasValue;
                if(p) Location(positive.Value,owner+" +");
                if(n) Location(negative.Value,owner+" −");
                if(p!=n)
                    Add(BenchConnectionSeverity.Warning,owner,"Only one output lead is connected.","Connect both + and − to the intended physical nodes; a ground colour does not provide a return.");
                if(enabled&&(!p||!n))
                    Add(BenchConnectionSeverity.Warning,owner,"Output is enabled in settings but has no complete two-lead connection.","Connect the missing endpoint or switch this output off.");
                if(enabled&&p&&n) _activeOutputs++;
                if(p&&n&&Same(positive,negative))
                    Add(BenchConnectionSeverity.Warning,owner,"Both output tips share strip/jumper continuity: a possible near-short through finite copper/jumper resistance.","Inspect the actual path. Current-limit/protection outcomes require a solve, not this continuity inspection.");
                if(p&&n)
                    Add(BenchConnectionSeverity.Information,owner,(enabled?"Enabled":"OFF")+" · + "+positive+" · − "+negative+". OFF is an output model, not deletion of connected hardware.");
            }
            private void Supplies()
            {
                if(_project.DcSupply==null) return;
                foreach(var channel in _project.DcSupply.Channels)
                {
                    string owner="PSU CH"+channel.Number;
                    Output(owner,channel.Settings.Enabled,channel.Positive,channel.Negative);
                    if(!channel.Connected) continue;
                    Add(BenchConnectionSeverity.Information,owner,
                        "Set "+Number(channel.Settings.Voltage)+" V / limit "+Number(channel.Settings.CurrentLimit)+" A; Rout "+Number(channel.Settings.OutputResistance)+" ohm. Setpoints are not measured readbacks.");
                    if(channel.Settings.BondNegativeToGround)
                        Add(BenchConnectionSeverity.Warning,owner,"Negative-to-ground bond is explicitly enabled.","Check other supply, generator and scope returns before solving; numerical datum selection alone does not create this bond.");
                }
            }
            private void Generators()
            {
                if(_project.Generator==null) return;
                foreach(var channel in _project.Generator.Channels)
                {
                    string owner="Generator CH"+channel.Number;
                    Output(owner,channel.Settings.Enabled,channel.Positive,channel.Negative);
                    if(!channel.Connected) continue;
                    var settings=channel.Settings;
                    Add(BenchConnectionSeverity.Information,owner,settings.Waveform+" / "+settings.Mode+" · "+Number(settings.FrequencyHz)+" Hz · "+Number(settings.AmplitudeVpp)+" Vpp ("+settings.LoadDisplay+") · Rout "+Number(settings.OutputResistance)+" ohm. Loaded amplitude requires the solved network.");
                    if(settings.BondNegative)
                        Add(BenchConnectionSeverity.Warning,owner,"Return-to-ground bond is explicitly enabled.","Inspect the combined return topology; an independent output is not automatically isolated after bonding.");
                }
            }
            private void Scope()
            {
                var scope=_project.Scope;
                if(scope==null) return;
                int connected=0;
                var returns=new List<BreadboardContactLocation>();
                foreach(var channel in scope.Channels)
                {
                    string owner="Scope CH"+channel.Number;
                    bool tip=channel.Tip.HasValue,ground=channel.Ground.HasValue;
                    if(tip) Location(channel.Tip.Value,owner+" tip");
                    if(ground)
                    {
                        Location(channel.Ground.Value,owner+" return");
                        returns.Add(channel.Ground.Value);
                    }
                    if(!channel.Settings.Enabled)
                    {
                        if(tip||ground) Add(BenchConnectionSeverity.Information,owner,"Channel display is disabled but attached input/return hardware can still load or join the circuit.");
                        continue;
                    }
                    if(!tip)
                    {
                        Add(BenchConnectionSeverity.Information,owner,"Enabled channel has no tip.","Attach a tip or disable the unused channel to reduce confusion.");
                        continue;
                    }
                    connected++;
                    if(scope.InputTopology==ScopeInputTopology.IsolatedPairs&&!ground)
                        Add(BenchConnectionSeverity.Warning,owner,"Isolated-pair channel has a tip but no return.","Connect this channel's own return; another channel return is not substituted.");
                    if(Same(channel.Tip,channel.Ground))
                        Add(BenchConnectionSeverity.Warning,owner,"Tip and return share strip/jumper continuity. A near-flat differential reading may be expected, not a missing waveform bug.","Move the tip to the intended signal node if this is unintended.");
                    if(channel.Settings.Coupling==ScopeCoupling.GND)
                        Add(BenchConnectionSeverity.Warning,owner,"GND coupling intentionally displays a receiver baseline instead of the input signal.","Choose DC for DC levels/transients; AC removes DC and introduces receiver settling.");
                    if(channel.Settings.Coupling==ScopeCoupling.AC)
                        Add(BenchConnectionSeverity.Information,owner,"AC coupling removes DC and has its own settling. A flat DC result here is not proof the circuit is unpowered.");
                    Add(BenchConnectionSeverity.Information,owner,"Tip "+channel.Tip+" · return "+(ground?channel.Ground.ToString():"shared/absent")+" · ×"+channel.Settings.ProbeFactor+" · Rin "+Number(channel.Settings.InputResistanceOhms)+" ohm / Cin "+Number(channel.Settings.InputCapacitanceFarads)+" F.");
                }
                if(connected>0&&!scope.HasRequiredReturns)
                    Add(BenchConnectionSeverity.Warning,"scope","Connected enabled tips do not have the required return topology.","Connect the shared common or every isolated-pair return before acquiring.");
                if(scope.InputTopology==ScopeInputTopology.SharedCommon&&returns.Count>1)
                {
                    bool different=false;
                    for(int i=1;i<returns.Count;i++) different|=!Same(returns[0],returns[i]);
                    if(different)
                        Add(BenchConnectionSeverity.Warning,"scope common","Shared-common ground clips occupy different strip/jumper regions. The actual scope common will join these regions through its modeled return network.","Confirm this deliberate connection is safe/intended; use isolated pairs if genuinely independent differential inputs are required.");
                }
                Add(BenchConnectionSeverity.Information,"scope acquisition",scope.Settings.Mode+" · "+Number(scope.Settings.SecondsPerDivision)+" s/div · sample request "+Number(scope.Settings.StepSeconds)+" s. This inspection does not certify raw-history coverage or trigger occurrence.");
            }
            private static string Number(double value) { return value.ToString("G9",CultureInfo.InvariantCulture); }
        }
    }
}
