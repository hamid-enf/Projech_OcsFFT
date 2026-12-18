using Enf.OcsFFT.Core.Lab.Editing;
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
using System.Windows.Controls;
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
        public void ApplyWorkbenchSurface(WorkbenchSurfaceAppearance appearance,string textureId="carbon-esd")
        {
            if (appearance == null) throw new ArgumentNullException(nameof(appearance));
            _surfaceAppearance = appearance;
            _surfaceTextureId=textureId;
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

            AddStudioSurface(style);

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

            // Only functioning instruments belong on the working surface.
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
                AppendMesh(combined, Box(new Point3D(x, -0.18, z),
                    lineThickness, depth, lineThickness));
            }
            for (int i = 0; i <= horizontalCount; i++)
            {
                double y = -0.18 - depth * 0.5 + i * pitch;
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

        private void AddComponentDetails(ComponentInstance component, Placement placement)
        {
            PartTemplate template = PartLibrary.Resolve(component,PartValues);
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
            if (footprint.AxialLeads)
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

            if(AddSpecialDiscreteFinish(component,template,placement)) return;

            if (definition.StartsWith("resistor", StringComparison.Ordinal))
            {
                PartValue value; var primary=PartValues!=null&&PartValues.TryGet(component.Id,out value)?value.Primary:template.Default;
                double tolerance=primary!=null&&primary.Typ>0?100*Math.Max(Math.Abs(primary.Max-primary.Typ),Math.Abs(primary.Typ-primary.Min))/primary.Typ:0;
                int[] code=primary==null?Array.Empty<int>():ResistorColourCode.Encode(primary.Typ,tolerance);
                Color[] palette={Colors.Black,Color.FromRgb(102,57,31),Color.FromRgb(180,42,38),Colors.DarkOrange,
                    Colors.Gold,Color.FromRgb(39,118,57),Color.FromRgb(40,86,170),Colors.BlueViolet,Colors.Gray,Colors.White,
                    Color.FromRgb(190,153,66),Colors.Silver,Colors.Transparent};
                for(int i=0;i<code.Length;i++)
                {
                    if(code[i]==12) continue;
                    double offset=code.Length==1?0:(i/(double)(code.Length-1)-.5)*footprint.BodyLengthM*.56;
                    AddDynamicCylinder(footprint.BodyWidthM*.51,Math.Min(.00035,footprint.BodyLengthM*.055),24,
                        AlongComponentAxis(placement,offset,0),placement.RotationRadians,MakeMaterial(palette[code[i]],null,14));
                }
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
                var winding=new List<Point3D>();
                double radius=footprint.BodyWidthM*.5-footprint.LeadDiameterM*.30,c=Math.Cos(placement.RotationRadians),sn=Math.Sin(placement.RotationRadians);
                for(int k=0;k<=480;k++)
                {
                    double t=k/480.0,angle=t*2*Math.PI*12,along=(t-.5)*footprint.BodyLengthM*.8,lateral=Math.Cos(angle)*radius;
                    winding.Add(new Point3D(placement.X+along*c-lateral*sn,placement.Y+along*sn+lateral*c,placement.Z+Math.Sin(angle)*radius));
                }
                AddDynamicMesh(CreateTubePath(winding,footprint.LeadDiameterM*.30,8),copper);
            }
            else if (template.Footprint.Style == FootprintStyle.LedRadial)
            {
                // Lens is the complete dimensioned dome in AddComponentBody,
                // not a second floating sphere shorter than the lead-exit height.
                AddDynamicMesh(LedCathodeFlange(placement,footprint),
                    MakeMaterial(DiscreteBodyColour(component.Definition.Value,Color.FromRgb(107,31,29)),null,28));
            }
            else if (template.Footprint.Style == FootprintStyle.RadialCan)
            {
                AddCanPolarityMarks(placement,footprint);
                double radius=footprint.BodyWidthM*.5;
                double top=placement.Z+footprint.BodyHeightM*.5;
                AddDynamicMesh(CylinderZ(radius*.88,.00012,32,new Point3D(placement.X,placement.Y,top-.00006)),metal);
                AddDynamicMesh(CylinderZ(radius*.93,.0003,32,new Point3D(placement.X,placement.Y,placement.Z-footprint.BodyHeightM*.5+.00015)),
                    MakeMaterial(Color.FromRgb(24,26,28),null,6));
                for(int cross=0;cross<2;cross++)
                {
                    double angle=placement.RotationRadians+cross*Math.PI/2,dx=Math.Cos(angle)*radius*.65,dy=Math.Sin(angle)*radius*.65;
                    AddDynamicMesh(CreateTubePath(new List<Point3D> {new Point3D(placement.X-dx,placement.Y-dy,top+.00003),
                        new Point3D(placement.X+dx,placement.Y+dy,top+.00003)},.000045,6),MakeMaterial(Color.FromRgb(60,66,70),null,6));
                }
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
            // VH-02: divert this call's AddDynamicMesh traffic into the wire
            // group so a drag preview can rebuild wires alone. Every other
            // AddDynamicMesh caller (component finishes, instruments,
            // jumpers) runs while _wireTarget is null and lands in _scene.
            _wireTarget = _wireGroup;
            try { AddCircuitWiresCore(graph, placements, wireRoutes); }
            finally { _wireTarget = null; }
        }

        private void AddCircuitWiresCore(CircuitGraph graph,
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

                    var pinIndices = new Dictionary<PinId, int>(net.Pins.Count);
                    for (int i = 0; i < net.Pins.Count; i++)
                        pinIndices.TryAdd(net.Pins[i], i);
                    for (int r = 0; r < explicitRoutes.Count; r++)
                    {
                        int a, b;
                        if (pinIndices.TryGetValue(explicitRoutes[r].StartPin, out a) &&
                            pinIndices.TryGetValue(explicitRoutes[r].EndPin, out b))
                            UnionVisualSets(parent, a, b);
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
            var path=RouteCable(start,end,.00036);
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

        private List<Point3D> BuildWireRoutePath(WireRoute route,
            Point3D start, Point3D end)
        {
            List<Point3D> prepared;
            if(_preparedWirePaths.TryGetValue(route.Id,out prepared)) return new List<Point3D>(prepared);
            var control = new List<Point3D>(route.ControlPoints.Count + 2);
            control.Add(new Point3D(start.X, start.Y, start.Z + 0.00045));
            IReadOnlyList<WireRoutePoint> points = route.ControlPoints;
            for (int i = 0; i < points.Count; i++)
                control.Add(new Point3D(points[i].X, points[i].Y, points[i].Z));
            control.Add(new Point3D(end.X, end.Y, end.Z + 0.00045));

            if (route.Mode == WireRoutingMode.Polyline)
                return control;
            if(route.Mode==WireRoutingMode.Pcb45||route.Mode==WireRoutingMode.Orthogonal)
            {
                var angular=new List<Point3D>();
                for(int i=1;i<control.Count;i++)
                {
                    var leg=RouteCable(control[i-1],control[i],route.RadiusMetres,route.Mode);
                    if(angular.Count>0&&leg.Count>0) leg.RemoveAt(0);
                    angular.AddRange(leg);
                }
                return angular;
            }

            // A two-terminal route without explicit bends becomes a smooth,
            // lifted jumper. With bends, Catmull-Rom interpolation passes
            // through each saved control point while keeping endpoint identity.
            if (control.Count == 2)
            {
                return RouteCable(control[0],control[1],route.RadiusMetres);
            }


            var smooth = new List<Point3D>(checked((control.Count - 1) * 8 + 1));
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

        private bool TryGetPinPosition(CircuitGraph graph,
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
            if(TryProjectPhysicalEndpoint(component,placement,pin.PinName,out point)) return true;

            PartTemplate template = PartLibrary.Resolve(component,PartValues);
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
            // VH-02: inside AddCircuitWires this lands in the wire group;
            // everywhere else _wireTarget is null and it lands in the scene.
            (_wireTarget ?? _scene).Children.Add(model);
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

            var circle = TubeCircle(radialSegments);
            if (radialSegments > 0)
            {
                int vertices = checked(path.Count * radialSegments);
                int indices = checked((path.Count - 1) * radialSegments * 6);
                mesh.Positions = new Point3DCollection(vertices);
                mesh.Normals = new Vector3DCollection(vertices);
                mesh.TriangleIndices = new Int32Collection(indices);
            }
            Vector3D previousNormal=new Vector3D();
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
                // Parallel transport avoids ring flips/twisted highlights on
                // near-vertical leads and crossing ramps.
                Vector3D u = i==0?Vector3D.CrossProduct(tangent,reference):previousNormal-tangent*Vector3D.DotProduct(previousNormal,tangent);
                if(u.LengthSquared<1e-12) u=Vector3D.CrossProduct(tangent,reference);
                if (u.LengthSquared < 1e-16) u = new Vector3D(1, 0, 0);
                u.Normalize(); previousNormal=u;
                Vector3D v = Vector3D.CrossProduct(tangent, u);
                v.Normalize();

                for (int s = 0; s < radialSegments; s++)
                {
                    Vector3D radial = u * circle.Cosines[s] + v * circle.Sines[s];
                    mesh.Positions.Add(path[i] + radial * radius);
                    mesh.Normals.Add(radial);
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

        public WorkbenchCameraPose CaptureCameraPose()
        {
            return new WorkbenchCameraPose(new WorkbenchCameraPoint(
                _cameraTarget.X,_cameraTarget.Y,_cameraTarget.Z),
                _cameraDistance,_cameraYaw,_cameraPitch);
        }

        public void RestoreCameraPose(WorkbenchCameraPose pose)
        {
            if(pose==null) throw new ArgumentNullException(nameof(pose));
            ApplyCameraPose(new Point3D(pose.Target.X,pose.Target.Y,pose.Target.Z),
                pose.Distance,pose.YawDegrees,pose.PitchDegrees);
        }

        private void ApplyCameraPose(Point3D target, double distance, double yawDegrees, double pitchDegrees)
        {
            var pose=new WorkbenchCameraPose(new WorkbenchCameraPoint(target.X,target.Y,target.Z),
                distance,yawDegrees,pitchDegrees);
            _cameraTarget = target;
            _cameraDistance = pose.Distance;
            _cameraYaw = pose.YawDegrees;
            _cameraPitch = pose.PitchDegrees;
            var eye=new Point3D(pose.Eye.X,pose.Eye.Y,pose.Eye.Z);
            var look=new Vector3D(pose.Look.X,pose.Look.Y,pose.Look.Z);
            var up=new Vector3D(pose.Up.X,pose.Up.Y,pose.Up.Z);

            _viewport.Camera = new PerspectiveCamera(eye, look, up, 42.0)
            {
                NearPlaneDistance = 0.0005,
                FarPlaneDistance = Math.Max(20.0, pose.Distance * 4.0)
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
            if(!TryCaptureWorkbenchProjection(viewportSize,out var frame)
                || !frame.TryProject(viewportPoint.X,viewportPoint.Y,planeZ,out var world))
                return false;
            worldPoint=new Point3D(world.X,world.Y,world.Z);
            return true;
        }

        public bool TryCaptureWorkbenchProjection(Size viewportSize, out WorkbenchProjectionFrame frame)
        {
            frame=null;
            var camera=_viewport.Camera as PerspectiveCamera;
            if(camera==null) return false;
            // WPF dependency properties can be animated; read each input once
            // and reject a non-finite intermediate rather than publishing NaN.
            var position=camera.Position;
            var look=camera.LookDirection;
            var up=camera.UpDirection;
            if(!double.IsFinite(position.X)||!double.IsFinite(position.Y)||!double.IsFinite(position.Z)
                ||!double.IsFinite(look.X)||!double.IsFinite(look.Y)||!double.IsFinite(look.Z)
                ||!double.IsFinite(up.X)||!double.IsFinite(up.Y)||!double.IsFinite(up.Z)) return false;
            return WorkbenchProjectionFrame.TryCreate(
                new ExteriorPoint(position.X,position.Y,position.Z),
                new ExteriorPoint(look.X,look.Y,look.Z),new ExteriorPoint(up.X,up.Y,up.Z),
                camera.FieldOfView,viewportSize.Width,viewportSize.Height,out frame);
        }

        internal static WorkbenchCameraPose InspectWorkbenchFit(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            var renderer=new LabScene3D(new Viewport3D())
            {
                PartValues=project.Values,
                PhysicalParts=project.PhysicalParts??new ProjectPhysicalPartMap(),
                InstrumentLayout=project.InstrumentLayout
            };
            renderer._activeGraph=project.Graph;
            var placements=new Dictionary<ComponentInstanceId,Placement>();
            foreach(var id in project.Placements.Ids)
                if(project.Placements.TryGet(id,out var pose)) placements.Add(id,pose);
            renderer.FitWorkbench(project.Breadboards,placements);
            return renderer.CaptureCameraPose();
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
                    double halfX = c * board.Definition.WidthM * 0.5 + s * board.Definition.DepthM * 0.5;
                    double halfY = s * board.Definition.WidthM * 0.5 + c * board.Definition.DepthM * 0.5;
                    IncludeBounds(board.Placement.X - halfX, board.Placement.X + halfX,
                        board.Placement.Y - halfY, board.Placement.Y + halfY,
                        ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                }
            }

            if (placements != null)
            {
                foreach (KeyValuePair<ComponentInstanceId, Placement> item in placements)
                {
                    Placement pose = item.Value;
                    // Camera framing must follow the actual complete package.
                    // A fixed 12 mm radius clipped large cans, radial packages,
                    // SMD carriers and retained constructions staged beside the
                    // board; a component could be correctly published yet remain
                    // entirely outside the viewport.
                    if (PhysicalParts != null && PhysicalParts.TryGet(item.Key, out var retained))
                    {
                        ProjectPhysicalEnvelope envelope = ProjectPhysicalEnvelope.Create(retained, pose);
                        IncludeBounds(envelope.MinX, envelope.MaxX,
                            envelope.MinY, envelope.MaxY,
                            ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                    }
                    else
                    {
                        double radius = 0.012;
                        ComponentInstance component = _activeGraph?.Component(item.Key);
                        PartTemplate template = component == null ? null : PartLibrary.Resolve(component, PartValues);
                        PartFootprint footprint = template?.Footprint;
                        if (footprint != null)
                        {
                            double axial = Math.Max(footprint.BodyLengthM, footprint.PinPitchM);
                            double transverse = Math.Max(footprint.BodyWidthM, footprint.BodyHeightM);
                            radius = Math.Max(radius, 0.5 * Math.Sqrt(axial * axial + transverse * transverse));
                        }
                        IncludeBounds(pose.X - radius, pose.X + radius,
                            pose.Y - radius, pose.Y + radius,
                            ref minX, ref maxX, ref minY, ref maxY, ref hasBounds);
                    }
                }
            }

            // Frame the actual movable instruments, not removed decorative props.
            foreach(string id in new[]{"$supply","$generator","$scope"})
            {
                double x=InstrumentLayout.X(id), y=InstrumentLayout.Y(id);
                IncludeBounds(x-InstrumentLayout.HalfX(id)-.025,x+InstrumentLayout.HalfX(id)+.025,
                    y-InstrumentLayout.HalfY(id)-.10,y+InstrumentLayout.HalfY(id)+.025,
                    ref minX,ref maxX,ref minY,ref maxY,ref hasBounds);
            }

            double width = Math.Max(0.165, maxX - minX);
            double depth = Math.Max(0.055, maxY - minY);
            double span = Math.Max(width, depth);
            Point3D target = new Point3D((minX + maxX) * 0.5,
                (minY + maxY) * 0.5, 0.012);
            _fittedDistance = Math.Max(0.72, span * 2.75);
            ApplyCameraPose(target, _fittedDistance, FrontWorkbenchYawDegrees, 34.0);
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
            RestoreCameraPose(CaptureCameraPose().Orbit(-deltaX*.34,deltaY*.30));
        }

        public void NavigateWorkbench(double horizontal,double vertical,double speed)
        {
            var camera=_viewport.Camera as ProjectionCamera; if(camera==null) return;
            var forward=new Vector3D(camera.LookDirection.X,camera.LookDirection.Y,0);
            if(forward.LengthSquared<1e-12) return; forward.Normalize();
            var right=Vector3D.CrossProduct(forward,new Vector3D(0,0,1)); right.Normalize();
            var target=_cameraTarget+(right*horizontal+forward*vertical)*(_cameraDistance*.035*speed);
            ApplyCameraPose(target,_cameraDistance,_cameraYaw,_cameraPitch);
        }

        public void PanPixels(double deltaX, double deltaY, double viewportWidth)
        {
            if (viewportWidth < 1.0) return;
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

            // PerspectiveCamera.FieldOfView is horizontal in this viewport.
            // One horizontal pixel therefore spans horizontal world width / viewportWidth.
            double scale = 2.0 * _cameraDistance * Math.Tan(21.0 * Math.PI / 180.0)
                / viewportWidth;
            Vector3D shift = right * (-deltaX * scale) + up * (deltaY * scale);
            ApplyCameraPose(_cameraTarget + shift, _cameraDistance, _cameraYaw, _cameraPitch);
        }

        public void ZoomByWheel(int wheelDelta)
        {
            if (wheelDelta == 0) return;
            double factor = Math.Pow(0.86, wheelDelta / 120.0);
            RestoreCameraPose(CaptureCameraPose().Zoom(Math.Clamp(factor,1e-100,1e100)));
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
            RestoreCameraPose(CaptureCameraPose().Zoom(Math.Clamp(factor,1e-100,1e100)));
        }

        public Vector BoardDeltaFromPixels(double deltaX, double deltaY, double viewportWidth)
        {
            if (viewportWidth < 1.0) return new Vector();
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
                / viewportWidth;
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