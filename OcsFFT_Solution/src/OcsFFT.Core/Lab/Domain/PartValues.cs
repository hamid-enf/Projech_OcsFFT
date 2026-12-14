// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / PartValues.cs
// ---------------------------------------------------------------------
// What each part IS, electrically: its resistance, capacitance, inductance
// or source value, with the provenance that says where the number came from.
//
// WHY THIS IS NOT A FIELD ON ComponentInstance
// ---------------------------------------------------------------------
// ComponentInstance is CONNECTIVITY and nothing else — its own header says a
// coordinate is never connectivity, and the same argument applies to a value.
// A graph that carried ohms would tempt a loader to build an answer out of
// whatever the file said, and it would put physics in the one structure that
// is supposed to be provable by inspection.
//
// So values live beside the graph, keyed by instance id, exactly like
// placements. The graph says what is joined to what; this says how much; the
// solver is handed both and composes them.
//
// WHY IT MATTERS THAT IT IS SAVED
// ---------------------------------------------------------------------
// Before this existed the document stored components and nets and no values,
// so every load invented 1 kΩ / 100 nF / 1 mH / 10 V. A board saved with a
// 4.7 kΩ resistor reopened as a 1 kΩ one and simulated correctly — for a
// circuit the user never built. That is the same shape as the missing board
// layout: right answer, wrong circuit.
//
// Handbook: §15, §20.4. Audit: R297 §4 items 1 and 8.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>The values that make one part the part it is.</summary>
    public sealed class PartValue
    {
        /// <summary>R, C or L. Null for a source, which has no primary value.</summary>
        public ParameterSpec Primary;
        public PassiveModel Passive { get; }
        public JunctionExtension Junction { get; }
        public PotentiometerModel Potentiometer { get; }
        public MagneticAssemblyModel Magnetic { get; }
        public DiscreteSourceDefinition SourceDefinition { get; }
        /// <summary>V or I, for a source. Null for a passive part.</summary>
        public ParameterSpec Source;
        /// <summary>Optional series resistance. Null means ideal, and the
        /// solver reports which it used rather than assuming.</summary>
        public ParameterSpec SeriesResistance;

        public PartValue(ParameterSpec primary, ParameterSpec source = null,
                         ParameterSpec seriesResistance = null, PassiveModel passive = null,DiscreteSourceDefinition sourceDefinition=null,JunctionExtension junction=null,MagneticAssemblyModel magnetic=null,PotentiometerModel potentiometer=null)
        {
            if(potentiometer!=null)
            {
                if(source!=null||seriesResistance!=null||passive!=null||sourceDefinition!=null||junction!=null||magnetic!=null)
                    throw new ArgumentException("Potentiometer cannot inherit a two-terminal, junction or magnetic equivalent.");
                potentiometer.RequirePrimary(primary);
            }
            Potentiometer=potentiometer;
            if(magnetic!=null&&(primary?.Name!="L"||primary.Unit!="H"||source!=null||seriesResistance!=null||passive!=null||junction!=null||sourceDefinition!=null))
                throw new ArgumentException("Magnetic assembly needs a separate attributed L and no incompatible passive/junction/source topology.");
            magnetic?.ValidatePrimary(primary);
            Magnetic=magnetic;
            if(passive!=null&&(primary==null||source!=null||seriesResistance!=null||
                primary.Unit!=(passive.Kind==Solver.ElementKind.Resistor?"ohm":passive.Kind==Solver.ElementKind.Capacitor?"F":"H")))
                throw new ArgumentException("Passive equivalent requires a compatible R/C/L primary and no source/legacy series field.");
            if(junction!=null&&(primary==null||source==null||passive!=null))
                throw new ArgumentException("Junction extension needs an explicit junction primary/emission and no passive equivalent.");
            if(junction?.Depletion!=null&&seriesResistance?.Typ!=0)
                throw new ArgumentException("Reverse depletion model requires explicit zero internal series resistance; place a separate external resistor.");
            if(junction?.Depletion!=null&&(seriesResistance.Min!=0||seriesResistance.Max!=0))
                throw new ArgumentException("Depletion internal Rs must stay exactly zero across its attributed bounds, not only its typical value.");
            if(junction?.Diffusion!=null&&(seriesResistance==null||seriesResistance.Min!=0||seriesResistance.Max!=0))
                throw new ArgumentException("Diffusion charge requires explicit exactly-zero internal Rs across all bounds; use external resistance.");
            if(junction?.Pin!=null&&(seriesResistance==null||seriesResistance.Min!=0||seriesResistance.Max!=0))
                throw new ArgumentException("PIN charge control owns explicit contact/bulk resistance; hidden diode Rs must be exactly zero.");
            if(passive?.DoubleLayer!=null)
            {
                if(sourceDefinition!=null) throw new ArgumentException("Double-layer construction cannot silently replace source-bound data.");
                passive.DoubleLayer.ValidatePrimary(primary);
            }
            if(passive?.Oxide!=null)
            {
                if(sourceDefinition!=null) throw new ArgumentException("Oxide construction cannot replace a source-bound equivalent silently.");
                passive.Oxide.ValidatePrimary(primary);
            }
            if(passive?.Layered!=null)
            {
                if(sourceDefinition!=null) throw new ArgumentException("Layered geometry cannot silently replace a source-bound equivalent.");
                passive.Layered.ValidatePrimary(primary);
            }
            if(passive?.FilmRoll!=null)
            {
                if(sourceDefinition!=null) throw new ArgumentException("Film-roll geometry cannot silently replace a source-bound equivalent.");
                passive.FilmRoll.ValidatePrimary(primary);
            }
            if(passive?.Construction!=null)
            {
                if(sourceDefinition!=null) throw new ArgumentException("Constructed inductor cannot silently replace source-bound manufacturer data.");
                passive.Construction.ValidatePrimary(primary);
            }
            if(passive?.Winding!=null)
            {
                if(sourceDefinition!=null) throw new ArgumentException("Physical winding geometry cannot silently replace a source-bound equivalent.");
                passive.Winding.ValidatePrimary(primary);
            }
            if(passive?.Tuning!=null)
            {
                if(sourceDefinition!=null) throw new ArgumentException("A generic mechanical tuning law cannot silently replace source-bound electrical values.");
                passive.Tuning.ValidatePrimary(primary);
            }
            Junction=junction;
            SourceDefinition=sourceDefinition;
            Passive=passive;
            Primary = primary;
            Source = source;
            SeriesResistance = seriesResistance;
        }

        /// <summary>Every attributed parameter, for the quality tier. A part
        /// with a primary and a source has two.</summary>
        public List<ParameterSpec> All()
        {
            var list = new List<ParameterSpec>(3);
            if (Passive != null) { list.AddRange(Passive.Parameters); if(Passive.NonlinearStorage!=null) list.AddRange(Passive.NonlinearStorage.Parameters); if(Passive.Temperature!=null) list.Add(Passive.Temperature.Coefficient); if(Passive.Thermal!=null) list.AddRange(Passive.Thermal.Parameters); }
            if(Passive?.DoubleLayer!=null) list.AddRange(Passive.DoubleLayer.Parameters);
            if(Passive?.Oxide!=null) list.AddRange(Passive.Oxide.Parameters);
            if(Passive?.Layered!=null) list.AddRange(Passive.Layered.Parameters);
            if(Passive?.FilmRoll!=null) list.AddRange(Passive.FilmRoll.Parameters);
            if(Passive?.Construction!=null) list.AddRange(Passive.Construction.Parameters);
            if(Passive?.Winding!=null) list.AddRange(Passive.Winding.Parameters);
            if(Passive?.Tuning!=null) list.AddRange(Passive.Tuning.Parameters);
            if(Junction!=null) list.AddRange(Junction.Parameters);
            if(Magnetic!=null) list.AddRange(Magnetic.Parameters);
            if(Potentiometer!=null) list.AddRange(Potentiometer.Parameters);
            if(SourceDefinition?.Network!=null) list.AddRange(SourceDefinition.Network.Parameters(SourceDefinition.NetworkProvenance()));
            if (Primary != null) list.Add(Primary);
            if (Source != null) list.Add(Source);
            if (SeriesResistance != null) list.Add(SeriesResistance);
            return list;
        }

        /// <summary>The worst tier among this part's parameters, or null when
        /// it has none. Null rather than Verified: a part with no attributed
        /// number has proved nothing, and QualityTierRules throws for that
        /// case precisely so it cannot be reported as trustworthy.</summary>
        public QualityTier? Tier()
        {
            List<ParameterSpec> all = All();
            if (all.Count == 0) return null;
            return QualityTierRules.Of(all);
        }
    }

    /// <summary>
    /// Every part's value, keyed by instance id. Ordinal-sorted so iteration
    /// and saving are stable, and so two equal documents produce equal bytes.
    /// </summary>
    public sealed class ValueMap
    {
        private readonly SortedDictionary<string, PartValue> _byId =
            new SortedDictionary<string, PartValue>(StringComparer.Ordinal);

        public int Count { get { return _byId.Count; } }

        public void Set(ComponentInstanceId id, PartValue value)
        {
            if (id.IsEmpty) throw new ArgumentException("a value needs a component id", nameof(id));
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (value.Primary == null && value.Source == null)
                throw new ArgumentException(
                    "component '" + id + "' would have no value at all; a part with "
                    + "neither a primary parameter nor a source is not a part");
            _byId[id.Value] = value;
        }

        public bool TryGet(ComponentInstanceId id, out PartValue value)
        {
            if (id.IsEmpty) { value = null; return false; }
            return _byId.TryGetValue(id.Value, out value);
        }

        public bool Remove(ComponentInstanceId id)
        {
            return !id.IsEmpty && _byId.Remove(id.Value);
        }

        public IEnumerable<ComponentInstanceId> Ids
        {
            get
            {
                foreach (string key in _byId.Keys) yield return new ComponentInstanceId(key);
            }
        }

        /// <summary>
        /// Ids that exist in the graph but have no value, and values that name
        /// no component. BOTH are reported and neither is fatal: a part with a
        /// missing value can fall back to its definition's default, and a
        /// ghost value is a leftover the user may want back when they undo a
        /// delete. What must never happen is either being silent.
        /// </summary>
        public void Audit(CircuitGraph graph,
                          out List<ComponentInstanceId> unvalued,
                          out List<ComponentInstanceId> ghosts)
        {
            unvalued = new List<ComponentInstanceId>();
            ghosts = new List<ComponentInstanceId>();
            if (graph == null) return;

            for (int i = 0; i < graph.Components.Count; i++)
            {
                ComponentInstance c = graph.Components[i];
                if (!_byId.ContainsKey(c.Id.Value)) unvalued.Add(c.Id);
            }
            foreach (string key in _byId.Keys)
            {
                if (graph.Component(new ComponentInstanceId(key)) == null)
                    ghosts.Add(new ComponentInstanceId(key));
            }
        }
    }
}
