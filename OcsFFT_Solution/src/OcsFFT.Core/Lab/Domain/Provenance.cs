// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / Provenance.cs
// ---------------------------------------------------------------------
// R297 Phase 1: where every number came from.
//
// Architecture Law 3: nothing is Verified unless provenance says so, and the
// tier is COMPUTED from the worst record among a model's parameters. A human
// cannot type "Verified" on a model built from three typical values (D5).
//
// That rule is enforced here by construction rather than by review: there is
// no way to set a quality tier. The only way to learn a model's tier is to ask
// it, and it answers by looking at its parameters.
//
// The second rule is the owner's: every model carries a VALIDITY RANGE. A
// resistor is a resistor from DC to its self-resonance and no further; a model
// asked outside its range must say so rather than answer confidently. The
// range is part of the record, not a comment.
//
// Handbook: §5.3 (state validity), §18.4 (estimated models), §22.4 (per-model
// acceptance), §28 (no silent single-valued shortcuts).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>
    /// Where a number came from. Ordered from most to least trustworthy, so
    /// the worst record in a model is a simple minimum. The numeric order is
    /// deliberate and must not be rearranged: <see cref="QualityTier"/> is
    /// derived from it.
    /// </summary>
    public enum SourceKind
    {
        /// <summary>From the manufacturer's own model file.</summary>
        ManufacturerModel = 0,
        /// <summary>Read off a datasheet table or curve.</summary>
        Datasheet = 1,
        /// <summary>Digitised from a published curve, so it carries error.</summary>
        CurveExtracted = 2,
        /// <summary>Typical value for the family, not this part.</summary>
        GenericFamily = 3,
        /// <summary>A reasonable guess. Must be flagged, never hidden.</summary>
        Estimated = 4,
        /// <summary>The user typed it. Respected, and marked as theirs.</summary>
        UserDefined = 5
    }

    /// <summary>The computed quality of a model. Never assigned by hand.</summary>
    public enum QualityTier
    {
        Verified = 0,
        DatasheetCalibrated = 1,
        CurveDerived = 2,
        FamilyTypical = 3,
        Estimated = 4,
        UserSupplied = 5
    }

    /// <summary>
    /// The provenance of one parameter. Immutable: a record you can edit after
    /// the fact is not a record.
    /// </summary>
    public sealed class Provenance
    {
        public SourceKind Source { get; }
        /// <summary>Where it came from — a URL, a document name, a part number.</summary>
        public string Reference { get; }
        /// <summary>"p.7 fig.9" — precise enough for a second person to check.</summary>
        public string PageOrFigure { get; }
        /// <summary>Required for CurveExtracted and Estimated; null otherwise.</summary>
        public double? UncertaintyPct { get; }
        public string Revision { get; }

        public Provenance(SourceKind source, string reference,
                          string pageOrFigure = null, double? uncertaintyPct = null,
                          string revision = null)
        {
            // D5: an estimated number without a stated uncertainty is exactly
            // the thing that becomes "Verified" by accident downstream.
            if ((source == SourceKind.CurveExtracted || source == SourceKind.Estimated)
                && !(uncertaintyPct.HasValue && uncertaintyPct.Value > 0.0))
                throw new ArgumentException(
                    "a " + source + " parameter must state its uncertainty in percent;"
                    + " an unquantified estimate cannot be reported honestly", nameof(uncertaintyPct));

            Source = source;
            Reference = reference ?? "";
            PageOrFigure = pageOrFigure ?? "";
            UncertaintyPct = uncertaintyPct;
            Revision = revision ?? "";
        }

        /// <summary>The tier this single record permits.</summary>
        public QualityTier Tier
        {
            get
            {
                switch (Source)
                {
                    case SourceKind.ManufacturerModel: return QualityTier.Verified;
                    case SourceKind.Datasheet: return QualityTier.DatasheetCalibrated;
                    case SourceKind.CurveExtracted: return QualityTier.CurveDerived;
                    case SourceKind.GenericFamily: return QualityTier.FamilyTypical;
                    case SourceKind.Estimated: return QualityTier.Estimated;
                    default: return QualityTier.UserSupplied;
                }
            }
        }

        public override string ToString()
        {
            return Source + (Reference.Length > 0 ? " (" + Reference + ")" : "")
                + (UncertaintyPct.HasValue
                    ? " ±" + UncertaintyPct.Value.ToString("G3", CultureInfo.InvariantCulture) + "%"
                    : "");
        }
    }

    /// <summary>
    /// One named physical parameter with its value, its separate min/typ/max,
    /// its unit and its provenance.
    ///
    /// min/typ/max are kept SEPARATE, per LAB_ARCHITECTURE 4.1: collapsing a
    /// tolerance into a single number early is how a 10 % capacitor silently
    /// becomes an exact one. Typical is the value the solver uses; min and max
    /// are used for the corner runs, and the spread between them is what the
    /// UI shows as a tolerance band.
    /// </summary>
    public sealed class ParameterSpec
    {
        public string Name { get; }
        public string Unit { get; }
        public double Min { get; }
        public double Typ { get; }
        public double Max { get; }
        public Provenance Provenance { get; }

        /// <summary>Where this parameter's model stops being valid. Null means
        /// the model makes no claim, which is honest for a purely algebraic
        /// parameter and dishonest for anything frequency-dependent.</summary>
        public ValidityRange Validity { get; set; }

        public ParameterSpec(string name, string unit,
                             double min, double typ, double max, Provenance provenance)
        {
            if (provenance == null)
                throw new ArgumentNullException(nameof(provenance),
                    "parameter '" + name + "' has no provenance; Law 3 forbids an unattributed number");
            if (!double.IsFinite(min) || !double.IsFinite(typ) || !double.IsFinite(max))
                throw new ArgumentException("parameter '" + name + "' is not a finite number", nameof(typ));
            if (min > typ || typ > max)
                throw new ArgumentException(
                    "parameter '" + name + "' has min/typ/max out of order ("
                    + min.ToString("G6", CultureInfo.InvariantCulture) + " / "
                    + typ.ToString("G6", CultureInfo.InvariantCulture) + " / "
                    + max.ToString("G6", CultureInfo.InvariantCulture) + ")");

            Name = name ?? "";
            Unit = unit ?? "";
            Min = min; Typ = typ; Max = max;
            Provenance = provenance;
        }

        /// <summary>Independent snapshot of mutable support metadata; immutable evidence is retained.</summary>
        public ParameterSpec Clone()
        {
            var copy = new ParameterSpec(Name, Unit, Min, Typ, Max, Provenance);
            if (Validity != null)
                copy.Validity = new ValidityRange(Validity.Quantity, Validity.Unit, Validity.Min, Validity.Max);
            if (FrequencyValidity != null)
                copy.FrequencyValidity = new ValidityRange(FrequencyValidity.Quantity, FrequencyValidity.Unit,
                    FrequencyValidity.Min, FrequencyValidity.Max);
            return copy;
        }

        /// <summary>Explicit scalar replacement retaining support dimensions, not original numerical uncertainty.</summary>
        public ParameterSpec WithExactValue(double value, Provenance provenance)
        {
            if (value == Typ)
                return Clone();
            if (provenance == null)
                throw new ArgumentNullException(nameof(provenance));
            var result = new ParameterSpec(Name, Unit, value, value, value, provenance);
            if (Validity != null)
                result.Validity = new ValidityRange(Validity.Quantity, Validity.Unit, Validity.Min, Validity.Max);
            if (FrequencyValidity != null)
                result.FrequencyValidity = new ValidityRange(FrequencyValidity.Quantity, FrequencyValidity.Unit,
                    FrequencyValidity.Min, FrequencyValidity.Max);
            return result;
        }

        /// <summary>A single-valued parameter: min = typ = max. Still needs provenance.</summary>
        public static ParameterSpec Exact(string name, string unit, double value, Provenance provenance)
            => new ParameterSpec(name, unit, value, value, value, provenance);

        /// <summary>Symmetric tolerance: typ ± pct/100·typ.</summary>
        public static ParameterSpec Symmetric(string name, string unit, double typ,
                                              double tolerancePct, Provenance provenance)
        {
            double d = typ * tolerancePct / 100.0;
            return new ParameterSpec(name, unit, typ - d, typ, typ + d, provenance);
        }

        /// <summary>Attach a VALUE-validity range (the units are this
        /// parameter's own). Returns this, so a model definition can read as one
        /// statement.</summary>
        public ParameterSpec ValidWithin(double? min, double? max)
        {
            Validity = new ValidityRange(Name, Unit, min, max);
            return this;
        }

        /// <summary>
        /// Attach a FREQUENCY range: outside it the model is not the model.
        ///
        /// This is a separate dimension from ValidWithin, which bounds the
        /// VALUE and therefore carries the parameter's own units. Without it
        /// there was no way to say "this capacitor is a capacitor from 1 Hz to
        /// 1 MHz", and a caller asking CheckRange(1e9) got a refusal whose text
        /// named a resistance -- technically a refusal, and useless as a
        /// diagnostic.
        ///
        /// The two are deliberately not one method with a units argument: a
        /// parameter cannot have two value ranges, but it can have a value range
        /// AND a frequency range at once.
        /// </summary>
        public ParameterSpec ValidWithinFrequency(double minHz, double maxHz)
        {
            if (!double.IsFinite(minHz) || !(minHz > 0.0))
                throw new ArgumentException(
                    "a frequency range must start above 0 Hz; a model that claims "
                    + "validity at exactly DC is making a claim about the limit, not "
                    + "about a frequency", nameof(minHz));
            if (!double.IsFinite(maxHz) || !(maxHz > minHz))
                throw new ArgumentException(
                    "a frequency range must be a range; got " + minHz.ToString("G6", CultureInfo.InvariantCulture)
                    + " Hz to " + maxHz.ToString("G6", CultureInfo.InvariantCulture) + " Hz",
                    nameof(maxHz));
            FrequencyValidity = new ValidityRange("frequency", "Hz", minHz, maxHz);
            return this;
        }

        /// <summary>The frequency range, or null when the model claims none.
        /// Kept apart from <see cref="Validity"/> because they answer different
        /// questions and a single field would let one silently overwrite the
        /// other.</summary>
        public ValidityRange FrequencyValidity { get; private set; }

        /// <summary>True when every corner is the same number, i.e. the
        /// parameter carries no uncertainty at all and must not pretend to.</summary>
        public bool IsExact => Min == Typ && Typ == Max;

        public override string ToString()
            => Name + "=" + Typ.ToString("G6", CultureInfo.InvariantCulture) + " " + Unit;
    }

    /// <summary>
    /// A validity range: a model answers inside it and refuses outside it.
    /// "Refuses" is the point — a resistor model that happily extrapolates past
    /// its self-resonance produces a number that looks fine and is wrong.
    ///
    /// Both bounds are optional so that "from DC" and "up to thermal failure"
    /// are expressible without inventing a sentinel number.
    /// </summary>
    public sealed class ValidityRange
    {
        public string Quantity { get; }      // "frequency", "junction temperature", ...
        public string Unit { get; }
        public double? Min { get; }
        public double? Max { get; }

        public ValidityRange(string quantity, string unit, double? min, double? max)
        {
            if (min.HasValue && !double.IsFinite(min.Value) || max.HasValue && !double.IsFinite(max.Value))
                throw new ArgumentException("Validity bounds must be finite; use null for an open boundary.");
            if (min.HasValue && max.HasValue && min.Value > max.Value)
                throw new ArgumentException(
                    "validity range for '" + quantity + "' has min above max");
            Quantity = quantity ?? "";
            Unit = unit ?? "";
            Min = min; Max = max;
        }

        public static ValidityRange AtLeast(string quantity, string unit, double min)
            => new ValidityRange(quantity, unit, min, null);

        public static ValidityRange AtMost(string quantity, string unit, double max)
            => new ValidityRange(quantity, unit, null, max);

        public bool Contains(double value)
            => double.IsFinite(value) && (!Min.HasValue || value >= Min.Value) && (!Max.HasValue || value <= Max.Value);

        /// <summary>The message a caller shows when the model is asked outside
        /// its range. Names the quantity, the range and the value asked for.</summary>
        public string DescribeViolation(double value)
        {
            return "outside its validity range for " + Quantity + ": the model covers "
                + (Min.HasValue ? Min.Value.ToString("G6", CultureInfo.InvariantCulture) : "−∞")
                + " … "
                + (Max.HasValue ? Max.Value.ToString("G6", CultureInfo.InvariantCulture) : "∞")
                + " " + Unit + ", but " + value.ToString("G6", CultureInfo.InvariantCulture)
                + " " + Unit + " was requested";
        }

        public override string ToString()
            => Quantity + " "
            + (Min.HasValue ? Min.Value.ToString("G6", CultureInfo.InvariantCulture) : "−∞")
            + "…"
            + (Max.HasValue ? Max.Value.ToString("G6", CultureInfo.InvariantCulture) : "∞")
            + " " + Unit;
    }

    /// <summary>
    /// The computed tier for a whole model: the WORST record among its
    /// parameters. This is the code that makes D5 enforceable — there is no
    /// setter, so a model cannot claim a tier its weakest parameter forbids.
    /// </summary>
    public static class QualityTierRules
    {
        public static QualityTier Of(IEnumerable<ParameterSpec> parameters)
        {
            if (parameters == null) throw new ArgumentNullException(nameof(parameters));
            QualityTier worst = QualityTier.Verified;
            int count = 0;
            foreach (ParameterSpec p in parameters)
            {
                if (p == null || p.Provenance == null) continue;
                count++;
                QualityTier t = p.Provenance.Tier;
                if (t > worst) worst = t;
            }
            // A model with no attributed parameters has proven nothing. Claiming
            // "Verified" for an empty list would be the loophole.
            if (count == 0)
                throw new InvalidOperationException(
                    "a model with no attributed parameters has no quality tier;"
                    + " it cannot be reported as Verified");
            return worst;
        }

        public static string Describe(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Verified: return "Verified";
                case QualityTier.DatasheetCalibrated: return "Datasheet-calibrated";
                case QualityTier.CurveDerived: return "Curve-derived";
                case QualityTier.FamilyTypical: return "Family-typical";
                case QualityTier.Estimated: return "Estimated";
                default: return "User-supplied";
            }
        }
    }
}
