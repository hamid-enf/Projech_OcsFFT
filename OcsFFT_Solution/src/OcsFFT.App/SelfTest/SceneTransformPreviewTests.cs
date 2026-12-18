using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App
{
    /// <summary>
    /// VH-02 control tests for the stratified transform-only drag preview.
    /// The acceptance shape from report.txt: preview-then-commit is
    /// equivalent to a direct rebuild (pickable count and structure),
    /// picking still resolves the moved part, a refused fast path falls
    /// back safely, and the delta matrix carries a baked pose onto a new
    /// one exactly. Frame-time and allocation budgets are bench
    /// measurements, not self-test claims; what is pinned here is
    /// CORRECTNESS of the fast path and its fallbacks.
    /// </summary>
    internal static class SceneTransformPreviewTests
    {
        public static void Run()
        {
            // The self-test host runs cases on a worker (MTA) thread, but every
            // WPF FrameworkElement — starting with Viewport3D — requires an STA
            // thread (CS-verified: "The calling thread must be STA"). Run the
            // whole case on a dedicated STA thread and rethrow any failure on
            // the caller so RunExternal reports it exactly as before; Join
            // orders all SelfTestHost.Check traffic before the host continues.
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                RunCore();
                return;
            }
            Exception failure = null;
            var sta = new Thread(() => { try { RunCore(); } catch (Exception ex) { failure = ex; } });
            sta.SetApartmentState(ApartmentState.STA);
            sta.IsBackground = true;
            sta.Start();
            sta.Join();
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
        private static void RunCore()
        {
            var template = PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            SelfTestHost.Check(template != null && template.Pins != null && template.Pins.Count >= 2,
                "VH-02 fixture: metal-film resistor template with real pins resolves");

            var a = new ComponentInstanceId("vh02a");
            var b = new ComponentInstanceId("vh02b");
            var graph = new CircuitGraph();
            graph.AddComponent(a, template.Definition, "R1");
            graph.SetPins(a, template.Pins);
            graph.AddComponent(b, template.Definition, "R2");
            graph.SetPins(b, template.Pins);
            var signal = new NetId("vh02sig");
            var ground = new NetId("vh02gnd");
            graph.AddNet(signal, false);
            graph.AddNet(ground, true);
            foreach (var id in new[] { a, b })
            {
                graph.Connect(PinId.Of(id, "1"), signal);
                graph.Connect(PinId.Of(id, "2"), ground);
            }

            var original = new Dictionary<ComponentInstanceId, Placement>
            {
                [a] = new Placement(.06, .04, .01, 0.0),
                [b] = new Placement(-.06, .04, .01, 0.0)
            };

            // ----------------------------------------------------------
            // Baseline rebuild on the production path.
            // ----------------------------------------------------------
            var scene = new LabScene3D(new Viewport3D());
            scene.Rebuild(graph, original);
            var baseline = Snapshot(scene);
            SelfTestHost.Check(scene.ComponentRangeCount == 2,
                "VH-02: Rebuild records a component range for every placed component",
                "ranges=" + scene.ComponentRangeCount);
            SelfTestHost.Check(baseline.Pickables > 0 && baseline.Children > 0,
                "VH-02: fixture scene actually drew pickable geometry",
                "pickables=" + baseline.Pickables + " children=" + baseline.Children);
            SelfTestHost.Check(scene.WireGroupChildCount > 0,
                "VH-02: the two-pin shared net produced wire tubes in the wire group",
                "wires=" + scene.WireGroupChildCount);

            // ----------------------------------------------------------
            // The refused-fast-path contracts: every one of these must
            // return false and leave the scene untouched.
            // ----------------------------------------------------------
            var moved = new Dictionary<ComponentInstanceId, Placement>(original);
            moved[a] = new Placement(.09, .04, .01, 0.0);
            SelfTestHost.Check(!scene.TryPreviewComponentPose(default(ComponentInstanceId), moved[a], moved),
                "VH-02: an empty owner refuses the fast path instead of guessing");
            bool nonFiniteRefused=false;
            try { _ = new Placement(double.NaN, .04, .01, 0.0); }
            catch(ArgumentException) { nonFiniteRefused=true; }
            SelfTestHost.Check(nonFiniteRefused,
                "VH-02: a non-finite pose is refused at the Placement contract, so no preview can ever receive one");
            var stranger = new LabScene3D(new Viewport3D());
            SelfTestHost.Check(!stranger.TryPreviewComponentPose(a, moved[a], moved),
                "VH-02: a renderer that never rebuilt has no ranges and refuses the fast path");
            SelfTestHost.Check(Snapshot(stranger).Children == 0
                    && Snapshot(stranger).Pickables == 0,
                "VH-02: a refused fast path on an empty renderer draws nothing");
            var afterRefusals = Snapshot(scene);
            SameSnapshot(baseline, afterRefusals,
                "VH-02: refused fast paths leave the scene byte-for-byte structurally identical");

            // ----------------------------------------------------------
            // The preview itself: stratify, move by transform, keep
            // picking identity, refresh wires, then flatten.
            // ----------------------------------------------------------
            SelfTestHost.Check(scene.TryPreviewComponentPose(a, moved[a], moved),
                "VH-02: the fast path accepts a valid pose over recorded ranges");
            int cableSerialFirst = scene.CableClearanceRouteCount;
            SelfTestHost.Check(cableSerialFirst > 0,
                "VH-02: the preview wire refresh recaptures the cable workspace",
                "serial=" + cableSerialFirst);
            SelfTestHost.Check(scene.TransformPreviewActive && scene.TransformPreviewOwner == a,
                "VH-02: the preview reports the owner it is holding");
            var during = Snapshot(scene);
            SelfTestHost.Check(during.Pickables == baseline.Pickables,
                "VH-02: a transform preview never adds or removes pickable meshes",
                "baseline=" + baseline.Pickables + " during=" + during.Pickables);

            // Picking after the drag: the moved part must resolve at its
            // NEW position, and its OLD position must no longer resolve
            // to it (the meshes all ride the preview root).
            var hitNew = scene.Pick(new RayHitTestParameters(
                new Point3D(moved[a].X, moved[a].Y, .5), new Vector3D(0, 0, -1)));
            SelfTestHost.Check(hitNew.Hit && hitNew.Component == a,
                "VH-02: a ray at the previewed position picks the dragged component",
                "hit=" + hitNew.Hit + " component=" + hitNew.Component);
            var hitOld = scene.Pick(new RayHitTestParameters(
                new Point3D(original[a].X, original[a].Y, .5), new Vector3D(0, 0, -1)));
            SelfTestHost.Check(!hitOld.Hit || hitOld.Component != a,
                "VH-02: a ray at the vacated position no longer picks the dragged component",
                "component=" + hitOld.Component);

            // Second sample through the UPDATE path (same owner): the
            // transform is rewritten in place, no re-stratification.
            var further = new Dictionary<ComponentInstanceId, Placement>(moved);
            further[a] = new Placement(.09, .055, .01, 0.0);
            SelfTestHost.Check(scene.TryPreviewComponentPose(a, further[a], further),
                "VH-02: a second sample for the same owner updates the held transform");
            int cableSerialSecond = scene.CableClearanceRouteCount;
            SelfTestHost.Check(cableSerialSecond == cableSerialFirst,
                "VH-02: successive preview refreshes recapture instead of accumulating cable reservations",
                "first=" + cableSerialFirst + " second=" + cableSerialSecond);
            SelfTestHost.Check(scene.TransformPreviewActive && scene.TransformPreviewOwner == a,
                "VH-02: the update path keeps holding the same owner");
            int wiresBeforeEnd = scene.WireGroupChildCount;
            SelfTestHost.Check(wiresBeforeEnd > 0,
                "VH-02: preview wire refresh rebuilt the wire group from preview placements",
                "wires=" + wiresBeforeEnd);

            scene.EndTransformPreview();
            SelfTestHost.Check(!scene.TransformPreviewActive,
                "VH-02: ending the preview clears the stratified root");
            var flattened = Snapshot(scene);
            SameSnapshot(baseline, flattened,
                "VH-02: end-of-preview restores the exact baseline structure",
                "end restored the ORIGINAL build pose, baseline was captured at that pose");

            // ----------------------------------------------------------
            // preview-then-commit ≡ direct rebuild: the SAME scene runs a
            // preview then a real Rebuild at the new placements (what a
            // commit does); a FRESH scene Rebuilds at the new placements
            // directly. Both must produce the identical structure.
            // ----------------------------------------------------------
            SelfTestHost.Check(scene.TryPreviewComponentPose(a, moved[a], moved),
                "VH-02: the second gesture stratifies again after ranges were re-recorded");
            scene.Rebuild(graph, moved);           // the commit-shaped rebuild
            var viaPreview = Snapshot(scene);

            var direct = new LabScene3D(new Viewport3D());
            direct.Rebuild(graph, moved);          // the direct rebuild
            var directSnap = Snapshot(direct);
            SameSnapshot(directSnap, viaPreview,
                "VH-02: preview-then-commit ≡ direct rebuild (children, pickables, bounds)");

            // A fresh gesture on the rebuilt scene must still find its
            // ranges: Rebuild re-records them after discarding the old.
            SelfTestHost.Check(direct.ComponentRangeCount == 2,
                "VH-02: ranges are re-recorded by every rebuild");
            SelfTestHost.Check(direct.TryPreviewComponentPose(b,
                    new Placement(-.06, .07, .01, 0.0),
                    new Dictionary<ComponentInstanceId, Placement>
                    {
                        [a] = moved[a],
                        [b] = new Placement(-.06, .07, .01, 0.0)
                    }),
                "VH-02: a fresh gesture on a rebuilt scene finds its ranges");
            direct.EndTransformPreview();

            // ----------------------------------------------------------
            // The delta matrix: exact carry of a baked pose onto a new
            // one, rotation included (row-vector WPF convention).
            // ----------------------------------------------------------
            CheckDeltaMatrix(new Placement(.06, .04, .01, 0.0),
                new Placement(.09, .04, .01, 0.0),
                "pure translation keeps every baked point on the line");
            CheckDeltaMatrix(new Placement(.06, .04, .01, 0.0),
                new Placement(.09, .04, .015, 0.0),
                "a lift rides the same exact translate on Z");
            CheckDeltaMatrix(new Placement(.06, .04, .01, 0.3),
                new Placement(.09, .02, .012, 1.1),
                "rotation plus translation carries the baked pose exactly");
            CheckDeltaMatrix(new Placement(-.05, .03, .008, -1.2),
                new Placement(-.05, .03, .008, -1.2),
                "identity delta maps every point to itself");

            // Rotation-only about the part: centre must not drift.
            var spinFrom = new Placement(.02, .02, .01, 0.0);
            var spinTo = new Placement(.02, .02, .01, Math.PI / 2);
            var spin = LabScene3D.PreviewDeltaMatrix(spinFrom, spinTo);
            var centre = spin.Transform(new Point3D(.02, .02, .01));
            SelfTestHost.Check(
                Math.Abs(centre.X - .02) < 1e-12 && Math.Abs(centre.Y - .02) < 1e-12
                && Math.Abs(centre.Z - .01) < 1e-12,
                "VH-02: rotation about a fixed centre never drifts the part",
                "centre=" + centre);

            // The exact wire path editor's routes-only preview path.
            WireRoutesPreview(scene, graph, moved, a, b);

            // The board-drag fast path: rigid translation with the
            // hole-riding overlay span re-drawn, refusal of non-rigid
            // candidates, and no reservation/child accumulation.
            BoardMovePreview(scene, graph, original, a, b);

            SelfTestHost.Check(true, "VH-02 scene transform preview: stratified drag, wire group and delta matrix");
        }

        /// <summary>The path editor moves control points only: an authored
        /// route must be accepted and refresh just the wire group; drifted
        /// placements and a live component transform preview must refuse.</summary>
        private static void WireRoutesPreview(LabScene3D scene, CircuitGraph graph,
            IDictionary<ComponentInstanceId, Placement> placements,
            ComponentInstanceId a, ComponentInstanceId b)
        {
            // The previous section left this scene built at the moved
            // placements; rebuild at exactly the poses under test so the
            // routes-only equality belt sees a matching build.
            scene.Rebuild(graph, placements);
            var routes = new WireRouteMap();
            routes.Add(new WireRoute(new WireRouteId("preview.route"), PinId.Of(a, "1"),
                PinId.Of(b, "1"), new[] { new WireRoutePoint(0, 0, 0.004) },
                WireRoutingMode.Pcb45, 0xFFCC4444, 0.0004));
            int before = scene.WireGroupChildCount;
            bool accepted = scene.TryPreviewWireRoutes(routes, placements);
            SelfTestHost.Check(accepted && scene.WireGroupChildCount > 0,
                "VH-02: wire-route preview is accepted and rebuilds the wire group",
                "accepted=" + accepted + " before=" + before
                + " after=" + scene.WireGroupChildCount);

            // A candidate that also moved a part is not routes-only.
            var drifted = new Dictionary<ComponentInstanceId, Placement>(placements);
            drifted[a] = new Placement(.09, .04, .01, 0.0);
            SelfTestHost.Check(!scene.TryPreviewWireRoutes(new WireRouteMap(), drifted),
                "VH-02: wire-route preview refuses candidate placements that moved");

            // While a component transform preview owns the stratification,
            // the routes-only path refuses instead of interleaving.
            var movedPlacements = MoveOwner(placements, a, .11, .03);
            scene.TryPreviewComponentPose(a, new Placement(.11, .03, .01, 0.0), movedPlacements);
            SelfTestHost.Check(!scene.TransformPreviewActive
                    || !scene.TryPreviewWireRoutes(routes, placements),
                "VH-02: wire-route preview refuses while a component transform preview is active");
            scene.EndTransformPreview();
            scene.Rebuild(graph, placements);
        }

        private static IDictionary<ComponentInstanceId, Placement> MoveOwner(
            IDictionary<ComponentInstanceId, Placement> placements,
            ComponentInstanceId owner, double x, double y)
        {
            var copy = new Dictionary<ComponentInstanceId, Placement>(placements);
            Placement pose = copy[owner];
            copy[owner] = new Placement(x, y, pose.Z, pose.RotationRadians);
            return copy;
        }

        /// <summary>Board-drag fast path control test: the rigid law
        /// (same pure translation everywhere, rotation refuses), the
        /// overlay span re-draw (children/pickables stable across moves,
        /// cable reservations recaptured not accumulated), picking at the
        /// moved pose, refusal while a component/routes preview owns the
        /// scene, the belt restore, and a jumper-carrying board whose
        /// overlays are re-drawn instead of translated.</summary>
        private static void BoardMovePreview(LabScene3D scene, CircuitGraph graph,
            IDictionary<ComponentInstanceId, Placement> original,
            ComponentInstanceId a, ComponentInstanceId b)
        {
            scene.Rebuild(graph, original);
            var baseline = Snapshot(scene);
            SelfTestHost.Check(scene.ComponentRangeCount == 2 && baseline.Children > 0,
                "VH-02 board: fixture rebuilt with component ranges over the default board",
                "ranges=" + scene.ComponentRangeCount + " children=" + baseline.Children);

            const double dx = .012, dy = .005;
            var buildBoards = BreadboardWorkspace.CreateDefault(
                BreadboardElectricalProfile.CreateGenericEstimate());
            Placement boardBuild = buildBoards.Boards[0].Placement;
            var candidateBoards = buildBoards.Clone();
            candidateBoards.Boards[0].SetPlacement(new Placement(
                boardBuild.X + dx, boardBuild.Y + dy, boardBuild.Z, boardBuild.RotationRadians));
            var translated = TranslatePlacements(original, dx, dy);

            // ---- refusals: none may mutate the scene ----
            var rotated = new Dictionary<ComponentInstanceId, Placement>(translated);
            rotated[a] = new Placement(translated[a].X, translated[a].Y, translated[a].Z, 0.5);
            var oneOnly = new Dictionary<ComponentInstanceId, Placement> { [a] = translated[a] };
            var unmoved = new Dictionary<ComponentInstanceId, Placement>(original);
            SelfTestHost.Check(!scene.TryPreviewBoardMove(candidateBoards, rotated),
                "VH-02 board: a rotated part refuses the rigid law instead of guessing");
            SelfTestHost.Check(!scene.TryPreviewBoardMove(candidateBoards, oneOnly),
                "VH-02 board: a candidate that dropped a placement refuses");
            SelfTestHost.Check(!scene.TryPreviewBoardMove(buildBoards, unmoved),
                "VH-02 board: a candidate with nothing to move refuses");
            SameSnapshot(baseline, Snapshot(scene),
                "VH-02 board: refused board previews leave the scene structurally identical");

            // ---- accept: rigid translate, span re-draw, picking follows ----
            SelfTestHost.Check(scene.TryPreviewBoardMove(candidateBoards, translated),
                "VH-02 board: a rigid board+parts translation is accepted");
            SelfTestHost.Check(scene.BoardTransformPreviewActive
                    && scene.BoardPreviewMutatedChildCount > 0,
                "VH-02 board: the preview reports the component children it holds by transform",
                "mutated=" + scene.BoardPreviewMutatedChildCount);
            int serialFirst = scene.CableClearanceRouteCount;
            SelfTestHost.Check(serialFirst > 0,
                "VH-02 board: the overlay re-draw recaptured the cable workspace",
                "serial=" + serialFirst);
            var during = Snapshot(scene);
            SelfTestHost.Check(during.Pickables == baseline.Pickables
                    && during.Children == baseline.Children,
                "VH-02 board: span re-draw keeps child and pickable counts (no accumulation)",
                "baseline p=" + baseline.Pickables + " c=" + baseline.Children
                + " | during p=" + during.Pickables + " c=" + during.Children);
            var hitNew = scene.Pick(new RayHitTestParameters(
                new Point3D(original[a].X + dx, original[a].Y + dy, .5), new Vector3D(0, 0, -1)));
            SelfTestHost.Check(hitNew.Hit && hitNew.Component == a,
                "VH-02 board: a ray at the translated position picks the moved part",
                "hit=" + hitNew.Hit + " component=" + hitNew.Component);
            var hitOld = scene.Pick(new RayHitTestParameters(
                new Point3D(original[a].X, original[a].Y, .5), new Vector3D(0, 0, -1)));
            SelfTestHost.Check(!hitOld.Hit || hitOld.Component != a,
                "VH-02 board: the vacated position no longer picks the moved part",
                "component=" + hitOld.Component);

            // ---- second move: recomposed from the original, still stable ----
            const double dx2 = .02, dy2 = .01;
            var candidate2 = buildBoards.Clone();
            candidate2.Boards[0].SetPlacement(new Placement(
                boardBuild.X + dx2, boardBuild.Y + dy2, boardBuild.Z, boardBuild.RotationRadians));
            var translated2 = TranslatePlacements(original, dx2, dy2);
            SelfTestHost.Check(scene.TryPreviewBoardMove(candidate2, translated2),
                "VH-02 board: a second move of the same rigid set is accepted");
            int serialSecond = scene.CableClearanceRouteCount;
            SelfTestHost.Check(serialSecond == serialFirst,
                "VH-02 board: successive moves recapture cable reservations instead of accumulating",
                "first=" + serialFirst + " second=" + serialSecond);
            var during2 = Snapshot(scene);
            SelfTestHost.Check(during2.Pickables == during.Pickables
                    && during2.Children == during.Children,
                "VH-02 board: the second move neither adds nor drops scene objects",
                "first p=" + during.Pickables + " c=" + during.Children
                + " | second p=" + during2.Pickables + " c=" + during2.Children);
            var hitSecond = scene.Pick(new RayHitTestParameters(
                new Point3D(original[a].X + dx2, original[a].Y + dy2, .5), new Vector3D(0, 0, -1)));
            SelfTestHost.Check(hitSecond.Hit && hitSecond.Component == a,
                "VH-02 board: the delta is recomposed from the build pose, never accumulated",
                "hit=" + hitSecond.Hit + " component=" + hitSecond.Component);

            // ---- other previews refuse while the board preview owns the scene ----
            SelfTestHost.Check(!scene.TryPreviewComponentPose(a, translated[a], translated),
                "VH-02 board: a component preview refuses while a board preview is active");
            SelfTestHost.Check(!scene.TryPreviewWireRoutes(new WireRouteMap(), original),
                "VH-02 board: a routes-only preview refuses while a board preview is active");

            // ---- belt restore without a rebuild ----
            scene.EndBoardTransformPreview();
            SelfTestHost.Check(!scene.BoardTransformPreviewActive,
                "VH-02 board: ending the preview clears the board state");
            var restored = scene.Pick(new RayHitTestParameters(
                new Point3D(original[a].X, original[a].Y, .5), new Vector3D(0, 0, -1)));
            SelfTestHost.Check(restored.Hit && restored.Component == a,
                "VH-02 board: the belt restore returns held children to the build pose",
                "hit=" + restored.Hit + " component=" + restored.Component);

            // ---- a jumper rides the board: its overlays are RE-DRAWN ----
            var jumperBoards = BreadboardWorkspace.CreateDefault(
                BreadboardElectricalProfile.CreateGenericEstimate());
            jumperBoards.AddJumper(BreadboardJumper.Estimated("vh02boardj",
                new BreadboardContactLocation(new NetId("bb.tl.00"), 0, BreadboardContactKind.TerminalStrip),
                new BreadboardContactLocation(new NetId("bb.tl.01"), 0, BreadboardContactKind.TerminalStrip),
                JumperRole.Signal, "#3366CC"));
            scene.Rebuild(graph, original, null, jumperBoards);
            var jumperBaseline = Snapshot(scene);
            SelfTestHost.Check(jumperBaseline.Pickables > baseline.Pickables,
                "VH-02 board: the jumper fixture drew its tube and boots",
                "jumper p=" + jumperBaseline.Pickables + " plain p=" + baseline.Pickables);
            var jumperCandidate = jumperBoards.Clone();
            Placement jumpBuild = jumperCandidate.Boards[0].Placement;
            jumperCandidate.Boards[0].SetPlacement(new Placement(
                jumpBuild.X + dx, jumpBuild.Y + dy, jumpBuild.Z, jumpBuild.RotationRadians));
            SelfTestHost.Check(scene.TryPreviewBoardMove(jumperCandidate, translated),
                "VH-02 board: a board carrying a jumper is accepted (the jumper is re-drawn, not translated)");
            var jumperDuring = Snapshot(scene);
            SelfTestHost.Check(jumperDuring.Pickables == jumperBaseline.Pickables
                    && jumperDuring.Children == jumperBaseline.Children,
                "VH-02 board: the jumper overlay re-draw does not accumulate children or picks",
                "baseline p=" + jumperBaseline.Pickables + " c=" + jumperBaseline.Children
                + " | during p=" + jumperDuring.Pickables + " c=" + jumperDuring.Children);
            SelfTestHost.Check(scene.CableClearanceRouteCount > 0,
                "VH-02 board: jumper and wire reservations were recaptured for the moved board",
                "serial=" + scene.CableClearanceRouteCount);
            scene.EndBoardTransformPreview();
            scene.Rebuild(graph, original);
        }

        private static Dictionary<ComponentInstanceId, Placement> TranslatePlacements(
            IDictionary<ComponentInstanceId, Placement> source, double dx, double dy)
        {
            var copy = new Dictionary<ComponentInstanceId, Placement>();
            foreach (var pair in source)
                copy[pair.Key] = new Placement(pair.Value.X + dx, pair.Value.Y + dy,
                    pair.Value.Z, pair.Value.RotationRadians);
            return copy;
        }

        private static void CheckDeltaMatrix(Placement from, Placement to, string what)
        {
            var m = LabScene3D.PreviewDeltaMatrix(from, to);
            // A point rigidly attached to the part at build time: half a
            // body length along the part's axis, lifted by a quarter body.
            const double half = .00315;
            const double lift = .00115;
            var localAxis = new Vector3D(Math.Cos(from.RotationRadians) * half,
                Math.Sin(from.RotationRadians) * half, lift);
            var baked = new Point3D(from.X + localAxis.X, from.Y + localAxis.Y, from.Z + localAxis.Z);
            var expected = new Point3D(
                to.X + Math.Cos(to.RotationRadians) * half,
                to.Y + Math.Sin(to.RotationRadians) * half,
                to.Z + lift);
            var mapped = m.Transform(baked);
            double error = Math.Abs(mapped.X - expected.X) + Math.Abs(mapped.Y - expected.Y)
                + Math.Abs(mapped.Z - expected.Z);
            SelfTestHost.Check(error < 1e-9,
                "VH-02 delta matrix: " + what,
                "error=" + error.ToString("E2", System.Globalization.CultureInfo.InvariantCulture));
            // Determinant must stay +1 (no mirroring, no scaling).
            SelfTestHost.Check(Math.Abs(m.M11 * m.M22 - m.M12 * m.M21 - 1) < 1e-9,
                "VH-02 delta matrix: " + what + " keeps unit determinant",
                "det=" + (m.M11 * m.M22 - m.M12 * m.M21));
        }

        /// <summary>Structural equivalence for the control tests: identical
        /// child counts, pickable counts, mesh counts, type nesting and a
        /// bounds union equal to 1 nm. Geometry is baked, so two rebuilds
        /// of one document are bit-identical in double maths; 1e-9 absorbs
        /// only the union's accumulation order.</summary>
        private static void SameSnapshot(SceneSnapshot expected, SceneSnapshot actual,
            string message, string detail = null)
        {
            bool same = expected.Pickables == actual.Pickables
                && expected.Children == actual.Children
                && expected.Meshes == actual.Meshes
                && string.Equals(expected.Types, actual.Types, StringComparison.Ordinal)
                && Near(expected.Union, actual.Union);
            SelfTestHost.Check(same, message,
                (detail == null ? "" : detail + " | ")
                + "expected p=" + expected.Pickables + " c=" + expected.Children
                + " m=" + expected.Meshes + " | actual p=" + actual.Pickables
                + " c=" + actual.Children + " m=" + actual.Meshes
                + " | unionError=" + UnionError(expected.Union, actual.Union)
                + " | typesEqual="
                + string.Equals(expected.Types, actual.Types, StringComparison.Ordinal));
        }

        private static bool Near(Rect3D a, Rect3D b)
        {
            if (a.IsEmpty || b.IsEmpty) return a.IsEmpty && b.IsEmpty;
            return UnionError(a, b) < 1e-9;
        }

        private static double UnionError(Rect3D a, Rect3D b)
        {
            if (a.IsEmpty || b.IsEmpty) return a.IsEmpty == b.IsEmpty ? 0 : double.PositiveInfinity;
            return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z)
                + Math.Abs(a.SizeX - b.SizeX) + Math.Abs(a.SizeY - b.SizeY)
                + Math.Abs(a.SizeZ - b.SizeZ);
        }

        /// <summary>Structural fingerprint of a FLAT scene: child count,
        /// pickable identity count, child type sequence and the union of
        /// every mesh's (transform-free, baked) bounds. Two rebuilds of
        /// the same document must agree on all of it.</summary>
        private static SceneSnapshot Snapshot(LabScene3D scene)
        {
            var types = new System.Text.StringBuilder();
            var union = Rect3D.Empty;
            int meshes = 0;
            Walk(scene.Scene.Children, types, ref union, ref meshes);
            return new SceneSnapshot(scene.PickableCount, scene.Scene.Children.Count,
                meshes, types.ToString(), union);
        }

        private static void Walk(Model3DCollection children, System.Text.StringBuilder types,
            ref Rect3D union, ref int meshes)
        {
            for (int i = 0; i < children.Count; i++)
            {
                Model3D model = children[i];
                if (model is Model3DGroup group)
                {
                    types.Append('(');
                    Walk(group.Children, types, ref union, ref meshes);
                    types.Append(')');
                }
                else if (model is GeometryModel3D mesh)
                {
                    types.Append('M');
                    meshes++;
                    if (mesh.Geometry is MeshGeometry3D geometry && geometry.Bounds.IsEmpty == false)
                    {
                        var bounds = geometry.Bounds;
                        if (union.IsEmpty) union = bounds;
                        else union.Union(bounds);
                    }
                }
                else types.Append('?');
            }
        }

        private readonly struct SceneSnapshot
        {
            internal readonly int Pickables;
            internal readonly int Children;
            internal readonly int Meshes;
            internal readonly string Types;
            internal readonly Rect3D Union;
            internal SceneSnapshot(int pickables, int children, int meshes, string types, Rect3D union)
            {
                Pickables = pickables;
                Children = children;
                Meshes = meshes;
                Types = types;
                Union = union;
            }
        }
    }
}
