// =====================================================================
// ENF OcsFFT — App / Lab / LabScene3D.Workbench.cs
// ---------------------------------------------------------------------
// R297 visual-workbench expansion.
// Static workshop geometry is cached separately from circuit geometry so
// moving a component does not rebuild the desk, instruments or 830 contacts.
// All dimensions are metres. This file contains presentation only: it never
// changes connectivity or computes an electrical result.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private readonly Model3DGroup _workbenchRoot = new Model3DGroup();
        private bool _workbenchBuilt;
        private WorkbenchSurfaceAppearance _surfaceAppearance =
            WorkbenchAppearanceCatalog.FindSurface("carbon-esd").CreateAppearance();

        /// <summary>
        /// Rebuilds only the cached physical bench presentation. The circuit,
        /// boards, placements, camera and solver are not touched.
        /// </summary>
        public void ApplyWorkbenchSurface(WorkbenchSurfaceAppearance appearance)
        {
            if (appearance == null) throw new ArgumentNullException(nameof(appearance));
            _surfaceAppearance = appearance;
            if (!_workbenchBuilt) return;

            _workbenchRoot.Children.Clear();
            BuildWorkbench();
            _viewport.InvalidateVisual();
        }

        private Point3D _cameraTarget = new Point3D(0, 0, 0.012);
        private double _cameraYaw = 55.0;
        private double _cameraPitch = 34.0;
        private double _cameraDistance = 0.72;
        private double _fittedDistance = 0.72;
        private Model3DGroup _breadboardDefinitionModel;

        /// <summary>
        /// Adds the fixed physical environment once. Rebuild() clears the
        /// dynamic circuit scene on every edit, but this model group is cached.
        /// </summary>
        private void AddStaticEnvironment()
        {
            if (!_workbenchBuilt)
            {
                BuildWorkbench();
                _workbenchBuilt = true;
            }

            _scene.Children.Add(_workbenchRoot);
        }

        private void BuildWorkbench()
        {
            WorkbenchSurfaceAppearance style = _surfaceAppearance;
            Material desk = MakeMaterial(style.DeskTop,
                Color.FromRgb(190, 198, 205), style.DeskSpecularPower);
            Material edge = MakeMaterial(style.DeskEdge,
                Color.FromRgb(145, 154, 162), style.EdgeSpecularPower);
            Material mat = MakeMaterial(style.Mat, null, 8);
            Material matTrim = MakeMaterial(style.MatTrim,
                Color.FromRgb(160, 170, 172), 16);
            Material matGrid = MakeMaterial(style.MatGrid, null, 4);
            Material feet = MakeMaterial(style.Feet, null, 6);

            // A spacious, replaceable ESD work surface. Board instances remain
            // independent objects above it; no desk colour enters the circuit.
            AddEnvironmentBox(new Point3D(0, 0, -0.0265), 2.00, 1.40, 0.030, desk);
            AddEnvironmentBox(new Point3D(0, 0.694, -0.010), 1.99, 0.006, 0.004, edge);
            AddEnvironmentBox(new Point3D(0, -0.694, -0.010), 1.99, 0.006, 0.004, edge);
            AddEnvironmentBox(new Point3D(-0.994, 0, -0.010), 0.006, 1.38, 0.004, edge);
            AddEnvironmentBox(new Point3D(0.994, 0, -0.010), 0.006, 1.38, 0.004, edge);

            double[] legX = { -0.94, 0.94 };
            double[] legY = { -0.64, 0.64 };
            for (int ix = 0; ix < legX.Length; ix++)
                for (int iy = 0; iy < legY.Length; iy++)
                {
                    AddEnvironmentBox(new Point3D(legX[ix], legY[iy], -0.067),
                        0.026, 0.026, 0.082, edge);
                    AddEnvironmentBox(new Point3D(legX[ix], legY[iy], -0.109),
                        0.038, 0.036, 0.006, feet);
                }

            // The bound ESD mat has a quiet perimeter seam and a fine 50 mm
            // registration grid. Both are a single cached mesh, not hundreds
            // of independent scene objects.
            AddEnvironmentBox(new Point3D(0, 0.317, -0.00840),
                1.88, 0.0014, 0.00012, matTrim);
            AddEnvironmentBox(new Point3D(0, -0.677, -0.00840),
                1.88, 0.0014, 0.00012, matTrim);
            AddEnvironmentBox(new Point3D(-0.939, -0.18, -0.00840),
                0.0014, 0.994, 0.00012, matTrim);
            AddEnvironmentBox(new Point3D(0.939, -0.18, -0.00840),
                0.0014, 0.994, 0.00012, matTrim);
            AddEnvironmentMesh(CreateMatGridMesh(1.86, 0.98, -0.00837,
                0.00010, 0.050), matGrid);
            AddEnvironmentBox(new Point3D(-0.90, -0.18, -0.00836),
                0.055, 0.0022, 0.00010, matTrim);

            BuildInstruments();
            BuildPartsTray();
        }

        private static MeshGeometry3D CreateMatGridMesh(double width,
            double depth, double z, double lineThickness, double pitch)
        {
            var combined = new MeshGeometry3D();
            int verticalCount = (int)Math.Floor(width / pitch);
            int horizontalCount = (int)Math.Floor(depth / pitch);

            for (int i = 0; i <= verticalCount; i++)
            {
                double x = -width * 0.5 + i * pitch;
                AppendMesh(combined, Box(new Point3D(x, 0.0, z),
                    lineThickness, depth, lineThickness));
            }
            for (int i = 0; i <= horizontalCount; i++)
            {
                double y = -depth * 0.5 + i * pitch;
                AppendMesh(combined, Box(new Point3D(0.0, y, z),
                    width, lineThickness, lineThickness));
            }

            combined.Freeze();
            return combined;
        }

        private static void AppendMesh(MeshGeometry3D target,
            MeshGeometry3D source)
        {
            int offset = target.Positions.Count;
            for (int i = 0; i < source.Positions.Count; i++)
                target.Positions.Add(source.Positions[i]);
            for (int i = 0; i < source.TriangleIndices.Count; i++)
                target.TriangleIndices.Add(source.TriangleIndices[i] + offset);
        }

        /// <summary>
        /// Draw every physical board as an independent transformed instance.
        /// The detailed 830-hole geometry is shared and frozen; only a small
        /// transform wrapper is allocated per placed board.
        /// </summary>
        private void AddBreadboardInstances(BreadboardWorkspace workspace)
        {
            if (workspace == null) return;
            if (_breadboardDefinitionModel == null)
                _breadboardDefinitionModel = CreateBreadboardDefinitionModel();

            IReadOnlyList<BreadboardInstance> boards = workspace.Boards;
            for (int i = 0; i < boards.Count; i++)
            {
                BreadboardInstance board = boards[i];
                if (!string.Equals(board.DefinitionId,
                    BreadboardInstance.FullSize830DefinitionId, StringComparison.Ordinal))
                    throw new InvalidOperationException("Unsupported breadboard definition '"
                        + board.DefinitionId + "' for board '" + board.Id + "'.");

                var instance = new Model3DGroup();
                instance.Children.Add(_breadboardDefinitionModel);

                var transform = new Transform3DGroup();
                transform.Children.Add(new RotateTransform3D(
                    new AxisAngleRotation3D(new Vector3D(0, 0, 1),
                        board.Placement.RotationRadians * 180.0 / Math.PI)));
                transform.Children.Add(new TranslateTransform3D(
                    board.Placement.X, board.Placement.Y, board.Placement.Z));
                instance.Transform = transform;
                _scene.Children.Add(instance);
            }
        }

        private static Model3DGroup CreateBreadboardDefinitionModel()
        {
            var group = new Model3DGroup();
            Material board = MakeMaterial(Color.FromRgb(224, 222, 211),
                Color.FromRgb(255, 255, 245), 22);
            Material channel = MakeMaterial(Color.FromRgb(70, 75, 79),
                Color.FromRgb(105, 110, 112), 20);
            Material hole = MakeMaterial(Color.FromRgb(27, 31, 34),
                Color.FromRgb(80, 84, 86), 12);
            Material railRed = MakeMaterial(Color.FromRgb(190, 65, 58),
                Color.FromRgb(235, 120, 110), 34);
            Material railBlue = MakeMaterial(Color.FromRgb(54, 112, 175),
                Color.FromRgb(120, 170, 220), 34);
            Material screw = MakeMaterial(Color.FromRgb(142, 150, 154),
                Color.FromRgb(235, 238, 240), 72);
            Material marks = MakeMaterial(Color.FromRgb(148, 146, 136), null, 8);

            AddBoardModelBox(group, new Point3D(0, 0, -BreadboardHeight / 2),
                BreadboardWidth, BreadboardDepth, BreadboardHeight, board);
            AddBoardModelBox(group, new Point3D(0, 0, 0.00006),
                0.1580, 0.00762, 0.00016, channel);

            for (int side = -1; side <= 1; side += 2)
            {
                double y1 = side * 0.0206;
                double y2 = side * 0.0238;
                AddBoardModelBox(group, new Point3D(0, y1, 0.00012),
                    0.158, 0.00038, 0.00015, railRed);
                AddBoardModelBox(group, new Point3D(0, y2, 0.00012),
                    0.158, 0.00038, 0.00015, railBlue);
            }

            AddBoardModelMesh(group, CreateBreadboardHoleMesh(), hole);

            for (int i = 0; i < 32; i++)
            {
                double x = -0.077 + i * 0.00497;
                AddBoardModelBox(group, new Point3D(x, 0.0262, 0.00010),
                    0.00025, 0.0012, 0.00012, marks);
                AddBoardModelBox(group, new Point3D(x, -0.0262, 0.00010),
                    0.00025, 0.0012, 0.00012, marks);
            }

            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    AddBoardModelSphere(group, new Point3D(sx * 0.078,
                        sy * 0.0245, 0.0002), 0.00105, 12, screw);

            group.Freeze();
            return group;
        }

        private static void AddBoardModelBox(Model3DGroup group, Point3D centre,
            double dx, double dy, double dz, Material material)
        {
            var model = new GeometryModel3D
            {
                Geometry = Box(centre, dx, dy, dz),
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            group.Children.Add(model);
        }

        private static void AddBoardModelMesh(Model3DGroup group,
            MeshGeometry3D mesh, Material material)
        {
            var model = new GeometryModel3D
            {
                Geometry = mesh,
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            group.Children.Add(model);
        }

        private static void AddBoardModelSphere(Model3DGroup group, Point3D centre,
            double radius, int rings, Material material)
        {
            var model = new GeometryModel3D
            {
                Geometry = Sphere(radius, rings, centre),
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            group.Children.Add(model);
        }

        private void BuildInstruments()
        {
            // These are physical scene models, not a second acquisition or
            // measurement engine. The live numerical result remains in OcsFFT's
            // existing chart below the workbench.
            AddInstrument(
                new Point3D(-0.145, 0.132, 0.016),
                0.180, 0.102, 0.055,
                Color.FromRgb(57, 65, 74),
                0.073, 0.035,
                Color.FromRgb(11, 24, 27),
                Color.FromRgb(85, 205, 164),
                true,
                Color.FromRgb(81, 91, 103));

            AddInstrument(
                new Point3D(0.125, 0.132, 0.016),
                0.165, 0.102, 0.055,
                Color.FromRgb(65, 70, 75),
                0.047, 0.026,
                Color.FromRgb(13, 26, 30),
                Color.FromRgb(130, 212, 184),
                false,
                Color.FromRgb(198, 65, 55));

            // A compact handheld DMM on the front-right of the work surface.
            Material dmmBody = MakeMaterial(Color.FromRgb(40, 47, 54), Color.FromRgb(130, 140, 148), 42);
            Material dmmFace = MakeMaterial(Color.FromRgb(27, 33, 39), Color.FromRgb(90, 100, 108), 28);
            Material dmmScreen = MakeMaterial(Color.FromRgb(24, 39, 43), Color.FromRgb(96, 142, 145), 18);
            AddEnvironmentBox(new Point3D(0.220, -0.112, 0.000), 0.073, 0.106, 0.022, dmmBody);
            AddEnvironmentBox(new Point3D(0.220, -0.0578, 0.0005), 0.066, 0.0010, 0.018, dmmFace);
            AddEnvironmentBox(new Point3D(0.211, -0.0570, 0.0045), 0.038, 0.0007, 0.010, dmmScreen);
            AddEnvironmentSphere(new Point3D(0.239, -0.0567, -0.003), 0.0068, 16,
                MakeMaterial(Color.FromRgb(164, 170, 174), Color.FromRgb(245, 245, 245), 60));
            AddEnvironmentSphere(new Point3D(0.207, -0.0565, -0.0075), 0.0025, 12,
                MakeMaterial(Color.FromRgb(190, 59, 52), null, 8));
            AddEnvironmentSphere(new Point3D(0.231, -0.0565, -0.0075), 0.0025, 12,
                MakeMaterial(Color.FromRgb(35, 38, 42), null, 8));
        }

        private void AddInstrument(Point3D centre, double width, double depth, double height,
            Color bodyColour, double screenWidth, double screenHeight,
            Color screenColour, Color traceColour, bool showWaveform, Color accentColour)
        {
            Material body = MakeMaterial(bodyColour, Color.FromRgb(155, 165, 174), 38);
            Material face = MakeMaterial(Color.FromRgb(29, 35, 41), Color.FromRgb(90, 100, 108), 26);
            Material bezel = MakeMaterial(Color.FromRgb(13, 18, 22), Color.FromRgb(110, 120, 128), 50);
            Material screen = MakeMaterial(screenColour, Color.FromRgb(80, 125, 132), 16);
            Material control = MakeMaterial(Color.FromRgb(115, 123, 130), Color.FromRgb(230, 235, 238), 72);
            Material accent = MakeMaterial(accentColour, Color.FromRgb(255, 220, 210), 45);

            AddEnvironmentBox(centre, width, depth, height, body);

            // Front panel faces the default camera (+Y).
            double panelY = centre.Y + depth / 2 + 0.00035;
            AddEnvironmentBox(new Point3D(centre.X, panelY, centre.Z),
                width * 0.94, 0.0007, height * 0.82, face);

            double screenX = centre.X - width * 0.23;
            double screenZ = centre.Z + height * 0.075;
            AddEnvironmentBox(new Point3D(screenX, panelY + 0.00055, screenZ),
                screenWidth + 0.004, 0.00055, screenHeight + 0.004, bezel);
            AddEnvironmentBox(new Point3D(screenX, panelY + 0.00088, screenZ),
                screenWidth, 0.0003, screenHeight, screen);

            // Fine graticule and a subtle trace make the display read as an
            // instrument face while keeping all numerical analysis authoritative
            // in the actual chart control.
            Material grid = MakeMaterial(Color.FromRgb(45, 70, 72), null, 4);
            for (int i = 1; i < 6; i++)
            {
                double x = screenX - screenWidth / 2 + screenWidth * i / 6.0;
                AddEnvironmentBox(new Point3D(x, panelY + 0.00108, screenZ),
                    0.00018, 0.00018, screenHeight * 0.94, grid);
            }
            for (int i = 1; i < 4; i++)
            {
                double z = screenZ - screenHeight / 2 + screenHeight * i / 4.0;
                AddEnvironmentBox(new Point3D(screenX, panelY + 0.00108, z),
                    screenWidth * 0.94, 0.00018, 0.00018, grid);
            }

            if (showWaveform)
            {
                var trace = new List<Point3D>();
                for (int i = 0; i <= 28; i++)
                {
                    double t = i / 28.0;
                    double x = screenX - screenWidth * 0.46 + screenWidth * 0.92 * t;
                    double z = screenZ + screenHeight * 0.18 * Math.Sin(t * Math.PI * 4.0);
                    trace.Add(new Point3D(x, panelY + 0.00135, z));
                }
                AddEnvironmentMesh(CreateTubePath(trace, 0.00032, 6),
                    MakeMaterial(traceColour, traceColour, 50));
            }

            // Physical controls: rotary encoders, soft keys and input sockets.
            double controlX = centre.X + width * 0.30;
            double controlY = panelY + 0.0020;
            AddEnvironmentSphere(new Point3D(controlX, controlY, centre.Z + height * 0.15),
                height * 0.15, 20, control);
            AddEnvironmentSphere(new Point3D(controlX, controlY, centre.Z - height * 0.16),
                height * 0.10, 16, accent);
            AddEnvironmentSphere(new Point3D(centre.X + width * 0.12, controlY,
                centre.Z - height * 0.30), height * 0.055, 12, control);
            AddEnvironmentSphere(new Point3D(centre.X + width * 0.28, controlY,
                centre.Z - height * 0.30), height * 0.055, 12, control);
        }

        private void BuildPartsTray()
        {
            Material tray = MakeMaterial(Color.FromRgb(67, 73, 78), Color.FromRgb(120, 128, 132), 24);
            Material divider = MakeMaterial(Color.FromRgb(92, 99, 103), null, 8);
            Material copper = MakeMaterial(Color.FromRgb(157, 101, 57), Color.FromRgb(220, 160, 100), 38);

            AddEnvironmentBox(new Point3D(0.220, 0.020, -0.002),
                0.082, 0.066, 0.010, tray);
            for (int i = -1; i <= 1; i++)
                AddEnvironmentBox(new Point3D(0.220 + i * 0.020, 0.020, 0.004),
                    0.0014, 0.061, 0.006, divider);
            AddEnvironmentBox(new Point3D(0.220, 0.020, 0.004),
                0.078, 0.0014, 0.006, divider);

            for (int i = 0; i < 6; i++)
                AddEnvironmentSphere(new Point3D(0.192 + i * 0.010, 0.004, 0.009),
                    0.0015, 8, copper);
            for (int i = 0; i < 4; i++)
                AddEnvironmentBox(new Point3D(0.190 + i * 0.018, 0.036, 0.007),
                    0.0060, 0.0020, 0.0020, divider);
        }

        private static MeshGeometry3D CreateBreadboardHoleMesh()
        {
            const int columns = 63;
            const int rowsPerField = 5;
            const int railColumns = 50;
            const int segments = 10;
            const double pitch = 2.54e-3;
            const double radius = 0.00068;
            var mesh = new MeshGeometry3D();

            void AddDisc(double x, double y)
            {
                int first = mesh.Positions.Count;
                mesh.Positions.Add(new Point3D(x, y, 0.00017));
                for (int s = 0; s < segments; s++)
                {
                    double a = 2.0 * Math.PI * s / segments;
                    mesh.Positions.Add(new Point3D(
                        x + radius * Math.Cos(a),
                        y + radius * Math.Sin(a),
                        0.00017));
                }
                for (int s = 0; s < segments; s++)
                {
                    mesh.TriangleIndices.Add(first);
                    mesh.TriangleIndices.Add(first + 1 + s);
                    mesh.TriangleIndices.Add(first + 1 + ((s + 1) % segments));
                }
            }

            double x0 = -(columns - 1) * pitch / 2.0;
            for (int col = 0; col < columns; col++)
            {
                double x = x0 + col * pitch;
                for (int row = 0; row < rowsPerField; row++)
                {
                    double y = 5.08e-3 + row * pitch;
                    AddDisc(x, y);
                    AddDisc(x, -y);
                }
            }

            double railX0 = -(railColumns - 1) * pitch / 2.0;
            for (int col = 0; col < railColumns; col++)
            {
                double x = railX0 + col * pitch;
                AddDisc(x, 20.32e-3);
                AddDisc(x, 22.86e-3);
                AddDisc(x, -20.32e-3);
                AddDisc(x, -22.86e-3);
            }

            mesh.Freeze();
            return mesh;
        }

        private void AddComponentDetails(ComponentInstance component, Placement placement)
        {
            PartTemplate template = PartLibrary.Find(component.Definition);
            if (template == null) return;
            PartFootprint footprint = template.Footprint;
            string definition = component.Definition.Value ?? "";
            Material metal = MakeMaterial(Color.FromRgb(157, 164, 168),
                Color.FromRgb(235, 238, 240), 76);
            Material copper = MakeMaterial(Color.FromRgb(165, 105, 58),
                Color.FromRgb(232, 173, 105), 60);

            // Horizontal lead stubs belong only to axial packages. Radial and
            // module footprints have their leads exiting the package underside;
            // AddPin() draws those vertical legs from the physical body bottom.
            if (footprint.Style == FootprintStyle.Axial)
            {
                double halfPitch = footprint.PinPitchM * 0.5;
                double bodyHalf = footprint.BodyLengthM * 0.5;
                double leadLength = Math.Max(0.00035, halfPitch - bodyHalf);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    double local = sign * (bodyHalf + leadLength * 0.5);
                    AddDynamicCylinder(footprint.LeadDiameterM * 0.5, leadLength, 12,
                        AlongComponentAxis(placement, local, 0.0),
                        placement.RotationRadians, metal);
                }
            }

            if (definition.StartsWith("resistor", StringComparison.Ordinal))
            {
                Color[] bands =
                {
                    Color.FromRgb(106, 59, 35),
                    Color.FromRgb(151, 44, 38),
                    Color.FromRgb(44, 48, 49),
                    Color.FromRgb(186, 144, 70)
                };
                double[] offsets =
                {
                    -footprint.BodyLengthM * 0.30,
                    -footprint.BodyLengthM * 0.10,
                    footprint.BodyLengthM * 0.10,
                    footprint.BodyLengthM * 0.30
                };
                for (int i = 0; i < offsets.Length; i++)
                    AddDynamicCylinder(footprint.BodyWidthM * 0.51, 0.00040, 16,
                        AlongComponentAxis(placement, offsets[i], 0.0),
                        placement.RotationRadians, MakeMaterial(bands[i], null, 10));
            }
            else if (definition.StartsWith("diode", StringComparison.Ordinal))
            {
                AddDynamicCylinder(footprint.BodyWidthM * 0.53, 0.00042, 16,
                    AlongComponentAxis(placement, footprint.BodyLengthM * 0.24, 0.0),
                    placement.RotationRadians,
                    MakeMaterial(Color.FromRgb(213, 211, 199), Color.FromRgb(245, 245, 240), 60));
            }
            else if (definition.StartsWith("inductor", StringComparison.Ordinal))
            {
                double coilRadius = footprint.BodyWidthM * 0.56;
                for (int turn = -2; turn <= 2; turn++)
                    AddDynamicCylinder(coilRadius, 0.00042, 16,
                        AlongComponentAxis(placement, turn * footprint.BodyLengthM * 0.13, 0.0),
                        placement.RotationRadians, copper);
            }
            else if (template.Footprint.Style == FootprintStyle.LedRadial)
            {
                Color lens = Color.FromRgb(224, 52, 48);
                AddDynamicMesh(Sphere(footprint.BodyWidthM * 0.42, 18,
                    new Point3D(placement.X, placement.Y, placement.Z + footprint.BodyHeightM * 0.24)),
                    MakeMaterial(lens, Color.FromRgb(255, 175, 160), 78));
            }
            else if (template.Footprint.Style == FootprintStyle.RadialCan)
            {
                // A contrasting negative stripe on the can is a visual
                // polarity cue; pin polarity remains the graph's identity.
                AddDynamicBox(new Point3D(placement.X + footprint.BodyWidthM * 0.31,
                    placement.Y, placement.Z), 0.00042,
                    footprint.BodyWidthM * 0.18, footprint.BodyHeightM * 0.78,
                    MakeMaterial(Color.FromRgb(210, 210, 205), null, 8));
            }
        }

        private void AddDynamicBox(Point3D centre, double dx, double dy, double dz, Material material)
        {
            var model = new GeometryModel3D
            {
                Geometry = Box(centre, dx, dy, dz),
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            _scene.Children.Add(model);
        }

        private void AddDynamicCylinder(double radius, double length, int segments,
            Point3D centre, double rotation, Material material)
        {
            var model = new GeometryModel3D
            {
                Geometry = Cylinder(radius, length, segments, centre, rotation),
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            _scene.Children.Add(model);
        }

        private void AddCircuitWires(CircuitGraph graph,
            IDictionary<ComponentInstanceId, Placement> placements,
            WireRouteMap wireRoutes)
        {
            Color[] colours =
            {
                Color.FromRgb(196, 61, 55),
                Color.FromRgb(53, 115, 178),
                Color.FromRgb(203, 158, 61),
                Color.FromRgb(56, 142, 105),
                Color.FromRgb(160, 115, 184)
            };

            // Explicit route geometry is rendered first. The endpoint pins must
            // still exist and belong to one real CircuitGraph net; a stale route
            // is retained by the document but not drawn as if it were valid.
            var routedEdgesByNet = new Dictionary<string, List<WireRoute>>(StringComparer.Ordinal);
            if (wireRoutes != null)
            {
                IReadOnlyList<WireRoute> routes = wireRoutes.Routes;
                for (int i = 0; i < routes.Count; i++)
                {
                    WireRoute route = routes[i];
                    NetId startNet = graph.NetOf(route.StartPin);
                    NetId endNet = graph.NetOf(route.EndPin);
                    if (startNet.IsEmpty || !startNet.Equals(endNet)
                        || graph.Net(startNet) == null)
                        continue;

                    Point3D start, end;
                    if (!TryGetPinPosition(graph, placements, route.StartPin, out start)
                        || !TryGetPinPosition(graph, placements, route.EndPin, out end))
                        continue;

                    List<Point3D> path = BuildWireRoutePath(route, start, end);
                    if (path.Count < 2) continue;
                    bool hasLength = false;
                    for (int p = 1; p < path.Count; p++)
                        if ((path[p] - path[p - 1]).Length > 1e-7)
                        { hasLength = true; break; }
                    if (!hasLength) continue;

                    Color colour = Color.FromArgb(
                        (byte)((route.ColorArgb >> 24) & 0xFF),
                        (byte)((route.ColorArgb >> 16) & 0xFF),
                        (byte)((route.ColorArgb >> 8) & 0xFF),
                        (byte)(route.ColorArgb & 0xFF));
                    Material material = MakeMaterial(colour,
                        Color.FromRgb(238, 240, 242), 62);
                    AddDynamicMesh(CreateTubePath(path, route.RadiusMetres, 8), material);
                    List<WireRoute> netRoutes;
                    if (!routedEdgesByNet.TryGetValue(startNet.Value, out netRoutes))
                    {
                        netRoutes = new List<WireRoute>();
                        routedEdgesByNet.Add(startNet.Value, netRoutes);
                    }
                    netRoutes.Add(route);
                }
            }

            // Untouched connections retain a deterministic automatic arch.
            // A saved explicit route suppresses only its endpoint pair, so
            // other branches of a multi-terminal net remain visible.
            for (int n = 0; n < graph.Nets.Count; n++)
            {
                Net net = graph.Nets[n];
                if (net.Pins.Count < 2) continue;

                if (net.Id.Value.StartsWith("bb.", StringComparison.Ordinal))
                {
                    string commonContact = null;
                    bool allInOneContact = true;
                    bool oneComponentOnly = true;
                    string firstOwner = net.Pins[0].Owner.Value;

                    for (int p = 0; p < net.Pins.Count; p++)
                    {
                        if (!string.Equals(firstOwner, net.Pins[p].Owner.Value,
                            StringComparison.Ordinal))
                            oneComponentOnly = false;

                        Point3D pinPoint;
                        NetId physicalContact;
                        if (!TryGetPinPosition(graph, placements, net.Pins[p], out pinPoint)
                            || !BreadboardLayout.TryGetContactNetId(
                                pinPoint.X, pinPoint.Y, out physicalContact))
                        {
                            allInOneContact = false;
                            break;
                        }

                        if (commonContact == null)
                            commonContact = physicalContact.Value;
                        else if (!string.Equals(commonContact, physicalContact.Value,
                            StringComparison.Ordinal))
                        {
                            allInOneContact = false;
                            break;
                        }
                    }

                    if (oneComponentOnly || allInOneContact)
                        continue;
                }

                Color colour = WireColorForNet(net, colours);
                Material wire = MakeMaterial(colour,
                    Color.FromRgb(225, 228, 230), 56);

                List<WireRoute> explicitRoutes;
                if (routedEdgesByNet.TryGetValue(net.Id.Value, out explicitRoutes)
                    && explicitRoutes.Count > 0)
                {
                    // Treat saved routes as edges of a visual graph. Only add
                    // automatic links between disconnected visual components;
                    // never draw a redundant star edge that closes a triangle
                    // over an already routed multi-terminal net.
                    int[] parent = new int[net.Pins.Count];
                    for (int i = 0; i < parent.Length; i++) parent[i] = i;

                    for (int r = 0; r < explicitRoutes.Count; r++)
                    {
                        int a = FindPinIndex(net.Pins, explicitRoutes[r].StartPin);
                        int b = FindPinIndex(net.Pins, explicitRoutes[r].EndPin);
                        if (a >= 0 && b >= 0) UnionVisualSets(parent, a, b);
                    }

                    Point3D anchor;
                    if (!TryGetPinPosition(graph, placements, net.Pins[0], out anchor))
                        continue;

                    for (int p = 1; p < net.Pins.Count; p++)
                    {
                        if (FindVisualRoot(parent, 0) == FindVisualRoot(parent, p))
                            continue;

                        Point3D endpoint;
                        if (!TryGetPinPosition(graph, placements, net.Pins[p], out endpoint))
                            continue;
                        AddAutomaticWire(anchor, endpoint, wire);
                        UnionVisualSets(parent, 0, p);
                    }
                    continue;
                }

                Point3D start;
                if (!TryGetPinPosition(graph, placements, net.Pins[0], out start)) continue;
                for (int p = 1; p < net.Pins.Count; p++)
                {
                    Point3D end;
                    if (!TryGetPinPosition(graph, placements, net.Pins[p], out end)) continue;
                    AddAutomaticWire(start, end, wire);
                }
            }
        }

        private void AddAutomaticWire(Point3D start, Point3D end, Material material)
        {
            if ((end - start).Length < 0.001) return;
            var path = new List<Point3D>();
            double lift = Math.Max(0.0024, Math.Min(0.009,
                (end - start).Length * 0.18));
            for (int i = 0; i <= 12; i++)
            {
                double t = i / 12.0;
                double omt = 1.0 - t;
                double z = omt * start.Z + t * end.Z + 4.0 * lift * t * omt;
                path.Add(new Point3D(
                    omt * start.X + t * end.X,
                    omt * start.Y + t * end.Y,
                    z));
            }
            // This helper is in the partial scene class and writes into the
            // same dynamic scene collection as explicit routes.
            AddDynamicMesh(CreateTubePath(path, 0.00036, 7), material);
        }

        private static int FindPinIndex(IReadOnlyList<PinId> pins, PinId pin)
        {
            for (int i = 0; i < pins.Count; i++)
                if (pins[i].Equals(pin)) return i;
            return -1;
        }

        private static int FindVisualRoot(int[] parent, int index)
        {
            int root = index;
            while (parent[root] != root) root = parent[root];
            while (parent[index] != index)
            {
                int next = parent[index];
                parent[index] = root;
                index = next;
            }
            return root;
        }

        private static void UnionVisualSets(int[] parent, int first, int second)
        {
            int a = FindVisualRoot(parent, first);
            int b = FindVisualRoot(parent, second);
            if (a != b) parent[b] = a;
        }

        private static string RoutePairKey(PinId first, PinId second)
        {
            return string.CompareOrdinal(first.Value, second.Value) <= 0
                ? first.Value + "|" + second.Value
                : second.Value + "|" + first.Value;
        }

        private static List<Point3D> BuildWireRoutePath(WireRoute route,
            Point3D start, Point3D end)
        {
            var control = new List<Point3D>();
            control.Add(new Point3D(start.X, start.Y, start.Z + 0.00045));
            IReadOnlyList<WireRoutePoint> points = route.ControlPoints;
            for (int i = 0; i < points.Count; i++)
                control.Add(new Point3D(points[i].X, points[i].Y, points[i].Z));
            control.Add(new Point3D(end.X, end.Y, end.Z + 0.00045));

            if (route.Mode == WireRoutingMode.Polyline)
                return control;

            // A two-terminal route without explicit bends becomes a smooth,
            // lifted jumper. With bends, Catmull-Rom interpolation passes
            // through each saved control point while keeping endpoint identity.
            if (control.Count == 2)
            {
                var arc = new List<Point3D>();
                double distance = (end - start).Length;
                double lift = Math.Max(0.0024, Math.Min(0.009, distance * 0.18));
                for (int i = 0; i <= 24; i++)
                {
                    double t = i / 24.0;
                    double omt = 1.0 - t;
                    arc.Add(new Point3D(
                        omt * control[0].X + t * control[1].X,
                        omt * control[0].Y + t * control[1].Y,
                        omt * control[0].Z + t * control[1].Z
                            + 4.0 * lift * t * omt));
                }
                return arc;
            }

            var smooth = new List<Point3D>();
            for (int segment = 0; segment < control.Count - 1; segment++)
            {
                Point3D p0 = control[Math.Max(0, segment - 1)];
                Point3D p1 = control[segment];
                Point3D p2 = control[segment + 1];
                Point3D p3 = control[Math.Min(control.Count - 1, segment + 2)];
                const int subdivisions = 8;
                for (int step = 0; step < subdivisions; step++)
                {
                    double t = step / (double)subdivisions;
                    smooth.Add(CatmullRom(p0, p1, p2, p3, t));
                }
            }
            smooth.Add(control[control.Count - 1]);
            return smooth;
        }

        private static Point3D CatmullRom(Point3D p0, Point3D p1,
            Point3D p2, Point3D p3, double t)
        {
            double t2 = t * t;
            double t3 = t2 * t;
            double x = 0.5 * ((2 * p1.X)
                + (-p0.X + p2.X) * t
                + (2 * p0.X - 5 * p1.X + 4 * p2.X - p3.X) * t2
                + (-p0.X + 3 * p1.X - 3 * p2.X + p3.X) * t3);
            double y = 0.5 * ((2 * p1.Y)
                + (-p0.Y + p2.Y) * t
                + (2 * p0.Y - 5 * p1.Y + 4 * p2.Y - p3.Y) * t2
                + (-p0.Y + 3 * p1.Y - 3 * p2.Y + p3.Y) * t3);
            double z = 0.5 * ((2 * p1.Z)
                + (-p0.Z + p2.Z) * t
                + (2 * p0.Z - 5 * p1.Z + 4 * p2.Z - p3.Z) * t2
                + (-p0.Z + 3 * p1.Z - 3 * p2.Z + p3.Z) * t3);
            return new Point3D(x, y, z);
        }

        /// <summary>
        /// Assigns a stable display colour to each electrical net. The previous
        /// index-based palette made every wire change colour whenever a net was
        /// inserted earlier in CircuitGraph.Nets. FNV-1a over the stable NetId
        /// keeps existing circuit colours unchanged across ordinary edits.
        /// </summary>
        private static Color WireColorForNet(Net net, Color[] palette)
        {
            if (net == null || net.IsGround)
                return Color.FromRgb(38, 43, 48);
            if (palette == null || palette.Length == 0)
                return Color.FromRgb(53, 115, 178);

            uint hash = 2166136261;
            string key = net.Id.Value ?? string.Empty;
            for (int i = 0; i < key.Length; i++)
            {
                hash ^= key[i];
                hash *= 16777619;
            }
            return palette[(int)(hash % (uint)palette.Length)];
        }

        private static bool TryGetPinPosition(CircuitGraph graph,
            IDictionary<ComponentInstanceId, Placement> placements,
            PinId pin, out Point3D point)
        {
            point = new Point3D();
            Placement placement;
            ComponentInstance component = graph.Component(pin.Owner);
            if (component == null || !placements.TryGetValue(pin.Owner, out placement))
                return false;

            int index = -1;
            for (int i = 0; i < component.Pins.Count; i++)
                if (string.Equals(component.Pins[i].Name, pin.PinName, StringComparison.Ordinal))
                {
                    index = i;
                    break;
                }
            if (index < 0) return false;

            PartTemplate template = PartLibrary.Find(component.Definition);
            double pitch = template == null ? 7.812e-3 : template.Footprint.PinPitchM;
            double t = component.Pins.Count <= 1 ? 0.0
                : (index / (double)(component.Pins.Count - 1)) - 0.5;
            double along = t * pitch;
            point = AlongComponentAxis(placement, along, 0.0);
            return true;
        }

        private static Point3D AlongComponentAxis(Placement placement, double along, double zOffset)
        {
            double c = Math.Cos(placement.RotationRadians);
            double s = Math.Sin(placement.RotationRadians);
            return new Point3D(
                placement.X + along * c,
                placement.Y + along * s,
                placement.Z + zOffset);
        }

        private void AddDynamicMesh(MeshGeometry3D mesh, Material material)
        {
            var model = new GeometryModel3D
            {
                Geometry = mesh,
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            _scene.Children.Add(model);
        }

        private void AddEnvironmentBox(Point3D centre, double dx, double dy, double dz, Material material)
        {
            var model = new GeometryModel3D
            {
                Geometry = Box(centre, dx, dy, dz),
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            _workbenchRoot.Children.Add(model);
        }

        private void AddEnvironmentSphere(Point3D centre, double radius, int rings, Material material)
        {
            var model = new GeometryModel3D
            {
                Geometry = Sphere(radius, rings, centre),
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            _workbenchRoot.Children.Add(model);
        }

        private void AddEnvironmentMesh(MeshGeometry3D mesh, Material material)
        {
            var model = new GeometryModel3D
            {
                Geometry = mesh,
                Material = material,
                BackMaterial = material
            };
            FreezeGeometryAndMaterial(model);
            _workbenchRoot.Children.Add(model);
        }

        private static Material MakeMaterial(Color colour, Color? specular, double power)
        {
            var group = new MaterialGroup();
            group.Children.Add(new DiffuseMaterial(new SolidColorBrush(colour)));
            if (specular.HasValue)
                group.Children.Add(new SpecularMaterial(new SolidColorBrush(specular.Value), power));
            group.Freeze();
            return group;
        }

        private static MeshGeometry3D CreateTubePath(IList<Point3D> path, double radius, int radialSegments)
        {
            var mesh = new MeshGeometry3D();
            if (path == null || path.Count < 2) return mesh;

            for (int i = 0; i < path.Count; i++)
            {
                Point3D before = path[Math.Max(0, i - 1)];
                Point3D after = path[Math.Min(path.Count - 1, i + 1)];
                Vector3D tangent = after - before;
                if (tangent.LengthSquared < 1e-16) tangent = new Vector3D(1, 0, 0);
                tangent.Normalize();

                Vector3D reference = Math.Abs(tangent.Z) > 0.92
                    ? new Vector3D(0, 1, 0)
                    : new Vector3D(0, 0, 1);
                Vector3D u = Vector3D.CrossProduct(tangent, reference);
                if (u.LengthSquared < 1e-16) u = new Vector3D(1, 0, 0);
                u.Normalize();
                Vector3D v = Vector3D.CrossProduct(tangent, u);
                v.Normalize();

                for (int s = 0; s < radialSegments; s++)
                {
                    double angle = 2.0 * Math.PI * s / radialSegments;
                    Vector3D radial = u * Math.Cos(angle) + v * Math.Sin(angle);
                    mesh.Positions.Add(path[i] + radial * radius);
                }
            }

            for (int i = 0; i < path.Count - 1; i++)
                for (int s = 0; s < radialSegments; s++)
                {
                    int a = i * radialSegments + s;
                    int b = i * radialSegments + (s + 1) % radialSegments;
                    int c = (i + 1) * radialSegments + s;
                    int d = (i + 1) * radialSegments + (s + 1) % radialSegments;
                    mesh.TriangleIndices.Add(a);
                    mesh.TriangleIndices.Add(c);
                    mesh.TriangleIndices.Add(b);
                    mesh.TriangleIndices.Add(b);
                    mesh.TriangleIndices.Add(c);
                    mesh.TriangleIndices.Add(d);
                }

            mesh.Freeze();
            return mesh;
        }

        // -----------------------------------------------------------------
        // Camera navigation. Z is world-up, metres are the scene units.
        // -----------------------------------------------------------------

        private void ApplyCameraPose(Point3D target, double distance, double yawDegrees, double pitchDegrees)
        {
            _cameraTarget = target;
            _cameraDistance = Math.Max(0.055, Math.Min(3.0, distance));
            _cameraYaw = yawDegrees;
            _cameraPitch = Math.Max(5.0, Math.Min(88.5, pitchDegrees));

            double yaw = _cameraYaw * Math.PI / 180.0;
            double pitch = _cameraPitch * Math.PI / 180.0;
            double horizontal = _cameraDistance * Math.Cos(pitch);
            var offset = new Vector3D(
                horizontal * Math.Cos(yaw),
                horizontal * Math.Sin(yaw),
                _cameraDistance * Math.Sin(pitch));
            Point3D eye = _cameraTarget + offset;
            Vector3D look = _cameraTarget - eye;
            Vector3D up = _cameraPitch > 84.0
                ? new Vector3D(0, 1, 0)
                : new Vector3D(0, 0, 1);

            _viewport.Camera = new PerspectiveCamera(eye, look, up, 42.0)
            {
                NearPlaneDistance = 0.0005,
                FarPlaneDistance = 20.0
            };
        }

        /// <summary>
        /// Unprojects a viewport pixel onto a horizontal workspace plane.
        /// This is used by the interactive wire tool to save world-space
        /// bendpoints; viewport pixels are never persisted in the project.
        /// </summary>
        public bool TryProjectToWorkbenchPlane(Point viewportPoint,
            Size viewportSize, double planeZ, out Point3D worldPoint)
        {
            worldPoint = new Point3D();
            if (viewportSize.Width <= 1.0 || viewportSize.Height <= 1.0
                || double.IsNaN(planeZ) || double.IsInfinity(planeZ))
                return false;

            PerspectiveCamera camera = _viewport.Camera as PerspectiveCamera;
            if (camera == null) return false;

            Vector3D forward = camera.LookDirection;
            if (forward.LengthSquared < 1e-18) return false;
            forward.Normalize();

            Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 0, 1));
            if (right.LengthSquared < 1e-18)
                right = Vector3D.CrossProduct(forward, camera.UpDirection);
            if (right.LengthSquared < 1e-18) return false;
            right.Normalize();

            Vector3D screenUp = Vector3D.CrossProduct(right, forward);
            if (screenUp.LengthSquared < 1e-18) return false;
            screenUp.Normalize();

            double normalizedX = (viewportPoint.X / viewportSize.Width) * 2.0 - 1.0;
            double normalizedY = 1.0 - (viewportPoint.Y / viewportSize.Height) * 2.0;
            double tangent = Math.Tan(camera.FieldOfView * Math.PI / 360.0);
            double aspect = viewportSize.Width / viewportSize.Height;

            Vector3D direction = forward
                + right * (normalizedX * tangent * aspect)
                + screenUp * (normalizedY * tangent);
            if (direction.LengthSquared < 1e-18) return false;
            direction.Normalize();

            if (Math.Abs(direction.Z) < 1e-10) return false;
            double distance = (planeZ - camera.Position.Z) / direction.Z;
            if (distance <= 0.0 || double.IsNaN(distance) || double.IsInfinity(distance))
                return false;

            worldPoint = camera.Position + direction * distance;
            return true;
        }

        public void FitWorkbench()
        {
            FitWorkbench(_activeBreadboards, null);
        }

        public void FitWorkbench(BreadboardWorkspace workspace,
            IDictionary<ComponentInstanceId, Placement> placements)
        {
            double minX = -BreadboardWidth * 0.5;
            double maxX = BreadboardWidth * 0.5;
            double minY = -BreadboardDepth * 0.5;
            double maxY = BreadboardDepth * 0.5;
            bool hasBounds = false;

            if (workspace != null)
            {
                IReadOnlyList<BreadboardInstance> boards = workspace.Boards;
                for (int i = 0; i < boards.Count; i++)
                {
                    BreadboardInstance board = boards[i];
                    double c = Math.Abs(Math.Cos(board.Placement.RotationRadians));
                    double s = Math.Abs(Math.Sin(board.Placement.RotationRadians));
                    double halfX = c * BreadboardWidth * 0.5 + s * BreadboardDepth * 0.5;
                    double halfY = s * BreadboardWidth * 0.5 + c * BreadboardDepth * 0.5;
                    IncludeBounds(board.Placement.X - halfX, board.Placement.X + halfX,
                        board.Placement.Y - halfY, board.Placement.Y + halfY,
                        ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                }
            }

            if (placements != null)
            {
                foreach (KeyValuePair<ComponentInstanceId, Placement> item in placements)
                {
                    Placement p = item.Value;
                    IncludeBounds(p.X - 0.012, p.X + 0.012,
                        p.Y - 0.012, p.Y + 0.012,
                        ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                }
            }

            // Include the fixed instrument rack and parts tray in the framing.
            IncludeBounds(-0.25, 0.29, -0.18, 0.19,
                ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);

            double width = Math.Max(0.165, maxX - minX);
            double depth = Math.Max(0.055, maxY - minY);
            double span = Math.Max(width, depth);
            Point3D target = new Point3D((minX + maxX) * 0.5,
                (minY + maxY) * 0.5, 0.012);
            _fittedDistance = Math.Max(0.72, span * 2.75);
            ApplyCameraPose(target, _fittedDistance, 55.0, 34.0);
        }

        private static void IncludeBounds(double left, double right,
            double bottom, double top, ref double minX, ref double maxX,
            ref double minY, ref double maxY, ref bool initialized)
        {
            if (!initialized)
            {
                minX = left; maxX = right;
                minY = bottom; maxY = top;
                initialized = true;
                return;
            }
            minX = Math.Min(minX, left);
            maxX = Math.Max(maxX, right);
            minY = Math.Min(minY, bottom);
            maxY = Math.Max(maxY, top);
        }

        public void OrbitPixels(double deltaX, double deltaY)
        {
            ApplyCameraPose(_cameraTarget, _cameraDistance,
                _cameraYaw + deltaX * 0.34,
                _cameraPitch - deltaY * 0.30);
        }

        public void PanPixels(double deltaX, double deltaY, double viewportHeight)
        {
            if (viewportHeight < 1.0) return;
            ProjectionCamera camera = _viewport.Camera as ProjectionCamera;
            if (camera == null) return;
            Vector3D forward = camera.LookDirection;
            if (forward.LengthSquared < 1e-16) return;
            forward.Normalize();

            Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 0, 1));
            if (right.LengthSquared < 1e-12) right = new Vector3D(1, 0, 0);
            right.Normalize();
            Vector3D up = Vector3D.CrossProduct(right, forward);
            up.Normalize();

            double scale = 2.0 * _cameraDistance * Math.Tan(21.0 * Math.PI / 180.0)
                / viewportHeight;
            Vector3D shift = right * (-deltaX * scale) + up * (deltaY * scale);
            ApplyCameraPose(_cameraTarget + shift, _cameraDistance, _cameraYaw, _cameraPitch);
        }

        public void ZoomByWheel(int wheelDelta)
        {
            if (wheelDelta == 0) return;
            double factor = Math.Pow(0.86, wheelDelta / 120.0);
            ApplyCameraPose(_cameraTarget, _cameraDistance * factor, _cameraYaw, _cameraPitch);
        }

        /// <summary>
        /// Right-button vertical drag zoom. Moving upward reduces the camera
        /// radius; moving downward increases it. Exponential scaling keeps the
        /// gesture proportional at every current zoom level.
        /// </summary>
        public void ZoomByDrag(double deltaY)
        {
            if (Math.Abs(deltaY) < 0.01) return;
            double factor = Math.Exp(deltaY * 0.006);
            ApplyCameraPose(_cameraTarget, _cameraDistance * factor, _cameraYaw, _cameraPitch);
        }

        public Vector BoardDeltaFromPixels(double deltaX, double deltaY, double viewportHeight)
        {
            if (viewportHeight < 1.0) return new Vector();
            ProjectionCamera camera = _viewport.Camera as ProjectionCamera;
            if (camera == null) return new Vector();
            Vector3D forward = camera.LookDirection;
            if (forward.LengthSquared < 1e-16) return new Vector();
            forward.Normalize();

            Vector3D right = Vector3D.CrossProduct(forward, new Vector3D(0, 0, 1));
            if (right.LengthSquared < 1e-12) right = new Vector3D(1, 0, 0);
            right.Normalize();
            Vector3D screenUp = Vector3D.CrossProduct(right, forward);
            screenUp.Normalize();

            double scale = 2.0 * _cameraDistance * Math.Tan(21.0 * Math.PI / 180.0)
                / viewportHeight;
            Vector3D delta = right * (deltaX * scale) + screenUp * (-deltaY * scale);
            return new Vector(delta.X, delta.Y);
        }

        public void FocusPlacement(Placement placement)
        {
            ApplyCameraPose(new Point3D(placement.X, placement.Y, placement.Z + 0.002),
                Math.Max(0.15, _cameraDistance * 0.46), _cameraYaw, _cameraPitch);
        }

    }
}