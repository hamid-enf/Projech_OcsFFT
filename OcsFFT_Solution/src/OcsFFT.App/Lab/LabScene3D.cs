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
        /// <summary>The board instance, when its physical surface was hit.</summary>
        public BoardId Board;
        public bool BoardHit;
        public string JumperId;
        /// <summary>Distance along the ray, metres — used to resolve the
        /// nearest hit when several meshes overlap.</summary>
        public double Distance;
    }

    /// <summary>
    /// The scene. One `Model3DGroup`, one map from mesh to identity, and no
    /// geometry that is not backed by a placed component.
    /// </summary>
    public sealed partial class LabScene3D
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
        /// <summary>The single ModelVisual3D that carries the whole scene.
        /// Held so the scene has one root and a test can reach it; picking goes
        /// through _viewport, because a 2D point must be unprojected by WPF's
        /// own camera maths and that only happens on the 2D visual.</summary>
        private readonly ModelVisual3D _visual;

        /// <summary>Every pickable mesh, with the circuit identity it
        /// represents. The ONLY path from a pixel back to the circuit.</summary>
        private readonly List<MeshHit> _pickables = new List<MeshHit>();
        private Dictionary<GeometryModel3D, MeshHit> _pickableIndex;
        private int _pickableIndexCount = -1;
        private CircuitGraph _activeGraph;
        private BreadboardSeatMap _activeBreadboardSeats;
        private readonly List<string> _sceneWarnings = new List<string>();
        public event Action<IReadOnlyList<string>> SceneWarningsUpdated;
        public IReadOnlyList<string> SceneWarnings => _sceneWarnings.AsReadOnly();

        private void AddSceneWarning(string message)
        {
            if (!string.IsNullOrWhiteSpace(message)) _sceneWarnings.Add(message);
        }
        private BreadboardWorkspace _activeBreadboards = new BreadboardWorkspace();
        private WireRouteMap _activeWireRoutes = new WireRouteMap();

        private readonly struct MeshHit
        {
            public readonly GeometryModel3D Model;
            public readonly ComponentInstanceId Component;
            public readonly PinId Pin;
            public readonly BoardId Board;
            public readonly bool IsBoard;
            public readonly string JumperId;
            public MeshHit(GeometryModel3D model, ComponentInstanceId component, PinId pin)
            {
                Model = model; Component = component; Pin = pin;
                Board = default(BoardId); IsBoard = false; JumperId = null;
            }
            public MeshHit(GeometryModel3D model, BoardId board)
            {
                Model = model; Component = default(ComponentInstanceId);
                Pin = default(PinId); Board = board; IsBoard = true; JumperId = null;
            }
            public MeshHit(GeometryModel3D model, string jumperId)
            {
                Model = model; Component = default(ComponentInstanceId);
                Pin = default(PinId); Board = default(BoardId);
                IsBoard = false; JumperId = jumperId;
            }
        }

        public LabScene3D(Viewport3D viewport)
        {
            _viewport = viewport ?? throw new ArgumentNullException(nameof(viewport));
            _visual = new ModelVisual3D { Content = _scene };
            _viewport.Children.Clear();
            _viewport.Children.Add(_visual);
            SetCamera(LabCameraPreset.Isometric, FrontWorkbenchYawDegrees);
        }

        /// <summary>The scene group, exposed for tests and for the window's
        /// own overlay work. Never mutate it from outside: geometry that is not
        /// in <see cref="_pickables"/> cannot be picked, so it would be a
        /// visible object the user cannot select.</summary>
        public Model3DGroup Scene => _scene;

        /// <summary>How many actual meshes the user can click, including body
        /// finishes and independent terminal shafts/tips. Multiple meshes share
        /// stable circuit identities; count alone is not selection acceptance.</summary>
        public int PickableCount => _pickables.Count;

        // =================================================================
        // Camera
        // =================================================================

        // Instrument panels face negative Y. Positive-Y startup views showed
        // their backs; use the front-side elevated pose for initial framing.
        public const double FrontWorkbenchYawDegrees=-65.0;
        public enum LabCameraPreset { Isometric, Top, Front }

        /// <summary>
        /// A perspective camera looking at the board's centre. Distances are in
        /// metres, so the near plane is 1 mm rather than a unitless "0.1" —
        /// getting that wrong clips the very objects being inspected.
        /// </summary>
        public void SetCamera(LabCameraPreset preset, double yawDegrees)
        {
            Point3D target = new Point3D(0, 0, 0.012);
            if (preset == LabCameraPreset.Top)
            {
                ApplyCameraPose(target, Math.Max(0.48, _fittedDistance * 0.67), yawDegrees, 88.0);
                return;
            }
            if (preset == LabCameraPreset.Front)
            {
                ApplyCameraPose(target, Math.Max(0.55, _fittedDistance * 0.78), -90.0, 9.0);
                return;
            }
            ApplyCameraPose(target, _fittedDistance, yawDegrees, 34.0);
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
            Rebuild(graph, placements, null,
                BreadboardWorkspace.CreateDefault(BreadboardElectricalProfile.CreateGenericEstimate()),
                new WireRouteMap());
        }

        public void Rebuild(CircuitGraph graph,
            IDictionary<ComponentInstanceId, Placement> placements,
            BreadboardSeatMap breadboardSeats)
        {
            Rebuild(graph, placements, breadboardSeats,
                BreadboardWorkspace.CreateDefault(BreadboardElectricalProfile.CreateGenericEstimate()),
                new WireRouteMap());
        }

        public void Rebuild(CircuitGraph graph,
            IDictionary<ComponentInstanceId, Placement> placements,
            BreadboardSeatMap breadboardSeats,
            BreadboardWorkspace breadboards)
        {
            Rebuild(graph, placements, breadboardSeats, breadboards, new WireRouteMap());
        }

        /// <summary>
        /// Rebuilds the workspace from authoritative electrical, physical and
        /// wire-presentation models. Route geometry never modifies the graph.
        /// </summary>
        public void Rebuild(CircuitGraph graph,
            IDictionary<ComponentInstanceId, Placement> placements,
            BreadboardSeatMap breadboardSeats,
            BreadboardWorkspace breadboards,
            WireRouteMap wireRoutes)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (placements == null) throw new ArgumentNullException(nameof(placements));

            ClearInsertionFeedback();
            _sceneWarnings.Clear();
            BeginElectricalGeometry(placements);
            _scene.Children.Clear();
            _ledBodies.Clear();
            _pickables.Clear();
            _pickableIndex = null;
            _pickableIndexCount = -1;
            // VH-02: a transform preview cannot survive a rebuild — its root
            // was just detached with _scene.Children.Clear() — and every
            // component range must be re-recorded against the new children.
            DiscardTransformPreview();
            // VH-02 board path: the board preview's mutated transforms and
            // span bookkeeping die with the cleared children too; the span
            // markers below are re-recorded for the next preview.
            DiscardBoardPreview();
            _componentRanges.Clear();
            _activeGraph = graph;
            // VH-02: the pose source this rebuild bakes geometry from; a
            // preview's End rewinds wires and glyphs to it.
            _buildPlacements = placements;
            _activeBreadboardSeats = breadboardSeats;
            _activeBreadboards = breadboards ?? BreadboardWorkspace.CreateDefault(
                BreadboardElectricalProfile.CreateGenericEstimate());
            _activeWireRoutes = wireRoutes ?? new WireRouteMap();

            AddStudioLighting();

            // The physical bench and instruments are cached. Breadboards are
            // document instances, so their transforms are applied independently.
            AddStaticEnvironment();
            // VH-02 board path: the phase below draws everything whose
            // geometry rides BOARD HOLES (instances, jumpers, instrument
            // bodies and leads). A board-move preview re-runs exactly this
            // span from the candidate workspace, so record where it begins
            // and ends — children and pickables alike.
            _spanFirst = _scene.Children.Count;
            _spanPickFirst = _pickables.Count;
            AddBreadboardInstances(_activeBreadboards);
            BeginCableRouting(placements);
            AddBreadboardJumpers(_activeBreadboards);
            AddDcSupply(_activeBreadboards);
            AddSignalGenerator(_activeBreadboards);
            AddBenchScope(_activeBreadboards);
            _spanEnd = _scene.Children.Count;
            _spanPickEnd = _pickables.Count;

            for (int i = 0; i < graph.Components.Count; i++)
            {
                ComponentInstance component = graph.Components[i];
                Placement placement;
                if (!placements.TryGetValue(component.Id, out placement))
                {
                    AddSceneWarning("Component '" + component.Id + "' has no saved placement; it remains in the circuit document but is omitted from the 3D scene.");
                    continue;
                }

                int sceneStart = _scene.Children.Count;
                int pickStart = _pickables.Count;
                try
                {
                    // A retained physical definition without its matching
                    // PhysicalPart must not silently become a generic resistor
                    // or placeholder body.
                    if (ProjectPhysicalPart.IsDefinition(component.Definition)
                        && (PhysicalParts == null || !PhysicalParts.TryGet(component.Id, out _)))
                        throw new InvalidOperationException(
                            "Physical construction data is missing for component '" + component.Id + "'.");

                    AddPlacedComponent(component,placement);
                    // VH-02: remember where this component's meshes landed
                    // and the pose they were baked at, so a drag preview can
                    // move them by transform instead of rebuilding the scene.
                    RecordComponentRange(component.Id, sceneStart, placement);
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException)
                    && !(ex is AccessViolationException))
                {
                    // Roll back only this component's partial visual. The
                    // project graph and the other scene objects are untouched.
                    while (_scene.Children.Count > sceneStart)
                        _scene.Children.RemoveAt(_scene.Children.Count - 1);
                    if (_pickables.Count > pickStart)
                        _pickables.RemoveRange(pickStart, _pickables.Count - pickStart);
                    _ledBodies.Remove(component.Id);
                    AddSceneWarning("Component '" + component.Id + "' was omitted from the 3D scene: " + ex.Message);
                }
            }

            // The graph defines connectivity; WireRouteMap defines how explicit
            // jumper wires are drawn. Untouched nets retain their auto route.
            // VH-02: wire tubes go into their own group so a drag preview can
            // rebuild them from preview placements without touching anything
            // else. The group attaches AFTER the component loop, so recorded
            // component ranges keep their indices.
            _wireGroup.Children.Clear();
            _scene.Children.Add(_wireGroup);
            AddCircuitWires(graph, placements, _activeWireRoutes);
            EndElectricalGeometry();
            if (_sceneWarnings.Count > 0)
                SceneWarningsUpdated?.Invoke(_sceneWarnings.AsReadOnly());
            CableRoutesUpdated?.Invoke(ElevatedCableFallbacks);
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
            if(c.Definition.Value=="reference.voltage")
            {
                var referenceMaterial=MakeMaterial(Color.FromRgb(77,221,203),Colors.White,24);
                for(int bar=0;bar<4;bar++)
                {
                    double half=bar==0?0:(.0035-(bar-1)*.001);
                    var a=StorageLocalPoint(place,-half,-.001-bar*.0013,0);
                    var b=StorageLocalPoint(place,half,-.001-bar*.0013,0);
                    if(bar==0) { a=StorageLocalPoint(place,0,.002,0); b=StorageLocalPoint(place,0,-.0023,0); }
                    var referenceModel=new GeometryModel3D(CreateTubePath(new[]{a,b},.00022,8),referenceMaterial) {BackMaterial=referenceMaterial};
                    _scene.Children.Add(referenceModel); _pickables.Add(new MeshHit(referenceModel,c.Id,default(PinId)));
                }
                return;
            }
            PartTemplate template = PartLibrary.Resolve(c,PartValues);
            PartFootprint footprint = template == null ? null : template.Footprint;
            if(AddClosedCapacitorBody(c, footprint, place)) return;
            if(AddImportedDiscreteBody(c,footprint,place)) return;
            MeshGeometry3D mesh;
            Color colour;

            if (footprint == null)
            {
                mesh = LocalPackageBox(place,0,0,0,.006,.006,.003);
                colour = Color.FromRgb(145, 150, 155);
            }
            else
            {
                switch (footprint.Style)
                {
                    case FootprintStyle.Axial:
                        mesh = c.Definition.Value.StartsWith("resistor",StringComparison.Ordinal)
                            ? ProfileBody(place,footprint.BodyLengthM,footprint.BodyWidthM*.5,true,
                                new double[,] {{-.5,.60},{-.43,.88},{-.34,1},{.34,1},{.43,.88},{.5,.60}})
                            : Cylinder(footprint.BodyWidthM*(c.Definition.Value.StartsWith("inductor",StringComparison.Ordinal)?.34:.5),footprint.BodyLengthM,48,CentreOf(place),place.RotationRadians);
                        colour = c.Definition.Value.StartsWith("resistor", StringComparison.Ordinal)
                            ? Color.FromRgb(196, 170, 120)
                            : c.Definition.Value.StartsWith("diode", StringComparison.Ordinal)
                                ? Color.FromRgb(38, 40, 43)
                                : c.Definition.Value.StartsWith("inductor", StringComparison.Ordinal)
                                    ? Color.FromRgb(75, 110, 82)
                                    : Color.FromRgb(65, 73, 81);
                        break;

                    case FootprintStyle.RadialDisc:
                        mesh = ProfileBody(new Placement(place.X,place.Y,place.Z,place.RotationRadians+Math.PI/2),
                            footprint.BodyWidthM,footprint.BodyLengthM*.5,true,
                            new double[,] {{-.5,.82},{-.44,.94},{-.22,1},{.22,1},{.44,.94},{.5,.82}});
                        colour = Color.FromRgb(173,98,36);
                        break;

                    case FootprintStyle.RadialCan:
                        mesh = ProfileBody(place,footprint.BodyHeightM,footprint.BodyWidthM*.5,false,
                            new double[,] {{-.5,.92},{-.47,1},{-.40,1},{-.37,.96},{.40,.96},{.46,1},{.5,.90}});
                        colour = Color.FromRgb(53, 62, 72);
                        break;

                    case FootprintStyle.Potentiometer:
                        mesh=LocalPackageBox(place,0,0,-footprint.BodyHeightM*.49,footprint.BodyLengthM,footprint.BodyWidthM,footprint.BodyHeightM*.02);
                        colour=Color.FromRgb(65,68,73);
                        break;
                    case FootprintStyle.MagneticAssembly:
                        mesh=LocalPackageBox(place,0,0,-footprint.BodyHeightM*.40,footprint.BodyLengthM,footprint.BodyWidthM,footprint.BodyHeightM*.20);
                        colour=Color.FromRgb(42,46,49);
                        break;
                    case FootprintStyle.RgbLedRadial:
                    case FootprintStyle.LedRadial:
                        mesh = ProfileBody(place,footprint.BodyHeightM,footprint.BodyWidthM*.5,false,
                            new double[,] {{-.5,.90},{-.44,.90},{-.43,.91},{.14,.91},{.29,.82},{.40,.64},{.47,.37},{.5,0}});
                        colour = Color.FromRgb(185, 53, 47);
                        break;

                    case FootprintStyle.AxialBox:
                    case FootprintStyle.RadialBox:
                        mesh=OrientedPackageBox(place,footprint);
                        colour=Color.FromRgb(170,165,140);
                        break;
                    case FootprintStyle.RadialBead:
                        mesh=StretchPackageX(ProfileBody(place,footprint.BodyHeightM,footprint.BodyWidthM*.5,false,
                            new double[,] {{-.5,.75},{-.4,.85},{-.15,1},{.2,.92},{.42,.6},{.5,.15}}),place,footprint.BodyLengthM/footprint.BodyWidthM);
                        colour=Color.FromRgb(190,139,36);
                        break;
                    case FootprintStyle.RadialDrum:
                        mesh=ProfileBody(place,footprint.BodyHeightM,footprint.BodyWidthM*.5,false,
                            new double[,] {{-.5,1},{-.4,1},{-.38,.72},{.38,.72},{.4,1},{.5,1}});
                        colour=Color.FromRgb(51,55,58);
                        break;
                    case FootprintStyle.Toroid:
                        mesh=ToroidalPackage(place,footprint);
                        colour=Color.FromRgb(65,100,65);
                        break;

                    case FootprintStyle.AirSolenoid:
                    case FootprintStyle.FerriteRod:
                    case FootprintStyle.Bobbin:
                    case FootprintStyle.LaminatedChoke:
                    case FootprintStyle.CoinCan:
                    case FootprintStyle.AirVariable:
                    case FootprintStyle.CeramicTrimmer:
                    case FootprintStyle.AxialCan:
                    case FootprintStyle.SupercapModule:
                    case FootprintStyle.RadialFilmCylinder:
                    case FootprintStyle.PhotodiodeWindow:
                        mesh=ExtendedPackageBody(place,footprint);
                        colour=Color.FromRgb(73,85,98);
                        break;
                    case FootprintStyle.SmdChipCarrier:
                    case FootprintStyle.SmdCanCarrier:
                    case FootprintStyle.SmdMoldedCarrier:
                    case FootprintStyle.SmdShieldedCarrier:
                        mesh=SmdCarrierBase(place,footprint);
                        colour=Color.FromRgb(34,89,65);
                        break;
                    case FootprintStyle.Module:
                    default:
                        mesh = OrientedPackageBox(place,footprint);
                        colour = Color.FromRgb(66, 75, 85);
                        break;
                }
            }

            var doubleLayer=footprint==null?null:ConfiguredDoubleLayerCapacitor(c,footprint);
            if(doubleLayer!=null) mesh=DoubleLayerPackageBody(place,doubleLayer);
            var oxide=footprint==null?null:ConfiguredOxideCapacitor(c,footprint);
            if(oxide!=null) mesh=OxidePackageBody(place,oxide);
            var layered=footprint==null?null:ConfiguredLayeredCapacitor(c,footprint);
            if(layered!=null) mesh=LayeredPackageBody(place,layered);
            var filmRoll=footprint==null?null:ConfiguredFilmRoll(c,footprint);
            if(filmRoll!=null) mesh=FilmPackageBody(place,filmRoll);
            var construction=footprint==null?null:ConfiguredConstructedInductor(c,footprint);
            if(construction!=null) mesh=ConstructedInductorBody(place,construction);
            var physicalWinding=footprint==null?null:ConfiguredPhysicalWinding(c,footprint);
            if(physicalWinding!=null) mesh=PhysicalWindingBody(place,physicalWinding);
            var tuningGeometry=footprint==null?null:ConfiguredTuningGeometry(c,footprint);
            if(tuningGeometry!=null) mesh=TunedPackageBody(place,tuningGeometry);
            // Open air coils and frame windings intentionally have no central
            // solid. Their finish builders own the actual visible geometry;
            // do not publish an empty, pickable placeholder body.
            if(mesh.Positions.Count==0||mesh.TriangleIndices.Count==0) return;
            colour=footprint?.IsSmdCarrier==true?Color.FromRgb(34,89,65):DiscreteBodyColour(c.Definition.Value,colour);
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
            if(c.Definition.Value.StartsWith("inductor.",StringComparison.Ordinal)
                &&footprint!=null&&PartValues!=null
                &&PartValues.TryGet(c.Id,out var inductorValue)
                &&inductorValue.Primary!=null&&inductorValue.Primary.Unit=="H")
            {
                var marking=PackageValueMarkingVisual.CreateInductorMarking(
                    footprint,PackageValueMarkingVisual.Format(inductorValue));
                if(marking.Children.Count>0)
                {
                    var posedMarking=new Model3DGroup();
                    posedMarking.Children.Add(marking);
                    var transform=new Transform3DGroup();
                    transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(
                        new Vector3D(0,0,1),place.RotationRadians*180/System.Math.PI)));
                    transform.Children.Add(new TranslateTransform3D(place.X,place.Y,place.Z));
                    posedMarking.Transform=transform;
                    posedMarking.Freeze();
                    _scene.Children.Add(posedMarking);
                }
            }
            if(c.Definition.Value.StartsWith("led.",StringComparison.Ordinal)) { _ledBodies[c.Id]=model; SetLedDisplayLevel(c.Id,0); }
        }

        /// <summary>
        /// A pin terminal: a small sphere at the end of the body, offset along
        /// the body's axis. Pin identity is what a wire is attached to, so a
        /// pin has to be its own pickable object.
        /// </summary>
        private void AddPin(ComponentInstanceId owner, string pinName, Placement place,
                            int index, int total)
        {
            // Lead positions come from the component's physical package,
            // not from a single resistor-specific constant.
            ComponentInstance part = null;
            PartTemplate template = null;
            double pitch = ResistorBodyLength * 1.24;
            // The scene caller's owner is the stable key; resolve the definition
            // through the graph-independent footprint registry by matching the
            // graph component at Rebuild time.
            if (_activeGraph != null)
            {
                part = _activeGraph.Component(owner);
                if (part != null)
                {
                    template = PartLibrary.Resolve(part,PartValues);
                    if (template != null) pitch = template.Footprint.PinPitchM;
                }
            }
            if(template != null && total >= 2 && total <= 64)
            {
                AddExteriorNativeLead(part, template.Footprint, place, index);
                return;
            }
            // Measurement overlays have no declared native package. Keep their
            // selectable terminal glyph local to the owner, never stretched to
            // a global board plane and never implying a fabricated contact.
            double along = total <= 1 ? 0 : (index / (double)(total - 1) - .5) * pitch;
            var pos = new Point3D(place.X + along * Math.Cos(place.RotationRadians),
                place.Y + along * Math.Sin(place.RotationRadians), place.Z);
            var material = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(205, 180, 90)));
            var model = new GeometryModel3D(Sphere(3.6e-4, 10, pos), material) {BackMaterial = material};
            FreezeGeometryAndMaterial(model);
            _scene.Children.Add(model);
            _pickables.Add(new MeshHit(model, owner, PinId.Of(owner, pinName)));
        }

        // =================================================================
        // Picking
        // =================================================================

        /// <summary>
        /// The nearest object along a ray, in the scene's own coordinates.
        ///
        /// There is no Model3D.HitTest and no VisualTreeHelper overload that
        /// takes a Visual3D and a pure ray. Verified against the WPF source
        /// rather than from memory, because I had already "known" two APIs in
        /// this file that do not exist:
        ///
        ///   VisualTreeHelper.HitTest has exactly four public forms --
        ///     (Visual, Point) -> HitTestResult
        ///     (Visual, HitTestFilterCallback?, HitTestResultCallback, HitTestParameters)
        ///     (Visual3D, HitTestFilterCallback?, HitTestResultCallback, HitTestParameters3D)
        ///     (Visual, Point) -> HitTestResult  [via Visual.HitTest]
        ///
        /// The 3D one needs a HitTestParameters3D, which is RayHitTestParameters
        /// -- so a ray CAN be tested, but it must be handed to a Visual3D and it
        /// reports through a callback, not by returning a result.
        /// </summary>
        public PickedObject Pick(RayHitTestParameters parameters)
        {
            if (parameters == null) throw new ArgumentNullException(nameof(parameters));
            var result = new PickedObject { Hit = false };
            if (parameters.Direction.LengthSquared < 1e-18) return result;

            // Note the declared type of the last argument: the Visual3D form of
            // VisualTreeHelper.HitTest takes a HitTestParameters3D, and
            // RayHitTestParameters derives from it, so `parameters` is passed
            // under its base type. Passing it as-is to an overload that wants
            // the base would also work; the cast just makes the binding explicit
            // instead of leaving it to overload resolution.
            VisualTreeHelper.HitTest(_visual, null,
                new HitTestResultCallback(r =>
                {
                    Take(r, ref result);
                    return HitTestResultBehavior.Continue;
                }),
                (HitTestParameters3D)parameters);

            return result;
        }

        /// <summary>Record a hit if it is nearer than the one already held.
        /// WPF reports EVERY mesh along the ray, so "nearest wins" is our
        /// decision and not the framework's.</summary>
        private void Take(HitTestResult r, ref PickedObject result)
        {
            var mesh = r as RayMeshGeometry3DHitTestResult;
            if (mesh == null) return;

            // The map is the only path from a mesh back to the circuit, so an
            // unmapped mesh is unselectable by construction rather than by a
            // check performed later and forgotten.
            MeshHit? owner = Find(mesh.ModelHit as GeometryModel3D);
            if (owner == null) return;

            MeshHit m = owner.Value;
            if (!result.Hit || mesh.DistanceToRayOrigin < result.Distance)
            {
                result.Hit = true;
                result.Component = m.Component;
                result.Pin = m.Pin;
                result.Board = m.Board;
                result.BoardHit = m.IsBoard;
                result.JumperId = m.JumperId;
                result.Distance = mesh.DistanceToRayOrigin;
            }
        }

        private void RegisterBoardPickModel(GeometryModel3D model, BoardId board)
        {
            if (model == null || board.IsEmpty) return;
            _pickables.Add(new MeshHit(model, board));
        }

        private MeshHit? Find(GeometryModel3D model)
        {
            if (model == null) return null;
            // Hit testing can return many overlapping mesh hits. Rebuild this
            // reference map only when the pickable inventory changes; never
            // scan every registered pin/body mesh for every hit result.
            if (_pickableIndex == null || _pickableIndexCount != _pickables.Count)
            {
                var index = new Dictionary<GeometryModel3D, MeshHit>(_pickables.Count);
                for (int i = 0; i < _pickables.Count; i++)
                {
                    MeshHit hit = _pickables[i];
                    if (hit.Model != null && !index.ContainsKey(hit.Model))
                        index.Add(hit.Model, hit);
                }
                _pickableIndex = index;
                _pickableIndexCount = _pickables.Count;
            }
            return _pickableIndex.TryGetValue(model, out var found)
                ? (MeshHit?)found : null;
        }

        /// <summary>
        /// What is under the cursor, given a point in the viewport's own
        /// coordinates.
        ///
        /// This used to unproject by hand -- rebuilding the camera basis and
        /// the half-angle from FieldOfView. That is a SECOND copy of the
        /// projection the renderer already does. WPF's own Viewport3DVisual
        /// turns a 2D point into a ray with Camera.RayFromViewportPoint, which
        /// is internal, so the supported public route is the 2D hit test:
        /// VisualTreeHelper.HitTest(visual, point) returns the TOPMOST result,
        /// and for a 3D viewport that result is a RayMeshGeometry3DHitTestResult.
        /// One conversion, in the framework, used by both drawing and picking.
        /// </summary>
        public PickedObject PickAt(Point viewportPoint, Size viewportSize, bool boardsOnly = false)
        {
            var result = new PickedObject { Hit = false };
            if (_viewport.Camera == null) return result;
            if (viewportSize.Width < 1.0 || viewportSize.Height < 1.0) return result;

            // Enumerate the framework's hits: an unpickable feedback ring or
            // transparent helper must never swallow the board underneath it.
            VisualTreeHelper.HitTest(_viewport,null,r=>
            {
                var mesh=r as RayMeshGeometry3DHitTestResult;
                MeshHit? identity=mesh==null?null:Find(mesh.ModelHit as GeometryModel3D);
                if(identity.HasValue&&(!boardsOnly||identity.Value.IsBoard)) Take(r,ref result);
                return HitTestResultBehavior.Continue;
            },new PointHitTestParameters(viewportPoint));
            return result;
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
            mesh.Positions = new Point3DCollection(v);
            mesh.TriangleIndices = BoxTriangleIndices;
            mesh.Freeze();
            return mesh;
        }

        /// <summary>A cylinder along the X axis (rotated by the placement),
        /// which is the axis a two-terminal part's leads run along.</summary>
        private static MeshGeometry3D Cylinder(double radius, double length, int segments,
                                               Point3D centre, double rotationRadians)
        {
            var mesh = new MeshGeometry3D();
            var circle = TubeCircle(segments);
            if (segments > 0)
            {
                mesh.Positions = new Point3DCollection(checked(segments * 2 + 2));
                mesh.TriangleIndices = new Int32Collection(checked(segments * 12));
            }
            double half = length / 2;
            double cos = Math.Cos(rotationRadians);
            double sin = Math.Sin(rotationRadians);

            for (int i = 0; i < segments; i++)
            {
                double y = radius * circle.Cosines[i];
                double z = radius * circle.Sines[i];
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

        /// <summary>A vertical cylinder, for radial capacitors and cans.</summary>
        private static MeshGeometry3D CylinderZ(double radius, double height, int segments,
                                                  Point3D centre)
        {
            var mesh = new MeshGeometry3D();
            var circle = TubeCircle(segments);
            if (segments > 0)
            {
                mesh.Positions = new Point3DCollection(checked(segments * 2 + 2));
                mesh.TriangleIndices = new Int32Collection(checked(segments * 12));
            }
            double half = height * 0.5;
            for (int i = 0; i < segments; i++)
            {
                double x = radius * circle.Cosines[i];
                double y = radius * circle.Sines[i];
                mesh.Positions.Add(new Point3D(centre.X + x, centre.Y + y, centre.Z - half));
                mesh.Positions.Add(new Point3D(centre.X + x, centre.Y + y, centre.Z + half));
            }
            int capBottom = mesh.Positions.Count;
            mesh.Positions.Add(new Point3D(centre.X, centre.Y, centre.Z - half));
            int capTop = mesh.Positions.Count;
            mesh.Positions.Add(new Point3D(centre.X, centre.Y, centre.Z + half));
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2;
                int b = ((i + 1) % segments) * 2;
                mesh.TriangleIndices.Add(a);
                mesh.TriangleIndices.Add(b);
                mesh.TriangleIndices.Add(a + 1);
                mesh.TriangleIndices.Add(b);
                mesh.TriangleIndices.Add(b + 1);
                mesh.TriangleIndices.Add(a + 1);
                mesh.TriangleIndices.Add(capBottom);
                mesh.TriangleIndices.Add(b);
                mesh.TriangleIndices.Add(a);
                mesh.TriangleIndices.Add(capTop);
                mesh.TriangleIndices.Add(a + 1);
                mesh.TriangleIndices.Add(b + 1);
            }
            mesh.Freeze();
            return mesh;
        }

        private static MeshGeometry3D Sphere(double radius, int rings, Point3D centre)
        {
            var mesh = new MeshGeometry3D();
            var angles = SphereAngles(rings);
            if (rings > 0)
            {
                mesh.Positions = new Point3DCollection(checked((rings + 1) * rings * 2));
                mesh.TriangleIndices = new Int32Collection(checked(rings * rings * 12));
            }
            for (int i = 0; i <= rings; i++)
            {
                double sinPhi = angles.SinPhi[i], cosPhi = angles.CosPhi[i];
                for (int j = 0; j < rings * 2; j++)
                {
                    mesh.Positions.Add(new Point3D(
                        centre.X + radius * sinPhi * angles.CosTheta[j],
                        centre.Y + radius * sinPhi * angles.SinTheta[j],
                        centre.Z + radius * cosPhi));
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
