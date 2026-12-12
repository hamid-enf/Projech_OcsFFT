using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.Core
{
    internal static class JumperGeometryEditTests
    {
        private static BreadboardContactLocation Hole(BreadboardInstance board, int strip, int position)
        {
            var definition = board.Definition.Strips[strip];
            return new BreadboardContactLocation(board.Id, new NetId(definition.Id), position, definition.Kind);
        }
        private static BreadboardWorkspace Fixture(out BreadboardJumper wire)
        {
            var workspace = BreadboardWorkspace.CreateDefault(null);
            var board = workspace.Boards[0];
            wire = new BreadboardJumper("jumper.geometry", Hole(board, 0, 0), Hole(board, 1, 0), JumperRole.Signal, "#E6B84D",
                ParameterSpec.Exact("R", "ohm", .02, new Provenance(SourceKind.UserDefined, "synthetic fixture")),
                new[] { new WireRoutePoint(-.01, -.01, .008), new WireRoutePoint(.01, .01, .008) },
                JumperConductorModel.Estimate(false));
            workspace.AddJumper(wire);
            return workspace;
        }
        private static bool Refuses(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return true; }
            catch (InvalidOperationException) { return true; }
            return false;
        }
        private static void Near(double actual, double expected, string name)
        {
            SelfTestHost.Check(Math.Abs(actual - expected) < 1e-10, name);
        }
        public static void Run()
        {
            BreadboardJumper wire;
            var workspace = Fixture(out wire);
            var seats = new BreadboardSeatMap();
            var context = new JumperEditContext(workspace, seats);
            var replacement = JumperBendOperations.Replace(wire, 0, new WireRoutePoint(-.015, -.01, .009));
            var change = new JumperEditChange(context, wire, replacement, "synthetic geometry-only change");
            SelfTestHost.Check(!change.ChangesElectricalModel && !change.ChangesEndpoints,
                "jumper edit: bends alone never change electrical model or contact identity");
            SelfTestHost.Check(Refuses(() => change.Apply(new JumperEditContext(workspace.Clone(), seats), false)),
                "jumper edit: prepared changes cannot be replayed into a different workspace instance");
            var history = new JumperEditHistory(2);
            history.Commit(change, context, false);
            SelfTestHost.Check(JumperEditValue.Same(JumperEditValue.Find(workspace, wire.Id), replacement) && history.UndoCount == 1,
                "jumper edit: atomic replacement enters history only after success");
            history.Undo(context, false);
            SelfTestHost.Check(JumperEditValue.Same(JumperEditValue.Find(workspace, wire.Id), wire) && history.RedoCount == 1,
                "jumper edit: geometry undo exactly restores bends, parameters and contacts");
            history.Redo(context, false);
            SelfTestHost.Check(JumperEditValue.Same(JumperEditValue.Find(workspace, wire.Id), replacement), "jumper edit: redo restores complete expected candidate");
            var isolated = change.After;
            isolated.Resistance.Validity = new ValidityRange("mutated", "ohm", 0, 1);
            SelfTestHost.Check(change.After.Resistance.Validity == null && replacement.Resistance.Validity == null,
                "jumper edit: public before/after copies cannot mutate retained history parameter validity");
            var board = workspace.Boards[0];
            var destination = Hole(board, 2, 0);
            var rewired = JumperBendOperations.Retarget(workspace, replacement, replacement.Start, destination, true);
            var contactChange = new JumperEditChange(context, replacement, rewired, "explicit end contact change");
            SelfTestHost.Check(contactChange.ChangesElectricalModel && contactChange.ChangesEndpoints,
                "jumper edit: physical hole change is an electrical edit even when visually close");
            SelfTestHost.Check(Refuses(() => history.Commit(contactChange, context, false)) && history.UndoCount == 1 && !contactChange.Applied,
                "jumper edit: missing electrical acknowledgement leaves wire and history unchanged");
            history.Commit(contactChange, context, true);
            SelfTestHost.Check(Refuses(() => history.Undo(context, false)) && history.UndoCount == 2,
                "jumper edit: electrical undo also requires acknowledgement without consuming history");
            history.Undo(context, true);
            var occupiedContext = new JumperEditContext(workspace, seats, hole => hole.Equals(destination));
            SelfTestHost.Check(Refuses(() => history.Redo(occupiedContext, true)) && history.RedoCount == 1,
                "jumper edit: instrument occupying destination blocks redo atomically");
            var originalPlacement = board.Placement;
            board.SetPlacement(new Placement(originalPlacement.X + .01, originalPlacement.Y, originalPlacement.Z, originalPlacement.RotationRadians));
            SelfTestHost.Check(Refuses(() => history.Redo(context, true)) && history.RedoCount == 1,
                "jumper edit: moved board invalidates stale geometry history without overwriting current model");
            board.SetPlacement(originalPlacement);
            history.Redo(context, true);
            var newer = JumperBendOperations.Translate(rewired, new WireRoutePoint(.001, 0, 0));
            workspace.ReplaceJumper(newer);
            SelfTestHost.Check(Refuses(() => history.Undo(context, true)) && JumperEditValue.Same(JumperEditValue.Find(workspace, newer.Id), newer),
                "jumper edit: intervening independent edits are never overwritten by undo");
            var second = new BreadboardInstance(new BoardId("board.second"), "rotated destination", board.Definition,
                new Placement(.2, -.1, .01, .73), board.ElectricalProfile);
            workspace.Add(second);
            var rebased = JumperBendOperations.Retarget(workspace, newer, Hole(second, 0, 0), newer.End, true);
            for (int i = 0; i < newer.Bends.Count; i++)
            {
                double ax, ay, az, bx, by, bz;
                board.LocalToWorld(newer.Bends[i].X, newer.Bends[i].Y, newer.Bends[i].Z, out ax, out ay, out az);
                second.LocalToWorld(rebased.Bends[i].X, rebased.Bends[i].Y, rebased.Bends[i].Z, out bx, out by, out bz);
                Near(ax, bx, "jumper edit: cross-board rebase preserves world X");
                Near(ay, by, "jumper edit: cross-board rebase preserves world Y");
                Near(az, bz, "jumper edit: cross-board rebase preserves world Z");
            }
            var reversed = JumperBendOperations.Reverse(workspace, rebased);
            var twice = JumperBendOperations.Reverse(workspace, reversed);
            SelfTestHost.Check(twice.Start.Equals(rebased.Start) && twice.End.Equals(rebased.End), "jumper edit: double reversal restores endpoint identity");
            for (int i = 0; i < twice.Bends.Count; i++)
            {
                Near(twice.Bends[i].X, rebased.Bends[i].X, "jumper edit: double reverse preserves local bend X up to frame arithmetic");
                Near(twice.Bends[i].Y, rebased.Bends[i].Y, "jumper edit: double reverse preserves local bend Y up to frame arithmetic");
            }
            var text = JumperGeometryText.Format(JumperGeometryText.FromWire(newer));
            var parsed = JumperGeometryText.Parse(text);
            var rebuilt = parsed.Build(context);
            SelfTestHost.Check(JumperEditValue.Same(rebuilt, newer), "jumper edit: draft text roundtrip retains geometry and existing attributed electrical parameters");
            SelfTestHost.Check(Refuses(() => JumperGeometryText.Parse(text + "frame|world\n")), "jumper edit: duplicate frame refuses rather than silently changing coordinate semantics");
            var controls = JumperAuthoredPath.ControlPath(workspace, newer);
            var rounded = JumperAuthoredPath.Rounded(workspace, newer);
            SelfTestHost.Check(rounded[0].Equals(controls[0]) && rounded[rounded.Count - 1].Equals(controls[controls.Count - 1]),
                "jumper edit: shared rendering path preserves exact physical endpoint centers");
            SelfTestHost.Check(JumperAuthoredPath.ChordLength(rounded) <= JumperAuthoredPath.ChordLength(controls) + 1e-12,
                "jumper edit: quadratic rounding remains within control polygon length");
            var profile = JumperGeometryProfile.Create(workspace, newer);
            SelfTestHost.Check(profile.HasExplicitBends && profile.ExplicitCutLengthMetres == newer.Conductor.Length.Typ && profile.ToCsv().Contains("world_x_m"),
                "jumper edit: profile reports actual saved-frame path without inferring conductor cut length");
            var inserted = JumperBendOperations.Insert(newer, 1, new WireRoutePoint(0, 0, .008));
            var removed = JumperBendOperations.Remove(inserted, 1);
            SelfTestHost.Check(JumperEditValue.Same(removed, newer), "jumper edit: insert/delete inverse leaves all electrical fields unchanged");
            SelfTestHost.Check(Refuses(() => JumperBendOperations.Remove(newer, newer.Bends.Count)), "jumper edit: out-of-range bend removal refuses");
            var raised = JumperBendOperations.SetHeight(newer, .015);
            SelfTestHost.Check(raised.Bends[0].Z == .015 && raised.Conductor.Length.Typ == newer.Conductor.Length.Typ,
                "jumper edit: explicit bend height does not infer electrical length");
            var noBends = JumperEditValue.WithBends(newer, new WireRoutePoint[0]);
            SelfTestHost.Check(!JumperGeometryProfile.Create(workspace, noBends).HasExplicitBends,
                "jumper edit: automatic routing metrics are explicitly marked hypothetical rather than pretending to measure rendered obstacle routing");
        }
    }
}
