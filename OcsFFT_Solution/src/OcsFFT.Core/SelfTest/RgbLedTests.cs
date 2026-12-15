using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class RgbLedTests
    {
        public static void Run()
        {
            foreach(bool anode in new[]{false,true})
            {
                var template=PartLibrary.Find(new ComponentDefinitionId(anode?"led.rgb.common-anode.educational":"led.rgb.common-cathode.educational"));
                var owner=new ComponentInstanceId("rgb.fixture");
                var graph=new CircuitGraph(); graph.AddComponent(owner,template.Definition,"RGB"); graph.SetPins(owner,template.Pins);
                foreach(string pin in new[]{"red","common","green","blue"})
                {
                    var net=new NetId(pin); graph.AddNet(net,pin=="common"); graph.Connect(PinId.Of(owner,pin),net);
                }
                var value=template.NewValue(); var values=new ValueMap(); values.Set(owner,value);
                var elements=CircuitBuilder.Build(graph,values,out var report);
                SelfTestHost.Check(template.Pins.Count==4&&report.Diodes.Count==3&&report.Skipped.Count==0&&elements.Count==0,"RGB compiles three nonlinear branches, not a two-pin substitute");
                var binding=RgbTerminalBinding.Create(graph,graph.Component(owner),value); binding.ValidateCompiled(report.Diodes);
                for(int channel=0;channel<3;channel++)
                {
                    var branch=report.Diodes[channel]; var color=new NetId(RgbLedModel.ColorPin(channel)); var common=new NetId("common");
                    SelfTestHost.Check(branch.Owner==RgbLedModel.Branch(owner,channel)&&branch.Anode==(anode?common:color)&&branch.Cathode==(anode?color:common),"RGB branch identity and common polarity are deterministic");
                }
                SelfTestHost.CheckThrows<ArgumentException>(()=>new DiodeModel(value.Primary,value.Source,value.SeriesResistance,300,extension:value.Junction),"RGB refuses a silent single-red-junction evaluation");
                var preview=RgbLedCharacteristic.Create(value,3.5,300,new[]{5.0,5.0,5.0},new[]{330.0,330.0,330.0},20);
                SelfTestHost.Check(preview.Rows.Count==63&&preview.LoadPoints.Count==3,"RGB preview evaluates all channel laws independently");
                foreach(var load in preview.LoadPoints)
                    SelfTestHost.Check(load.ForwardCurrentAmps>0&&Math.Abs(load.KvlResidualVolts)<1e-8&&load.ResistorPowerWatts>0,"RGB resistor fixture root obeys actual diode-plus-resistor KVL");
                SelfTestHost.Check((preview.CommonTerminalCurrentAmps>0)==anode,"RGB common terminal current sign follows common topology");
                var tangent=RgbIncrementalNetwork.AtBias(value,new[]{2.0,2.0,2.0}); var matrix=tangent.ConductanceMatrix;
                for(int row=0;row<4;row++)
                {
                    double sum=0;
                    for(int column=0;column<4;column++) { sum+=matrix[row,column]; SelfTestHost.Check(matrix[row,column]==matrix[column,row],"RGB incremental stamp is reciprocal"); }
                    SelfTestHost.Check(Math.Abs(sum)<1e-12,"RGB tangent conserves terminal current");
                }
                foreach(var terminal in tangent.Apply(new[]{1000.0,1000.0,1000.0,1000.0}))
                    SelfTestHost.Check(terminal.CurrentEnteringAmps==0,"RGB tangent does not invent an earth bond under uniform potential shift");
                SelfTestHost.Check(tangent.IncrementalAbsorbedPower(new[]{.001,0.0,0.0,0.0})>=0,"RGB passive tangent quadratic power is nonnegative");
                var supplied=new List<LabElement>();
                var driveNet=new NetId("drive"); graph.AddNet(driveNet,false);
                var provenance=new Provenance(SourceKind.UserDefined,"Synthetic RGB electrical fixture; not manufacturer data");
                supplied.Add(new LabElement(new ComponentInstanceId("vdrive"),ElementKind.VoltageSource,driveNet,new NetId("common"),null,ParameterSpec.Exact("V","V",anode?-5:5,provenance)));
                for(int channel=0;channel<3;channel++)
                    supplied.Add(new LabElement(new ComponentInstanceId("limit"+channel),ElementKind.Resistor,driveNet,new NetId(RgbLedModel.ColorPin(channel)),ParameterSpec.Exact("R","ohm",330,provenance)));
                var point=DcAnalysis.OperatingPoint(graph,supplied,report.Diodes);
                SelfTestHost.Check(point.Ok,"RGB three current-limited color channels reach a common solved operating point");
                if(point.Ok)
                {
                    var solved=RgbLedObservation.AtOperatingPoint(owner,value,point,report.Diodes);
                    foreach(var channel in solved.Channels)
                        SelfTestHost.Check(channel.ForwardCurrentAmps>0&&channel.ForwardCurrentAmps<5.0/330,"RGB solved color current is positive and limited by its actual external resistor");
                }
                var run=new TransientResult {Ok=true,Time=new[]{0.0,.001},BranchStates=Endpoint(binding,value,.001)};
                for(int channel=0;channel<3;channel++) run.VoltageByComponent[RgbLedModel.Branch(owner,channel)]=new[]{2.0,2.0};
                var observation=RgbLedObservation.FromTransient(owner,value,run);
                SelfTestHost.Check(observation.Channels.Count==3&&observation.CurrentEnteringCommonAmps.HasValue&&observation.ToCsv().Contains("accepted_forward_A"),"RGB accepted endpoint retains per-channel and common electrical evidence");
                var trace=RgbLedTrace.Create(binding,run,report.Diodes);
                SelfTestHost.Check(trace.Samples.Count==2&&trace.Channels[0].RmsCurrentAmps.HasValue&&trace.ToCsv().Contains("reconstructed_A"),"RGB retained trace labels law reconstruction rather than inventing accepted optical data");
                run.BranchStates=Endpoint(binding,value,.002);
                SelfTestHost.CheckThrows<ArgumentException>(()=>RgbLedTrace.Create(binding,run,report.Diodes),"RGB trace refuses stale endpoint clocks");
                var project=new LabProject(); project.Values.Set(owner,value); string json=project.ToJson(); var loaded=LabProject.FromJson(json);
                PartValue restored=null;
                SelfTestHost.Check(loaded.Ok&&loaded.Project.Values.TryGet(owner,out restored)&&restored.Junction.Rgb.CommonAnode==anode&&loaded.Project.ToJson()==json,"RGB six attributed color coefficients and common topology roundtrip canonically");
                SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"rgb\":{","\"rgb\":{\"unknown\":0,")).Ok,"RGB nested unknown field is rejected");
                SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"commonAnode\":","\"commonAnode\":true,\"commonAnode\":")).Ok,"RGB duplicated topology field is rejected");
                graph.Disconnect(PinId.Of(owner,"blue")); CircuitBuilder.Build(graph,values,out var open);
                SelfTestHost.Check(open.Diodes.Count==2&&open.Skipped.Count==0,"Unused RGB color stays open without fabricated ground");
                graph.Disconnect(PinId.Of(owner,"common")); CircuitBuilder.Build(graph,values,out var missing);
                SelfTestHost.Check(missing.Diodes.Count==0&&missing.Skipped.Count==1,"Missing common refuses RGB atomically");
                Placement(template,value,owner);
            }
        }
        private static IReadOnlyList<TransientBranchState> Endpoint(RgbTerminalBinding binding,PartValue value,double time)
        {
            var rows=new List<TransientBranchState>();
            foreach(var channel in binding.Channels)
            {
                double current=value.Junction.Rgb.Junction(value,channel.ChannelIndex,300).Current(2,out _);
                rows.Add(new TransientBranchState(channel.Primitive,channel.Anode,channel.Cathode,time,2,current,0,false,true));
            }
            return rows;
        }
        private static void Placement(PartTemplate template,PartValue value,ComponentInstanceId owner)
        {
            var graph=new CircuitGraph(); graph.AddComponent(owner,template.Definition,"RGB"); graph.SetPins(owner,template.Pins);
            var values=new ValueMap(); values.Set(owner,value);
            var boards=new BreadboardWorkspace(); var seats=new BreadboardSeatMap(); var poses=new Dictionary<ComponentInstanceId,Placement>();
            bool found=BreadboardInsertion.FindFreePlacement(graph,poses,boards,seats,owner,BreadboardWorkspace.MainBoardId,out var plan,values:values);
            SelfTestHost.Check(found&&plan.Contacts.Count==4&&!plan.ShuntsComponent,"RGB insertion search checks four exact contacts and independent strips");
            if(!found) return;
            var blocker=new ComponentInstanceId("blocker"); var resistor=PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            graph.AddComponent(blocker,resistor.Definition,"Rblock"); graph.SetPins(blocker,resistor.Pins);
            seats.Seat(PinId.Of(blocker,resistor.Pins[0].Name),plan.Contacts[1]);
            var refused=BreadboardInsertion.Insert(graph,poses,boards,seats,owner,plan.Placement,false,out _,values:values);
            SelfTestHost.Check(!refused.Ok&&!poses.ContainsKey(owner)&&graph.NetOf(PinId.Of(owner,"red")).IsEmpty,"RGB occupied interior common pin refuses insertion without partial nets or placement");
            seats.RemoveComponent(blocker); graph.RemoveComponent(blocker);
            var inserted=BreadboardInsertion.Insert(graph,poses,boards,seats,owner,plan.Placement,false,out var committed,values:values);
            SelfTestHost.Check(inserted.Ok&&committed.Contacts.Count==4&&seats.Count==4,"RGB commit seats all four physical leads atomically");
            var saved=new LabProject(); saved.Graph=graph; saved.Values.Set(owner,value);
            foreach(var pose in poses) saved.Placements.Set(pose.Key,pose.Value);
            foreach(var seat in seats.Seats) saved.BreadboardSeats.Seat(seat.Pin,seat.Location);
            saved.Breadboards.Mount(owner,committed.Board);
            var loaded=LabProject.FromJson(saved.ToJson());
            SelfTestHost.Check(loaded.Ok&&loaded.Project.BreadboardSeats.Count==4,"RGB physical four-contact seat map survives strict project loading");
        }
    }
}
