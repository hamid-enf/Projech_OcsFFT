using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class LabStarterProject
    {
        public LabStarterCircuit Guide { get; }
        public LabProject Project { get; }
        public IReadOnlyList<string> Wiring { get; }
        internal LabStarterProject(LabStarterCircuit guide,LabProject project,List<string> wiring)
        {
            Guide=guide;
            Project=project;
            Wiring=Array.AsReadOnly(wiring.ToArray());
        }
    }

    /// <summary>Builds an isolated document before the window replaces any
    /// workspace. Every lead has its own terminal net/contact. Only modeled
    /// copper and jumpers connect these terminals, never coordinates or colour.</summary>
    public static class LabStarterProjectBuilder
    {
        public static LabStarterProject Create(LabStarterKind kind)
        {
            var guide=LabStarterCircuits.Find(kind);
            var builder=new PhysicalBuilder(guide);
            switch(kind)
            {
                case LabStarterKind.Divider:
                    builder.Part("r1","resistor.metal-film",1000,"input","output");
                    builder.Part("r2","resistor.metal-film",1000,"output","return");
                    builder.Supply(5,.1);
                    break;
                case LabStarterKind.RcCharge:
                    builder.Part("r1","resistor.metal-film",1000,"input","output");
                    builder.Part("c1","capacitor.ceramic.x7r",1e-6,"output","return");
                    builder.Supply(5,.1);
                    break;
                case LabStarterKind.RlCurrent:
                    builder.Part("r1","resistor.metal-film",100,"input","output");
                    builder.Part("l1","inductor.wirewound",.01,"output","return");
                    builder.Supply(5,.1);
                    break;
                case LabStarterKind.RlcRing:
                    builder.Part("r1","resistor.metal-film",10,"input","series");
                    builder.Part("l1","inductor.wirewound",.001,"series","output");
                    builder.Part("c1","capacitor.ceramic.x7r",1e-6,"output","return");
                    builder.Supply(1,.1);
                    break;
                case LabStarterKind.DiodeLimiter:
                    builder.Part("r1","resistor.metal-film",1000,"input","output");
                    builder.Part("d1","diode.switching.generic",null,"output","return");
                    builder.Generator();
                    break;
                case LabStarterKind.LedLoad:
                    builder.Part("r1","resistor.metal-film",330,"input","output");
                    builder.Part("led1","led.red.generic",null,"output","return");
                    builder.Supply(5,.1);
                    break;
                case LabStarterKind.SupplyCurrentLimit:
                    builder.Part("r1","resistor.metal-film",100,"input","return");
                    builder.Alias("output","input");
                    builder.Supply(5,.01);
                    break;
                case LabStarterKind.ResistorHeating:
                    builder.Part("r1","resistor.metal-film",100,"input","return",true);
                    builder.Alias("output","input");
                    builder.Supply(10,.2);
                    break;
                default:
                    throw new ArgumentException("Unknown laboratory starter circuit.");
            }
            builder.Scope();
            return builder.Finish();
        }

        private sealed class PhysicalBuilder
        {
            private readonly LabStarterCircuit _guide;
            private readonly LabProject _project;
            private readonly BreadboardInstance _board;
            private readonly Dictionary<ComponentInstanceId,Placement> _placements=new Dictionary<ComponentInstanceId,Placement>();
            private readonly Dictionary<string,List<BreadboardContactLocation>> _nodes=new Dictionary<string,List<BreadboardContactLocation>>(StringComparer.Ordinal);
            private readonly HashSet<string> _claimedStrips=new HashSet<string>(StringComparer.Ordinal);
            private readonly HashSet<BreadboardContactLocation> _occupied=new HashSet<BreadboardContactLocation>();
            private readonly List<string> _wiring=new List<string>();
            private int _jumperNumber;
            private bool _wired;
            private double _scopeVoltsPerDivision=2;

            internal PhysicalBuilder(LabStarterCircuit guide)
            {
                _guide=guide;
                _project=new LabProject
                {
                    Title=guide.Title,
                    AmbientCelsius=25,
                    Breadboards=BreadboardWorkspace.CreateDefault(BreadboardElectricalProfile.CreateGenericEstimate())
                };
                if(!_project.Breadboards.TryGet(BreadboardWorkspace.MainBoardId,out var board))
                    throw new InvalidOperationException("The starter requires its explicit main breadboard.");
                _board=board;
            }

            internal void Part(string id,string definition,double? value,string firstNode,string secondNode,bool thermal=false)
            {
                if(_wired) throw new InvalidOperationException("Parts must be placed before wiring.");
                var owner=new ComponentInstanceId(id);
                var template=PartLibrary.Find(new ComponentDefinitionId(definition));
                if(template==null||template.Pins.Count!=2||template.Footprint==null)
                    throw new InvalidOperationException("Unsupported starter footprint: "+definition);
                _project.Graph.AddComponent(owner,template.Definition,id.ToUpperInvariant());
                _project.Graph.SetPins(owner,template.Pins);
                var parameters=template.NewValue();
                if(value.HasValue)
                {
                    var provenance=new Provenance(SourceKind.UserDefined,"Explicit educational starter nominal, not a measured component");
                    PassiveModel passive=null;
                    if(thermal)
                    {
                        var estimates=PassiveModel.Estimated(template);
                        var coefficients=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                        // Keep the thermal example's electrical model slow and
                        // explicit: no hidden RF poles competing with seconds.
                        foreach(string key in PassiveModel.Keys)
                        {
                            var prior=estimates[key];
                            coefficients.Add(key,ParameterSpec.Exact(key,prior.Unit,key=="tcr"?100e-6:0,prior.Provenance));
                        }
                        passive=new PassiveModel(ElementKind.Resistor,"Estimated single-mass heating example",false,coefficients,ResistorThermalModel.Estimate());
                    }
                    parameters=new PartValue(ParameterSpec.Exact(parameters.Primary.Name,parameters.Primary.Unit,value.Value,provenance),passive:passive);
                }
                _project.Values.Set(owner,parameters);
                var plan=FindPlacement(owner,template);
                BreadboardInsertionPlan inserted;
                var result=BreadboardInsertion.Insert(_project.Graph,_placements,_project.Breadboards,
                    _project.BreadboardSeats,owner,plan.Placement,false,out inserted,_project.DcSupply,_project.Generator,_project.Scope);
                if(!result.Ok) throw new InvalidOperationException("Starter insertion refused for "+id+".");
                _project.Placements.Set(owner,inserted.Placement);
                Register(firstNode,inserted.First,PinId.Of(owner,template.Pins[0].Name));
                Register(secondNode,inserted.Second,PinId.Of(owner,template.Pins[1].Name));
            }

            private BreadboardInsertionPlan FindPlacement(ComponentInstanceId owner,PartTemplate template)
            {
                foreach(var hole in _board.Definition.EnumerateHolePoints(0))
                {
                    for(int quarter=0;quarter<2;quarter++)
                    {
                        double angle=quarter*Math.PI/2;
                        double half=template.Footprint.PinPitchM/2;
                        double x,y,z;
                        _board.LocalToWorld(hole.X+half*Math.Cos(angle),hole.Y+half*Math.Sin(angle),0,out x,out y,out z);
                        var pose=new Placement(x,y,z,angle+_board.Placement.RotationRadians);
                        if(BreadboardInsertion.PlacementOccupied(_board,pose,template.Footprint,_project.Graph,_placements,owner)) continue;
                        BreadboardInsertionPlan candidate;
                        var result=BreadboardInsertion.Plan(_project.Graph,_placements,_project.Breadboards,
                            _project.BreadboardSeats,owner,pose,out candidate,_project.DcSupply,_project.Generator,_project.Scope);
                        if(!result.Ok||candidate==null||candidate.ShuntsComponent) continue;
                        // Use only five-hole terminal strips. Distinct nodes
                        // cannot accidentally share copper before jumpers exist.
                        if(candidate.First.Kind!=BreadboardContactKind.TerminalStrip||candidate.Second.Kind!=BreadboardContactKind.TerminalStrip) continue;
                        if(_claimedStrips.Contains(Strip(candidate.First))||_claimedStrips.Contains(Strip(candidate.Second))) continue;
                        return candidate;
                    }
                }
                throw new InvalidOperationException("No independent physical footprint available for "+owner+"; existing workspace is unchanged.");
            }

            private string Strip(BreadboardContactLocation hole)
            {
                return _board.ElectricalProfile.EffectiveStripId(hole).Value;
            }

            private void Register(string node,BreadboardContactLocation contact,PinId pin)
            {
                if(!_claimedStrips.Add(Strip(contact)))
                    throw new InvalidOperationException("Starter attempted to reuse a component strip.");
                if(!_nodes.TryGetValue(node,out var contacts))
                {
                    contacts=new List<BreadboardContactLocation>();
                    _nodes.Add(node,contacts);
                }
                contacts.Add(contact);
                _occupied.Add(contact);
                _wiring.Add(pin+" at "+contact+" → "+node+" (through modeled contact)");
            }

            internal void Alias(string alias,string original)
            {
                if(_nodes.ContainsKey(alias)||!_nodes.TryGetValue(original,out var contacts))
                    throw new InvalidOperationException("Invalid starter node alias.");
                _nodes.Add(alias,contacts);
            }

            private void WireNodes()
            {
                if(_wired) return;
                var visited=new HashSet<List<BreadboardContactLocation>>();
                foreach(var pair in _nodes)
                {
                    if(!visited.Add(pair.Value)) continue;
                    for(int i=1;i<pair.Value.Count;i++)
                    {
                        var start=FreeOnStrip(pair.Value[i-1]);
                        var end=FreeOnStrip(pair.Value[i]);
                        JumperRole role=pair.Key=="return"?JumperRole.Ground:pair.Key=="input"?JumperRole.PositiveSupply:JumperRole.Signal;
                        string color=role==JumperRole.Ground?"#202C38":role==JumperRole.PositiveSupply?"#E85F5F":"#58BA83";
                        string id="starter.jumper."+(++_jumperNumber);
                        _project.Breadboards.AddJumper(BreadboardJumper.Estimated(id,start,end,role,color));
                        _wiring.Add(id+": "+start+" ↔ "+end+" · "+pair.Key+" · estimated 20 mohm");
                    }
                }
                _wired=true;
            }

            private BreadboardContactLocation FreeOnStrip(BreadboardContactLocation anchor)
            {
                foreach(var strip in _board.Definition.Strips)
                {
                    for(int position=0;position<strip.Count;position++)
                    {
                        var candidate=new BreadboardContactLocation(_board.Id,new NetId(strip.Id),position,strip.Kind);
                        if(Strip(candidate)!=Strip(anchor)||_occupied.Contains(candidate)) continue;
                        _occupied.Add(candidate);
                        return candidate;
                    }
                }
                throw new InvalidOperationException("Starter strip has no free hole: "+anchor);
            }

            private BreadboardContactLocation FreeOnNode(string node)
            {
                if(!_nodes.TryGetValue(node,out var contacts)||contacts.Count==0)
                    throw new InvalidOperationException("Missing starter node: "+node);
                foreach(var anchor in contacts)
                {
                    foreach(var strip in _board.Definition.Strips)
                    {
                        for(int position=0;position<strip.Count;position++)
                        {
                            var candidate=new BreadboardContactLocation(_board.Id,new NetId(strip.Id),position,strip.Kind);
                            if(Strip(candidate)!=Strip(anchor)||_occupied.Contains(candidate)) continue;
                            _occupied.Add(candidate);
                            return candidate;
                        }
                    }
                }
                throw new InvalidOperationException("Starter node has no free hole: "+node);
            }

            internal void Supply(double volts,double currentLimit)
            {
                WireNodes();
                _scopeVoltsPerDivision=volts>8?5:volts<=2?.5:2;
                var channel=_project.DcSupply.Channel(1);
                channel.Configure(new DcSupplySettings(DcSupplyRange.General30V,volts,currentLimit,.02,
                    Math.Max(6,volts*1.2),true,false,false));
                var positive=FreeOnNode("input");
                var negative=FreeOnNode("return");
                channel.Attach(true,positive);
                channel.Attach(false,negative);
                _wiring.Add("PSU CH1 + at "+positive+" → input; − at "+negative+" → return. No inferred earth bond.");
            }

            internal void Generator()
            {
                WireNodes();
                var channel=_project.Generator.Channel(1);
                channel.Configure(new GeneratorSettings(GeneratorWaveform.Sine,GeneratorMode.Continuous,
                    GeneratorLoadDisplay.HighImpedance,1000,4,0,0,50,1,50,10000,.01,100,.5,100,5,true,false,new[]{-1.0,1.0}));
                var positive=FreeOnNode("input");
                var negative=FreeOnNode("return");
                channel.Attach(true,positive);
                channel.Attach(false,negative);
                _wiring.Add("Generator CH1 + at "+positive+" → input; − at "+negative+" → return. 50 ohm output; 4 Vpp open-circuit convention.");
            }

            internal void Scope()
            {
                WireNodes();
                _project.Scope.ConfigureInputTopology(ScopeInputTopology.SharedCommon);
                for(int number=1;number<=4;number++)
                {
                    var channel=_project.Scope.Channel(number);
                    channel.Configure(new ScopeChannelSettings(number<=2,ScopeCoupling.DC,10,_scopeVoltsPerDivision,0));
                    if(number>2) continue;
                    string node=number==1?"input":"output";
                    var tip=FreeOnNode(node);
                    var ground=FreeOnNode("return");
                    channel.Attach(true,tip);
                    channel.Attach(false,ground);
                    _wiring.Add("Scope CH"+number+" tip at "+tip+" → "+node+"; common at "+ground+" → return. DC / ×10.");
                }
                _project.Scope.Configure(new ScopeAcquisitionSettings(_guide.SecondsPerDivision,
                    _guide.MaximumStepSeconds,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false));
            }

            internal LabStarterProject Finish()
            {
                WireNodes();
                var problems=_project.BreadboardSeats.Validate(_project.Graph,_project.Placements,_project.Breadboards);
                foreach(var problem in problems)
                    if(problem.Severity=="error")
                        throw new InvalidOperationException("Starter seating validation refused: "+problem.Detail);
                _project.DcSupply.ValidateLocations(_project.Breadboards,_project.BreadboardSeats);
                _project.Generator.ValidateLocations(_project.Breadboards,_project.BreadboardSeats,_project.DcSupply);
                _project.Scope.ValidateLocations(_project.Breadboards,_project.BreadboardSeats,_project.DcSupply,_project.Generator);
                return new LabStarterProject(_guide,_project,_wiring);
            }
        }
    }
}
