using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchBoardTests
    {
        public static void Run()
        {
            RotatedOutlinesUseActualDimensions();
            EveryCustomHoleResolvesExactly();
            GeometryAndJumpersRoundTrip();
            JumpersDriveTheActualOperatingPoint();
            InvalidJumpersAreRejected();
            VersionSixStillLoads();
        }

        private static BreadboardContactLocation Hole(BoardId board, int position)
        {
            return new BreadboardContactLocation(board, new NetId("bb.tl.00"),
                position, BreadboardContactKind.TerminalStrip);
        }

        private static void RotatedOutlinesUseActualDimensions()
        {
            BreadboardDefinition d = BreadboardDefinition.CreateStandard830();
            var origin = new Placement(0,0,0,0);
            SelfTestHost.Check(!BreadboardGeometry.Overlaps(d, origin, d,
                new Placement(d.WidthM,0,0,0)), "boards: touching edges do not overlap");
            SelfTestHost.Check(BreadboardGeometry.Overlaps(d, origin, d,
                new Placement(d.WidthM-0.001,0,0,0)), "boards: 1 mm overlap is refused");
            SelfTestHost.Check(BreadboardGeometry.Overlaps(d, origin, d,
                new Placement(0,0,0,Math.PI/2)), "boards: crossed boards overlap");
            SelfTestHost.Check(!BreadboardGeometry.Overlaps(d, origin, d,
                new Placement((d.WidthM+d.DepthM)/2+0.001,0,0,Math.PI/2)),
                "boards: rotated dimensions permit a 1 mm gap");
        }

        private static BreadboardDefinition Custom()
        {
            return BreadboardGeometry.CreateRegular("custom.test", "Compact custom", 17,3,2,15,
                0.00254,0.050,0.045,0.008);
        }

        private static void EveryCustomHoleResolvesExactly()
        {
            BreadboardDefinition d = Custom();
            var board = new BreadboardInstance(new BoardId("test"),"test",d,
                new Placement(0.22,-0.14,0,0.73),null);
            int count = 0; bool exact = true;
            foreach (WireRoutePoint point in d.EnumerateHolePoints(0))
            {
                count++;
                double wx,wy,wz;
                board.LocalToWorld(point.X,point.Y,point.Z,out wx,out wy,out wz);
                BreadboardContactLocation location;
                double x,y;
                bool found = board.TryGetContactLocationFromWorld(wx,wy,out location)
                    && d.TryGetHolePosition(location,out x,out y);
                if (!found) { exact = false; continue; }
                d.TryGetHolePosition(location,out x,out y);
                exact &= Math.Abs(x-point.X)<1e-12 && Math.Abs(y-point.Y)<1e-12;
            }
            SelfTestHost.Check(count == 132 && exact,
                "boards: all 132 custom holes retain exact centres after rotated world lookup");
        }

        private static void GeometryAndJumpersRoundTrip()
        {
            var project = new LabProject();
            project.Breadboards = BreadboardWorkspace.CreateEmpty();
            BoardId id = new BoardId("custom");
            project.Breadboards.Add(new BreadboardInstance(id,"Compact",Custom(),
                new Placement(0.12,0.04,0,0.3),null));
            BreadboardJumper wire = BreadboardJumper.Estimated("j1",Hole(id,0),
                Hole(id,2),JumperRole.Ground,"#252B32");
            project.Breadboards.AddJumper(new BreadboardJumper(wire.Id,wire.Start,wire.End,wire.Role,
                wire.ColorHex,wire.Resistance,new[] {new WireRoutePoint(0.01,0.01,0.006)}));
            string json = project.ToJson();
            ProjectLoadResult loaded = LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok,"boards: custom geometry and independent jumper load",loaded.Detail);
            // No early return masquerading as successful coverage.
            SelfTestHost.Check(loaded.Ok && loaded.Project.ToJson() == json,
                "boards: geometry + jumper save/load/save is byte stable");
            SelfTestHost.Check(loaded.Ok && loaded.Project.Breadboards.Jumpers.Count == 1
                && loaded.Project.Breadboards.Jumpers[0].Bends.Count == 1
                && Math.Abs(loaded.Project.Breadboards.Jumpers[0].Bends[0].Z-0.006)<1e-12,
                "jumpers: board-local bend anchors survive the document round trip");
            BreadboardWorkspace clone = project.Breadboards.Clone();
            SelfTestHost.Check(clone.Jumpers.Count == 1 && clone.Boards[0].Definition.TotalHoleCount == 132,
                "boards: document snapshot retains custom geometry and jumpers");
            clone.RemoveJumper("j1");
            SelfTestHost.Check(project.Breadboards.Jumpers.Count == 1,
                "boards: removing a jumper from a snapshot does not alter the original");
        }

        private static void JumpersDriveTheActualOperatingPoint()
        {
            var graph = new CircuitGraph();
            var v = new ComponentInstanceId("v1"); var r = new ComponentInstanceId("r1");
            graph.AddComponent(v,new ComponentDefinitionId("source.dc.ideal"),"V1");
            graph.SetPins(v,new[] {new PinDefinition("pos",PinElectricalType.Output,1),
                new PinDefinition("neg",PinElectricalType.PowerInput,2)});
            graph.AddComponent(r,new ComponentDefinitionId("resistor.metal-film"),"R1");
            graph.SetPins(r,new[] {new PinDefinition("1",PinElectricalType.Passive,1),
                new PinDefinition("2",PinElectricalType.Passive,2)});
            var vin = new NetId("vin"); var output = new NetId("out"); var ground = new NetId("gnd");
            graph.AddNet(vin,false); graph.AddNet(output,false); graph.AddNet(ground,true);
            graph.Connect(PinId.Of(v,"pos"),vin); graph.Connect(PinId.Of(v,"neg"),ground);
            graph.Connect(PinId.Of(r,"1"),output); graph.Connect(PinId.Of(r,"2"),ground);
            var workspace = new BreadboardWorkspace();
            var second = new BoardId("board.second");
            workspace.Add(new BreadboardInstance(second,"Second",BreadboardDefinition.CreateStandard830(),
                new Placement(0.2,0,0,0),null));
            var seats = new BreadboardSeatMap();
            seats.Seat(PinId.Of(v,"pos"),Hole(BreadboardWorkspace.MainBoardId,0));
            seats.Seat(PinId.Of(r,"1"),Hole(second,0));
            workspace.AddJumper(BreadboardJumper.Estimated("j1",Hole(BreadboardWorkspace.MainBoardId,1),
                Hole(second,1),JumperRole.PositiveSupply,"#DB4D4D"));
            var provenance = new Provenance(SourceKind.UserDefined,"test");
            var elements = new List<LabElement>
            {
                new LabElement(v,ElementKind.VoltageSource,vin,ground,null,
                    ParameterSpec.Exact("V","V",10,provenance)),
                new LabElement(r,ElementKind.Resistor,output,ground,
                    ParameterSpec.Exact("R","ohm",1000,provenance))
            };
            BreadboardPhysicalNetworkReport report;
            elements.AddRange(BreadboardPhysicalNetworkBuilder.Build(graph,seats,workspace,out report));
            OperatingPointResult op = DcAnalysis.OperatingPoint(graph,elements,null);
            // Four contact resistors, two copper pitches, and one jumper.
            double expected = 10*1000/(1000+4*0.05+2*0.001+0.02);
            SelfTestHost.Check(op.Ok && Math.Abs(op.VoltsAt(output)-expected)<1e-7,
                "jumpers: cross-board voltage includes both contacts, copper and wire resistance",op.FailureDetail);
            SelfTestHost.Check(report.JumperCount == 1 && report.ContactElements == 4
                && report.CopperSegments == 2,"jumpers: stamped network has every physical interface");
            var original = workspace.Jumpers[0];
            var path = JumperAuthoredPath.ControlPath(workspace, original);
            var captured = new List<BenchCablePoint>();
            foreach (var point in path)
                captured.Add(new BenchCablePoint(point.X, point.Y, point.Z));
            var scene = new CableGeometryWorkspace(Array.Empty<BenchCableObstacle>());
            scene.Add("capture.dc.fixture", captured, .00055, .008, jumperId: original.Id);
            var frozen = scene.JumperSnapshot().CapturePolyline(workspace, original).Candidate;
            var editContext = new JumperEditContext(workspace, seats);
            var edit = new JumperEditChange(editContext, original, frozen, "Synthetic geometry-only direct polyline freeze");
            var history = new JumperEditHistory();
            history.Commit(edit, editContext, false);
            elements.RemoveRange(2, elements.Count - 2);
            elements.AddRange(BreadboardPhysicalNetworkBuilder.Build(graph, seats, workspace, out report));
            op = DcAnalysis.OperatingPoint(graph, elements, null);
            SelfTestHost.Check(op.Ok && Math.Abs(op.VoltsAt(output) - expected) < 1e-7 && report.JumperCount == 1,
                "jumpers: freezing actual geometry does not infer wire R or alter the solved physical DC network", op.FailureDetail);
            var project = new LabProject { Graph = graph, Breadboards = workspace, BreadboardSeats = seats };
            // The solver-only fixture had seats but no package placements.
            // A saved project validates both: each lead must actually lie over
            // the saved physical hole. Supply real footprint-aligned placements
            // rather than weakening the production document validator.
            foreach (var seat in seats.Seats)
            {
                var component = graph.Component(seat.Pin.Owner);
                var template = PartLibrary.Find(component.Definition);
                int pinIndex = -1;
                for (int index = 0; index < component.Pins.Count; index++)
                    if (component.Pins[index].Name == seat.Pin.PinName)
                        pinIndex = index;
                if (pinIndex < 0 || template?.Footprint == null)
                    throw new InvalidOperationException("DC fixture needs a modeled package for every seated pin.");
                var hole = JumperAuthoredPath.Hole(workspace, seat.Location);
                BreadboardInstance seatedBoard;
                workspace.TryGet(seat.Location.BoardId, out seatedBoard);
                double rotation = seatedBoard.Placement.RotationRadians;
                double along = (pinIndex / (double)(component.Pins.Count - 1) - .5) * template.Footprint.PinPitchM;
                project.Placements.Set(component.Id, new Placement(hole.X - along * Math.Cos(rotation),
                    hole.Y - along * Math.Sin(rotation), hole.Z + .003, rotation));
            }
            SelfTestHost.Check(seats.Validate(graph, project.Placements, workspace).Count == 0,
                "jumpers: saved physical fixture has footprint-aligned package placements before serialization");
            var reopened = LabProject.FromJson(project.ToJson());
            SelfTestHost.Check(reopened.Ok, "jumpers: frozen physical DC fixture survives project reopening", reopened.Detail);
            if (!reopened.Ok)
                throw new InvalidOperationException("Frozen physical fixture did not reopen: " + reopened.Detail);
            var reopenedElements = new List<LabElement> { elements[0], elements[1] };
            reopenedElements.AddRange(BreadboardPhysicalNetworkBuilder.Build(reopened.Project.Graph, reopened.Project.BreadboardSeats,
                reopened.Project.Breadboards, out var reopenedReport));
            var reopenedOp = DcAnalysis.OperatingPoint(reopened.Project.Graph, reopenedElements, null);
            SelfTestHost.Check(reopenedOp.Ok && Math.Abs(reopenedOp.VoltsAt(output) - expected) < 1e-7 &&
                reopenedReport.ContactElements == 4 && reopenedReport.CopperSegments == 2,
                "jumpers: reopened direct path retains actual contacts/copper and solved DC transfer", reopenedOp.FailureDetail);
            history.Undo(editContext, false);
            elements.RemoveRange(2, elements.Count - 2);
            elements.AddRange(BreadboardPhysicalNetworkBuilder.Build(graph, seats, workspace, out report));
            op = DcAnalysis.OperatingPoint(graph, elements, null);
            SelfTestHost.Check(op.Ok && Math.Abs(op.VoltsAt(output) - expected) < 1e-7 && !workspace.Jumpers[0].HasAuthoredPath,
                "jumpers: geometry-only model undo restores automatic mode without changing solved contacts or voltage", op.FailureDetail);
            workspace.RemoveJumper("j1");
            elements.RemoveRange(2,elements.Count-2);
            elements.AddRange(BreadboardPhysicalNetworkBuilder.Build(graph,seats,workspace,out report));
            op = DcAnalysis.OperatingPoint(graph,elements,null);
            SelfTestHost.Check(op.Ok && Math.Abs(op.VoltsAt(output))<1e-9,
                "jumpers: removing the jumper actually disconnects the powered load",op.FailureDetail);
            SelfTestHost.Check(!graph.Net(ground).Id.IsEmpty && graph.Net(ground).IsGround,
                "jumpers: colour roles never replace the circuit ground");
        }

        private static void InvalidJumpersAreRejected()
        {
            var workspace = new BreadboardWorkspace();
            BoardId id = BreadboardWorkspace.MainBoardId;
            workspace.AddJumper(BreadboardJumper.Estimated("j1",Hole(id,0),Hole(id,1),
                JumperRole.Signal,"#E6B84D"));
            bool occupied = false, missing = false, same = false;
            try { workspace.AddJumper(BreadboardJumper.Estimated("j2",Hole(id,1),Hole(id,2),
                JumperRole.Signal,"#E6B84D")); } catch (ArgumentException) { occupied = true; }
            try { workspace.AddJumper(BreadboardJumper.Estimated("j3",Hole(new BoardId("absent"),0),
                Hole(id,2),JumperRole.Signal,"#E6B84D")); } catch (ArgumentException) { missing = true; }
            try { BreadboardJumper.Estimated("j4",Hole(id,2),Hole(id,2),JumperRole.Signal,"#E6B84D"); }
            catch (ArgumentException) { same = true; }
            SelfTestHost.Check(occupied && missing && same && workspace.Jumpers.Count == 1,
                "jumpers: occupied, missing-board and identical endpoints are refused without mutation");
        }

        private static void VersionSixStillLoads()
        {
            const string old = "{\"kind\":\"ocsfft.circuit-lab\",\"schemaVersion\":6,"
                + "\"components\":[],\"nets\":[],\"wireRoutes\":[],\"breadboardSeats\":[]}";
            ProjectLoadResult loaded = LabProject.FromJson(old);
            SelfTestHost.Check(loaded.Ok && loaded.Project.SchemaVersion == LabProject.CurrentSchemaVersion,
                "boards: v6 documents migrate to the current schema",loaded.Detail);
        }
    }
}
