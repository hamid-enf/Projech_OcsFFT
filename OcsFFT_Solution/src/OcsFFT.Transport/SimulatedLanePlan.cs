// ENF OcsFFT — Transport / SimulatedLanePlan.cs
//
// R291 (HIS ORDER): «روی خط D0 D1 D2 فلان انکودر باشه ... روی خط ۴ و ۵ UART ...
// یه موتور جداست که داره دیتا میذاره روی خط.»
//
// THE DIGITAL SOURCE IS A PLAN OF GROUPS, NOT ONE PATTERN ON ALL EIGHT LINES.
//
// The previous model was one pattern filling all eight lanes, which is not how a
// digital bench works: a real bench has separate engines driving separate pins,
// each at its own rate. His example is exactly the shape this class models --
// SPI on three lanes while a UART runs on two others, independent, each with its
// own bit rate.
//
// WHY GROUPS AND NOT PER-LANE ROLES: a protocol IS a group. UART needs one lane,
// SPI needs three, and a "role per lane" model would let an operator build a
// two-lane SPI -- a configuration that describes no hardware. The group carries
// the lane count its protocol requires, so the panel cannot offer an impossible
// wiring.
//
// THE GROUPS ARE COMPOSED BY OR-ING. Each group renders through the SAME
// SimulatedDigitalEngine the previous round built and his build proved: the group
// shifts that engine's lanes to its start lane. There is no second generator and
// no second bit law -- a group is that engine, positioned.

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Transport
{
    /// <summary>R291: what a group of lanes is doing. The count each one needs is
    /// fixed by the protocol, and <see cref="SimulatedLaneGroup.LanesNeeded"/> is
    /// the only place that is decided.</summary>
    public enum SimulatedLaneRole
    {
        /// <summary>Nothing is driving these lanes: tied low, and that is a real
        /// state (an unconnected pin reads as a steady level, not as silence).</summary>
        Idle = 0,
        /// <summary>UART 8N1 on lane 0 of the group.</summary>
        Uart = 1,
        /// <summary>SPI mode 0: SCK, MOSI, CS on lanes 0/1/2 of the group.</summary>
        Spi = 2,
        /// <summary>I²C: SCL on lane 0, SDA on lane 1.</summary>
        I2c = 3,
        /// <summary>CAN 2.0A on lane 0 of the group.</summary>
        Can = 4,
        /// <summary>A clock on lane 0 of the group, for measuring a divider.</summary>
        Clock = 5,
        /// <summary>An 8-bit counter across the group's lanes.</summary>
        Counter = 6,
        /// <summary>A walking one across the group's lanes.</summary>
        WalkingOne = 7,
        /// <summary>A seeded random pattern across the group's lanes.</summary>
        Random = 8,

        // ---- R292: EVERY PROTOCOL THE ANALYZER CAN DECODE -----------------
        //
        // His order: the bench must be able to produce whatever the analyzer
        // can read, so the whole catalogue is here. The list is NOT maintained
        // by hand in two places: SimulatedProtocolCatalog owns the widths, the
        // pin roles and the sample-rate floors, and the values below are only
        // the identities. A test walks the catalogue and fails if a decoder in
        // Core has no role here.
        ModbusRtu = 9,
        ModbusAscii = 10,
        Smbus = 11,
        Lin = 12,
        Dmx512 = 13,
        Ps2 = 14,
        NecIr = 15,
        Manchester = 16,
        OneWire = 17,
        I2s = 18,
        Jtag = 19,
        /// <summary>Kept because the analyzer has the decoder, but NOT generated:
        /// see SimulatedProtocolCatalog for why the CRC makes it dishonest.</summary>
        CanFd = 20,
        /// <summary>Analyzer feature only: costs more pins than it is worth here.</summary>
        ParallelBus = 21
    }

    /// <summary>R291: one engine driving one run of lanes, at its own bit rate.</summary>
    public sealed class SimulatedLaneGroup
    {
        /// <summary>Which lanes, 0-based, this group starts at. The pins it drives
        /// are StartLane .. StartLane + LanesNeeded - 1.</summary>
        public int StartLane;
        public SimulatedLaneRole Role = SimulatedLaneRole.Idle;
        /// <summary>THIS group's bit rate. Independent per group, which is the
        /// whole point of the model: his SPI and his UART do not share a clock.</summary>
        public double BitRateHz = 100000.0;
        /// <summary>ASCII payload for the encoded roles.</summary>
        public string Payload = "ENF";
        public uint Seed = 0x9E3779B9u;

        /// <summary>How many lanes this role occupies. Named here and nowhere else,
        /// so the panel and the composer cannot disagree about the wiring.</summary>
        public int LanesNeeded { get { return LanesFor(Role); } }

        /// <summary>How many lanes a role occupies.
        ///
        /// R292: the widths come from SimulatedProtocolCatalog, which is also what
        /// the panel renders and what the analyzer's pin map is checked against.
        /// The generic sources stay here because they are not protocols and have no
        /// decoder: they exist to exercise the analyzer's own edge counting.</summary>
        public static int LanesFor(SimulatedLaneRole role)
        {
            switch (role)
            {
                case SimulatedLaneRole.Counter:
                case SimulatedLaneRole.WalkingOne:
                case SimulatedLaneRole.Random: return 8;
                default: return SimulatedProtocolCatalog.LanesFor(role);
            }
        }

        public bool IsActive { get { return Role != SimulatedLaneRole.Idle; } }

        /// <summary>R292: the four generic sources are not protocols: they exist so
        /// the analyzer's own edge counting and rate measurement can be exercised.
        /// They are driven by SimulatedDigitalEngine rather than by a wire encoder,
        /// because there is no wire format to be faithful to.</summary>
        public static bool IsGenericSource(SimulatedLaneRole role)
        {
            switch (role)
            {
                case SimulatedLaneRole.Clock:
                case SimulatedLaneRole.Counter:
                case SimulatedLaneRole.WalkingOne:
                case SimulatedLaneRole.Random:
                    return true;
                default:
                    return false;
            }
        }

        public SimulatedLaneGroup Clone()
        {
            return new SimulatedLaneGroup
            {
                StartLane = StartLane,
                Role = Role,
                BitRateHz = BitRateHz,
                Payload = Payload,
                Seed = Seed
            };
        }
    }

    /// <summary>
    /// R291: the whole eight-lane picture, composed from independent groups.
    ///
    /// Pure in the sample index, like the engine it composes: no buffer, no state,
    /// no ordering. Two captures at the same plan are byte-identical.
    /// </summary>
    public sealed class SimulatedLanePlan
    {
        public const int LaneCount = 8;

        private readonly SimulatedLaneGroup[] _groups;
        /// <summary>Engines for the generic sources (clock, counter, walking one,
        /// random). Protocol roles go through SimulatedProtocolWire instead; the
        /// two families are told apart by <see cref="_usesWire"/>.</summary>
        private readonly SimulatedDigitalEngine[] _engines;
        private readonly bool[] _usesWire;
        private readonly int[] _shifts;
        private readonly uint[] _masks;
        private readonly double _rate;

        public SimulatedLanePlan(IEnumerable<SimulatedLaneGroup> groups, double sampleRateHz,
            out string refusal)
        {
            refusal = null;
            double rate = sampleRateHz > 0.0 ? sampleRateHz : 1.0;
            var built = new List<SimulatedLaneGroup>();
            var engines = new List<SimulatedDigitalEngine>();
            var usesWire = new List<bool>();
            var shifts = new List<int>();
            var masks = new List<uint>();
            // Occupancy, so an overlap is refused BY NAME rather than silently
            // letting the later group win. Two engines on one pin is not a
            // configuration a bench can have, and drawing it would be a lie.
            int occupied = 0;

            if (groups != null)
            {
                foreach (SimulatedLaneGroup group in groups)
                {
                    if (group == null || !group.IsActive) continue;
                    int lanes = group.LanesNeeded;
                    if (group.StartLane < 0 || group.StartLane + lanes > LaneCount)
                    {
                        refusal = group.Role + " needs " + lanes + " lane"
                            + (lanes == 1 ? "" : "s")
                            + " and would run off the end of an eight-lane bus from lane "
                            + group.StartLane + ". Move it, or use a role that needs fewer.";
                        return;
                    }
                    // Placement (on the bus) and trimming (in the engine's space)
                    // are two different masks. Keep them named apart.
                    int span = ((1 << lanes) - 1) << group.StartLane;
                    if ((occupied & span) != 0)
                    {
                        // NAME BOTH SIDES. "Overlap" alone makes the operator hunt
                        // through the other cards to find which one it collides
                        // with, and on a bench he would simply look at the two
                        // probes. The refusal should tell him what the probes
                        // would tell him.
                        string incumbent = "another group";
                        int sharedLane = -1;
                        for (int k = 0; k < built.Count; k++)
                        {
                            int kFirst = built[k].StartLane;
                            int kLast = kFirst + built[k].LanesNeeded - 1;
                            int overlapFirst = Math.Max(kFirst, group.StartLane);
                            if (overlapFirst <= Math.Min(kLast,
                                    group.StartLane + lanes - 1))
                            {
                                incumbent = built[k].Role.ToString();
                                sharedLane = overlapFirst;
                                break;
                            }
                        }
                        refusal = group.Role + " at lane " + group.StartLane
                            + " overlaps " + incumbent + " — both would drive lane "
                            + sharedLane + ". A pin carries one engine; two would have "
                            + "to fight for it, and the waveform would be a drawing of "
                            + "that fight rather than a bench.";
                        return;
                    }
                    // R292: A ROLE THAT CANNOT HONESTLY BE GENERATED IS REFUSED HERE,
                    // at placement time, by name. Drawing an empty lane under a card
                    // that says "CAN FD" would be the worst of the three options: the
                    // operator would believe a frame was on the wire, the decoder would
                    // show nothing, and neither would say why.
                    if (!SimulatedProtocolCatalog.CanGenerate(group.Role)
                        && !SimulatedLaneGroup.IsGenericSource(group.Role))
                    {
                        SimulatedProtocolInfo info = SimulatedProtocolCatalog.ForRole(group.Role);
                        refusal = group.Role + " cannot be generated on this bench. "
                            + (info == null ? "No catalogue entry describes it." : info.Note);
                        return;
                    }
                    occupied |= span;

                    built.Add(group.Clone());
                    bool generic = SimulatedLaneGroup.IsGenericSource(group.Role);
                    usesWire.Add(!generic);
                    if (generic)
                    {
                        engines.Add(new SimulatedDigitalEngine(new SimulatedDigitalOptions
                        {
                            LineCount = LaneCount,
                            Pattern = ToPattern(group.Role),
                            BitRateHz = group.BitRateHz,
                            Payload = group.Payload,
                            Seed = group.Seed
                        }, rate));
                    }
                    else engines.Add(null);
                    shifts.Add(group.StartLane);
                    // THE MASK IS IN THE ENGINE'S OWN LANE SPACE, NOT THE BUS'S.
                    //
                    // This is the difference between a plan that works and one that
                    // looks like it works only when every group starts at lane 0.
                    // A UART speaks on its local bit 0; trim it with the bus mask
                    // 0x10 and bit 0 is gone, so a UART placed on lane 4 outputs
                    // nothing at all -- a flat line, silently. Caught by
                    // TheLanePlanRunsIndependentEnginesOnRuns, which asserts the
                    // UART lane actually moves.
                    masks.Add((uint)((1 << lanes) - 1));
                }
            }

            _groups = built.ToArray();
            _engines = engines.ToArray();
            _usesWire = usesWire.ToArray();
            _shifts = shifts.ToArray();
            _masks = masks.ToArray();
            _rate = rate;
        }

        /// <summary>The groups that were accepted, in placement order.</summary>
        public SimulatedLaneGroup[] Groups { get { return _groups; } }

        /// <summary>True when every lane is still free. A plan with no holes is the
        /// normal case; a plan with holes is legal (unused pins read low) but worth
        /// saying out loud, so the panel can.</summary>
        public bool CoversEveryLane
        {
            get
            {
                // _masks is the LOCAL trim, so coverage is counted from the
                // placement instead. Counting the trim here would report an
                // eight-lane bus as covered whenever a single all-lane role ran.
                uint used = 0;
                for (int i = 0; i < _groups.Length; i++)
                {
                    int first = _groups[i].StartLane;
                    int lanes = _groups[i].LanesNeeded;
                    used |= (uint)(((1 << lanes) - 1) << first);
                }
                return used == 0xFFu;
            }
        }

        /// <summary>The eight lane levels at one sample, bit k = lane k.
        ///
        /// R292: each group is asked for its OWN lane word by the wire encoder for
        /// its protocol, then trimmed to its span and shifted onto its pins. Still a
        /// pure function of the index: no buffer, no accumulator, so two captures of
        /// the same plan are byte-identical.</summary>
        public byte LinesAt(long sample)
        {
            uint lanes = 0;
            for (int i = 0; i < _groups.Length; i++)
            {
                byte word = _usesWire[i]
                    ? SimulatedProtocolWire.LinesAt(_groups[i].Role, sample, _rate,
                        _groups[i].BitRateHz, _groups[i].Payload)
                    : _engines[i].LinesAt(sample);
                // Trim to the group's own span (local), then shift onto its pins.
                uint local = (uint)(word & _masks[i]);
                lanes |= _shifts[i] == 0 ? local : (local << _shifts[i]);
            }
            return (byte)(lanes & 0xFFu);
        }

        /// <summary>The group driving a given lane, or null for an idle pin.</summary>
        public SimulatedLaneGroup GroupForLane(int lane)
        {
            for (int i = 0; i < _groups.Length; i++)
            {
                int first = _groups[i].StartLane;
                int last = first + _groups[i].LanesNeeded - 1;
                if (lane >= first && lane <= last) return _groups[i];
            }
            return null;
        }

        /// <summary>Samples per bit for a group, so the panel can say whether the
        /// capture can resolve it. The slowest group decides whether the PLAN is
        /// resolvable, because one unreadable engine spoils the record.</summary>
        public double SamplesPerBitOf(SimulatedLaneGroup group, double sampleRateHz)
        {
            if (group == null || !(group.BitRateHz > 0.0)) return 0.0;
            return (sampleRateHz > 0.0 ? sampleRateHz : 1.0) / group.BitRateHz;
        }

        /// <summary>The tightest samples-per-bit in the plan; 0 when it is empty.</summary>
        public double WorstSamplesPerBit(double sampleRateHz)
        {
            double worst = 0.0;
            for (int i = 0; i < _groups.Length; i++)
            {
                double spb = SamplesPerBitOf(_groups[i], sampleRateHz);
                if (i == 0 || spb < worst) worst = spb;
            }
            return _groups.Length == 0 ? 0.0 : worst;
        }

        private static SimulatedDigitalPattern ToPattern(SimulatedLaneRole role)
        {
            switch (role)
            {
                case SimulatedLaneRole.Uart: return SimulatedDigitalPattern.Uart;
                case SimulatedLaneRole.Spi: return SimulatedDigitalPattern.Spi;
                case SimulatedLaneRole.I2c: return SimulatedDigitalPattern.I2c;
                case SimulatedLaneRole.Can: return SimulatedDigitalPattern.Can;
                case SimulatedLaneRole.Counter: return SimulatedDigitalPattern.Counter;
                case SimulatedLaneRole.WalkingOne: return SimulatedDigitalPattern.WalkingOne;
                case SimulatedLaneRole.Random: return SimulatedDigitalPattern.Random;
                case SimulatedLaneRole.Clock: return SimulatedDigitalPattern.Pwm;
                default: return SimulatedDigitalPattern.Counter;
            }
        }
    }
}
