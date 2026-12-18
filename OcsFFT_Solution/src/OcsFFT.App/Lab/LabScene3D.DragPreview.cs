// =====================================================================
// ENF OcsFFT — App / Lab / LabScene3D.DragPreview.cs
// ---------------------------------------------------------------------
// VH-02: transform-only component drag preview over a STRATIFIED scene.
//
// The drag paths used to call RebuildPlacementPreview on every pointer
// move: a full scene rebuild (every component's meshes, the bench, the
// instruments, the wires) for a gesture that moves ONE part by a few
// millimetres. This file makes the preview O(part + wires) instead:
//
// 1. Rebuild records, per component, the contiguous child range it
//    appended to the flat scene plus the pose its geometry was baked
//    at (ComponentSceneRange). Anchors (first/last child references)
//    are stored so a range that a later overlay removal could have
//    shifted is DETECTED rather than mis-stratified — any mismatch
//    returns false and the caller keeps the old full-rebuild path.
//
// 2. TryPreviewComponentPose moves that range into a private
//    Model3DGroup (identity transform — the rendered image does not
//    change) and then, per pointer move, sets only the group's
//    transform. Geometry keeps its baked pose; picking is unaffected
//    because _pickables is a manual MeshHit list keyed by mesh
//    reference and WPF hit-testing walks the Model3D tree either way.
//
// 3. Wires are NOT part of any component range: their tube meshes are
//    diverted into _wireGroup while AddCircuitWires runs (see
//    AddDynamicMesh), so a preview refreshes only the wire group from
//    the preview placements. Wires follow placements by construction —
//    the design finding that made body-only previews insufficient.
//
// 4. Electrical glyph paths are re-pointed at the preview placements
//    and rebuilt (a no-op while no electrical frame is pinned).
//
// Known, deliberate mid-gesture differences from a full rebuild, all
// self-correcting at gesture end because every commit/cancel path
// Rebuilds: seated-lead styling rides the transform instead of being
// re-rendered detached; authored cable routing keeps the obstacle
// workspace captured at the last real rebuild; pinned physical
// publication sample overlays are NOT transformed (that mode returns
// false and keeps the suppression rebuild of RebuildPlacementPreview).
//
// Handoff: §15; report.txt VH-02 / continuation-15.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        /// <summary>One component's contiguous slice of the flat scene,
        /// recorded at Rebuild time, with the pose its geometry was baked
        /// at and both range anchors for later validation.</summary>
        private sealed class ComponentSceneRange
        {
            internal int First;
            internal int Count;
            internal Model3D FirstChild;
            internal Model3D LastChild;
            internal Placement BuildPose;
        }

        private readonly Dictionary<ComponentInstanceId, ComponentSceneRange> _componentRanges
            = new Dictionary<ComponentInstanceId, ComponentSceneRange>();

        /// <summary>Wire tube meshes live here — attached to the scene
        /// after the component loop in Rebuild — so a preview can clear
        /// and rebuild wires without touching component geometry.</summary>
        private readonly Model3DGroup _wireGroup = new Model3DGroup();

        /// <summary>Non-null only while AddCircuitWires runs; AddDynamicMesh
        /// diverts into it so wire tubes land in _wireGroup and every other
        /// dynamic mesh (component finishes, instruments) keeps landing in
        /// the scene root.</summary>
        private Model3DGroup _wireTarget;

        private Model3DGroup _previewRoot;
        private ComponentInstanceId _previewOwner;
        private int _previewIndex = -1;
        private Placement _previewBuildPose;

        /// <summary>The placements the last Rebuild baked geometry from.
        /// A preview rewrites wires and electrical paths from the preview
        /// dict; EndTransformPreview rewinds them from this reference so a
        /// flattened scene is bit-identical to the pre-gesture one even if
        /// no rebuild follows immediately.</summary>
        private IDictionary<ComponentInstanceId, Placement> _buildPlacements;

        /// <summary>How many components the last Rebuild recorded ranges
        /// for. Zero on an isolated audit renderer (it never Rebuilds).</summary>
        internal int ComponentRangeCount => _componentRanges.Count;

        /// <summary>Wire tubes currently in the preview-refreshable group;
        /// a control-test hook for proving a preview rewires without
        /// touching component geometry.</summary>
        internal int WireGroupChildCount => _wireGroup.Children.Count;

        /// <summary>True while a transform-only preview holds a component
        /// range in its private root.</summary>
        public bool TransformPreviewActive => _previewRoot != null;

        /// <summary>The owner currently held by the transform preview.</summary>
        public ComponentInstanceId TransformPreviewOwner => _previewOwner;

        /// <summary>Recorded by Rebuild after a component's meshes were
        /// appended. Zero-length ranges are not recorded: those components
        /// simply fall back to the full-rebuild preview path.</summary>
        private void RecordComponentRange(ComponentInstanceId owner, int first, Placement buildPose)
        {
            if (owner.IsEmpty || first < 0) return;
            int count = _scene.Children.Count - first;
            if (count <= 0) return;
            _componentRanges[owner] = new ComponentSceneRange
            {
                First = first,
                Count = count,
                FirstChild = _scene.Children[first],
                LastChild = _scene.Children[first + count - 1],
                BuildPose = buildPose
            };
        }

        /// <summary>Rebuild is about to re-stratify everything: the preview's
        /// root dies with _scene.Children.Clear(), so only the bookkeeping
        /// has to be dropped. No child shuffling — the scene is rebuilt
        /// from scratch one line later.</summary>
        private void DiscardTransformPreview()
        {
            _previewRoot = null;
            _previewOwner = default(ComponentInstanceId);
            _previewIndex = -1;
            _previewBuildPose = default(Placement);
        }

        /// <summary>Flatten a live preview back into the scene without a
        /// rebuild: the component's meshes return to their original indices
        /// and the pose goes back to the baked build pose. Gesture-end
        /// paths Rebuild anyway (belt and braces), but this keeps the
        /// invariant local: no caller may observe a nested preview root
        /// after the gesture it belongs to.</summary>
        public void EndTransformPreview()
        {
            Model3DGroup root = _previewRoot;
            if (root == null) return;
            int index = _previewIndex;
            var children = new List<Model3D>(root.Children.Count);
            for (int i = 0; i < root.Children.Count; i++) children.Add(root.Children[i]);
            root.Transform = null;
            _scene.Children.Remove(root);
            root.Children.Clear();
            if (index < 0 || index > _scene.Children.Count) index = _scene.Children.Count;
            for (int i = 0; i < children.Count; i++)
                _scene.Children.Insert(index + i, children[i]);
            // The preview rewrote wires and electrical glyph paths from the
            // preview placements; rewind them from the build placements so
            // the flattened scene equals the pre-gesture one exactly.
            if (_buildPlacements != null && _activeGraph != null)
            {
                RefreshCircuitWires(_buildPlacements, _activeWireRoutes);
                _electricalPlacements = _buildPlacements;
                RebuildElectricalGlyphs();
            }
            DiscardTransformPreview();
        }

        /// <summary>
        /// Move one component's meshes by transform only, refreshing wires
        /// and electrical glyph geometry from <paramref name="previewPlacements"/>.
        /// Returns false whenever the stratified fast path cannot provably
        /// reproduce a full rebuild for this pose — the caller then keeps
        /// the existing RebuildPlacementPreview path, so a failed lookup,
        /// a shifted range, a non-finite pose or a pinned physical
        /// publication can never corrupt the scene.
        /// </summary>
        public bool TryPreviewComponentPose(ComponentInstanceId owner,
            Placement renderPose,
            IDictionary<ComponentInstanceId, Placement> previewPlacements)
        {
            if (owner.IsEmpty || previewPlacements == null) return false;
            if (!FinitePose(renderPose)) return false;
            // A live board-move preview owns the overlay span and the
            // component transforms; a component preview on top of it would
            // double-move ranges. Refuse — the caller keeps the full path.
            if (_boardPreview != null) return false;
            // Pinned physical publication sample overlays are suppressed by
            // RebuildPlacementPreview's try/finally; a transform-only move
            // cannot suppress them, so that mode keeps the full path.
            if (_physicalPublication != null) return false;
            if (_activeGraph == null) return false;

            if (_previewRoot != null)
            {
                if (_previewOwner == owner)
                    return ApplyPreviewTransform(renderPose, previewPlacements);
                // A different owner mid-gesture: flatten the old one first,
                // then continue as a fresh stratification.
                EndTransformPreview();
            }

            if (!_componentRanges.TryGetValue(owner, out ComponentSceneRange range)) return false;
            if (range.First < 0 || range.Count <= 0) return false;
            if (range.First + range.Count > _scene.Children.Count) return false;
            // Anchors prove the recorded slice still sits where Rebuild left
            // it. Any overlay removal that shifted the range shows up here
            // as a reference mismatch and falls back to the full path.
            if (!ReferenceEquals(_scene.Children[range.First], range.FirstChild)) return false;
            if (!ReferenceEquals(_scene.Children[range.First + range.Count - 1], range.LastChild)) return false;
            if (!FinitePose(range.BuildPose)) return false;

            // Move the slice into a private root. The root starts with an
            // identity transform, so the rendered image is unchanged until
            // ApplyPreviewTransform writes the delta.
            var captured = new List<Model3D>(range.Count);
            for (int i = 0; i < range.Count; i++) captured.Add(_scene.Children[range.First + i]);
            for (int i = range.Count - 1; i >= 0; i--) _scene.Children.RemoveAt(range.First + i);
            var root = new Model3DGroup();
            for (int i = 0; i < captured.Count; i++) root.Children.Add(captured[i]);
            _scene.Children.Insert(range.First, root);

            _previewRoot = root;
            _previewOwner = owner;
            _previewIndex = range.First;
            _previewBuildPose = range.BuildPose;
            return ApplyPreviewTransform(renderPose, previewPlacements);
        }

        /// <summary>Write the rigid delta (build pose -> render pose) onto the
        /// preview root and refresh the placement-dependent overlays. Pure
        /// translation is the common case — every current drag path preserves
        /// rotation — and takes the TranslateTransform3D branch.</summary>
        private bool ApplyPreviewTransform(Placement renderPose,
            IDictionary<ComponentInstanceId, Placement> previewPlacements)
        {
            Model3DGroup root = _previewRoot;
            if (root == null) return false;
            Matrix3D delta = PreviewDeltaMatrix(_previewBuildPose, renderPose);
            if (delta.HasInverse == false) return false;
            root.Transform = Math.Abs(delta.M12) < 1e-15 && Math.Abs(delta.M11 - 1) < 1e-12
                ? (Transform3D)new TranslateTransform3D(delta.OffsetX, delta.OffsetY, delta.OffsetZ)
                : new MatrixTransform3D(delta);

            RefreshCircuitWires(previewPlacements, _activeWireRoutes);
            _electricalPlacements = previewPlacements;
            RebuildElectricalGlyphs();
            return true;
        }

        /// <summary>
        /// The rigid transform that carries geometry baked at <paramref name="from"/>
        /// onto <paramref name="to"/>: p' = Rz(dθ)·(p − from) + to, written in
        /// WPF's row-vector convention (p' = p·M) as rotate-then-translate with
        /// translation to − Rz(dθ)·from. The rotation uses the SAME cos/sin
        /// convention the geometry builders bake into meshes, so the delta
        /// cannot disagree with the scene by a sign.
        /// Internal so the control tests can assert the matrix directly.
        /// </summary>
        internal static Matrix3D PreviewDeltaMatrix(Placement from, Placement to)
        {
            double dTheta = to.RotationRadians - from.RotationRadians;
            double cos = Math.Cos(dTheta);
            double sin = Math.Sin(dTheta);
            double rotatedX = from.X * cos - from.Y * sin;
            double rotatedY = from.X * sin + from.Y * cos;
            double tx = to.X - rotatedX;
            double ty = to.Y - rotatedY;
            double tz = to.Z - from.Z;
            return new Matrix3D(
                cos, sin, 0, 0,
                -sin, cos, 0, 0,
                0, 0, 1, 0,
                tx, ty, tz, 1);
        }

        /// <summary>
        /// Routes-only preview for the exact wire path editor: the dialog
        /// moves control points without touching components, so only the
        /// wire group is rebuilt from the candidate routes. Any placement
        /// difference from the build pose returns false — the editor never
        /// moves parts, but a candidate project is opaque here, so the
        /// belt falls back to the full rebuild instead of trusting the
        /// assumption. A live component transform preview also refuses
        /// (it owns the scene's stratification).
        /// </summary>
        public bool TryPreviewWireRoutes(WireRouteMap routes,
            IDictionary<ComponentInstanceId, Placement> previewPlacements)
        {
            if (routes == null || previewPlacements == null) return false;
            if (_physicalPublication != null) return false;
            if (_activeGraph == null || _buildPlacements == null) return false;
            if (_previewRoot != null) return false;
            if (_boardPreview != null) return false;
            if (!SamePoses(previewPlacements, _buildPlacements)) return false;
            RefreshCircuitWires(previewPlacements, routes);
            return true;
        }

        /// <summary>Exact value equality: candidate placements come from the
        /// same document snapshot, so bit-identical doubles are expected and
        /// any arithmetic difference is a real pose change.</summary>
        private static bool SamePoses(IDictionary<ComponentInstanceId, Placement> left,
            IDictionary<ComponentInstanceId, Placement> right)
        {
            if (left.Count != right.Count) return false;
            foreach (var pair in left)
            {
                if (!right.TryGetValue(pair.Key, out Placement other)) return false;
                if (pair.Value.X != other.X || pair.Value.Y != other.Y
                    || pair.Value.Z != other.Z
                    || pair.Value.RotationRadians != other.RotationRadians)
                    return false;
            }
            return true;
        }

        /// <summary>Rebuild every circuit wire into _wireGroup from the given
        /// placements and routes. The group is already attached to the scene
        /// (Rebuild attached it after the component loop); the Contains belt
        /// covers a preview that somehow runs against a detached group.</summary>
        private void RefreshCircuitWires(IDictionary<ComponentInstanceId, Placement> placements,
            WireRouteMap routes, BreadboardWorkspace boards = null)
        {
            if (_activeGraph == null || placements == null) return;
            if (routes != null) _activeWireRoutes = routes;
            // Mirror Rebuild's wiring prologue (BeginCableRouting precedes
            // AddCircuitWires there). Route() reserves every path it returns
            // and RecordCableClearance appends with a fresh serial, so a
            // refresh against a router still holding the previous preview's
            // state would route around its own ghosts and grow the capture
            // until the reservation budget refused the drag outright. A
            // fresh capture per refresh costs what the pre-VH-02 per-move
            // rebuild cost for routing while still skipping every component
            // mesh bake; the gesture-end Rebuild records the authoritative
            // set. The board-move path begins the router itself BEFORE the
            // overlay span (so jumper/lead reservations reach the wire
            // pass, exactly as in Rebuild) and then calls the core only.
            BeginCableRouting(placements, boards);
            RefreshCircuitWiresCore(placements);
        }

        /// <summary>Wire-group rebuild against the router the caller has
        /// already begun — the second half of RefreshCircuitWires, shared
        /// with the board-move preview's begin-once ordering.</summary>
        private void RefreshCircuitWiresCore(IDictionary<ComponentInstanceId, Placement> placements)
        {
            if (_activeGraph == null || placements == null) return;
            _wireGroup.Children.Clear();
            if (!_scene.Children.Contains(_wireGroup)) _scene.Children.Add(_wireGroup);
            AddCircuitWires(_activeGraph, placements, _activeWireRoutes);
        }

        private static bool FinitePose(Placement place)
        {
            return double.IsFinite(place.X) && double.IsFinite(place.Y)
                && double.IsFinite(place.Z) && double.IsFinite(place.RotationRadians);
        }
    }
}
