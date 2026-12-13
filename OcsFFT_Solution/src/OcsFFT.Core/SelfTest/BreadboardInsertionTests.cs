using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class BreadboardInsertionTests
    {
        public static void Run()
        {
            BoardMoveIndexOptimizationTests.Run();
            LegacyFixtureTravelsWithoutInventingContacts();
            TheInitialFixtureSeatsAndTravelsExactly();
            ARejectedReseatRetainsBothOldContacts();
            NewPartGetsTwoDistinctTerminalNets();
            ShortsRequireExplicitPermission();
            AutomaticBoardDetectionUsesTheDestinationFrame();
            MechanicalParentsSurviveSaveLoad();
        }

        private static Dictionary<ComponentInstanceId,Placement> FixturePositions()
        {
            return new Dictionary<ComponentInstanceId,Placement>
            {
                [new ComponentInstanceId("v1")]=new Placement(-0.045,0.004,0.003,0),
                [new ComponentInstanceId("r1")]=new Placement(-0.015,0.004,0.003,0),
                [new ComponentInstanceId("c1")]=new Placement(0.018,0.00508,0.003,0)
            };
        }
        private static PlacementMap Map(IDictionary<ComponentInstanceId,Placement> positions)
        {
            var map=new PlacementMap();
            foreach(var entry in positions) map.Set(entry.Key,entry.Value);
            return map;
        }
        private static void LegacyFixtureTravelsWithoutInventingContacts()
        {
            LabFixture fixture=LabFixtures.RcDivider();
            var positions=FixturePositions();
            var original=new Dictionary<ComponentInstanceId,Placement>(positions);
            var seats=new BreadboardSeatMap();
            var workspace=new BreadboardWorkspace();
            BreadboardAssembly.InferLegacyMounts(fixture.Graph,Map(positions),workspace,seats);
            var routes=new WireRouteMap();
            routes.Add(new WireRoute(new WireRouteId("wire.fixture"),
                PinId.Of(new ComponentInstanceId("v1"),"pos"),PinId.Of(new ComponentInstanceId("r1"),"1"),
                new[]{new WireRoutePoint(-0.03,0.01,0.008)},WireRoutingMode.SmoothCurve,0xFFDB4D4Du,0.0004));
            var editor=new LabEditor(fixture.Graph);
            string before=editor.ConnectivityFingerprint(fixture.Elements);
            EditResult moved=BreadboardAssembly.Move(fixture.Graph,positions,workspace,seats,routes,
                BreadboardWorkspace.MainBoardId,new Placement(0.2,0.1,0,Math.PI/2));
            bool exact=true;
            foreach(var entry in original)
            {
                Placement current=positions[entry.Key];
                exact &= Math.Abs(current.X-(0.2-entry.Value.Y))<1e-12
                    && Math.Abs(current.Y-(0.1+entry.Value.X))<1e-12
                    && Math.Abs(current.RotationRadians-entry.Value.RotationRadians-Math.PI/2)<1e-12;
            }
            SelfTestHost.Check(moved.Ok && exact && workspace.Mounts.Count==3,
                "assembly: every legacy fixture part follows board translation and rotation",moved.ToString());
            SelfTestHost.Check(seats.Count==0 && before==editor.ConnectivityFingerprint(fixture.Elements),
                "assembly: migrating mechanical ownership invents no contacts or electrical changes");
            WireRoutePoint bend=routes.Routes[0].ControlPoints[0];
            SelfTestHost.Check(Math.Abs(bend.X-0.19)<1e-12 && Math.Abs(bend.Y-0.07)<1e-12,
                "assembly: a wire with both ends on the board carries its bend anchors");
        }

        private static void TheInitialFixtureSeatsAndTravelsExactly()
        {
            LabFixture fixture=LabFixtures.RcDivider();
            var positions=FixturePositions(); var workspace=new BreadboardWorkspace();
            var seats=new BreadboardSeatMap(); bool all=true;
            foreach(string name in new[]{"v1","r1","c1"})
            {
                var id=new ComponentInstanceId(name); BreadboardInsertionPlan plan;
                EditResult result=BreadboardInsertion.Insert(fixture.Graph,positions,workspace,seats,
                    id,positions[id],false,out plan);
                all &= result.Ok;
            }
            SelfTestHost.Check(all && seats.Count==6,"insertion: all six initial fixture leads seat successfully");
            EditResult moved=BreadboardAssembly.Move(fixture.Graph,positions,workspace,seats,new WireRouteMap(),
                BreadboardWorkspace.MainBoardId,new Placement(0.18,-0.07,0,0.63));
            bool valid=true;
            foreach(GraphProblem problem in seats.Validate(fixture.Graph,Map(positions),workspace))
                valid &= problem.Severity=="warning";
            SelfTestHost.Check(moved.Ok && valid,"assembly: all six leads still match their exact saved holes after rotation");
            BreadboardInstance board; workspace.TryGet(BreadboardWorkspace.MainBoardId,out board);
            var second=new BoardId("obstacle");
            workspace.Add(new BreadboardInstance(second,"Obstacle",BreadboardDefinition.CreateStandard830(),
                new Placement(0.5,-0.07,0,0),null));
            var saved=new Dictionary<ComponentInstanceId,Placement>(positions);
            Placement oldBoard=board.Placement;
            EditResult refused=BreadboardAssembly.Move(fixture.Graph,positions,workspace,seats,new WireRouteMap(),
                board.Id,new Placement(0.5,-0.07,0,0));
            bool untouched=board.Placement.Equals(oldBoard);
            foreach(var entry in saved) untouched &= positions[entry.Key].Equals(entry.Value);
            SelfTestHost.Check(!refused.Ok && untouched,"assembly: collision rejection changes no component or board pose");
        }

        private static void ARejectedReseatRetainsBothOldContacts()
        {
            LabFixture fixture=LabFixtures.RcDivider(); var positions=FixturePositions();
            var seats=new BreadboardSeatMap(); var workspace=new BreadboardWorkspace();
            var owner=new ComponentInstanceId("r1"); BreadboardInsertionPlan old;
            EditResult seated=BreadboardInsertion.Insert(fixture.Graph,positions,workspace,seats,
                owner,positions[owner],false,out old);
            SelfTestHost.Check(seated.Ok,"insertion: rejection regression has a genuinely seated starting part",seated.ToString());
            Placement saved=positions[owner]; int netCount=fixture.Graph.Nets.Count;
            BreadboardInsertionPlan ignored;
            EditResult refused=BreadboardInsertion.Insert(fixture.Graph,positions,workspace,seats,owner,
                new Placement(2,2,0.003,0),false,out ignored);
            BreadboardContactLocation first,second;
            bool retained=old!=null && seats.TryGet(PinId.Of(owner,"1"),out first) && first.Equals(old.First)
                && seats.TryGet(PinId.Of(owner,"2"),out second) && second.Equals(old.Second);
            SelfTestHost.Check(!refused.Ok && retained && positions[owner].Equals(saved)
                && fixture.Graph.Nets.Count==netCount,"insertion: invalid drop restores both contacts, pose and net count");
            // A jumper occupying one destination is another failure before any mutation.
            var start=new BreadboardContactLocation(BreadboardWorkspace.MainBoardId,new NetId("bb.tl.31"),0,
                BreadboardContactKind.TerminalStrip);
            var end=new BreadboardContactLocation(BreadboardWorkspace.MainBoardId,new NetId("bb.tl.31"),1,
                BreadboardContactKind.TerminalStrip);
            workspace.AddJumper(BreadboardJumper.Estimated("block",start,end,JumperRole.Signal,"#E6B84D"));
            EditResult occupied=BreadboardInsertion.Insert(fixture.Graph,positions,workspace,seats,owner,
                new Placement(0.00381,0.00508,0.003,0),false,out ignored);
            SelfTestHost.Check(!occupied.Ok && positions[owner].Equals(saved) && seats.Count==2,
                "insertion: occupied jumper hole does not partially replace a seated part");
        }

        private static CircuitGraph NewResistor(out ComponentInstanceId owner)
        {
            var graph=new CircuitGraph(); owner=new ComponentInstanceId("r1");
            PartTemplate template=PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            graph.AddComponent(owner,template.Definition,"R1"); graph.SetPins(owner,template.Pins);
            return graph;
        }
        private static void NewPartGetsTwoDistinctTerminalNets()
        {
            ComponentInstanceId owner; CircuitGraph graph=NewResistor(out owner);
            var positions=new Dictionary<ComponentInstanceId,Placement>();
            var seats=new BreadboardSeatMap(); var workspace=new BreadboardWorkspace();
            BreadboardInsertionPlan plan;
            EditResult result=BreadboardInsertion.Insert(graph,positions,workspace,seats,owner,
                new Placement(0,0.005,0.003,0),false,out plan);
            NetId a=graph.NetOf(PinId.Of(owner,"1")), b=graph.NetOf(PinId.Of(owner,"2"));
            SelfTestHost.Check(result.Ok && seats.Count==2 && !a.IsEmpty && !b.IsEmpty && a!=b,
                "insertion: unconnected part receives separate terminal-side nets, never an ideal pin merge");
        }
        private static void ShortsRequireExplicitPermission()
        {
            ComponentInstanceId owner; CircuitGraph graph=NewResistor(out owner);
            var positions=new Dictionary<ComponentInstanceId,Placement>(); var seats=new BreadboardSeatMap();
            var workspace=new BreadboardWorkspace(); BreadboardInsertionPlan plan;
            var vertical=new Placement(0,0.00889,0.003,Math.PI/2);
            EditResult refused=BreadboardInsertion.Insert(graph,positions,workspace,seats,owner,vertical,false,out plan);
            SelfTestHost.Check(!refused.Ok && plan!=null && plan.ShuntsComponent
                && seats.Count==0 && graph.Nets.Count==0,"insertion: same-strip short requires confirmation without partial nets");
            EditResult deliberate=BreadboardInsertion.Insert(graph,positions,workspace,seats,owner,vertical,true,out plan);
            SelfTestHost.Check(deliberate.Ok && seats.Count==2,"insertion: deliberate short-circuit experiments remain possible");
        }
        private static void AutomaticBoardDetectionUsesTheDestinationFrame()
        {
            ComponentInstanceId owner; CircuitGraph graph=NewResistor(out owner);
            var workspace=new BreadboardWorkspace(); var id=new BoardId("rotated");
            var board=new BreadboardInstance(id,"Rotated",BreadboardDefinition.CreateStandard830(),
                new Placement(0.3,-0.12,0,0.7),null); workspace.Add(board);
            double x,y,z; board.LocalToWorld(0.00127,0.00508,0.003,out x,out y,out z);
            var positions=new Dictionary<ComponentInstanceId,Placement>(); var seats=new BreadboardSeatMap();
            BreadboardInsertionPlan plan;
            EditResult result=BreadboardInsertion.Insert(graph,positions,workspace,seats,owner,
                new Placement(x,y,z,0.7),false,out plan);
            bool valid=true;
            foreach(GraphProblem problem in seats.Validate(graph,Map(positions),workspace)) valid &= problem.Severity=="warning";
            SelfTestHost.Check(result.Ok && plan.Board==id && valid,
                "insertion: rotated destination board is detected without an active-board input",result.ToString());
        }
        private static void MechanicalParentsSurviveSaveLoad()
        {
            LabFixture fixture=LabFixtures.RcDivider(); var positions=FixturePositions();
            var project=new LabProject {Graph=fixture.Graph,Placements=Map(positions)};
            BreadboardAssembly.InferLegacyMounts(project.Graph,project.Placements,project.Breadboards,project.BreadboardSeats);
            string json=project.ToJson(); ProjectLoadResult loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok && loaded.Project.Breadboards.Mounts.Count==3
                && loaded.Project.ToJson()==json,"assembly: mechanical parents persist in a stable project round trip",loaded.Detail);
            // An actual pre-mount document must infer parents without creating electrical contacts.
            string legacy=json.Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 7");
            int start=legacy.IndexOf("  \"boardMounts\": [",StringComparison.Ordinal);
            int stop=legacy.IndexOf("],",start,StringComparison.Ordinal);
            SelfTestHost.Check(start>=0 && stop>start,"assembly: migration fixture contains a real mount array");
            if(start>=0 && stop>start) legacy=legacy.Remove(start,stop+3-start);
            ProjectLoadResult migrated=LabProject.FromJson(legacy);
            SelfTestHost.Check(migrated.Ok && migrated.Project.Breadboards.Mounts.Count==3
                && migrated.Project.BreadboardSeats.Count==0,"assembly: v7 mechanical migration retains the old electrical circuit",migrated.Detail);
        }
    }
}
