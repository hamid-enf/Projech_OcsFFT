using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private readonly List<GeometryModel3D> _jumperEditHandles = new List<GeometryModel3D>();
        private void ClearJumperEditHandles()
        {
            foreach (var model in _jumperEditHandles)
                _scene.Children.Remove(model);
            if (_jumperEditHandles.Count > 0)
            {
                var handles = new HashSet<GeometryModel3D>(_jumperEditHandles);
                _pickables.RemoveAll(hit => handles.Contains(hit.Model));
            }
            _jumperEditHandles.Clear();
        }
        public bool ShowJumperEditHandles(Enf.OcsFFT.Core.Lab.Domain.BreadboardWorkspace workspace,
            Enf.OcsFFT.Core.Lab.Domain.BreadboardJumper wire, int expectedVersion, int onlyIndex = -1)
        {
            if (workspace == null || wire == null)
                throw new ArgumentNullException();
            if (expectedVersion != CableGeometryVersion)
                return false;
            Enf.OcsFFT.Core.Lab.Domain.BreadboardInstance board;
            if (!workspace.TryGet(wire.Start.BoardId, out board))
                throw new ArgumentException("Jumper handle start board does not exist.");
            ClearJumperEditHandles();
            var material = MakeMaterial(Color.FromRgb(245, 165, 35), Color.FromRgb(230, 230, 220), 32);
            for (int i = 0; i < wire.Bends.Count; i++)
            {
                if (onlyIndex >= 0 && i != onlyIndex)
                    continue;
                var p = wire.Bends[i];
                double x, y, z;
                board.LocalToWorld(p.X, p.Y, p.Z, out x, out y, out z);
                var model = new GeometryModel3D(Sphere(.00115, 10, new Point3D(x, y, z)), material) { BackMaterial = material };
                FreezeGeometryAndMaterial(model);
                _jumperEditHandles.Add(model);
                _scene.Children.Add(model);
                _pickables.Add(new MeshHit(model, "$edit.jumper.bend:" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
            return true;
        }
        public bool ShowJumperBatchPreview(IReadOnlyList<JumperGeometryProfile> profiles, int expectedVersion)
        {
            if (profiles == null || profiles.Count < 1 || profiles.Count > 64)
                throw new ArgumentException("Batch preview requires 1..64 bounded jumper profiles.");
            if (expectedVersion != CableGeometryVersion)
                return false;
            int vertices = 0;
            foreach (var profile in profiles)
            {
                if (profile == null || !profile.HasExplicitBends)
                    throw new ArgumentException("Batch preview requires explicit authored paths, not hypothetical automatic routing.");
                vertices += profile.DisplayPath.Count;
            }
            if (vertices > 32768)
                throw new ArgumentException("Batch preview contains " + vertices
                    + " centerline vertices; the safe preview limit is 32768. Reduce the number of selected jumpers, simplify authored bend points, or split the draft into smaller batches before preparing.");
            var group = new Model3DGroup();
            var material = MakeMaterial(Color.FromRgb(245, 165, 35), Color.FromRgb(220, 230, 220), 42);
            foreach (var profile in profiles)
            {
                var points = new List<Point3D>(profile.DisplayPath.Count);
                foreach (var point in profile.DisplayPath)
                    points.Add(new Point3D(point.X, point.Y, point.Z));
                var model = new GeometryModel3D(CreateTubePath(points, .00065, 10), material) { BackMaterial = material };
                FreezeGeometryAndMaterial(model);
                group.Children.Add(model);
            }
            group.Freeze();
            ClearCableGeometryPreview();
            _cableGeometryOverlay = group;
            _scene.Children.Add(group);
            return true;
        }
        public bool ShowJumperEditPreview(JumperGeometryProfile profile, int expectedVersion)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            if (expectedVersion != CableGeometryVersion)
                return false;
            var points = new List<Point3D>(profile.DisplayPath.Count);
            foreach (var p in profile.DisplayPath)
                points.Add(new Point3D(p.X, p.Y, p.Z));
            if (points.Count < 2 || profile.RoundedChordMetres < 1e-12)
                throw new ArgumentException("Jumper candidate has no drawable path.");
            var material = MakeMaterial(Color.FromRgb(245, 165, 35), Color.FromRgb(220, 230, 220), 42);
            var overlay = new GeometryModel3D(CreateTubePath(points, .00065, 10), material) { BackMaterial = material };
            FreezeGeometryAndMaterial(overlay);
            ClearCableGeometryPreview();
            _cableGeometryOverlay = overlay;
            _scene.Children.Add(overlay);
            return true;
        }
    }
}
