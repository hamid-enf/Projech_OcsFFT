// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / LabProject.cs
// ---------------------------------------------------------------------
// The versioned document: everything needed to reopen a circuit exactly.
//
// Handbook D3 / §21: a project file must be versioned and migratable, and
// §24 says a corrupt file must not destroy the project. Three decisions
// follow, and each is here because the naive version fails in a specific
// way:
//
//   1. A DOCUMENT NEWER THAN THE CODE IS REFUSED, never partially loaded.
//      Reading a v3 file with v2 code and dropping the fields you do not
//      recognise is how a user loses an hour of work and only finds out
//      two saves later.
//
//   2. MIGRATION IS A PURE CHAIN. Migrate_1_to_2 takes a document and
//      returns a new one. Nothing is mutated in place, so a failed
//      migration cannot leave a half-upgraded project in memory.
//
//   3. STATE IS KEYED BY StateVariableId, NOT BY POSITION (handbook D3).
//      Re-ordering a model's state array must be a non-event. A snapshot
//      that stores 12 doubles in order and reloads them into a re-ordered
//      model silently loads the wrong physics into every variable.
//
// Serialisation is written by hand against System.Text.Json rather than by
// reflection, because the domain types are deliberately small and explicit
// and a reflection round-trip would quietly serialise a field that is not
// part of the contract.
//
// Handbook: §5.3 (snapshot versioning), §21 (project contents), §24 (safety).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Why a document could not be loaded. Every value is a distinct
    /// user-facing situation, because "invalid file" is not a message.</summary>
    public enum ProjectLoadOutcome
    {
        Ok = 0,
        /// <summary>The file is not JSON, or not this application's JSON.</summary>
        NotAProject = 1,
        /// <summary>schemaVersion is newer than this build understands.</summary>
        NewerThanCode = 2,
        /// <summary>schemaVersion is older and no migration path exists.</summary>
        NoMigrationPath = 3,
        /// <summary>The document parses but its content is inconsistent.</summary>
        InvalidContent = 4,
        /// <summary>The document is a project, but from a different product.</summary>
        ForeignProduct = 5
    }

    /// <summary>A saved physics state: one value per state variable, by id.</summary>
    public sealed class StateSnapshot
    {
        /// <summary>The model versions that produced this state. A snapshot
        /// taken with a different model version is flagged, because the same
        /// id may mean a different physical variable after a model revision
        /// (handbook §5.3, "detect that an old snapshot is incompatible").</summary>
        public readonly Dictionary<StateVariableId, double> Values
            = new Dictionary<StateVariableId, double>();
        public readonly Dictionary<string, int> ModelVersions
            = new Dictionary<string, int>(StringComparer.Ordinal);

        public void Set(StateVariableId id, double value) { Values[id] = value; }

        public bool TryGet(StateVariableId id, out double value)
        {
            return Values.TryGetValue(id, out value);
        }
    }

    /// <summary>The load result: either a usable project or a precise reason.</summary>
    public sealed class ProjectLoadResult
    {
        public ProjectLoadOutcome Outcome;
        public LabProject Project;
        public string Detail = "";
        public readonly List<GraphProblem> Problems = new List<GraphProblem>();

        public bool Ok { get { return Outcome == ProjectLoadOutcome.Ok && Project != null; } }
    }

    /// <summary>
    /// A circuit project. Deliberately a plain data object: the loader and the
    /// saver are separate, so a test can build one by hand and compare it to a
    /// document without going near the UI.
    /// </summary>
    public sealed partial class LabProject
    {
        /// <summary>The schema this code writes. Bump it and add a
        /// Migrate_n_to_m -- never write a new field under an old number.</summary>
        public const int CurrentSchemaVersion = 46;

        /// <summary>Distinguishes our documents from any other JSON on disk.
        /// A file without it is refused as NotAProject rather than parsed into
        /// an empty circuit that looks like a working project.</summary>
        public const string DocumentKind = "ocsfft.circuit-lab";

        public int SchemaVersion = CurrentSchemaVersion;
        public WireRoutingMode AutomaticCableMode=WireRoutingMode.SmoothCurve;
        public string AppVersion = "";
        public string Title = "";

        public CircuitGraph Graph = new CircuitGraph();

        /// <summary>Physics state, present when the user saved one. Null means
        /// "no memory carried over", which is different from "empty memory".</summary>
        public StateSnapshot State;

        /// <summary>Values the kernel recorded for the run that is being
        /// reopened, so a reopened project can say how it was produced.</summary>
        public string ProbeLoading = "Realistic";
        public double AmbientCelsius = 25.0;

        /// <summary>
        /// Where the parts sit on the board, in metres. Part of the DOCUMENT
        /// and not part of the CIRCUIT: the graph never reads it, so moving a
        /// part cannot change a simulation, and the solver never sees it.
        ///
        /// It is saved because a board that comes back with every part stacked
        /// at the origin is not the board the user saved -- even though it
        /// simulates identically. Those two facts are the whole reason this is
        /// a separate collection rather than a field on ComponentInstance.
        /// </summary>
        public PlacementMap Placements = new PlacementMap();

        /// <summary>
        /// What each part IS: R, C, L, V or I, with provenance. Saved because
        /// a board that reopens with every resistor back at 1 kΩ is a
        /// different circuit that happens to look the same -- and it would
        /// simulate perfectly.
        /// </summary>
        public ValueMap Values = new ValueMap();

        /// <summary>All physical breadboards in this workspace. The map is
        /// independent of CircuitGraph; every board has its own local frame and
        /// electrical contact/copper profile.</summary>
        public BreadboardWorkspace Breadboards = new BreadboardWorkspace();

        /// <summary>Mechanical pin-to-hole seating. Each location carries a
        /// BoardId, local strip id and local position; contacts are compiled
        /// into resistive interfaces and never merged directly into logical nets.</summary>
        public BreadboardSeatMap BreadboardSeats = new BreadboardSeatMap();

        /// <summary>
        /// Editable presentation routes. CircuitGraph remains the sole source
        /// of connectivity; removing or bending a route does not mutate nets.
        /// </summary>
        public WireRouteMap WireRoutes = new WireRouteMap();
        public DcPowerSupply DcSupply = new DcPowerSupply();
        public SignalGenerator Generator = new SignalGenerator();
        public BenchInstrumentLayout InstrumentLayout = new BenchInstrumentLayout();
        public BenchOscilloscope Scope = new BenchOscilloscope();

        /// <summary>
        /// Compatibility seam for the original one-board App code. This maps
        /// to board.main; new multi-board code must use the profile belonging
        /// to the seat's BoardId.
        /// </summary>
        public BreadboardElectricalProfile BreadboardProfile
        {
            get
            {
                return Breadboards == null
                    ? BreadboardElectricalProfile.CreateGenericEstimate()
                    : Breadboards.MainBoardProfile;
            }
            set
            {
                if (Breadboards == null) Breadboards = new BreadboardWorkspace();
                Breadboards.MainBoardProfile = value
                    ?? BreadboardElectricalProfile.CreateGenericEstimate();
            }
        }

        public IReadOnlyList<GraphProblem> Validate()
        {
            return Graph == null ? new List<GraphProblem>() : Graph.Validate();
        }

        private static bool IsKnownProbeLoading(string mode)
        {
            return mode=="Ideal"||mode=="Realistic"||mode=="RealisticButExcluded";
        }

        // -----------------------------------------------------------------
        // VH-01: in-memory deep copy
        // -----------------------------------------------------------------

        /// <summary>
        /// A deep copy with the same content as <c>FromJson(ToJson())</c>,
        /// without building, writing and re-parsing the whole document — the
        /// round-trip that every editing transaction and every bench snapshot
        /// used to pay for. The structural collections are cloned; parameter
        /// records (PartValue) and their nested model objects are shared on
        /// purpose: the codebase replaces them wholesale through
        /// <see cref="ValueMap.Set"/> and never mutates one in place, so a
        /// shared record cannot change under the copy. The Clone ≡ round-trip
        /// golden test pins the content, and the mutation test pins the
        /// independence of the structure.
        /// </summary>
        public LabProject Clone()
        {
            var copy=new LabProject
            {
                SchemaVersion=SchemaVersion,
                AutomaticCableMode=AutomaticCableMode,
                AppVersion=AppVersion,
                Title=Title,
                ProbeLoading=ProbeLoading,
                AmbientCelsius=AmbientCelsius,
                Graph=Graph.Clone(),
                PhysicalParts=PhysicalParts==null?null:PhysicalParts.Clone(),
                PhysicalSettings=PhysicalSettings==null?null:PhysicalSettings.Clone(),
                Breadboards=Breadboards==null?null:Breadboards.Clone(),
                BreadboardSeats=BreadboardSeats==null?null:BreadboardSeats.Clone(),
                WireRoutes=WireRoutes==null?null:WireRoutes.Clone(),
                DcSupply=DcSupply==null?null:DcSupply.Clone(),
                Generator=Generator==null?null:Generator.Clone(),
                InstrumentLayout=InstrumentLayout==null?null:InstrumentLayout.Clone(),
                Scope=Scope==null?null:Scope.Clone(),
                State=CloneState(State),
                Placements=new PlacementMap(),
                Values=new ValueMap(),
            };
            foreach(ComponentInstanceId id in Placements.Ids)
            {
                Placement placed;
                if(Placements.TryGet(id,out placed)) copy.Placements.Set(id,placed);
            }
            foreach(ComponentInstanceId id in Values.Ids)
            {
                PartValue value;
                if(Values.TryGet(id,out value)) copy.Values.Set(id,value);
            }
            return copy;
        }

        private static StateSnapshot CloneState(StateSnapshot state)
        {
            if(state==null) return null;
            var copy=new StateSnapshot();
            foreach(var pair in state.Values) copy.Values[pair.Key]=pair.Value;
            foreach(var pair in state.ModelVersions) copy.ModelVersions[pair.Key]=pair.Value;
            return copy;
        }

        /// <summary>
        /// The content checks the JSON loader used to perform, for documents
        /// that never went through a file. Returns null when the document is
        /// acceptable, otherwise the refusal detail the old FromJson Ok gate
        /// produced — including the named non-warning problems the old
        /// message appended. Source and physical-package problems still
        /// throw directly, exactly as the save path always has.
        /// </summary>
        public string ContentRefusalDetail()
        {
            ValidateDiscreteSources();
            ValidatePhysicalParts();
            var problems=new List<GraphProblem>();
            bool badSeat=false;
            if(BreadboardSeats!=null)
                foreach(GraphProblem problem in BreadboardSeats.Validate(Graph,Placements,Breadboards,Values,PhysicalParts))
                {
                    problems.Add(problem);
                    if(!string.Equals(problem.Severity,"warning",StringComparison.Ordinal)) badSeat=true;
                }
            foreach(GraphProblem problem in Validate()) problems.Add(problem);
            if(!badSeat&&Graph.IsValid()) return null;
            string detail=badSeat
                ?"the physical breadboard seating map is inconsistent; see Problems."
                :"the circuit in the file is inconsistent; see Problems.";
            var named=new List<string>();
            foreach(GraphProblem problem in problems)
            {
                if(string.Equals(problem.Severity,"warning",StringComparison.Ordinal)) continue;
                named.Add(problem.Object+": "+problem.Detail);
                if(named.Count==8) break;
            }
            return detail+" "+string.Join("; ",named);
        }

        // -----------------------------------------------------------------
        // Save
        // -----------------------------------------------------------------

        /// <summary>Source binding cannot survive base or ordered pin substitution.</summary>
        public void ValidateDiscreteSources()
        {
            foreach(var component in Graph.Components)
            {
                if(!Values.TryGet(component.Id,out var value)) continue;
                if(value.Junction!=null&&PartLibrary.Find(component.Definition)?.IsDiode!=true)
                    throw new ArgumentException("Junction extension belongs to a supported diode definition only: "+component.Id);
                value.Junction?.Illumination?.ValidatePackage(component.Definition.Value,PartLibrary.Find(component.Definition)?.Footprint);
                bool potDefinition=PotentiometerModel.Supports(component.Definition.Value);
                if(potDefinition!=(value.Potentiometer!=null)) throw new ArgumentException("Physical potentiometer definition and retained electrical model disagree: "+component.Id);
                if(potDefinition) Enf.OcsFFT.Core.Lab.Analysis.PotentiometerNetwork.Validate(component,value);
                bool magneticDefinition=MagneticAssemblyModel.IsDefinition(component.Definition.Value);
                if(magneticDefinition!=(value.Magnetic!=null)) throw new ArgumentException("Magnetic physical definition and model must agree: "+component.Id);
                if(magneticDefinition)
                {
                    Enf.OcsFFT.Core.Lab.Analysis.MagneticCircuitCompiler.ValidatePins(component,value.Magnetic);
                    value.Magnetic.ValidatePrimary(value.Primary);
                    value.Magnetic.Inductance(value.Primary.Typ,0,0);
                }
                bool rgbDefinition=RgbLedModel.IsDefinition(component.Definition.Value);
                if(rgbDefinition!=(value.Junction?.Rgb!=null))
                    throw new ArgumentException("RGB physical definition and four-terminal model must agree: "+component.Id);
                if(rgbDefinition)
                {
                    Enf.OcsFFT.Core.Lab.Analysis.RgbTerminalBinding.Create(Graph,component,value);
                    value.Junction.Rgb.ValidateAt(value,300);
                }
                if(value.Passive?.DoubleLayer!=null)
                {
                    value.Passive.DoubleLayer.ValidateDefinition(component.Definition.Value);
                    value.Passive.DoubleLayer.ValidatePackage(PartLibrary.Find(component.Definition)?.Footprint);
                    value.Passive.DoubleLayer.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Oxide!=null)
                {
                    value.Passive.Oxide.ValidateDefinition(component.Definition.Value);
                    value.Passive.Oxide.ValidatePackage(PartLibrary.Find(component.Definition)?.Footprint);
                    value.Passive.Oxide.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Layered!=null)
                {
                    value.Passive.Layered.ValidateDefinition(component.Definition.Value);
                    value.Passive.Layered.ValidatePackage(PartLibrary.Find(component.Definition)?.Footprint);
                    value.Passive.Layered.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.FilmRoll!=null)
                {
                    value.Passive.FilmRoll.ValidateDefinition(component.Definition.Value);
                    value.Passive.FilmRoll.ValidatePackage(PartLibrary.Find(component.Definition)?.Footprint);
                    value.Passive.FilmRoll.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Construction!=null)
                {
                    value.Passive.Construction.ValidateDefinition(component.Definition.Value);
                    value.Passive.Construction.ValidatePackage(PartLibrary.Find(component.Definition)?.Footprint);
                    value.Passive.Construction.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Winding!=null)
                {
                    value.Passive.Winding.ValidateDefinition(component.Definition.Value);
                    value.Passive.Winding.ValidatePackage(PartLibrary.Find(component.Definition)?.Footprint);
                    value.Passive.Winding.ValidatePrimary(value.Primary);
                }
                if(value.Passive?.Tuning!=null)
                {
                    value.Passive.Tuning.ValidateDefinition(component.Definition.Value);
                    value.Passive.Tuning.ValidatePackage(PartLibrary.Find(component.Definition)?.Footprint);
                    value.Passive.Tuning.ValidatePrimary(value.Primary);
                }
                if(value.SourceDefinition==null) continue;
                value.SourceDefinition.RequireBase(component.Definition);
                var basis=PartLibrary.Find(component.Definition);
                if(component.Pins.Count!=2||basis==null||basis.Pins.Count!=2)
                    throw new ArgumentException("Source-bound discrete component must retain its two-terminal pin contract: "+component.Id);
                for(int i=0;i<2;i++)
                    if(component.Pins[i].Name!=basis.Pins[i].Name||component.Pins[i].Number!=basis.Pins[i].Number||component.Pins[i].Type!=basis.Pins[i].Type)
                        throw new ArgumentException("Source-bound discrete pin order/name/type differs from supported base definition: "+component.Id);
            }
            foreach(var id in Values.Ids)
                if(Values.TryGet(id,out var value)&&value.SourceDefinition!=null&&Graph.Component(id)==null)
                    throw new ArgumentException("Source-bound value has no graph owner: "+id);
        }

        /// <summary>Writes the deterministic project document, including immutable source assertions.</summary>
        public string ToJson()
        {
            ValidateDiscreteSources();
            ValidatePhysicalParts();
            var sb = new StringBuilder(4096);
            if(!IsKnownProbeLoading(ProbeLoading??"Realistic"))
                throw new ArgumentException("Unknown legacy probe loading mode.");
            if(AutomaticCableMode!=WireRoutingMode.SmoothCurve&&AutomaticCableMode!=WireRoutingMode.Pcb45&&AutomaticCableMode!=WireRoutingMode.Orthogonal)
                throw new ArgumentException("Invalid automatic cable geometry mode.");
            sb.Append("{\n");
            sb.Append("  \"physicalNetwork\": ").Append(ProjectPhysicalJson.Write(PhysicalParts,PhysicalSettings)).Append(",\n");
            sb.Append("  \"automaticCableMode\": ").Append(Quote(AutomaticCableMode.ToString())).Append(",\n");
            sb.Append("  \"kind\": ").Append(Quote(DocumentKind)).Append(",\n");
            sb.Append("  \"schemaVersion\": ").Append(SchemaVersion.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"appVersion\": ").Append(Quote(AppVersion ?? "")).Append(",\n");
            sb.Append("  \"title\": ").Append(Quote(Title ?? "")).Append(",\n");
            sb.Append("  \"probeLoading\": ").Append(Quote(ProbeLoading ?? "Realistic")).Append(",\n");
            sb.Append("  \"ambientCelsius\": ")
              .Append(Number(AmbientCelsius)).Append(",\n");

            // --- components, sorted so the file is stable.
            var components = new List<ComponentInstance>(Graph.Components);
            components.Sort((a, b) => string.CompareOrdinal(a.Id.Value, b.Id.Value));
            sb.Append("  \"components\": [");
            for (int i = 0; i < components.Count; i++)
            {
                ComponentInstance c = components[i];
                if (i > 0) sb.Append(",");
                sb.Append("\n    { \"id\": ").Append(Quote(c.Id.Value))
                  .Append(", \"definition\": ").Append(Quote(c.Definition.Value))
                  .Append(", \"reference\": ").Append(Quote(c.Reference ?? ""))
                  .Append(", \"pins\": [");
                for (int p = 0; p < c.Pins.Count; p++)
                {
                    if (p > 0) sb.Append(", ");
                    sb.Append("{ \"name\": ").Append(Quote(c.Pins[p].Name))
                      .Append(", \"type\": ").Append(Quote(c.Pins[p].Type.ToString()))
                      .Append(", \"number\": ").Append(c.Pins[p].Number.ToString(CultureInfo.InvariantCulture))
                      .Append(" }");
                }
                sb.Append("] }");
            }
            sb.Append("\n  ],\n");

            // --- nets, sorted by id.
            var nets = new List<Net>(Graph.Nets);
            nets.Sort((a, b) => string.CompareOrdinal(a.Id.Value, b.Id.Value));
            sb.Append("  \"nets\": [");
            for (int i = 0; i < nets.Count; i++)
            {
                Net n = nets[i];
                if (i > 0) sb.Append(",");
                sb.Append("\n    { \"id\": ").Append(Quote(n.Id.Value))
                  .Append(", \"name\": ").Append(Quote(n.Name ?? ""))
                  .Append(", \"ground\": ").Append(n.IsGround ? "true" : "false")
                  .Append(", \"pins\": [");
                var pins = new List<PinId>(n.Pins);
                pins.Sort((a, b) => string.CompareOrdinal(a.Value, b.Value));
                for (int p = 0; p < pins.Count; p++)
                {
                    if (p > 0) sb.Append(", ");
                    sb.Append(Quote(pins[p].Value));
                }
                sb.Append("] }");
            }
            sb.Append("\n  ],\n");

            // --- placements, sorted by component id (PlacementMap is ordinal).
            sb.Append("  \"placements\": {");
            {
                bool first = true;
                foreach (ComponentInstanceId placed in Placements.Ids)
                {
                    Placement p;
                    if (!Placements.TryGet(placed, out p)) continue;
                    sb.Append(first ? "\n" : ",\n");
                    first = false;
                    sb.Append("    ").Append(Quote(placed.Value)).Append(": [")
                      .Append(Number(p.X)).Append(", ")
                      .Append(Number(p.Y)).Append(", ")
                      .Append(Number(p.Z)).Append(", ")
                      .Append(Number(p.RotationRadians)).Append("]");
                }
                sb.Append(first ? "},\n" : "\n  },\n");
            }

            // --- physical board instances, sorted by stable BoardId.
            sb.Append("  \"breadboards\": [");
            IReadOnlyList<BreadboardInstance> boards = Breadboards == null
                ? new List<BreadboardInstance>() : Breadboards.Boards;
            for (int i = 0; i < boards.Count; i++)
            {
                if (i > 0) sb.Append(",");
                BreadboardInstance board = boards[i];
                Placement boardPlacement = board.Placement;
                BreadboardElectricalProfile boardProfile = board.ElectricalProfile
                    ?? BreadboardElectricalProfile.CreateGenericEstimate();
                sb.Append("\n    { \"id\": ").Append(Quote(board.Id.Value))
                  .Append(", \"name\": ").Append(Quote(board.Name))
                  .Append(", \"definition\": ").Append(Quote(board.DefinitionId));
                AppendBoardGeometry(sb, board.Definition);
                sb
                  .Append(", \"placement\": [")
                  .Append(Number(boardPlacement.X)).Append(", ")
                  .Append(Number(boardPlacement.Y)).Append(", ")
                  .Append(Number(boardPlacement.Z)).Append(", ")
                  .Append(Number(boardPlacement.RotationRadians)).Append("]")
                  .Append(", \"profile\": {");
                bool firstBoardProfileField = true;
                firstBoardProfileField = AppendParameter(sb, "contactResistance",
                    boardProfile.ContactResistance, firstBoardProfileField);
                firstBoardProfileField = AppendParameter(sb, "copperResistancePerPitch",
                    boardProfile.CopperResistancePerPitch, firstBoardProfileField);
                firstBoardProfileField=AppendParameter(sb,"copperInductancePerPitch",boardProfile.CopperInductancePerPitch,firstBoardProfileField);
                firstBoardProfileField=AppendParameter(sb,"adjacentContactCapacitance",boardProfile.AdjacentContactCapacitance,firstBoardProfileField);
                sb.Append(firstBoardProfileField ? " " : ", ")
                  .Append(Quote("railSecondSegmentStartsAtColumn")).Append(": ")
                  .Append(boardProfile.RailSecondSegmentStartsAtColumn.ToString(CultureInfo.InvariantCulture))
                  .Append(" } }");
            }
            sb.Append(boards.Count == 0 ? "],\n" : "\n  ],\n");

            sb.Append("  \"breadboardJumpers\": [");
            IReadOnlyList<BreadboardJumper> jumpers = Breadboards == null
                ? new List<BreadboardJumper>() : Breadboards.Jumpers;
            for (int i = 0; i < jumpers.Count; i++)
            {
                if (i > 0) sb.Append(",");
                BreadboardJumper wire = jumpers[i];
                sb.Append("\n    { \"id\": ").Append(Quote(wire.Id));
                AppendJumperEnd(sb, "start", wire.Start);
                AppendJumperEnd(sb, "end", wire.End);
                sb.Append(", \"role\": ").Append(Quote(wire.Role.ToString()))
                  .Append(", \"color\": ").Append(Quote(wire.ColorHex)).Append(", ");
                AppendParameter(sb, "resistance", wire.Resistance, true);
                if(wire.Conductor!=null)
                {
                    sb.Append(", \"conductor\": {\"material\": ").Append(Quote(wire.Conductor.Material));
                    AppendParameter(sb,"length",wire.Conductor.Length,false); AppendParameter(sb,"diameter",wire.Conductor.Diameter,false);
                    AppendParameter(sb,"resistivity25",wire.Conductor.Resistivity25,false); AppendParameter(sb,"temperatureCoefficient",wire.Conductor.TemperatureCoefficient,false);
                    AppendParameter(sb,"inductance",wire.Conductor.Inductance,false); sb.Append(" }");
                }
                sb.Append(", \"pathMode\": ").Append(Quote(wire.ExactPolyline ? "polyline" : "legacy"));
                sb.Append(", \"bends\": [");
                for (int bend = 0; bend < wire.Bends.Count; bend++)
                {
                    if (bend > 0) sb.Append(", ");
                    WireRoutePoint p = wire.Bends[bend];
                    sb.Append("[").Append(Number(p.X)).Append(", ").Append(Number(p.Y))
                      .Append(", ").Append(Number(p.Z)).Append("]");
                }
                sb.Append("] }");
            }
            sb.Append(jumpers.Count == 0 ? "],\n" : "\n  ],\n");

            sb.Append("  \"boardMounts\": [");
            bool firstMount = true;
            if (Breadboards != null)
                foreach (KeyValuePair<ComponentInstanceId,BoardId> mount in Breadboards.Mounts)
                {
                    if (!firstMount) sb.Append(",");
                    sb.Append("\n    { \"component\": ").Append(Quote(mount.Key.Value))
                      .Append(", \"board\": ").Append(Quote(mount.Value.Value)).Append(" }");
                    firstMount = false;
                }
            sb.Append(firstMount ? "],\n" : "\n  ],\n");

            // --- physical breadboard seats, sorted by pin id.
            sb.Append("  \"breadboardSeats\": [");
            IReadOnlyList<BreadboardSeat> seats = BreadboardSeats == null
                ? new List<BreadboardSeat>() : BreadboardSeats.Seats;
            for (int i = 0; i < seats.Count; i++)
            {
                if (i > 0) sb.Append(",");
                BreadboardSeat seat = seats[i];
                sb.Append("\n    { \"pin\": ").Append(Quote(seat.Pin.Value))
                  .Append(", \"board\": ").Append(Quote(seat.Location.BoardId.Value))
                  .Append(", \"strip\": ").Append(Quote(seat.Location.StripId.Value))
                  .Append(", \"position\": ")
                  .Append(seat.Location.Position.ToString(CultureInfo.InvariantCulture))
                  .Append(", \"contactKind\": ")
                  .Append(Quote(seat.Location.Kind.ToString())).Append(" }");
            }
            sb.Append(seats.Count == 0 ? "],\n" : "\n  ],\n");

            // --- editable wire routes, sorted by stable route id.
            sb.Append("  \"wireRoutes\": [");
            IReadOnlyList<WireRoute> routes = WireRoutes == null
                ? new List<WireRoute>() : WireRoutes.Routes;
            for (int i = 0; i < routes.Count; i++)
            {
                if (i > 0) sb.Append(",");
                WireRoute route = routes[i];
                sb.Append("\n    { \"id\": ").Append(Quote(route.Id.Value))
                  .Append(", \"startPin\": ").Append(Quote(route.StartPin.Value))
                  .Append(", \"endPin\": ").Append(Quote(route.EndPin.Value))
                  .Append(", \"mode\": ").Append(Quote(route.Mode.ToString()))
                  .Append(", \"colorArgb\": ")
                  .Append(route.ColorArgb.ToString(CultureInfo.InvariantCulture))
                  .Append(", \"radiusMetres\": ").Append(Number(route.RadiusMetres))
                  .Append(", \"controlPoints\": [");
                IReadOnlyList<WireRoutePoint> points = route.ControlPoints;
                for (int p = 0; p < points.Count; p++)
                {
                    if (p > 0) sb.Append(", ");
                    sb.Append("[")
                      .Append(Number(points[p].X)).Append(", ")
                      .Append(Number(points[p].Y)).Append(", ")
                      .Append(Number(points[p].Z)).Append("]");
                }
                sb.Append("] }");
            }
            sb.Append(routes.Count == 0 ? "],\n" : "\n  ],\n");

            sb.Append("  \"dcSupply\": ").Append(DcPowerSupplyJson.Write(DcSupply ?? new DcPowerSupply())).Append(",\n");

            sb.Append("  \"generator\": ").Append(SignalGeneratorJson.Write(Generator ?? new SignalGenerator())).Append(",\n");

            sb.Append("  \"instrumentLayout\": ").Append((InstrumentLayout ?? new BenchInstrumentLayout()).ToJson()).Append(",\n");
            sb.Append("  \"scope\": ").Append(BenchScopeJson.Write(Scope ?? new BenchOscilloscope())).Append(",\n");

            // --- values, sorted by component id. Each entry is an object of
            // parameter records; a parameter with no provenance is written as
            // null so a reader knows the number was never attributed rather
            // than defaulting it to something trustworthy-looking.
            sb.Append("  \"values\": {");
            {
                bool first = true;
                foreach (ComponentInstanceId owner in Values.Ids)
                {
                    PartValue v;
                    if (!Values.TryGet(owner, out v)) continue;
                    sb.Append(first ? "\n" : ",\n");
                    first = false;
                    sb.Append("    ").Append(Quote(owner.Value)).Append(": {");
                    bool firstField = true;
                    firstField = AppendParameter(sb, "primary", v.Primary, firstField);
                    firstField = AppendParameter(sb, "source", v.Source, firstField);
                    firstField=AppendParameter(sb, "series", v.SeriesResistance, firstField);
                    if(v.Potentiometer!=null) sb.Append(",\"potentiometer\":").Append(PotentiometerJson.Write(v.Potentiometer));
                    if(v.Magnetic!=null)
                    {
                        if(!firstField) sb.Append(",");
                        sb.Append("\"magnetic\":{\"windings\":").Append(v.Magnetic.WindingCount).Append(",\"reverseSecondary\":").Append(v.Magnetic.ReverseSecondary?"true":"false");
                        foreach(var parameter in v.Magnetic.Parameters) AppendParameter(sb,parameter.Name,parameter,false);
                        if(v.Magnetic.Transformer!=null) sb.Append(",\"transformer\":").Append(TransformerConstructionJson.Write(v.Magnetic.Transformer));
                        sb.Append("}"); firstField=false;
                    }
                    if(v.Junction!=null)
                    {
                        if(!firstField) sb.Append(",");
                        sb.Append(" \"junctionExtension\":{");
                        sb.Append("\"basis\":").Append(Quote(v.Junction.Basis));
                        sb.Append(",\"symmetricBreakdown\":").Append(v.Junction.SymmetricBreakdown?"true":"false");
                        foreach(var parameter in v.Junction.ConductionParameters) AppendParameter(sb,parameter.Name,parameter,false);
                        if(v.Junction.Illumination!=null) AppendPhotodiodeIllumination(sb,v.Junction.Illumination);
                        if(v.Junction.Rgb!=null)
                        {
                            sb.Append(",\"rgb\":{\"commonAnode\":").Append(v.Junction.Rgb.CommonAnode?"true":"false");
                            foreach(var parameter in v.Junction.Rgb.Parameters) AppendParameter(sb,parameter.Name,parameter,false);
                            sb.Append("}");
                        }
                        if(v.Junction.Pin!=null)
                        {
                            sb.Append(",\"pinCarrier\":{"); bool firstPin=true;
                            foreach(var parameter in v.Junction.Pin.Parameters) firstPin=AppendParameter(sb,parameter.Name,parameter,firstPin);
                            sb.Append("}");
                        }
                        if(v.Junction.Diffusion!=null)
                        {
                            sb.Append(",\"diffusion\":{"); bool firstDiffusion=true;
                            foreach(var parameter in v.Junction.Diffusion.Parameters) firstDiffusion=AppendParameter(sb,parameter.Name,parameter,firstDiffusion);
                            sb.Append("}");
                        }
                        if(v.Junction.Depletion!=null)
                        {
                            sb.Append(",\"depletion\":{");
                            bool firstCharge=true;
                            foreach(var parameter in v.Junction.Depletion.Parameters)
                                firstCharge=AppendParameter(sb,parameter.Name,parameter,firstCharge);
                            sb.Append("}");
                        }
                        sb.Append("}"); firstField=false;
                    }
                    if(v.SourceDefinition!=null)
                    {
                        if(!firstField) sb.Append(",");
                        sb.Append(" \"discreteSource\":").Append(v.SourceDefinition.Json);
                        firstField=false;
                    }
                    if(v.Passive!=null)
                    {
                        if(!firstField) sb.Append(",");
                        sb.Append(" \"passive\": {\"technology\":").Append(Quote(v.Passive.Technology))
                            .Append(",\"ideal\":").Append(v.Passive.Ideal?"true":"false")
                            .Append(",\"kind\":").Append(Quote(v.Passive.Kind.ToString()));
                        if(v.Passive.LeakageAcrossPrimary) sb.Append(",\"leakageAcrossPrimary\":true");
                        foreach(string key in PassiveModel.Keys) AppendParameter(sb,key,v.Passive[key],false);
                        if(v.Passive.DoubleLayer!=null) AppendDoubleLayerCapacitor(sb,v.Passive.DoubleLayer);
                        if(v.Passive.Oxide!=null) AppendOxideCapacitor(sb,v.Passive.Oxide);
                        if(v.Passive.Layered!=null) AppendLayeredCapacitor(sb,v.Passive.Layered);
                        if(v.Passive.FilmRoll!=null) AppendFilmRoll(sb,v.Passive.FilmRoll);
                        if(v.Passive.Construction!=null) AppendConstructedInductor(sb,v.Passive.Construction);
                        if(v.Passive.Winding!=null) AppendPhysicalWinding(sb,v.Passive.Winding);
                        if(v.Passive.Tuning!=null) AppendMechanicalTuning(sb,v.Passive.Tuning);
                        if(v.Passive.NonlinearStorage!=null)
                        {
                            sb.Append(", \"nonlinearStorage\": {");
                            bool firstStorage=AppendParameter(sb,"knee",v.Passive.NonlinearStorage.Knee,true);
                            firstStorage=AppendParameter(sb,"residualFraction",v.Passive.NonlinearStorage.ResidualFraction,firstStorage);
                            AppendParameter(sb,"maximumAbsoluteState",v.Passive.NonlinearStorage.MaximumAbsoluteState,firstStorage); sb.Append(" }");
                        }
                        if(v.Passive.Temperature!=null)
                        {
                            sb.Append(", \"temperature\": {");
                            AppendParameter(sb,"coefficient",v.Passive.Temperature.Coefficient,true);
                            sb.Append(", \"minimumCelsius\": ").Append(Number(v.Passive.Temperature.MinimumCelsius))
                                .Append(", \"maximumCelsius\": ").Append(Number(v.Passive.Temperature.MaximumCelsius)).Append(" }");
                        }
                        if(v.Passive.Thermal!=null)
                        {
                            sb.Append(", \"thermal\": {");
                            bool firstThermal=AppendParameter(sb,"resistance",v.Passive.Thermal.Resistance,true);
                            firstThermal=AppendParameter(sb,"capacity",v.Passive.Thermal.Capacity,firstThermal);
                            AppendParameter(sb,"maximumCelsius",v.Passive.Thermal.MaximumCelsius,firstThermal);
                            sb.Append(" }");
                        }
                        sb.Append(" }");
                    }
                    sb.Append(" }");
                }
                sb.Append(first ? "},\n" : "\n  },\n");
            }

            // --- state, sorted by id. Null and empty are DIFFERENT: null means
            // "no memory carried over", which a warm restart must not confuse
            // with "every variable is zero".
            if (State == null)
            {
                sb.Append("  \"state\": null,\n");
            }
            else
            {
                var ids = new List<StateVariableId>(State.Values.Keys);
                ids.Sort((a, b) => string.CompareOrdinal(a.Value, b.Value));
                sb.Append("  \"state\": {");
                for (int i = 0; i < ids.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append("\n    ").Append(Quote(ids[i].Value))
                      .Append(": ").Append(Number(State.Values[ids[i]]));
                }
                sb.Append(ids.Count == 0 ? "},\n" : "\n  },\n");

                var models = new List<string>(State.ModelVersions.Keys);
                models.Sort(string.CompareOrdinal);
                sb.Append("  \"modelVersions\": {");
                for (int i = 0; i < models.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append("\n    ").Append(Quote(models[i])).Append(": ")
                      .Append(State.ModelVersions[models[i]].ToString(CultureInfo.InvariantCulture));
                }
                sb.Append(models.Count == 0 ? "}\n" : "\n  }\n");
            }
            if (State == null) sb.Append("  \"modelVersions\": {}\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        // -----------------------------------------------------------------
        // Load
        // -----------------------------------------------------------------

        /// <summary>
        /// Parses a document. Never throws for bad input -- it returns an
        /// outcome, because a corrupt file is an expected situation and an
        /// exception on the UI thread is not a user interface (handbook §24).
        /// </summary>
        public static ProjectLoadResult FromJson(string text)
        {
            var result = new ProjectLoadResult();
            if (string.IsNullOrWhiteSpace(text))
            {
                result.Outcome = ProjectLoadOutcome.NotAProject;
                result.Detail = "the file is empty.";
                return result;
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(text, new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
            }
            catch (JsonException ex)
            {
                result.Outcome = ProjectLoadOutcome.NotAProject;
                result.Detail = "the file is not valid JSON: " + ex.Message;
                return result;
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    result.Outcome = ProjectLoadOutcome.NotAProject;
                    result.Detail = "the document root is not an object.";
                    return result;
                }

                string kind = ReadString(root, "kind");
                if (!string.Equals(kind, DocumentKind, StringComparison.Ordinal))
                {
                    result.Outcome = ProjectLoadOutcome.ForeignProduct;
                    result.Detail = "this is not a Circuit Laboratory project"
                        + (string.IsNullOrEmpty(kind) ? " (no 'kind' field)." : " (kind '" + kind + "').");
                    return result;
                }

                int version;
                if (!TryReadInt(root, "schemaVersion", out version))
                {
                    result.Outcome = ProjectLoadOutcome.InvalidContent;
                    result.Detail = "schemaVersion is missing or not an integer.";
                    return result;
                }

                // THE REFUSAL THAT MATTERS. A document from a newer build is
                // never loaded partially: doing so silently drops whatever the
                // newer build added, and the user only discovers it after the
                // next save.
                if (version > CurrentSchemaVersion)
                {
                    result.Outcome = ProjectLoadOutcome.NewerThanCode;
                    result.Detail = "the file is schema v" + version.ToString(CultureInfo.InvariantCulture)
                        + "; this build understands up to v" + CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture)
                        + ". Open it with a newer build so nothing is lost.";
                    return result;
                }

                JsonElement upgraded;
                if (version < CurrentSchemaVersion)
                {
                    if (!TryMigrate(text, version, out upgraded, out string migrationDetail))
                    {
                        result.Outcome = ProjectLoadOutcome.NoMigrationPath;
                        result.Detail = migrationDetail;
                        return result;
                    }
                }
                else upgraded = root;

                LabProject project;
                try
                {
                    project = ReadBody(upgraded, result);
                    project.ValidateDiscreteSources();
                }
                catch (ArgumentException ex)
                {
                    result.Outcome = ProjectLoadOutcome.InvalidContent;
                    result.Detail = ex.Message;
                    return result;
                }
                catch (InvalidOperationException ex)
                {
                    result.Outcome = ProjectLoadOutcome.InvalidContent;
                    result.Detail = ex.Message;
                    return result;
                }

                project.SchemaVersion = CurrentSchemaVersion;
                project.AppVersion = ReadString(upgraded, "appVersion") ?? "";
                project.Title = ReadString(upgraded, "title") ?? "";
                string cableMode=ReadString(upgraded,"automaticCableMode")??"SmoothCurve";
                if(!Enum.TryParse(cableMode,false,out project.AutomaticCableMode)
                    ||(project.AutomaticCableMode!=WireRoutingMode.SmoothCurve&&project.AutomaticCableMode!=WireRoutingMode.Pcb45&&project.AutomaticCableMode!=WireRoutingMode.Orthogonal))
                { result.Outcome=ProjectLoadOutcome.InvalidContent; result.Detail="Unknown automatic cable mode."; return result; }
                project.ProbeLoading = ReadString(upgraded, "probeLoading") ?? "Realistic";
                if(!IsKnownProbeLoading(project.ProbeLoading))
                {
                    result.Outcome=ProjectLoadOutcome.InvalidContent;
                    result.Detail="Unknown legacy probe loading mode; expected Ideal, Realistic or RealisticButExcluded.";
                    return result;
                }
                project.AmbientCelsius = ReadDouble(upgraded, "ambientCelsius", 25.0);

                // A v3 project may still contain the former ideal-contact
                // representation: component pins were merged directly into
                // bb.* nets and the individual hole positions were not saved.
                // Preserve that topology for compatibility, but state clearly
                // that it has NOT acquired contact or copper resistance.
                for (int i = 0; i < project.Graph.Nets.Count; i++)
                {
                    Net net = project.Graph.Nets[i];
                    if (net.Id.Value.StartsWith("bb.", StringComparison.Ordinal)
                        && net.Pins.Count > 0)
                    {
                        result.Problems.Add(new GraphProblem
                        {
                            Severity = "warning",
                            Object = net.Id.Value,
                            Detail = "is a legacy ideal breadboard connection. Its exact pin-to-hole positions were not stored, so this connection cannot be converted to a resistive physical model automatically.",
                            Remedy = "Disconnect and re-seat these terminals on a physical board in schema v5 to model contact and copper resistance."
                        });
                    }
                }

                // A snapshot that names a state variable of a component that
                // is no longer in the project is a STALE snapshot: the part was
                // deleted after the state was saved. Loading it silently would
                // carry physics for something that is not there, and the next
                // warm restart would restore it into nothing. Report it, and
                // keep the value: the user may re-add the part.
                if (project.State != null)
                {
                    foreach (StateVariableId id in project.State.Values.Keys)
                    {
                        ComponentInstanceId owner = id.Owner;
                        if (owner.IsEmpty || project.Graph.Component(owner) == null)
                        {
                            result.Problems.Add(new GraphProblem
                            {
                                Severity = "warning",
                                Object = id.Value,
                                Detail = "is saved state for a component that is not in this "
                                       + "project; the part was probably deleted after the "
                                       + "state was saved.",
                                Remedy = "Re-add the component, or clear the saved state."
                            });
                        }
                    }
                }

                // Content validation is reported, not fatal: a circuit with a
                // floating input is a real circuit, and the user may want to
                // open it precisely to fix it.
                IReadOnlyList<GraphProblem> seatProblems = project.BreadboardSeats.Validate(project.Graph, project.Placements, project.Breadboards,project.Values,project.PhysicalParts);
                bool invalidSeat = false;
                for (int i = 0; i < seatProblems.Count; i++)
                {
                    result.Problems.Add(seatProblems[i]);
                    if (!string.Equals(seatProblems[i].Severity, "warning", StringComparison.Ordinal))
                        invalidSeat = true;
                }
                if (invalidSeat)
                {
                    result.Outcome = ProjectLoadOutcome.InvalidContent;
                    result.Detail = "the physical breadboard seating map is inconsistent; see Problems.";
                    return result;
                }

                IReadOnlyList<GraphProblem> problems = project.Validate();
                for (int i = 0; i < problems.Count; i++) result.Problems.Add(problems[i]);
                if (!project.Graph.IsValid())
                {
                    result.Outcome = ProjectLoadOutcome.InvalidContent;
                    result.Detail = "the circuit in the file is inconsistent; see Problems.";
                    return result;
                }

                result.Project = project;
                result.Outcome = ProjectLoadOutcome.Ok;
                return result;
            }
        }

        /// <summary>The migration chain. Each step is pure and named after the
        /// versions it joins. Adding schema 2 means adding one method here and
        /// bumping CurrentSchemaVersion -- and a test that migrates a v1
        /// fixture forward.</summary>
        private static bool TryMigrate(string text, int from, out JsonElement upgraded,
            out string detail)
        {
            upgraded = default(JsonElement);
            detail = "";

            if (from < 1)
            {
                detail = "schema v" + from.ToString(CultureInfo.InvariantCulture)
                    + " predates this application; there is no migration path.";
                return false;
            }

            // ---- v1 -> v2: placements -------------------------------------
            // v1 had no `placements` map at all, so a v1 board loaded into a
            // v2 build would come back with every part at the origin. The
            // migration adds an EMPTY map and touches nothing else.
            //
            // Why empty rather than "centre the parts on the board": a v1 file
            // does not contain the layout, and inventing one would be a claim
            // the file never made. An empty map is the truth -- the parts are
            // unplaced -- and PlacementMap.Audit() reports them so the window
            // can say "3 parts have no position; place them" instead of
            // stacking them where the user cannot tell them apart.
            if (from == 1)
            {
                try
                {
                    using (JsonDocument document = JsonDocument.Parse(text))
                    {
                        JsonElement root = document.RootElement;
                        JsonElement existing;
                        if (root.TryGetProperty("placements", out existing)
                            && existing.ValueKind == JsonValueKind.Object)
                        {
                            // A v1 file that already carries placements (a
                            // hand-edited file, or one written by a build in
                            // between) keeps them: the migration's job is to
                            // add what is missing, never to overwrite.
                            upgraded = root.Clone();
                        }
                        else
                        {
                            string patched = InsertTopLevelObject(text, "placements", "{}");
                            using (JsonDocument patchedDocument = JsonDocument.Parse(patched))
                                upgraded = patchedDocument.RootElement.Clone();
                        }
                    }
                }
                catch (JsonException ex)
                {
                    detail = "schema v1 document could not be migrated: " + ex.Message;
                    return false;
                }
                return true;
            }

            // ---- v2 -> v3: values -----------------------------------------
            // v2 had components, nets and placements but NO values, so every
            // load fell back to the library defaults. The migration adds an
            // EMPTY values map and touches nothing else: the file never said
            // what the parts were, so inventing numbers here would put a
            // fabricated 1 kΩ into a document and lose the fact that it was
            // fabricated. The loader reports which ids fell back instead.
            if (from == 2)
            {
                try
                {
                    using (JsonDocument document = JsonDocument.Parse(text))
                    {
                        JsonElement root = document.RootElement;
                        JsonElement existing;
                        if (root.TryGetProperty("values", out existing)
                            && existing.ValueKind == JsonValueKind.Object)
                        {
                            upgraded = root.Clone();
                        }
                        else
                        {
                            string patched = InsertTopLevelObject(text, "values", "{}");
                            using (JsonDocument patchedDocument = JsonDocument.Parse(patched))
                                upgraded = patchedDocument.RootElement.Clone();
                        }
                    }
                }
                catch (JsonException ex)
                {
                    detail = "schema v2 document could not be migrated: " + ex.Message;
                    return false;
                }
                return true;
            }

            // ---- v3 -> v4: explicit physical breadboard seating ----------
            // Earlier files represented insertion by merging a component pin
            // into an ideal contact net. The original hole index is no longer
            // recoverable from that graph, so migration adds an EMPTY seat map
            // rather than fabricating a physical location.
            if (from == 3)
            {
                try
                {
                    using (JsonDocument document = JsonDocument.Parse(text))
                    {
                        JsonElement root = document.RootElement;
                        JsonElement existing;
                        if (root.TryGetProperty("breadboardSeats", out existing)
                            && existing.ValueKind == JsonValueKind.Array)
                        {
                            upgraded = root.Clone();
                        }
                        else
                        {
                            string patched = InsertTopLevelObject(text, "breadboardSeats", "[]");
                            using (JsonDocument patchedDocument = JsonDocument.Parse(patched))
                                upgraded = patchedDocument.RootElement.Clone();
                        }
                    }
                }
                catch (JsonException ex)
                {
                    detail = "schema v3 document could not be migrated: " + ex.Message;
                    return false;
                }
                return true;
            }

            // ---- v4 -> v5: board instances and board-scoped contacts ----
            // A v4 document has exactly one implicit board. Materialise it as
            // board.main, preserving the old electrical profile verbatim.
            // Every old seat without a board id is interpreted as belonging
            // to this one legacy board; no additional board is invented.
            if (from == 4)
            {
                try
                {
                    using (JsonDocument document = JsonDocument.Parse(text))
                    {
                        JsonElement root = document.RootElement;
                        JsonElement existing;
                        if (root.TryGetProperty("breadboards", out existing)
                            && existing.ValueKind == JsonValueKind.Array)
                        {
                            upgraded = root.Clone();
                        }
                        else
                        {
                            string profile = "";
                            JsonElement oldProfile;
                            if (root.TryGetProperty("breadboardProfile", out oldProfile)
                                && oldProfile.ValueKind == JsonValueKind.Object)
                                profile = ", \"profile\": " + oldProfile.GetRawText();

                            string board = "[{ \"id\": \"board.main\", "
                                + "\"name\": \"Main breadboard\", "
                                + "\"definition\": \"breadboard.solderless.830\", "
                                + "\"placement\": [0, 0, 0, 0]"
                                + profile + " }]";
                            string patched = InsertTopLevelObject(text, "breadboards", board);
                            using (JsonDocument patchedDocument = JsonDocument.Parse(patched))
                                upgraded = patchedDocument.RootElement.Clone();
                        }
                    }
                }
                catch (JsonException ex)
                {
                    detail = "schema v4 document could not be migrated: " + ex.Message;
                    return false;
                }
                return true;
            }

            // ---- v5 -> v6: persistent editable wire routes ----
            // Existing graph connectivity remains authoritative; old projects
            // start with an empty route collection and retain their old wires'
            // auto-rendered presentation.
            if (from == 5)
            {
                try
                {
                    using (JsonDocument document = JsonDocument.Parse(text))
                    {
                        JsonElement root = document.RootElement;
                        JsonElement existing;
                        if (root.TryGetProperty("wireRoutes", out existing)
                            && existing.ValueKind == JsonValueKind.Array)
                            upgraded = root.Clone();
                        else
                        {
                            string patched = InsertTopLevelObject(text, "wireRoutes", "[]");
                            using (JsonDocument patchedDocument = JsonDocument.Parse(patched))
                                upgraded = patchedDocument.RootElement.Clone();
                        }
                    }
                }
                catch (JsonException ex)
                {
                    detail = "schema v5 document could not be migrated: " + ex.Message;
                    return false;
                }
                return true;
            }

            // v6..v25 -> current: optional fields retain historical semantics.
            // v26 inner-leakage topology is absent/false in legacy documents;
            // do not move their existing terminal shunt behind series branches.
            // Missing instruments stay unplugged; missing body
            // layout uses the side-by-side presentation default. Contacts are unchanged.
            // Optional geometry keeps the registered standard
            // fallback; missing mechanical parents are inferred once by the
            // body reader without changing a single electrical connection.
            if (from == 6 || from == 7 || from == 8 || from == 9 || from == 10 || from == 11 || from == 12 || from == 13 || from == 14 || from == 15 || from == 16 || from == 17 || from == 18 || from == 19 || from == 20 || from == 21 || from == 22 || from == 23 || from == 24 || from == 25 || from == 26 || from == 27 || from == 28 || from == 29 || from == 30 || from == 31 || from == 32 || from == 33 || from == 34 || from == 35 || from == 36 || from == 37 || from == 38 || from == 39 || from == 40 || from == 41 || from == 42 || from == 43 || from == 44 || from == 45)
            {
                using (JsonDocument document = JsonDocument.Parse(text))
                    upgraded = document.RootElement.Clone();
                return true;
            }

            detail = "no migration path from schema v" + from.ToString(CultureInfo.InvariantCulture) + ".";
            return false;
        }

        /// <summary>
        /// Inserts `"name": literal` as a top-level member, immediately after
        /// the opening brace. Textual rather than parse-and-rewrite because a
        /// rewrite would reorder keys and change the bytes of a document the
        /// user may be diffing.
        /// </summary>
        private static string InsertTopLevelObject(string text, string name, string literal)
        {
            int brace = text.IndexOf('{');
            if (brace < 0) throw new JsonException("the document has no opening brace.");
            // Skip whitespace so the insertion lands on its own line.
            int at = brace + 1;
            while (at < text.Length && (text[at] == '\r' || text[at] == '\n'
                                        || text[at] == ' ' || text[at] == '\t'))
                at++;
            bool empty = at < text.Length && text[at] == '}';
            string insertion = "\n  \"" + name + "\": " + literal + (empty ? "" : ",");
            return text.Substring(0, brace + 1) + insertion + text.Substring(brace + 1);
        }

        private static MagneticAssemblyModel ReadMagnetic(JsonElement value,string owner)
        {
            if(!value.TryGetProperty("magnetic",out var record)) return null;
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Magnetic record must be an object: "+owner);
            var allowed=new HashSet<string>(new[]{"windings","reverseSecondary","k","turnsRatio","Rw"},StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var field in record.EnumerateObject())
                if((!allowed.Contains(field.Name)&&field.Name!="transformer")||!seen.Add(field.Name)) throw new ArgumentException("Unknown/duplicate magnetic field: "+field.Name);
            bool hasTransformer=seen.Remove("transformer");
            if(seen.Count!=allowed.Count) throw new ArgumentException("Incomplete magnetic coefficient record: "+owner);
            return new MagneticAssemblyModel(record.GetProperty("windings").GetInt32(),record.GetProperty("reverseSecondary").GetBoolean(),
                ReadParameter(record,"k",owner),ReadParameter(record,"turnsRatio",owner),ReadParameter(record,"Rw",owner),
                hasTransformer?TransformerConstructionJson.Read(record.GetProperty("transformer").GetRawText()):null);
        }

        private static JunctionExtension ReadJunction(JsonElement value,string owner)
        {
            if(!value.TryGetProperty("junctionExtension",out var row)) return null;
            var allowed=new HashSet<string>(new[]{"illumination","pinCarrier","diffusion","rgb","depletion","basis","symmetricBreakdown","BV","IBV","VbrSlope","BVtemp","Iphoto","Vmin","Vmax"},StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            if(row.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Junction extension must be an object: "+owner);
            foreach(var field in row.EnumerateObject())
                if(!allowed.Contains(field.Name)||!seen.Add(field.Name)) throw new ArgumentException("Unknown/duplicate junction field: "+field.Name);
            int expected=allowed.Count-(seen.Contains("illumination")?0:1)-(seen.Contains("pinCarrier")?0:1)-(seen.Contains("diffusion")?0:1)-(seen.Contains("depletion")?0:1)-(seen.Contains("rgb")?0:1);
            if(seen.Count!=expected) throw new ArgumentException("Incomplete explicit junction extension: "+owner);
            JunctionDepletionModel depletion=null;
            if(row.TryGetProperty("depletion",out var charge))
            {
                if(charge.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Invalid depletion record: "+owner);
                var fields=new HashSet<string>(new[]{"Cj0","Vj","M","VreverseMin","FchargeMax"},StringComparer.Ordinal);
                var present=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in charge.EnumerateObject())
                    if(!fields.Contains(field.Name)||!present.Add(field.Name)) throw new ArgumentException("Unknown/duplicate depletion field: "+field.Name);
                if(present.Count!=fields.Count) throw new ArgumentException("Incomplete depletion record: "+owner);
                depletion=new JunctionDepletionModel(ReadParameter(charge,"Cj0",owner),ReadParameter(charge,"Vj",owner),
                    ReadParameter(charge,"M",owner),ReadParameter(charge,"VreverseMin",owner),ReadParameter(charge,"FchargeMax",owner));
            }
            PinCarrierModel pin=null;
            if(row.TryGetProperty("pinCarrier",out var pinRecord))
            {
                if(pinRecord.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Invalid independent PIN carrier record: "+owner);
                var parameters=new List<ParameterSpec>();
                var expectedPinFields=new HashSet<string>(PinCarrierModel.Educational().Parameters.Select(p=>p.Name),StringComparer.Ordinal);
                foreach(var field in pinRecord.EnumerateObject())
                {
                    if(!expectedPinFields.Remove(field.Name)) throw new ArgumentException("Unknown/duplicate PIN carrier field: "+field.Name);
                    parameters.Add(ReadParameter(pinRecord,field.Name,owner));
                }
                if(expectedPinFields.Count!=0) throw new ArgumentException("Incomplete PIN carrier coefficient inventory: "+owner);
                pin=PinCarrierModel.FromParameters(parameters);
            }
            JunctionDiffusionModel diffusion=null;
            if(row.TryGetProperty("diffusion",out var diffusionRecord))
            {
                if(diffusionRecord.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Invalid diffusion record: "+owner);
                var fields=new HashSet<string>(new[]{"TT","Cbase","VdiffMin","VdiffMax","FdiffMax"},StringComparer.Ordinal);
                var present=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in diffusionRecord.EnumerateObject())
                    if(!fields.Contains(field.Name)||!present.Add(field.Name)) throw new ArgumentException("Unknown/duplicate diffusion coefficient: "+field.Name);
                if(present.Count!=fields.Count) throw new ArgumentException("Incomplete diffusion record: "+owner);
                diffusion=new JunctionDiffusionModel(ReadParameter(diffusionRecord,"TT",owner),ReadParameter(diffusionRecord,"Cbase",owner),
                    ReadParameter(diffusionRecord,"VdiffMin",owner),ReadParameter(diffusionRecord,"VdiffMax",owner),ReadParameter(diffusionRecord,"FdiffMax",owner));
            }
            RgbLedModel rgb=null;
            if(row.TryGetProperty("rgb",out var rgbRecord))
            {
                if(rgbRecord.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Invalid RGB record: "+owner);
                var fields=new HashSet<string>(new[]{"commonAnode","IsG","nG","RsG","IsB","nB","RsB"},StringComparer.Ordinal);
                var present=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in rgbRecord.EnumerateObject())
                    if(!fields.Contains(field.Name)||!present.Add(field.Name)) throw new ArgumentException("Unknown/duplicate RGB field: "+field.Name);
                if(present.Count!=fields.Count) throw new ArgumentException("Incomplete RGB record: "+owner);
                rgb=new RgbLedModel(rgbRecord.GetProperty("commonAnode").GetBoolean(),ReadParameter(rgbRecord,"IsG",owner),ReadParameter(rgbRecord,"nG",owner),
                    ReadParameter(rgbRecord,"RsG",owner),ReadParameter(rgbRecord,"IsB",owner),ReadParameter(rgbRecord,"nB",owner),ReadParameter(rgbRecord,"RsB",owner));
            }
            return new JunctionExtension(ReadParameter(row,"BV",owner),ReadParameter(row,"IBV",owner),ReadParameter(row,"VbrSlope",owner),
                ReadParameter(row,"BVtemp",owner),ReadParameter(row,"Iphoto",owner),ReadParameter(row,"Vmin",owner),ReadParameter(row,"Vmax",owner),ReadString(row,"basis"),row.GetProperty("symmetricBreakdown").GetBoolean(),depletion,rgb,diffusion,pin,ReadPhotodiodeIllumination(row,owner));
        }

        private static LabProject ReadBody(JsonElement root, ProjectLoadResult result)
        {
            var project = new LabProject();

            JsonElement components;
            if (root.TryGetProperty("components", out components)
                && components.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement element in components.EnumerateArray())
                {
                    string id = ReadString(element, "id");
                    string definition = ReadString(element, "definition");
                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(definition))
                        throw new ArgumentException(
                            "component #" + index.ToString(CultureInfo.InvariantCulture)
                            + " has no id or no definition.");
                    ComponentInstance instance = project.Graph.AddComponent(
                        new ComponentInstanceId(id), new ComponentDefinitionId(definition),
                        ReadString(element, "reference") ?? "");

                    JsonElement pins;
                    if (element.TryGetProperty("pins", out pins)
                        && pins.ValueKind == JsonValueKind.Array)
                    {
                        var defs = new List<PinDefinition>();
                        foreach (JsonElement pin in pins.EnumerateArray())
                        {
                            string name = ReadString(pin, "name");
                            if (string.IsNullOrEmpty(name))
                                throw new ArgumentException(
                                    "component '" + id + "' has a pin with no name.");
                            PinElectricalType type;
                            string typeText = ReadString(pin, "type");
                            if (!string.IsNullOrEmpty(typeText))
                            {
                                try { type = (PinElectricalType)Enum.Parse(typeof(PinElectricalType), typeText, false); }
                                catch (ArgumentException)
                                {
                                    throw new ArgumentException(
                                        "component '" + id + "' pin '" + name
                                        + "' has unknown electrical type '" + typeText + "'.");
                                }
                            }
                            else type = PinElectricalType.Passive;
                            double number=ReadDouble(pin,"number",defs.Count+1);
                            if(!double.IsFinite(number)||number<1||number>int.MaxValue||number!=Math.Truncate(number))
                                throw new ArgumentException("Pin number must be a positive 32-bit integer: "+name);
                            defs.Add(new PinDefinition(name,type,(int)number));
                        }
                        project.Graph.SetPins(instance.Id, defs);
                    }
                    index++;
                }
            }

            JsonElement nets;
            if (root.TryGetProperty("nets", out nets) && nets.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement element in nets.EnumerateArray())
                {
                    string id = ReadString(element, "id");
                    if (string.IsNullOrEmpty(id))
                        throw new ArgumentException("net #" + index.ToString(CultureInfo.InvariantCulture) + " has no id.");
                    JsonElement groundElement;
                    bool ground = false;
                    if (element.TryGetProperty("ground", out groundElement))
                        ground = groundElement.ValueKind == JsonValueKind.True;
                    Net net = project.Graph.AddNet(new NetId(id), ground);
                    net.Name = ReadString(element, "name") ?? "";

                    JsonElement pins;
                    if (element.TryGetProperty("pins", out pins)
                        && pins.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement pin in pins.EnumerateArray())
                        {
                            string pinText = pin.ValueKind == JsonValueKind.String ? pin.GetString() : null;
                            if (string.IsNullOrEmpty(pinText))
                                throw new ArgumentException(
                                    "net '" + id + "' has a pin entry that is not a string.");
                            project.Graph.Connect(new PinId(pinText), net.Id);
                        }
                    }
                    index++;
                }
            }

            JsonElement state;
            if (root.TryGetProperty("state", out state) && state.ValueKind == JsonValueKind.Object)
            {
                var snapshot = new StateSnapshot();
                foreach (JsonProperty property in state.EnumerateObject())
                {
                    if (property.Value.ValueKind != JsonValueKind.Number)
                        throw new ArgumentException(
                            "state '" + property.Name + "' is not a number.");
                    snapshot.Set(new StateVariableId(property.Name), property.Value.GetDouble());
                }
                project.State = snapshot;
            }

            // Placements are OPTIONAL and their absence is not an error: a
            // schema-v1 document predates them, and a document written by hand
            // may omit a part. Both cases produce the same honest outcome --
            // the board loads with that part unplaced, and Audit() names it so
            // the caller can place it instead of drawing it at the origin
            // where it would sit inside another part.
            JsonElement placements;
            if (root.TryGetProperty("placements", out placements)
                && placements.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in placements.EnumerateObject())
                {
                    JsonElement value = property.Value;
                    if (value.ValueKind != JsonValueKind.Array)
                        throw new ArgumentException(
                            "placement '" + property.Name + "' is not an array of four numbers.");
                    int count = 0;
                    var numbers = new double[4];
                    foreach (JsonElement number in value.EnumerateArray())
                    {
                        if (number.ValueKind != JsonValueKind.Number)
                            throw new ArgumentException(
                                "placement '" + property.Name + "' has a non-numeric entry.");
                        if (count >= 4)
                            throw new ArgumentException(
                                "placement '" + property.Name + "' has more than four numbers;"
                                + " expected [x, y, z, rotationRadians].");
                        numbers[count++] = number.GetDouble();
                    }
                    if (count != 4)
                        throw new ArgumentException(
                            "placement '" + property.Name + "' has " + count
                            + " number(s); expected 4: [x, y, z, rotationRadians].");
                    project.Placements.Set(new ComponentInstanceId(property.Name),
                        new Placement(numbers[0], numbers[1], numbers[2], numbers[3]));
                }
            }

            // Physical board instances. Older schemas without this array keep
            // the constructor's single board.main compatibility workspace.
            JsonElement breadboards;
            if (root.TryGetProperty("breadboards", out breadboards))
            {
                if (breadboards.ValueKind != JsonValueKind.Array)
                    throw new ArgumentException("breadboards must be an array.");

                project.Breadboards = BreadboardWorkspace.CreateEmpty();
                foreach (JsonElement board in breadboards.EnumerateArray())
                {
                    string idText = ReadString(board, "id");
                    if (string.IsNullOrEmpty(idText))
                        throw new ArgumentException("a breadboard instance has no id.");
                    string name = ReadString(board, "name") ?? idText;
                    string definition = ReadString(board, "definition")
                        ?? BreadboardInstance.FullSize830DefinitionId;
                    Placement placement = new Placement(0.0, 0.0, 0.0, 0.0);
                    JsonElement boardPlacement;
                    if (board.TryGetProperty("placement", out boardPlacement))
                        placement = ReadPlacement(boardPlacement, "breadboard '" + idText + "'");

                    BreadboardElectricalProfile boardProfile =
                        BreadboardElectricalProfile.CreateGenericEstimate();
                    JsonElement profileElement;
                    if (board.TryGetProperty("profile", out profileElement))
                        boardProfile = ReadBreadboardProfile(profileElement,
                            "breadboards[" + idText + "].profile");

                    JsonElement geometry;
                    if (board.TryGetProperty("geometry", out geometry))
                        project.Breadboards.Add(new BreadboardInstance(new BoardId(idText), name,
                            ReadBoardGeometry(geometry, definition, name), placement, boardProfile));
                    else
                        project.Breadboards.Add(new BreadboardInstance(
                            new BoardId(idText), name, definition, placement, boardProfile));
                }
            }

            // Physical seating. Schema v4 used an implicit single board; its
            // migration adds board.main and this fallback retains compatibility
            // with hand-authored v4 documents that were missing the new field.
            JsonElement breadboardSeats;
            if (root.TryGetProperty("breadboardSeats", out breadboardSeats))
            {
                if (breadboardSeats.ValueKind != JsonValueKind.Array)
                    throw new ArgumentException("breadboardSeats must be an array.");
                foreach (JsonElement seat in breadboardSeats.EnumerateArray())
                {
                    string pinText = ReadString(seat, "pin");
                    string boardText = ReadString(seat, "board");
                    string stripText = ReadString(seat, "strip");
                    string kindText = ReadString(seat, "contactKind");
                    int position;
                    if (string.IsNullOrEmpty(pinText) || string.IsNullOrEmpty(stripText)
                        || !TryReadInt(seat, "position", out position))
                        throw new ArgumentException("a breadboard seat is missing pin, strip or position.");
                    BreadboardContactKind kind;
                    if (!Enum.TryParse(kindText, false, out kind))
                        throw new ArgumentException("breadboard seat '" + pinText
                            + "' has an unknown contact kind '" + (kindText ?? "") + "'.");
                    BoardId boardId = new BoardId(string.IsNullOrEmpty(boardText)
                        ? BreadboardWorkspace.MainBoardId.Value : boardText);
                    if (!project.Breadboards.Contains(boardId))
                        throw new ArgumentException("breadboard seat '" + pinText
                            + "' references missing board '" + boardId + "'.");
                    PinId pin = new PinId(pinText);
                    if (project.BreadboardSeats.Contains(pin))
                        throw new ArgumentException("breadboard pin '" + pin
                            + "' is listed more than once in breadboardSeats.");
                    project.BreadboardSeats.Seat(pin,
                        new BreadboardContactLocation(boardId, new NetId(stripText),
                            position, kind));
                }
            }

            // Compatibility read for an unmigrated/hand-authored v4 profile.
            // Setting it updates only board.main and never overwrites profiles
            // belonging to other board instances.
            JsonElement legacyBreadboardProfile;
            if (root.TryGetProperty("breadboardProfile", out legacyBreadboardProfile))
                project.BreadboardProfile = ReadBreadboardProfile(
                    legacyBreadboardProfile, "breadboardProfile");

            // Editable wire routes. Geometry is preserved even if an endpoint
            // is stale; validation reports a warning instead of deleting it.
            JsonElement wireRoutes;
            if (root.TryGetProperty("wireRoutes", out wireRoutes))
            {
                if (wireRoutes.ValueKind != JsonValueKind.Array)
                    throw new ArgumentException("wireRoutes must be an array.");
                foreach (JsonElement route in wireRoutes.EnumerateArray())
                {
                    string idText = ReadString(route, "id");
                    string startText = ReadString(route, "startPin");
                    string endText = ReadString(route, "endPin");
                    string modeText = ReadString(route, "mode");
                    if (string.IsNullOrEmpty(idText) || string.IsNullOrEmpty(startText)
                        || string.IsNullOrEmpty(endText))
                        throw new ArgumentException("a wire route is missing id, startPin or endPin.");

                    WireRoutingMode mode;
                    if (!Enum.TryParse(modeText, false, out mode))
                        throw new ArgumentException("wire route '" + idText
                            + "' has an unknown routing mode '" + (modeText ?? "") + "'.");

                    uint colorArgb;
                    if (!TryReadUInt32(route, "colorArgb", out colorArgb))
                        throw new ArgumentException("wire route '" + idText + "' has no valid colorArgb.");
                    double radius = ReadDouble(route, "radiusMetres", double.NaN);
                    if (double.IsNaN(radius) || double.IsInfinity(radius))
                        throw new ArgumentException("wire route '" + idText + "' has no valid radiusMetres.");

                    var points = new List<WireRoutePoint>();
                    JsonElement controlPoints;
                    if (route.TryGetProperty("controlPoints", out controlPoints))
                    {
                        if (controlPoints.ValueKind != JsonValueKind.Array)
                            throw new ArgumentException("wire route '" + idText + "' controlPoints must be an array.");
                        foreach (JsonElement point in controlPoints.EnumerateArray())
                            points.Add(ReadWireRoutePoint(point, idText));
                    }

                    project.WireRoutes.Add(new WireRoute(
                        new WireRouteId(idText), new PinId(startText), new PinId(endText),
                        points, mode, colorArgb, radius));
                }
            }

            JsonElement supplyRows;
            if(root.TryGetProperty("dcSupply",out supplyRows))
                project.DcSupply=DcPowerSupplyJson.Read(supplyRows,project.Breadboards,project.BreadboardSeats);

            JsonElement generatorRows;
            if(root.TryGetProperty("generator",out generatorRows))
                project.Generator=SignalGeneratorJson.Read(generatorRows,project.Breadboards,project.BreadboardSeats,project.DcSupply);

            JsonElement layoutRows;
            if(root.TryGetProperty("instrumentLayout",out layoutRows)) project.InstrumentLayout=BenchInstrumentLayout.Read(layoutRows);
            JsonElement scopeRows;
            if(root.TryGetProperty("scope",out scopeRows))
                project.Scope=BenchScopeJson.Read(scopeRows,project.Breadboards,project.BreadboardSeats,project.DcSupply,project.Generator);

            IReadOnlyList<GraphProblem> routeProblems = project.WireRoutes.Validate(project.Graph);
            for (int i = 0; i < routeProblems.Count; i++)
                result.Problems.Add(routeProblems[i]);

            // Values. Absent is not an error -- a v1/v2 document predates the
            // field, and the loader falls back to the part library's defaults
            // while SAYING SO (LabProject reports which ids fell back), rather
            // than silently substituting a number the file never contained.
            JsonElement values;
            if (root.TryGetProperty("values", out values)
                && values.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty entry in values.EnumerateObject())
                {
                    if (entry.Value.ValueKind != JsonValueKind.Object)
                        throw new ArgumentException(
                            "value entry '" + entry.Name + "' is not an object.");
                    ParameterSpec primary = ReadParameter(entry.Value, "primary", entry.Name);
                    ParameterSpec source = ReadParameter(entry.Value, "source", entry.Name);
                    ParameterSpec series = ReadParameter(entry.Value, "series", entry.Name);
                    if (primary == null && source == null)
                        throw new ArgumentException(
                            "value entry '" + entry.Name + "' has neither a primary nor "
                            + "a source parameter, so it describes no part.");
                    project.Values.Set(new ComponentInstanceId(entry.Name),
                        new PartValue(primary, source, series,ReadPassive(entry.Value,entry.Name),
                            entry.Value.TryGetProperty("discreteSource",out var discreteSource)?Enf.OcsFFT.Core.Lab.Parts.DiscreteSourceDefinition.Parse(discreteSource.GetRawText()):null,
                            ReadJunction(entry.Value,entry.Name),ReadMagnetic(entry.Value,entry.Name),
                            entry.Value.TryGetProperty("potentiometer",out var potRecord)?PotentiometerJson.Read(potRecord.GetRawText()):null));
                }
            }

            JsonElement models;
            if (project.State != null
                && root.TryGetProperty("modelVersions", out models)
                && models.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in models.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.Number)
                        project.State.ModelVersions[property.Name] = property.Value.GetInt32();
                }
            }
            JsonElement jumpers;
            if (root.TryGetProperty("breadboardJumpers", out jumpers))
            {
                if (jumpers.ValueKind != JsonValueKind.Array)
                    throw new ArgumentException("breadboardJumpers must be an array");
                foreach (JsonElement entry in jumpers.EnumerateArray())
                {
                    string id = ReadString(entry, "id");
                    JumperRole role;
                    if (!Enum.TryParse(ReadString(entry, "role"), false, out role))
                        throw new ArgumentException("unknown jumper role");
                    BreadboardContactLocation start = ReadJumperEnd(entry, "start");
                    BreadboardContactLocation end = ReadJumperEnd(entry, "end");
                    if (project.BreadboardSeats.IsOccupied(start) || project.BreadboardSeats.IsOccupied(end))
                        throw new ArgumentException("jumper shares a hole with a seated component");
                    var bends = new List<WireRoutePoint>();
                    JsonElement bendArray;
                    if (entry.TryGetProperty("bends",out bendArray))
                    {
                        if (bendArray.ValueKind != JsonValueKind.Array)
                            throw new ArgumentException("jumper bends must be an array");
                        foreach (JsonElement bend in bendArray.EnumerateArray())
                        {
                            if (bend.ValueKind != JsonValueKind.Array || bend.GetArrayLength() != 3)
                                throw new ArgumentException("jumper bend must be [x,y,z]");
                            foreach (JsonElement coordinate in bend.EnumerateArray())
                                if (coordinate.ValueKind != JsonValueKind.Number)
                                    throw new ArgumentException("jumper bend coordinates must be numbers");
                            bends.Add(new WireRoutePoint(bend[0].GetDouble(),bend[1].GetDouble(),bend[2].GetDouble()));
                        }
                    }
                    bool exactPolyline = false;
                    JsonElement pathMode;
                    if (entry.TryGetProperty("pathMode", out pathMode))
                    {
                        if (pathMode.ValueKind != JsonValueKind.String ||
                            pathMode.GetString() != "polyline" && pathMode.GetString() != "legacy")
                            throw new ArgumentException("Unknown jumper pathMode; no automatic geometry conversion permitted.");
                        exactPolyline = pathMode.GetString() == "polyline";
                    }
                    project.Breadboards.AddJumper(new BreadboardJumper(id, start, end, role,
                        ReadString(entry, "color"), ReadParameter(entry, "resistance", id),bends,ReadJumperConductor(entry,id),exactPolyline));
                }
            }
            JsonElement mounts;
            if (root.TryGetProperty("boardMounts",out mounts))
            {
                if (mounts.ValueKind != JsonValueKind.Array) throw new ArgumentException("boardMounts must be an array");
                foreach (JsonElement mount in mounts.EnumerateArray())
                {
                    var component = new ComponentInstanceId(ReadString(mount,"component"));
                    var board = new BoardId(ReadString(mount,"board"));
                    Placement placement;
                    BoardId existing;
                    if (project.Graph.Component(component) == null || !project.Placements.TryGet(component,out placement))
                        throw new ArgumentException("mount references a missing component or placement");
                    if (project.Breadboards.TryGetMount(component,out existing))
                        throw new ArgumentException("duplicate component mount");
                    foreach (BreadboardSeat seat in project.BreadboardSeats.Seats)
                        if (seat.Pin.Owner == component && seat.Location.BoardId != board)
                            throw new ArgumentException("mount disagrees with physical pin seats");
                    project.Breadboards.Mount(component,board);
                }
            }
            else
                Enf.OcsFFT.Core.Lab.Editing.BreadboardAssembly.InferLegacyMounts(project.Graph,
                    project.Placements,project.Breadboards,project.BreadboardSeats);
            project.ReadPhysicalParts(root);
            return project;
        }

        // -----------------------------------------------------------------
        // Small readers, so one malformed field yields one clear message
        // rather than a cast exception three frames deep.
        // -----------------------------------------------------------------

        private static string ReadString(JsonElement element, string name)
        {
            JsonElement value;
            if (!element.TryGetProperty(name, out value)) return null;
            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        private static Placement ReadPlacement(JsonElement value, string owner)
        {
            if (value.ValueKind != JsonValueKind.Array)
                throw new ArgumentException(owner + " placement must be [x, y, z, rotationRadians].");
            var numbers = new double[4];
            int count = 0;
            foreach (JsonElement number in value.EnumerateArray())
            {
                if (number.ValueKind != JsonValueKind.Number || count >= 4)
                    throw new ArgumentException(owner
                        + " placement must contain exactly four finite numbers.");
                numbers[count++] = number.GetDouble();
            }
            if (count != 4)
                throw new ArgumentException(owner
                    + " placement must contain exactly four numbers [x, y, z, rotationRadians].");
            return new Placement(numbers[0], numbers[1], numbers[2], numbers[3]);
        }

        private static BreadboardElectricalProfile ReadBreadboardProfile(
            JsonElement profile, string owner)
        {
            if (profile.ValueKind != JsonValueKind.Object)
                throw new ArgumentException(owner + " must be an object.");

            ParameterSpec contact = ReadParameter(profile,
                "contactResistance", owner);
            ParameterSpec copper = ReadParameter(profile,
                "copperResistancePerPitch", owner);
            if (contact == null || copper == null)
                throw new ArgumentException(owner
                    + " must contain contactResistance and copperResistancePerPitch.");

            int breakAt = 0;
            if (profile.TryGetProperty("railSecondSegmentStartsAtColumn", out _)
                && !TryReadInt(profile, "railSecondSegmentStartsAtColumn", out breakAt))
                throw new ArgumentException(owner
                    + ".railSecondSegmentStartsAtColumn must be an integer.");

            return new BreadboardElectricalProfile(contact, copper, breakAt,ReadParameter(profile,"copperInductancePerPitch",owner),ReadParameter(profile,"adjacentContactCapacitance",owner));
        }

        private static WireRoutePoint ReadWireRoutePoint(JsonElement value, string routeId)
        {
            if (value.ValueKind != JsonValueKind.Array)
                throw new ArgumentException("wire route '" + routeId
                    + "' control points must be [x, y, z] arrays.");
            var coordinates = new double[3];
            int count = 0;
            foreach (JsonElement coordinate in value.EnumerateArray())
            {
                if (coordinate.ValueKind != JsonValueKind.Number || count >= 3)
                    throw new ArgumentException("wire route '" + routeId
                        + "' control points must contain exactly three finite numbers.");
                coordinates[count++] = coordinate.GetDouble();
            }
            if (count != 3)
                throw new ArgumentException("wire route '" + routeId
                    + "' control points must contain exactly three numbers.");
            return new WireRoutePoint(coordinates[0], coordinates[1], coordinates[2]);
        }

        private static bool TryReadUInt32(JsonElement element, string name, out uint value)
        {
            value = 0;
            JsonElement field;
            if (!element.TryGetProperty(name, out field)
                || field.ValueKind != JsonValueKind.Number)
                return false;
            return field.TryGetUInt32(out value);
        }

        private static void AppendJumperEnd(StringBuilder sb, string key, BreadboardContactLocation end)
        {
            sb.Append(", ").Append(Quote(key)).Append(": { \"board\": ").Append(Quote(end.BoardId.Value))
              .Append(", \"strip\": ").Append(Quote(end.StripId.Value))
              .Append(", \"position\": ").Append(end.Position.ToString(CultureInfo.InvariantCulture))
              .Append(", \"kind\": ").Append(Quote(end.Kind.ToString())).Append(" }");
        }

        private static BreadboardContactLocation ReadJumperEnd(JsonElement entry, string key)
        {
            JsonElement end;
            int position;
            BreadboardContactKind kind;
            if (!entry.TryGetProperty(key, out end) || end.ValueKind != JsonValueKind.Object
                || !TryReadInt(end, "position", out position)
                || !Enum.TryParse(ReadString(end, "kind"), false, out kind))
                throw new ArgumentException("invalid jumper endpoint: " + key);
            return new BreadboardContactLocation(new BoardId(ReadString(end, "board")),
                new NetId(ReadString(end, "strip")), position, kind);
        }

        private static void AppendBoardGeometry(StringBuilder sb, BreadboardDefinition d)
        {
            sb.Append(", \"geometry\": {");
            sb.Append("\"terminalColumns\": ").Append(Number(d.TerminalColumns));
            sb.Append(", \"rowsPerField\": ").Append(Number(d.RowsPerField));
            sb.Append(", \"railCount\": ").Append(Number(d.RailCount));
            sb.Append(", \"railColumns\": ").Append(Number(d.RailColumns));
            sb.Append(", \"pitchM\": ").Append(Number(d.PitchM));
            sb.Append(", \"widthM\": ").Append(Number(d.WidthM));
            sb.Append(", \"depthM\": ").Append(Number(d.DepthM));
            sb.Append(", \"heightM\": ").Append(Number(d.HeightM));
            sb.Append(", \"trenchWidthM\": ").Append(Number(d.TrenchWidthM));
            sb.Append(", \"holeRadiusM\": ").Append(Number(d.HoleRadiusM));
            sb.Append(", \"railFirstRowYM\": ").Append(Number(d.RailFirstRowYM));
            sb.Append(", \"railRowPitchM\": ").Append(Number(d.RailRowPitchM));
            sb.Append(" }");
        }

        private static BreadboardDefinition ReadBoardGeometry(JsonElement g, string id, string name)
        {
            if (g.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("board geometry must be an object.");
            int Count(string key)
            {
                int count;
                if (!TryReadInt(g, key, out count))
                    throw new ArgumentException("board geometry requires integer " + key);
                return count;
            }
            double Value(string key) { return ReadDouble(g, key, double.NaN); }
            return new BreadboardDefinition(id, name,
                Count("terminalColumns"), Count("rowsPerField"), Value("pitchM"),
                Count("railCount"), Count("railColumns"), Value("widthM"),
                Value("depthM"), Value("heightM"), Value("trenchWidthM"),
                Value("holeRadiusM"), Value("railFirstRowYM"), Value("railRowPitchM"));
        }

        private static bool TryReadInt(JsonElement element, string name, out int value)
        {
            value = 0;
            JsonElement field;
            if (!element.TryGetProperty(name, out field)) return false;
            if (field.ValueKind != JsonValueKind.Number) return false;
            if (!field.TryGetInt32(out value)) return false;
            return true;
        }

        private static double ReadDouble(JsonElement element, string name, double fallback)
        {
            JsonElement value;
            if (!element.TryGetProperty(name, out value)) return fallback;
            if (value.ValueKind != JsonValueKind.Number) return fallback;
            double parsed;
            return value.TryGetDouble(out parsed) ? parsed : fallback;
        }

        /// <summary>Round-trip-safe number text: "R" is the shortest string that
        /// parses back to the same double, so a save/load/save is byte-identical
        /// without a tolerance.</summary>
        /// <summary>
        /// Reads one parameter record, or null when absent. Every field is
        /// required when the record exists: a half-written parameter is a
        /// file that has been corrupted, and defaulting the missing half is
        /// how a 0 min and a 0 max become "a 1 kΩ resistor".
        /// </summary>
        private static JumperConductorModel ReadJumperConductor(JsonElement wire,string owner)
        {
            if(!wire.TryGetProperty("conductor",out var record)) return null;
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Invalid jumper conductor: "+owner);
            return new JumperConductorModel(ReadString(record,"material"),ReadParameter(record,"length",owner),ReadParameter(record,"diameter",owner),
                ReadParameter(record,"resistivity25",owner),ReadParameter(record,"temperatureCoefficient",owner),ReadParameter(record,"inductance",owner));
        }
        private static PassiveModel ReadPassive(JsonElement parent,string owner)
        {
            JsonElement record;
            if(!parent.TryGetProperty("passive",out record)) return null; // Legacy document: preserve original ideal primitive.
            if(record.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Invalid passive model for "+owner);
            Solver.ElementKind kind;
            if(!Enum.TryParse(ReadString(record,"kind"),false,out kind)) throw new ArgumentException("Invalid passive kind for "+owner);
            JsonElement ideal;
            if(!record.TryGetProperty("ideal",out ideal)||(ideal.ValueKind!=JsonValueKind.True&&ideal.ValueKind!=JsonValueKind.False))
                throw new ArgumentException("Explicit passive ideal/nonideal choice required for "+owner);
            var parameters=new Dictionary<string,ParameterSpec>();
            foreach(string key in PassiveModel.Keys) parameters.Add(key,ReadParameter(record,key,owner));
            ResistorThermalModel thermal=null; JsonElement thermalRecord;
            if(record.TryGetProperty("thermal",out thermalRecord))
            {
                if(thermalRecord.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Invalid resistor thermal record: "+owner);
                thermal=new ResistorThermalModel(ReadParameter(thermalRecord,"resistance",owner),ReadParameter(thermalRecord,"capacity",owner),ReadParameter(thermalRecord,"maximumCelsius",owner));
            }
            PassiveTemperatureModel temperature=null; JsonElement temperatureRecord;
            if(record.TryGetProperty("temperature",out temperatureRecord))
            {
                if(temperatureRecord.ValueKind!=JsonValueKind.Object
                    ||!temperatureRecord.TryGetProperty("minimumCelsius",out var lower)||lower.ValueKind!=JsonValueKind.Number||!lower.TryGetDouble(out double minimum)
                    ||!temperatureRecord.TryGetProperty("maximumCelsius",out var upper)||upper.ValueKind!=JsonValueKind.Number||!upper.TryGetDouble(out double maximum))
                    throw new ArgumentException("Invalid passive temperature interval: "+owner);
                temperature=new PassiveTemperatureModel(ReadParameter(temperatureRecord,"coefficient",owner),minimum,maximum);
            }
            NonlinearStorageModel storage=null;
            if(record.TryGetProperty("nonlinearStorage",out var storageRecord))
            {
                if(storageRecord.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Invalid nonlinear storage record: "+owner);
                storage=new NonlinearStorageModel(kind,ReadParameter(storageRecord,"knee",owner),ReadParameter(storageRecord,"residualFraction",owner),ReadParameter(storageRecord,"maximumAbsoluteState",owner));
            }
            bool innerLeakage=false;
            if(record.TryGetProperty("leakageAcrossPrimary",out var leakage))
            {
                if(leakage.ValueKind!=JsonValueKind.True&&leakage.ValueKind!=JsonValueKind.False)
                    throw new ArgumentException("Inner leakage topology must be explicit boolean: "+owner);
                innerLeakage=leakage.GetBoolean();
            }
            return new PassiveModel(kind,ReadString(record,"technology"),ideal.GetBoolean(),parameters,thermal,temperature,storage,innerLeakage,ReadMechanicalTuning(record,owner),ReadPhysicalWinding(record,owner),ReadFilmRoll(record,owner),ReadLayeredCapacitor(record,owner),ReadOxideCapacitor(record,owner),ReadDoubleLayerCapacitor(record,owner),ReadConstructedInductor(record,owner));
        }

        private static ParameterSpec ReadParameter(JsonElement parent, string name, string owner)
        {
            JsonElement record;
            if (!parent.TryGetProperty(name, out record)) return null;
            if (record.ValueKind != JsonValueKind.Object)
                throw new ArgumentException(
                    "value '" + owner + "'." + name + " is not an object.");

            string parameter = ReadString(record, "name");
            if (string.IsNullOrEmpty(parameter))
                throw new ArgumentException(
                    "value '" + owner + "'." + name + " has no parameter name.");

            double min = ReadDouble(record, "min", double.NaN);
            double typ = ReadDouble(record, "typ", double.NaN);
            double max = ReadDouble(record, "max", double.NaN);
            if (double.IsNaN(min) || double.IsNaN(typ) || double.IsNaN(max))
                throw new ArgumentException(
                    "value '" + owner + "'." + name + " is missing min, typ or max;"
                    + " an unattributed number cannot be reconstructed");

            string kind = ReadString(record, "source") ?? "Estimated";
            SourceKind sourceKind;
            if (!Enum.TryParse(kind, false, out sourceKind))
                throw new ArgumentException(
                    "value '" + owner + "'." + name + " names an unknown source kind '"
                    + kind + "'.");

            JsonElement uncertainty;
            double? pct = null;
            if (record.TryGetProperty("uncertaintyPct", out uncertainty)
                && uncertainty.ValueKind == JsonValueKind.Number)
                pct = uncertainty.GetDouble();

            var provenance = new Provenance(sourceKind, ReadString(record, "reference") ?? "",
                OptionalParameterText(record,"pageOrFigure",owner), pct,OptionalParameterText(record,"revision",owner));
            return RestoreParameterConstraints(record,new ParameterSpec(parameter, ReadString(record, "unit") ?? "",
                min, typ, max, provenance),owner);
        }

        /// <summary>
        /// Writes one parameter record, or nothing when the parameter is
        /// absent. `first` keeps the separating commas right without the
        /// caller tracking them.
        /// </summary>
        private static bool AppendParameter(StringBuilder sb, string name,
                                            ParameterSpec spec, bool first)
        {
            if (spec == null) return first;
            sb.Append(first ? " " : ", ");
            sb.Append(Quote(name)).Append(": { \"name\": ").Append(Quote(spec.Name))
              .Append(", \"unit\": ").Append(Quote(spec.Unit))
              .Append(", \"min\": ").Append(Number(spec.Min))
              .Append(", \"typ\": ").Append(Number(spec.Typ))
              .Append(", \"max\": ").Append(Number(spec.Max))
              .Append(", \"source\": ").Append(Quote(spec.Provenance.Source.ToString()))
              .Append(", \"reference\": ").Append(Quote(spec.Provenance.Reference ?? ""))
              .Append(", \"uncertaintyPct\": ")
              .Append(spec.Provenance.UncertaintyPct.HasValue
                  ? Number(spec.Provenance.UncertaintyPct.Value) : "null");
            AppendParameterConstraints(sb,spec);
            sb.Append(" }");
            return false;
        }

        private static string Number(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException("a project cannot store NaN or infinity.");
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string Quote(string value)
        {
            if (value == null) return "null";
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
