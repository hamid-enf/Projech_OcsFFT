using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.Core
{
    internal static class JumperPolylineTests
    {
        private static BreadboardContactLocation Hole(BreadboardInstance board, int strip)
        {
            var d = board.Definition.Strips[strip];
            return new BreadboardContactLocation(board.Id, new NetId(d.Id), 0, d.Kind);
        }
        private static bool Refuses(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return true; }
            catch (InvalidOperationException) { return true; }
            return false;
        }
        private static void NearPath(IReadOnlyList<WireRoutePoint> a, IReadOnlyList<WireRoutePoint> b, string name)
        {
            SelfTestHost.Check(a.Count == b.Count, name + ": same vertex count");
            double error = 0;
            if (a.Count != b.Count)
                throw new InvalidOperationException("Polyline regression cannot compare missing vertices.");
            for (int i = 0; i < a.Count; i++)
                error = Math.Max(error, JumperBendOperations.Distance(a[i], b[i]));
            SelfTestHost.Check(error < 1e-10, name + ": every retained vertex within frame arithmetic tolerance");
        }
        public static void Run()
        {
            var project = new LabProject();
            var workspace = project.Breadboards;
            var board = workspace.Boards[0];
            board.SetPlacement(new Placement(.12, -.07, .009, .73));
            var automatic = BreadboardJumper.Estimated("jumper.polyline", Hole(board, 0), Hole(board, 1), JumperRole.Signal, "#AABBCC");
            workspace.AddJumper(automatic);
            var first = JumperAuthoredPath.Hole(workspace, automatic.Start);
            var last = JumperAuthoredPath.Hole(workspace, automatic.End);
            var actual = new List<BenchCablePoint>
            {
                new BenchCablePoint(first.X, first.Y, first.Z),
                new BenchCablePoint(first.X, first.Y, first.Z + .03),
                new BenchCablePoint(last.X, last.Y, last.Z + .03),
                new BenchCablePoint(last.X, last.Y, last.Z)
            };
            var scene = new CableGeometryWorkspace(Array.Empty<BenchCableObstacle>());
            scene.Add("capture.polyline", actual, .00055, .008, jumperId: automatic.Id);
            var capture = scene.JumperSnapshot().CapturePolyline(workspace, automatic);
            var frozen = capture.Candidate;
            SelfTestHost.Check(capture.WasAutomatic && frozen.ExactPolyline && frozen.HasAuthoredPath && frozen.Bends.Count == 2,
                "polyline: actual automatic capture becomes direct segments with every intermediate vertex retained");
            SelfTestHost.Check(capture.MaximumFrameRoundtripErrorMetres < 1e-10 &&
                JumperEditValue.Same(automatic.Resistance, frozen.Resistance) && frozen.Conductor == automatic.Conductor,
                "polyline: finite inverse-frame conversion preserves electrical model without inferring drawn length");
            var expected = new List<WireRoutePoint>();
            foreach (var p in actual)
                expected.Add(new WireRoutePoint(p.X, p.Y, p.Z));
            NearPath(JumperAuthoredPath.Rounded(workspace, frozen), expected,
                "polyline: renderer path does not inject legacy lifts or round captured corners");
            NearPath(JumperAuthoredPath.Rounded(workspace, frozen, 16), expected,
                "polyline: subdivision refinement cannot reinterpret exact direct segments");
            var context = new JumperEditContext(workspace, project.BreadboardSeats);
            var change = new JumperEditChange(context, automatic, frozen, "Capture actual path as direct polyline");
            SelfTestHost.Check(!change.ChangesElectricalModel && !change.ChangesEndpoints,
                "polyline: changing geometric representation alone is not an electrical contact/model edit");
            var history = new JumperEditHistory();
            history.Commit(change, context, false);
            string json = project.ToJson();
            var loaded = LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok && loaded.Project.Breadboards.Jumpers[0].ExactPolyline && loaded.Project.ToJson() == json,
                "polyline: schema 25 preserves mode/anchors and stable save-load-save", loaded.Detail);
            if (!loaded.Ok)
                throw new InvalidOperationException("Polyline roundtrip fixture failed: " + loaded.Detail);
            var reopened = loaded.Project.Breadboards.Jumpers[0];
            NearPath(JumperAuthoredPath.Rounded(loaded.Project.Breadboards, reopened), expected,
                "polyline: reopening reproduces captured centerline instead of a second smoothing pass");
            var draft = JumperGeometryText.Parse(JumperGeometryText.Format(JumperGeometryText.FromWire(frozen)));
            SelfTestHost.Check(draft.ExactPolyline && draft.Build(context).ExactPolyline,
                "polyline: draft formatter/parser retain representation mode");
            var copy = JumperEditValue.Copy(frozen);
            SelfTestHost.Check(copy.ExactPolyline && JumperEditValue.Same(copy, frozen) &&
                !JumperEditValue.Same(frozen, JumperEditValue.WithPathMode(frozen, false)),
                "polyline: exact value/history equality distinguishes path interpretation, not just coordinates");
            var translated = JumperBendOperations.Translate(frozen, new WireRoutePoint(.001, 0, 0));
            SelfTestHost.Check(translated.ExactPolyline && JumperBendOperations.Reverse(workspace, translated).ExactPolyline,
                "polyline: bend transforms and reversal retain the explicit mode");
            var straight = JumperEditValue.WithBends(frozen, Array.Empty<WireRoutePoint>());
            SelfTestHost.Check(straight.HasAuthoredPath && JumperAuthoredPath.Rounded(workspace, straight).Count == 2,
                "polyline: an empty direct path means a known hole-to-hole segment, not automatic routing");
            SelfTestHost.Check(new JumperRouteCandidate(workspace, frozen, straight).Points.Count == 2,
                "polyline: known straight destination is eligible for mandatory clearance checking");
            var split = JumperBendCommand.Apply(workspace, frozen, "split|1|0.5");
            SelfTestHost.Check(split.Bends.Count == frozen.Bends.Count + 1 && split.ExactPolyline &&
                Math.Abs(JumperAuthoredPath.ChordLength(JumperAuthoredPath.Rounded(workspace, split)) -
                    JumperAuthoredPath.ChordLength(JumperAuthoredPath.Rounded(workspace, frozen))) < 1e-12,
                "polyline: segment split inserts an anchor without intentional path-length change");
            SelfTestHost.Check(Refuses(() => JumperBendCommand.Apply(workspace, frozen, "split|1|1")) &&
                Refuses(() => JumperBendCommand.Apply(workspace, frozen, "remove|256")) &&
                Refuses(() => JumperBendCommand.Apply(workspace, frozen, "height|NaN")),
                "polyline: invalid command fraction/index/nonfinite coordinate cannot stage silent corruption");
            var invalid = LabProject.FromJson(json.Replace("\"pathMode\": \"polyline\"", "\"pathMode\": \"unrecognized\""));
            SelfTestHost.Check(!invalid.Ok, "polyline: unknown saved path mode refuses instead of reinterpreting geometry");
            history.Undo(context, false);
            SelfTestHost.Check(!workspace.Jumpers[0].HasAuthoredPath, "polyline: raw history restores original automatic mode exactly");
            // The public raw model history is not the WPF checked replay gate.
            // UI replay to an unknown automatic destination still refuses by design.
            var legacy = LabProject.FromJson(project.ToJson().Replace("\"schemaVersion\": 25", "\"schemaVersion\": 24")
                .Replace(", \"pathMode\": \"legacy\"", ""));
            SelfTestHost.Check(legacy.Ok && !legacy.Project.Breadboards.Jumpers[0].ExactPolyline &&
                !legacy.Project.Breadboards.Jumpers[0].HasAuthoredPath,
                "polyline: real schema-24 missing-mode migration retains automatic semantics", legacy.Detail);
        }
    }
}
