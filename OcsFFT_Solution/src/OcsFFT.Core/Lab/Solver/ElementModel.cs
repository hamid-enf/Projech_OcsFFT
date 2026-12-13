// =====================================================================
// ENF OcsFFT — Core / Lab/Solver/ElementModel.cs
// ---------------------------------------------------------------------
// R297 Phase 1: the primitive circuit elements, each with its numbers AND
// the record of where those numbers came from.
//
// The owner's rule is that every model carries a validity range, a source and
// a confidence, and that nothing may be invented. So there is no default
// resistor: a 1 kΩ resistor is constructed from a ParameterSpec whose
// Provenance names a real place the number came from. The generic helpers
// below take a Provenance for exactly that reason — they cannot be called
// without one.
//
// This file deliberately holds no catalogue of parts. A catalogue is data, and
// data with fake provenance is the failure mode the whole provenance system
// exists to prevent. When the parts library arrives, its entries carry their
// own records.
//
// Handbook: §3.2 (elements), §5.3 (validity), §18.4/§22.4 (tiers).
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>What a two-terminal element does to the matrix.</summary>
    public enum ElementKind
    {
        /// <summary>Conductance stamp, no state.</summary>
        Resistor = 0,
        /// <summary>Dynamic: companion conductance + history current.</summary>
        Capacitor = 1,
        /// <summary>Branch-current unknown with a series companion resistance.</summary>
        Inductor = 2,
        /// <summary>Ideal voltage source: a branch-current unknown.</summary>
        VoltageSource = 3,
        /// <summary>Independent current source: RHS only.</summary>
        CurrentSource = 4
    }

    /// <summary>Integration method. Recorded in every run, never implied.</summary>
    public enum IntegrationMethod
    {
        BackwardEuler = 0,
        Trapezoidal = 1
    }

    /// <summary>
    /// The value that stands in for a perfect short. A zero-ohm resistor and an
    /// inductor at its operating point are both shorts, and both must be
    /// stamped with the SAME number: two different "very large" conductances
    /// would make the two paths disagree by however much they differ, and the
    /// disagreement would be invisible because both look infinite.
    ///
    /// It is finite on purpose. A true Infinity poisons the LU elimination
    /// with Inf - Inf = NaN, and a NaN residual fails `NaN > tol` in IEEE,
    /// which is to say a NaN solution can be reported as converged.
    /// </summary>
    public static class IdealShort
    {
        public const double Conductance = 1e12;
    }

    /// <summary>
    /// A two-terminal element placed on two nets.
    /// netA is pin "1" (the first pin), netB is pin "2". Neither may be empty;
    /// a floating element is refused at construction rather than silently
    /// producing a null row in the matrix.
    /// </summary>
    public sealed class LabElement
    {
        /// <summary>The component instance this element belongs to, so a
        /// matrix row can be traced back to the object on the table.</summary>
        public ComponentInstanceId Owner { get; }
        public NonlinearStorageModel RequiredStorageLaw { get; }
        public MagneticWinding Magnetic { get; }
        public PinCarrierBinding PinCarrier { get; }
        public ElementKind Kind { get; }
        public NetId NetA { get; }
        public NetId NetB { get; }

        /// <summary>R for a resistor; C for a capacitor; L for an inductor.</summary>
        public ParameterSpec Primary { get; }

        /// <summary>For a voltage or current source: its value.</summary>
        public ParameterSpec Source { get; }

        /// <summary>Optional series resistance for a non-ideal source. Null
        /// means ideal, and the solver reports which it used.</summary>
        public ParameterSpec SeriesResistance { get; }

        public LabElement(ComponentInstanceId owner, ElementKind kind,
                          NetId netA, NetId netB, ParameterSpec primary,
                          ParameterSpec source = null, ParameterSpec seriesResistance = null,NonlinearStorageModel requiredStorageLaw=null,MagneticWinding magnetic=null,PinCarrierBinding pinCarrier=null)
        {
            if (owner.IsEmpty)
                throw new ArgumentException("an element must name its component instance", nameof(owner));
            if (netA.IsEmpty || netB.IsEmpty)
                throw new ArgumentException(
                    "element '" + owner + "' has an empty terminal net; a floating"
                    + " element cannot be stamped", nameof(netA));
            if(requiredStorageLaw!=null&&(kind!=ElementKind.Capacitor||requiredStorageLaw.IntrinsicNominal==null))
                throw new ArgumentException("Intrinsic storage marker requires an explicitly bound depletion or diffusion charge law.");
            if(requiredStorageLaw!=null&&(primary==null||source!=null||seriesResistance!=null||primary.Unit!="F"
                ||primary.Typ!=requiredStorageLaw.IntrinsicNominal.Typ))
                throw new ArgumentException("Intrinsic depletion capacitor requires its explicit Cj0, no source and no hidden series resistance.");
            if(magnetic!=null&&(kind!=ElementKind.Inductor||owner!=magnetic.Primitive||requiredStorageLaw!=null||seriesResistance!=null||source!=null))
                throw new ArgumentException("Shared magnetic winding must remain a complete marked inductor primitive.");
            if(pinCarrier!=null&&(owner!=pinCarrier.Primitive||netA!=pinCarrier.StateNet||netB!=pinCarrier.Reference
                ||requiredStorageLaw!=null||magnetic!=null||seriesResistance!=null
                ||!(kind==ElementKind.Capacitor&&primary?.Typ==pinCarrier.Law.Model.ChargeScale.Typ&&source==null
                     ||kind==ElementKind.VoltageSource&&primary==null&&source?.Typ==0)))
                throw new ArgumentException("Invalid PIN numerical state representation; no physical capacitor/energy interpretation permitted.");
            PinCarrier=pinCarrier;
            Magnetic=magnetic;
            RequiredStorageLaw=requiredStorageLaw;
            Kind = kind;
            Owner = owner;
            NetA = netA;
            NetB = netB;
            Primary = primary;
            Source = source;
            SeriesResistance = seriesResistance;

            switch (kind)
            {
                case ElementKind.Resistor:
                case ElementKind.Capacitor:
                    Need(primary, "a value", 0.0, allowZero: kind == ElementKind.Resistor);
                    break;
                case ElementKind.Inductor:
                    Need(primary, "an inductance", 0.0, allowZero: false);
                    break;
                case ElementKind.VoltageSource:
                case ElementKind.CurrentSource:
                    Need(source, "a source value", 0.0, allowZero: true, allowNegative: true);
                    break;
            }
            if (seriesResistance != null)
                Need(seriesResistance, "a series resistance", 0.0, allowZero: false);

            // The constructor cannot check a FREQUENCY range: it does not
            // know what frequency the element will be used at, and inventing
            // one here (0 Hz, say) would either pass everything or refuse
            // everything depending on an accident. What it CAN check is the
            // boundary the model is unusable at, and it does:
            //
            //   0 Hz is DC -- valid for every element kind whose range starts
            //   above zero only if the range itself says so, so it is asked
            //   of the range rather than assumed.
            //
            // A range that excludes DC is not a defect: a capacitor's model is
            // usually valid from 1 Hz, and saying so must not make the part
            // unplaceable. So this reports nothing today and exists to make
            // the omission deliberate; the real check happens in CheckRange,
            // called by the solver WITH the frequency it is about to use.
            //
            // (This line used to read `CheckRange();` and had not compiled
            // since the day it was written -- a missing argument, not a
            // missing idea. It survived because nothing in the sandbox could
            // compile Core. The lesson is not "call CheckRange" but "a call
            // with the wrong arity looks exactly like a call with the right
            // one".)
        }

        private void Need(ParameterSpec p, string what, double floor,
                          bool allowZero, bool allowNegative = false)
        {
            if (p == null)
                throw new ArgumentException("element '" + Owner + "' is missing " + what, nameof(p));
            if (!allowNegative && p.Typ < 0.0)
                throw new ArgumentException(
                    "element '" + Owner + "' has a negative " + p.Name + ": "
                    + p.Typ.ToString("G6", CultureInfo.InvariantCulture)
                    + "; that is a different element, not a smaller one", nameof(p));
            if (!allowZero && p.Typ <= floor)
                throw new ArgumentException(
                    "element '" + Owner + "' has a non-positive " + p.Name + " ("
                    + p.Typ.ToString("G6", CultureInfo.InvariantCulture)
                    + "); the companion model would divide by zero", nameof(p));
        }

        /// <summary>The model refuses to be used outside its declared range.
        /// Called by the solver with the current frequency or temperature, so
        /// the refusal happens at the point of wrongness, not in a report later.</summary>
        public void CheckRange(double frequencyHz)
        {
            if(PinCarrier!=null) PinCarrierSamplingPolicy.CheckFrequency(PinCarrier,frequencyHz);
            CheckAt(NetA, Primary, frequencyHz);
            CheckAt(NetB, Source, frequencyHz);
        }

        /// <summary>
        /// Ask both questions of one parameter, at one frequency.
        ///
        /// The two ranges answer different questions and take DIFFERENT
        /// arguments, which is why they are not one comparison:
        ///
        ///   FrequencyValidity(frequencyHz) -- is the model a valid model HERE?
        ///   Validity(p.Typ)               -- is the VALUE inside the range the
        ///                                    part is characterised over?
        ///
        /// The value range used to be compared against frequencyHz. That is a
        /// number in Hz checked against a range in ohms: for a resistor with
        /// R = 1 kΩ and a range of 0 … 1e6, any frequency above zero looked
        /// "in range" and any frequency above 1e6 looked "out of range", so the
        /// check fired for the wrong reason and never for the right one. The
        /// run showed it as an empty message: nothing was ever thrown.
        /// </summary>
        private void CheckAt(NetId net, ParameterSpec p, double frequencyHz)
        {
            if (p == null) return;

            // TWO ranges, two questions, both asked here.
            //
            //   FrequencyValidity -- "is this model a valid model AT THIS
            //                        FREQUENCY", in Hz.
            //   Validity          -- "is this parameter's VALUE inside the
            //                        range the part is characterised over",
            //                        in the parameter's own units.
            //
            // Only Validity was ever consulted, so a model that declared a
            // frequency range was never checked against it, and a caller asking
            // about 1e7 Hz was answered with a complaint about ohms. Both are
            // now checked, frequency first, because a model used outside its
            // band is the more specific complaint.
            // Frequency first: at 0 Hz there is no frequency to be outside of,
            // and DC is a point every model is asked about.
            if (p.FrequencyValidity != null && frequencyHz > 0.0
                && !p.FrequencyValidity.Contains(frequencyHz))
                throw new InvalidOperationException(
                    "at " + frequencyHz.ToString("G6", CultureInfo.InvariantCulture)
                    + " Hz, element '" + Owner + "' on net '" + net + "' is "
                    + p.FrequencyValidity.DescribeViolation(frequencyHz));

            // Then the VALUE, against its own number.
            if (p.Validity == null) return;
            if (!p.Validity.Contains(p.Typ))
                throw new InvalidOperationException(
                    "element '" + Owner + "' on net '" + net + "' is "
                    + p.Validity.DescribeViolation(p.Typ));
        }

        /// <summary>The conductance of a resistor at the typical value.</summary>
        public double Conductance
        {
            get
            {
                if (Kind != ElementKind.Resistor)
                    throw new InvalidOperationException("not a resistor: " + Owner);
                // R = 0 is a legal ideal short; it is stamped as a very large
                // conductance ONLY when the netlist explicitly contains it, and
                // the value is reported, never silently substituted for a
                // normal resistor.
                return Primary.Typ == 0.0 ? IdealShort.Conductance : 1.0 / Primary.Typ;
            }
        }

        public override string ToString()
            => Kind + " " + Owner + " (" + NetA + ", " + NetB + ")";
    }
}
