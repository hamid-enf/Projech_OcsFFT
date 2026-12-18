// =====================================================================
// ENF OcsFFT — App / Lab / LabScene3D.BoardPreview.cs
// ---------------------------------------------------------------------
// VH-02 board-drag fast path (design note: report continuation-19).
//
// Board drag used to call RebuildPlacementPreview on every pointer move —
// a full scene rebuild whose dominant cost is re-baking every component
// body (ProfileBody, physical assembly visuals, materials) for a gesture
// that translates the board and the parts on it by a few millimetres.
// This file makes the preview O(rigid move + overlays) instead:
//
// 1. RIGID LAW. Every placement difference between the build document
//    and the candidate must be the SAME pure translation (identical
//    rotation, identical delta for every moved component and board).
//    Anything else — a rotated part, a second board moving differently,
//    a missing id — refuses to false and the caller keeps the verbatim
//    RebuildPlacementPreview path, so a non-rigid candidate can never
//    corrupt the scene.
//
// 2. RIDING OVERLAYS ARE RE-DRAWN, NOT TRANSLATED. Breadboard instances,
//    jumpers and instrument bodies/leads are drawn from board-hole
//    coordinates: a jumper endpoint and a scope tip ride the board, but
//    their other ends (the table, another board) do not — a rigid
//    transform cannot carry them, they must be re-routed. Rebuild draws
//    that whole phase contiguously between AddStaticEnvironment and the
//    component loop; Rebuild records that span, and a preview removes the
//    span, re-runs the SAME draw calls with the candidate workspace in
//    Rebuild's exact order (instances, cable prologue, jumpers, supply,
//    generator, scope) and moves the freshly appended block back into the
//    span. Pickables and scene warnings are snapshotted/restored the same
//    way, so a second move starts from the captured baseline — no
//    accumulation (the VH-02c ghost class).
//
// 3. COMPONENT BODIES RIDE BY TRANSFORM. Each moved component's recorded
//    range keeps its meshes in place; only child transforms are composed
//    with the translation (originals snapshotted once, recomposed from
//    the ORIGINAL every move so deltas never accumulate) and every
//    component range index is carried across the span-size change. The
//    dominant body-bake cost is skipped; geometry, picking identity and
//    seat styling are untouched.
//
// 4. WIRES + GLYPHS follow the preview placements through the same
//    prologue-mirrored refresh the component preview uses, except the
//    cable router is begun ONCE above the span so jumper/lead
//    reservations are visible to the wire pass exactly as in Rebuild.
//
// Gesture end always Rebuilds (Finish/Cancel/refusal all do), which
// discards this state; EndBoardTransformPreview is the belt for tests
// and any future flatten-without-rebuild caller.
//
// Handoff: report.txt continuation-19 (BoardDrag fast path design+close).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        /// <summary>Rebuild-recorded span of the riding-overlay phase:
        /// breadboard instances through instrument leads. Children and
        /// pickables between these markers are re-drawn when board holes
        /// move; everything before (studio/bench) and after (component
        /// ranges, wire group, electrical layer) is not.</summary>
        private int _spanFirst = -1, _spanEnd = -1, _spanPickFirst = -1, _spanPickEnd = -1;

        private sealed class BoardPreviewState
        {
            internal double Dx, Dy, Dz;
            /// <summary>Current span ends after the latest re-draw.</summary>
            internal int SpanEnd;
            internal int SpanPickEnd;
            internal int WarningsSnapshot;
            internal Dictionary<string, Point3D[]> PathsSnapshot;
            /// <summary>Component ranges at capture time, so a flatten
            /// restores the exact Rebuild indices after span arithmetic.</summary>
            internal List<ComponentInstanceId> RangeIds = new List<ComponentInstanceId>();
            internal List<int> RangeInitialFirst = new List<int>();
            internal List<ComponentInstanceId> MovedIds = new List<ComponentInstanceId>();
            internal List<Model3D> MovedChildren = new List<Model3D>();
            internal List<Transform3D> MovedOriginals = new List<Transform3D>();
        }

        private BoardPreviewState _boardPreview;

        /// <summary>True while a board-move preview holds mutated
        /// component transforms and a re-drawn overlay span.</summary>
        public bool BoardTransformPreviewActive => _boardPreview != null;

        /// <summary>Component children currently carried by transform
        /// (control-test hook: zero means the fast path moved nothing).</summary>
        internal int BoardPreviewMutatedChildCount =>
            _boardPreview == null ? -1 : _boardPreview.MovedChildren.Count;

        /// <summary>
        /// Move the board and every part riding it by transform only,
        /// re-drawing the hole-riding overlays (boards, jumpers, instrument
        /// leads) from <paramref name="previewBoards"/>. Returns false for
        /// any candidate this path cannot provably reproduce — the caller
        /// then keeps the verbatim RebuildPlacementPreview, so a failed
        /// law, a missing range or a pinned physical publication can never
        /// leave a half-moved scene.
        /// </summary>
        public bool TryPreviewBoardMove(BreadboardWorkspace previewBoards,
            IDictionary<ComponentInstanceId, Placement> previewPlacements)
        {
            if (previewBoards == null || previewPlacements == null) return false;
            if (_physicalPublication != null) return false;
            if (_activeGraph == null || _buildPlacements == null || _activeBreadboards == null) return false;
            // A component or routes preview owns the scene's stratification.
            if (_previewRoot != null) return false;
            if (_spanFirst < 0 || _spanEnd < _spanFirst
                || _spanPickFirst < 0 || _spanPickEnd < _spanPickFirst) return false;
            if (previewPlacements.Count != _buildPlacements.Count) return false;

            // 1. One rigid translation law across every placement change.
            bool hasDelta = false;
            double dx = 0, dy = 0, dz = 0;
            foreach (var pair in _buildPlacements)
            {
                if (!previewPlacements.TryGetValue(pair.Key, out Placement to)) return false;
                Placement from = pair.Value;
                if (from.X == to.X && from.Y == to.Y && from.Z == to.Z
                    && from.RotationRadians == to.RotationRadians) continue;
                if (from.RotationRadians != to.RotationRadians) return false;
                if (!double.IsFinite(to.X) || !double.IsFinite(to.Y) || !double.IsFinite(to.Z)) return false;
                double tx = to.X - from.X, ty = to.Y - from.Y, tz = to.Z - from.Z;
                if (!hasDelta) { hasDelta = true; dx = tx; dy = ty; dz = tz; }
                else if (tx != dx || ty != dy || tz != dz) return false;
            }
            if (!hasDelta) return false;

            // 2. The board set is identical; each board is unchanged or
            //    carried by the same translation (rotation changes refuse).
            if (previewBoards.Boards.Count != _activeBreadboards.Boards.Count) return false;
            foreach (BreadboardInstance board in previewBoards.Boards)
            {
                BreadboardInstance build = null;
                foreach (BreadboardInstance candidate in _activeBreadboards.Boards)
                    if (candidate.Id.Equals(board.Id)) { build = candidate; break; }
                if (build == null) return false;
                Placement f = build.Placement, t = board.Placement;
                if (f.X == t.X && f.Y == t.Y && f.Z == t.Z && f.RotationRadians == t.RotationRadians) continue;
                if (f.RotationRadians != t.RotationRadians) return false;
                if (t.X - f.X != dx || t.Y - f.Y != dy || t.Z - f.Z != dz) return false;
            }

            // 3. The moved component set (candidate minus build) must have
            //    valid recorded ranges; on the first move the anchors are
            //    proven, on later moves the previously carried indices are.
            var movedIds = new List<ComponentInstanceId>();
            foreach (var pair in previewPlacements)
            {
                if (!_buildPlacements.TryGetValue(pair.Key, out Placement build)) return false;
                if (build.X == pair.Value.X && build.Y == pair.Value.Y && build.Z == pair.Value.Z
                    && build.RotationRadians == pair.Value.RotationRadians) continue;
                movedIds.Add(pair.Key);
            }
            if (_boardPreview == null)
            {
                foreach (ComponentInstanceId id in movedIds)
                {
                    if (!_componentRanges.TryGetValue(id, out ComponentSceneRange range)) return false;
                    if (range.First < _spanEnd || range.First + range.Count > _scene.Children.Count) return false;
                    if (!ReferenceEquals(_scene.Children[range.First], range.FirstChild)) return false;
                    if (!ReferenceEquals(_scene.Children[range.First + range.Count - 1], range.LastChild)) return false;
                    if (!FinitePose(range.BuildPose)) return false;
                }
                if (!CaptureBoardPreviewBaseline(movedIds, dx, dy, dz)) return false;
            }
            try
            {
                return ApplyBoardPreview(previewBoards, previewPlacements, dx, dy, dz, movedIds);
            }
            catch (ArgumentException) { DiscardBoardPreview(); return false; }
            catch (InvalidOperationException) { DiscardBoardPreview(); return false; }
        }

        /// <summary>Snapshot the build-state side effects the overlay span
        /// may rewrite (warnings, jumper path map, every range index and
        /// every child transform of the moved components) before the first
        /// move mutates anything.</summary>
        private bool CaptureBoardPreviewBaseline(List<ComponentInstanceId> movedIds,
            double dx, double dy, double dz)
        {
            var state = new BoardPreviewState
            {
                Dx = dx, Dy = dy, Dz = dz,
                SpanEnd = _spanEnd,
                SpanPickEnd = _spanPickEnd,
                WarningsSnapshot = _sceneWarnings.Count,
                PathsSnapshot = new Dictionary<string, Point3D[]>(_electricalJumperPaths, StringComparer.Ordinal)
            };
            foreach (var pair in _componentRanges)
            {
                state.RangeIds.Add(pair.Key);
                state.RangeInitialFirst.Add(pair.Value.First);
            }
            foreach (ComponentInstanceId id in movedIds)
            {
                if (!_componentRanges.TryGetValue(id, out ComponentSceneRange range)) return false;
                state.MovedIds.Add(id);
                for (int i = 0; i < range.Count; i++)
                {
                    Model3D child = _scene.Children[range.First + i];
                    state.MovedChildren.Add(child);
                    state.MovedOriginals.Add(child.Transform);
                }
            }
            _boardPreview = state;
            return true;
        }

        private bool ApplyBoardPreview(BreadboardWorkspace previewBoards,
            IDictionary<ComponentInstanceId, Placement> previewPlacements,
            double dx, double dy, double dz, List<ComponentInstanceId> movedIds)
        {
            BoardPreviewState state = _boardPreview;
            if (state == null) return false;
            // The gesture moves one rigid set: a candidate that changed the
            // moved set mid-drag is not provable here — rebuild instead.
            if (state.MovedIds.Count != movedIds.Count) return false;
            foreach (ComponentInstanceId id in movedIds)
                if (!state.MovedIds.Contains(id)) return false;

            // Restore the captured side state so this move re-runs from the
            // build baseline (deterministic: the same warnings and path map
            // a fresh Rebuild would produce for this candidate).
            while (_sceneWarnings.Count > state.WarningsSnapshot)
                _sceneWarnings.RemoveAt(_sceneWarnings.Count - 1);
            _electricalJumperPaths.Clear();
            foreach (var pair in state.PathsSnapshot)
                _electricalJumperPaths[pair.Key] = pair.Value;

            // Carried range indices must still address their anchors — any
            // mismatch means the scene changed under us; rebuild.
            foreach (var pair in _componentRanges)
            {
                ComponentSceneRange range = pair.Value;
                if (range.First < _spanFirst || range.First + range.Count > _scene.Children.Count) return false;
                if (!ReferenceEquals(_scene.Children[range.First], range.FirstChild)) return false;
                if (!ReferenceEquals(_scene.Children[range.First + range.Count - 1], range.LastChild)) return false;
            }
            if (state.SpanEnd > _scene.Children.Count || state.SpanPickEnd > _pickables.Count) return false;

            // 1. Remove the previous overlay span (children and picks).
            int oldSpanCount = state.SpanEnd - _spanFirst;
            for (int i = state.SpanEnd - 1; i >= _spanFirst; i--) _scene.Children.RemoveAt(i);
            for (int i = state.SpanPickEnd - 1; i >= _spanPickFirst; i--) _pickables.RemoveAt(i);

            // 2. Re-run the riding-overlay phase in Rebuild's exact order,
            //    against the candidate workspace and placements. The cable
            //    prologue runs ONCE here so jumper/lead reservations are
            //    visible to the wire pass below, exactly as in Rebuild.
            int childrenBefore = _scene.Children.Count;
            int picksBefore = _pickables.Count;
            AddBreadboardInstances(previewBoards);
            BeginCableRouting(previewPlacements, previewBoards);
            AddBreadboardJumpers(previewBoards);
            AddDcSupply(previewBoards);
            AddSignalGenerator(previewBoards);
            AddBenchScope(previewBoards);

            // 3. The draws appended at the tail; move that block back into
            //    the span so component ranges (which follow it) stay put
            //    apart from the size delta applied below.
            var appended = new List<Model3D>();
            for (int i = _scene.Children.Count - 1; i >= childrenBefore; i--)
            {
                appended.Add(_scene.Children[i]);
                _scene.Children.RemoveAt(i);
            }
            appended.Reverse();
            for (int i = 0; i < appended.Count; i++) _scene.Children.Insert(_spanFirst + i, appended[i]);
            state.SpanEnd = _spanFirst + appended.Count;

            var appendedPicks = new List<MeshHit>();
            for (int i = _pickables.Count - 1; i >= picksBefore; i--)
            {
                appendedPicks.Add(_pickables[i]);
                _pickables.RemoveAt(i);
            }
            appendedPicks.Reverse();
            for (int i = 0; i < appendedPicks.Count; i++) _pickables.Insert(_spanPickFirst + i, appendedPicks[i]);
            state.SpanPickEnd = _spanPickFirst + appendedPicks.Count;

            // 4. A span-size change shifts every component range (they all
            //    sit after the span); anchors travel with the arithmetic.
            int delta = appended.Count - oldSpanCount;
            if (delta != 0)
                foreach (var pair in _componentRanges) pair.Value.First += delta;
            _pickableIndex = null;
            _pickableIndexCount = -1;

            // 5. The rigid move: recompose every moved child from its
            //    snapshotted ORIGINAL so repeated moves never accumulate.
            state.Dx = dx; state.Dy = dy; state.Dz = dz;
            for (int i = 0; i < state.MovedChildren.Count; i++)
                state.MovedChildren[i].Transform = ComposeAfter(state.MovedOriginals[i], dx, dy, dz);

            // 6. Wires and electrical glyph paths from the preview
            //    placements, sharing the router the span just reserved on.
            RefreshCircuitWiresCore(previewPlacements);
            _electricalPlacements = previewPlacements;
            RebuildElectricalGlyphs();
            return true;
        }

        /// <summary>Belt: flatten a live board preview without a rebuild —
        /// component transforms return to their snapshotted originals and
        /// the side state returns to the captured baseline. Production
        /// gesture ends Rebuild anyway; tests use this to prove restore.</summary>
        public void EndBoardTransformPreview()
        {
            BoardPreviewState state = _boardPreview;
            if (state == null) return;
            for (int i = 0; i < state.MovedChildren.Count; i++)
                state.MovedChildren[i].Transform = state.MovedOriginals[i];
            for (int i = 0; i < state.RangeIds.Count; i++)
                if (_componentRanges.TryGetValue(state.RangeIds[i], out ComponentSceneRange range))
                    range.First = state.RangeInitialFirst[i];
            while (_sceneWarnings.Count > state.WarningsSnapshot)
                _sceneWarnings.RemoveAt(_sceneWarnings.Count - 1);
            _electricalJumperPaths.Clear();
            foreach (var pair in state.PathsSnapshot)
                _electricalJumperPaths[pair.Key] = pair.Value;
            _boardPreview = null;
        }

        /// <summary>Rebuild is re-stratifying everything: only the
        /// bookkeeping dies (children were cleared one line later); the
        /// span markers are re-recorded by Rebuild itself.</summary>
        private void DiscardBoardPreview()
        {
            _boardPreview = null;
            _spanFirst = -1; _spanEnd = -1; _spanPickFirst = -1; _spanPickEnd = -1;
        }

        /// <summary>Compose the original child transform with a pure
        /// translation applied AFTER it (row-vector order: p·original·T).
        /// The translation-only fast paths avoid allocating a group per
        /// child per move; anything else wraps in a group, whose
        /// composition order is unambiguous.</summary>
        private static Transform3D ComposeAfter(Transform3D original, double dx, double dy, double dz)
        {
            if (original == null) return new TranslateTransform3D(dx, dy, dz);
            if (original is TranslateTransform3D translate)
                return new TranslateTransform3D(translate.OffsetX + dx, translate.OffsetY + dy, translate.OffsetZ + dz);
            if (original is MatrixTransform3D matrixTransform)
            {
                Matrix3D matrix = matrixTransform.Value;
                matrix.OffsetX += dx;
                matrix.OffsetY += dy;
                matrix.OffsetZ += dz;
                return new MatrixTransform3D(matrix);
            }
            var group = new Transform3DGroup();
            group.Children.Add(original);
            group.Children.Add(new TranslateTransform3D(dx, dy, dz));
            return group;
        }
    }
}
