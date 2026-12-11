// =====================================================================
// ENF OcsFFT — App / Lab / LabScene3D.cs
// ---------------------------------------------------------------------
// R297 Phase 1: the Circuit Laboratory's 3D scene, on the ONE graph.
//
// This file replaces nothing and draws nothing of its own: it is the renderer
// for the `CircuitGraph` that already exists. That separation is Law 1 — the
// graph decides connectivity, this file decides where the objects look like
// they are, and the two never swap roles.
//
// Two decisions, both from the owner and both load-bearing:
//
// 1. **Everything is genuinely 3D in one space.** Not a 2D drawing with a
//    faux-3D shadow. Every object is a `GeometryModel3D` on a shared
//    `Model3DGroup`, in metres, so a 1 kΩ resistor is 6.3 mm long and a
//    breadboard is 165 mm wide because those are the real dimensions. A part
//    that is picked and a part that is drawn are the same object at the same
//    coordinates.
//
// 2. **Identity binding.** Every `Model3D` carries a
//    `ComponentInstanceId`/`PinId` tag via a `GeometryModel3D` -> id map, which
//    is what makes picking possible: a ray hit returns an index into that map,
//    so a click cannot select "whatever looked nearest". The map is the only
//    way from pixels back to the circuit.
//
// WPF `Viewport3D` is used, with zero NuGet: Helix/SharpDX/Unity/CPU rasteriser
// are banned by RENDERING_DECISION.md. `Viewport3D` has no hit-test of its own,
// so picking is done with `RayMeshGeometry3DHitTestResult` over the same meshes
// the scene holds — no parallel geometry is maintained.
//
// Handbook: §15, §28; RENDERING_DECISION.md.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    // R297: the placement is Core's `Placement` (Domain/Placement.cs), not a
    // WPF struct declared here. It moved because the BOARD IS PART OF THE
    // SAVED DOCUMENT: a view-only type could not be written to the project
    // file, and a project file without a layout reloads with every part
    // stacked at the origin. The scene reads Core's metres and converts once,
    // here, rather than owning a second notion of where things are.

    /// <summary>What a ray hit: the circuit object, not a triangle.</summary>
    public struct PickedObject
    {
        public bool Hit;
        /// <summary>The component, when one was hit.</summary>
        public ComponentInstanceId Component;
        /// <summary>The pin, when a pin terminal was hit.</summary>
        public PinId Pin;
        /// <summary>Distance along the ray, metres — used to resolve the
        /// nearest hit when several meshes overlap.</summary>
        public double Distance;
    }

    /// <summary>
    /// The scene. One `Model3DGroup`, one map from mesh to identity, and no
    /// geometry that is not backed by a placed component.
    /// </summary>
    public sealed class LabScene3D
    {
        // ---- real dimensions, in metres -----------------------------------
        private const double ResistorBodyLength = 6.3e-3;   // 1/4 W axial
        private const double ResistorBodyDiameter = 2.3e-3;
        private const double BreadboardWidth = 165.0e-3;
        private const double BreadboardDepth = 55.0e-3;
        private const double BreadboardHeight = 8.5e-3;
        private const double TieStripPitch = 2.54e-3;       // 0.1 inch

        private readonly Model3DGroup _scene = new Model3DGroup();
        private readonly Viewport3D _viewport;

        /// <summary>Every pickable mesh, with the circuit identity it
        /// represents. The ONLY path from a pixel back to the circuit.</summary>
        private readonly List<MeshHit> _pickables = new List<MeshHit>();

        private readonly struct MeshHit
        {
            public readonly GeometryModel3D Model;
            public readonly ComponentInstanceId Component;
            public readonly PinId Pin;
            public MeshHit(GeometryModel3D model, ComponentInstanceId component, PinId pin)
            {
                Model = model; Component = component; Pin = pin;
            }
        }

        public LabScene3D(Viewport3D viewport)
        {
            _viewport = viewport ?? throw new ArgumentNullException(nameof(viewport));
            var visual = new ModelVisual3D { Content = _scene };
            _viewport.Children.Clear();
            _viewport.Children.Add(visual);
            SetCamera(LabCameraPreset.Isometric, 0.0);
        }

        /// <summary>The scene group, exposed for tests and for the window's
        /// own overlay work. Never mutate it from outside: geometry that is not
        /// in <see cref="_pickables"/> cannot be picked, so it would be a
        /// visible object the user cannot select.</summary>
        public Model3DGroup Scene => _scene;

        /// <summary>How many objects the user can click. A test asserts this
        /// equals the number of components plus pins, so a drawn-but-unpickable
        /// object cannot exist silently.</summary>
        public int PickableCount => _pickables.Count;

        // =================================================================
        // Camera
        // =================================================================

        public enum LabCameraPreset { Isometric, Top, Front }

        /// <summary>
        /// A perspective camera looking at the board's centre. Distances are in
        /// metres, so the near plane is 1 mm rather than a unitless "0.1" —
        /// getting that wrong clips the very objects being inspected.
        /// </summary>
        public void SetCamera(LabCameraPreset preset, double yawDegrees)
        {
            var target = new Point3D(0, 0, 0);
            double w = BreadboardWidth;
            double d = BreadboardDepth;

            if (preset == LabCameraPreset.Top)
            {
                _viewport.Camera = new PerspectiveCamera(
                    new Point3D(0, 0, 0.28),
                    new Vector3D(0, 0, -1),
                    new Vector3D(0, 1, 0),
                    45);
                return;
            }
            if (preset == LabCameraPreset.Front)
            {
                _viewport.Camera = new PerspectiveCamera(
                    new Point3D(0, -0.22, 0.055),
                    new Vector3D(0, 1, -0.16),
                    new Vector3D(0, 0, 1),
                    45);
                return;
            }

            double rad = yawDegrees * Math.PI / 180.0;
            double dist = Math.Max(w, d) * 1.35;
            var eye = new Point3D(dist * Math.Cos(rad), dist * Math.Sin(rad), dist * 0.95);
            var look = new Vector3D(target.X - eye.X, target.Y - eye.Y, target.Z - eye.Z);
            _viewport.Camera = new PerspectiveCamera(eye, look, new Vector3D(0, 0, 1), 45);
            if (_viewport.Camera is PerspectiveCamera pc)
            {
                pc.NearPlaneDistance = 1e-3;   // 1 mm
                pc.FarPlaneDistance = 10.0;    // 10 m
            }
        }

        // =================================================================
        // Building the scene
        // =================================================================

        /// <summary>
        /// Rebuild the whole scene from the graph plus a placement for each
        /// component. A component with no placement is REFUSED rather than
        /// placed at the origin: two parts on top of each other would be
        /// pickable but indistinguishable, and the user would think the click
        /// was broken.
        /// </summary>
        /// <summary>Centre of a part in scene coordinates, from Core's metres.
        /// One conversion, in one place, so a change of convention cannot be
        /// applied to the drawing and missed by the picking.</summary>
        private static Point3D CentreOf(Placement place)
        {
            return new Point3D(place.X, place.Y, place.Z);
        }

        public void Rebuild(CircuitGraph graph, IDictionary<ComponentInstanceId, Placement> placements)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (placements == null) throw new ArgumentNullException(nameof(placements));

            _scene.Children.Clear();
            _pickables.Clear();

            _scene.Children.Add(new AmbientLight(Color.FromRgb(140, 140, 150)));
            var key = new DirectionalLight(Colors.White, new Vector3D(-0.5, 0.6, -1.0));
            _scene.Children.Add(key);
            _scene.Children.Add(new DirectionalLight(Color.FromRgb(90, 100, 120),
                new Vector3D(0.6, -0.4, -0.5)));

            AddBoard();

            for (int i = 0; i < graph.Components.Count; i++)
            {
                ComponentInstance c = graph.Components[i];
                Placement place;
                if (!placements.TryGetValue(c.Id, out place))
                    throw new InvalidOperationException(
                        "component '" + c.Id + "' has no placement, so it cannot be drawn"
                        + " or picked; place it before rebuilding the scene");

                AddComponentBody(c, place);
                for (int p = 0; p < c.Pins.Count; p++)
                    AddPin(c.Id, c.Pins[p].Name, place, p, c.Pins.Count);
            }
        }

        /// <summary>The breadboard slab and its tie strips. This is scenery:
        /// it carries no identity and is not pickable, because it is not part
        /// of the circuit.</summary>
        private void AddBoard()
        {
            var body = new GeometryModel3D
            {
                Geometry = Box(new Point3D(0, 0, -BreadboardHeight / 2),
                               BreadboardWidth, BreadboardDepth, BreadboardHeight),
                Material = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(232, 228, 218))),
                BackMaterial = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(180, 176, 168)))
            };
            FreezeGeometryAndMaterial(body);
            _scene.Children.Add(body);

            // Tie strips: 63 columns at 2.54 mm, the real 0.1-inch pitch.
            int columns = (int)((BreadboardWidth - 2 * TieStripPitch) / TieStripPitch);
            var stripMaterial = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(60, 62, 66)));
            for (int col = 0; col < columns; col++)
            {
                double x = -BreadboardWidth / 2 + TieStripPitch + col * TieStripPitch;
                AddSceneryBox(new Point3D(x, BreadboardDepth * 0.18, 0),
                              TieStripPitch * 0.42, BreadboardDepth * 0.30, 1.0e-4,
                              stripMaterial);
                AddSceneryBox(new Point3D(x, -BreadboardDepth * 0.18, 0),
                              TieStripPitch * 0.42, BreadboardDepth * 0.30, 1.0e-4,
                              stripMaterial);
            }
        }

        private void AddSceneryBox(Point3D centre, double dx, double dy, double dz,
                                   Material material)
        {
            var m = new GeometryModel3D
            {
                Geometry = Box(centre, dx, dy, dz),
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(m);
            _scene.Children.Add(m);
        }

        /// <summary>
        /// A component's body. The shape follows the DEFINITION, so a resistor
        /// is a cylinder and a capacitor is a flat disc: the geometry is a
        /// claim about the part, and the claim comes from the definition id.
        /// </summary>
        private void AddComponentBody(ComponentInstance c, Placement place)
        {
            string def = c.Definition.Value ?? "";
            MeshGeometry3D mesh;
            Color colour;

            if (def.StartsWith("resistor", StringComparison.Ordinal))
            {
                mesh = Cylinder(ResistorBodyDiameter / 2, ResistorBodyLength, 16,
                                CentreOf(place), place.RotationRadians);
                colour = Color.FromRgb(196, 170, 120);   // carbon film beige
            }
            else if (def.StartsWith("capacitor", StringComparison.Ordinal))
            {
                mesh = Cylinder(2.5e-3, 1.2e-3, 20, CentreOf(place), place.RotationRadians);
                colour = Color.FromRgb(120, 140, 190);   // ceramic disc blue
            }
            else if (def.StartsWith("inductor", StringComparison.Ordinal))
            {
                mesh = Cylinder(2.8e-3, 5.0e-3, 16, CentreOf(place), place.RotationRadians);
                colour = Color.FromRgb(80, 120, 90);
            }
            else if (def.StartsWith("diode", StringComparison.Ordinal))
            {
                mesh = Cylinder(1.7e-3, 3.6e-3, 12, CentreOf(place), place.RotationRadians);
                colour = Color.FromRgb(40, 40, 44);      // black epoxy
            }
            else
            {
                // An unknown definition gets a neutral box rather than a guess
                // at its shape: a wrong shape is a false claim about the part.
                mesh = Box(CentreOf(place), 5e-3, 5e-3, 3e-3);
                colour = Color.FromRgb(150, 150, 150);
            }

            var material = new DiffuseMaterial(new SolidColorBrush(colour));
            var model = new GeometryModel3D
            {
                Geometry = mesh,
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            _scene.Children.Add(model);
            _pickables.Add(new MeshHit(model, c.Id, default(PinId)));
        }

        /// <summary>
        /// A pin terminal: a small sphere at the end of the body, offset along
        /// the body's axis. Pin identity is what a wire is attached to, so a
        /// pin has to be its own pickable object.
        /// </summary>
        private void AddPin(ComponentInstanceId owner, string pinName, Placement place,
                            int index, int total)
        {
            // Pins are laid out along the body axis, symmetric about the centre.
            double span = ResistorBodyLength * 0.62;
            double t = total <= 1 ? 0.0 : (index / (double)(total - 1)) - 0.5;
            double along = t * 2.0 * span;

            double cos = Math.Cos(place.RotationRadians);
            double sin = Math.Sin(place.RotationRadians);
            var pos = new Point3D(CentreOf(place).X + along * cos,
                                  CentreOf(place).Y + along * sin,
                                  CentreOf(place).Z);

            var mesh = Sphere(4.0e-4, 8, pos);
            var material = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(205, 180, 90)));
            var model = new GeometryModel3D
            {
                Geometry = mesh,
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            _scene.Children.Add(model);
            _pickables.Add(new MeshHit(model, owner, PinId.Of(owner, pinName)));
        }

        // =================================================================
        // Picking
        // =================================================================

        /// <summary>
        /// Hit-test a ray against the scene meshes and return the CIRCUIT
        /// object, not a triangle. Uses `RayMeshGeometry3DHitTestResult` over
        /// the same meshes the scene holds, so it cannot disagree with what is
        /// drawn.
        ///
        /// The nearest hit wins by distance along the ray, which is what the
        /// user means by "the one in front".
        /// </summary>
        public PickedObject Pick(RayHitTestParameters parameters)
        {
            if (parameters == null) throw new ArgumentNullException(nameof(parameters));
            var result = new PickedObject { Hit = false };

            for (int i = 0; i < _pickables.Count; i++)
            {
                MeshHit hit = _pickables[i];
                // Model3D.HitTest is the API that produces a
                // RayMeshGeometry3DHitTestResult; Geometry.HitTest does not
                // exist and would not compile.
                RayMeshGeometry3DHitTestResult r =
                    hit.Model.HitTest(parameters) as RayMeshGeometry3DHitTestResult;
                if (r == null) continue;
                if (!result.Hit || r.DistanceToRayOrigin < result.Distance)
                {
                    result.Hit = true;
                    result.Component = hit.Component;
                    result.Pin = hit.Pin;
                    result.Distance = r.DistanceToRayOrigin;
                }
            }
            return result;
        }

        /// <summary>
        /// Convenience: build a ray from a point in the viewport's own
        /// coordinates. Kept here so the window does not need to know about
        /// `Visual3DHelper` or the projection maths.
        /// </summary>
        public PickedObject PickAt(Point viewportPoint, Size viewportSize)
        {
            if (_viewport.Camera == null) return new PickedObject { Hit = false };

            // Orthographic: the ray is straightforward. Perspective: unproject
            // through the camera basis.
            Point3D origin;
            Vector3D direction;
            if (_viewport.Camera is PerspectiveCamera pc)
            {
                double nx = (viewportPoint.X / Math.Max(1.0, viewportSize.Width)) * 2.0 - 1.0;
                double ny = 1.0 - (viewportPoint.Y / Math.Max(1.0, viewportSize.Height)) * 2.0;

                Vector3D forward = pc.LookDirection;
                forward.Normalize();
                Vector3D right = Vector3D.CrossProduct(forward, pc.UpDirection);
                right.Normalize();
                Vector3D up = Vector3D.CrossProduct(right, forward);
                up.Normalize();

                double aspect = viewportSize.Width / Math.Max(1.0, viewportSize.Height);
                double half = Math.Tan(pc.FieldOfView * Math.PI / 360.0);
                direction = forward + right * (nx * half * aspect) + up * (ny * half);
                direction.Normalize();
                origin = pc.Position;
            }
            else if (_viewport.Camera is OrthographicCamera oc)
            {
                double nx = (viewportPoint.X / Math.Max(1.0, viewportSize.Width)) - 0.5;
                double ny = 0.5 - (viewportPoint.Y / Math.Max(1.0, viewportSize.Height));

                Vector3D forward = oc.LookDirection;
                forward.Normalize();
                Vector3D right = Vector3D.CrossProduct(forward, oc.UpDirection);
                right.Normalize();
                Vector3D up = Vector3D.CrossProduct(right, forward);
                up.Normalize();

                origin = oc.Position + right * (nx * oc.Width) + up * (ny * oc.Width / Math.Max(1e-9,
                         viewportSize.Width / Math.Max(1.0, viewportSize.Height)));
                direction = forward;
            }
            else return new PickedObject { Hit = false };

            return Pick(new RayHitTestParameters(origin, direction));
        }

        // =================================================================
        // Geometry helpers
        // =================================================================

        private static MeshGeometry3D Box(Point3D centre, double dx, double dy, double dz)
        {
            double hx = dx / 2, hy = dy / 2, hz = dz / 2;
            var mesh = new MeshGeometry3D();
            Point3D[] v =
            {
                new Point3D(centre.X - hx, centre.Y - hy, centre.Z - hz),
                new Point3D(centre.X + hx, centre.Y - hy, centre.Z - hz),
                new Point3D(centre.X + hx, centre.Y + hy, centre.Z - hz),
                new Point3D(centre.X - hx, centre.Y + hy, centre.Z - hz),
                new Point3D(centre.X - hx, centre.Y - hy, centre.Z + hz),
                new Point3D(centre.X + hx, centre.Y - hy, centre.Z + hz),
                new Point3D(centre.X + hx, centre.Y + hy, centre.Z + hz),
                new Point3D(centre.X - hx, centre.Y + hy, centre.Z + hz)
            };
            foreach (Point3D p in v) mesh.Positions.Add(p);
            int[] tri =
            {
                0,2,1, 0,3,2,   // -z
                4,5,6, 4,6,7,   // +z
                0,1,5, 0,5,4,   // -y
                3,7,6, 3,6,2,   // +y
                0,4,7, 0,7,3,   // -x
                1,2,6, 1,6,5    // +x
            };
            foreach (int i in tri) mesh.TriangleIndices.Add(i);
            mesh.Freeze();
            return mesh;
        }

        /// <summary>A cylinder along the X axis (rotated by the placement),
        /// which is the axis a two-terminal part's leads run along.</summary>
        private static MeshGeometry3D Cylinder(double radius, double length, int segments,
                                               Point3D centre, double rotationRadians)
        {
            var mesh = new MeshGeometry3D();
            double half = length / 2;
            double cos = Math.Cos(rotationRadians);
            double sin = Math.Sin(rotationRadians);

            for (int i = 0; i < segments; i++)
            {
                double a = 2.0 * Math.PI * i / segments;
                double y = radius * Math.Cos(a);
                double z = radius * Math.Sin(a);
                // -x cap ring
                mesh.Positions.Add(new Point3D(centre.X - half * cos - y * sin,
                                               centre.Y - half * sin + y * cos,
                                               centre.Z + z));
                // +x cap ring
                mesh.Positions.Add(new Point3D(centre.X + half * cos - y * sin,
                                               centre.Y + half * sin + y * cos,
                                               centre.Z + z));
            }
            int ring = segments * 2;
            for (int i = 0; i < segments; i++)
            {
                int a0 = i * 2;
                int b0 = ((i + 1) % segments) * 2;
                mesh.TriangleIndices.Add(a0); mesh.TriangleIndices.Add(b0);
                mesh.TriangleIndices.Add(a0 + 1);
                mesh.TriangleIndices.Add(b0); mesh.TriangleIndices.Add(b0 + 1);
                mesh.TriangleIndices.Add(a0 + 1);
            }
            // end caps as fans
            mesh.Positions.Add(new Point3D(centre.X - half * cos, centre.Y - half * sin, centre.Z));
            mesh.Positions.Add(new Point3D(centre.X + half * cos, centre.Y + half * sin, centre.Z));
            int capL = ring, capR = ring + 1;
            for (int i = 0; i < segments; i++)
            {
                int a0 = i * 2, b0 = ((i + 1) % segments) * 2;
                mesh.TriangleIndices.Add(capL); mesh.TriangleIndices.Add(a0); mesh.TriangleIndices.Add(b0);
                mesh.TriangleIndices.Add(capR); mesh.TriangleIndices.Add(b0 + 1); mesh.TriangleIndices.Add(a0 + 1);
            }
            mesh.Freeze();
            return mesh;
        }

        private static MeshGeometry3D Sphere(double radius, int rings, Point3D centre)
        {
            var mesh = new MeshGeometry3D();
            for (int i = 0; i <= rings; i++)
            {
                double phi = Math.PI * i / rings;
                for (int j = 0; j < rings * 2; j++)
                {
                    double theta = Math.PI * j / rings;
                    mesh.Positions.Add(new Point3D(
                        centre.X + radius * Math.Sin(phi) * Math.Cos(theta),
                        centre.Y + radius * Math.Sin(phi) * Math.Sin(theta),
                        centre.Z + radius * Math.Cos(phi)));
                }
            }
            int stride = rings * 2;
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < stride; j++)
                {
                    int a = i * stride + j;
                    int b = i * stride + (j + 1) % stride;
                    int c = (i + 1) * stride + j;
                    int d = (i + 1) * stride + (j + 1) % stride;
                    mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(c); mesh.TriangleIndices.Add(b);
                    mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(c); mesh.TriangleIndices.Add(d);
                }
            mesh.Freeze();
            return mesh;
        }

        /// <summary>Freeze geometry and materials so the render thread can use
        /// them without per-frame cost. WPF freezing is what makes a static
        /// scene cheap; without it every rebuild pays the marshal.</summary>
        private static void FreezeGeometryAndMaterial(GeometryModel3D g)
        {
            if (g == null) return;
            if (g.Geometry != null && !g.Geometry.IsFrozen) g.Geometry.Freeze();
            if (g.Material != null && !g.Material.IsFrozen) g.Material.Freeze();
            if (g.BackMaterial != null && !g.BackMaterial.IsFrozen) g.BackMaterial.Freeze();
        }
    }
}
