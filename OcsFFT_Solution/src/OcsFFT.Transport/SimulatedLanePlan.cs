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

        // ---- R295: THE ENCODER STUDIO, DRIVEN ONTO THE SIMULATED WIRES -----
        //
        // «هر آن چیزی که توی دیجیتال آوتپوت PWM بخش انکودر داریم رو بیار اینجا
        // کپیش بکن ... روی موتور داده فرضی دیجیتال خودمون بذاریم.»
        //
        // The DigitalScopeWindow encoder studio is a mature subsystem: 11
        // protocols, a command queue, per-command framing and per-command idle
        // gaps. Copying its MATH would have been a second derivation that drifts.
        // Instead a group can carry the SAME compiled plan the studio would build
        // (ProtocolEncoderEngine.Compile returns a CompiledProtocolPlan whose
        // PreviewWords is already the bit-accurate word stream at the wire's own
        // tick rate), and the simulated wires replay it.
        //
        // That is a COPY in the sense he asked for -- the same encoders, the same
        // frames, the same commands -- without the hardware path, because the
        // simulated board has no timers to program. The plan is data; this class
        // stays a pure function of the sample index.
        public string EncodedPlanKey;
        public uint[] EncodedWords;
        /// <summary>Ticks per second of EncodedWords (the plan's own carrier).</summary>
        public double EncodedWordRateHz;
        /// <summary>Idle word this plan parks the wires on between frames.</summary>
        public uint EncodedIdleWord;

        // ---- R295: NOISE ON THE WIRE ---------------------------------------
        //
        // «یه پارامتر میخوام بهش اضافه کنی که از حالت ایدئال خارج میشه، درصد
        // نویز ... نویزی که روی اون خط باید قرار بگیره.»
        //
        // A real bench line is not ideal: it has crosstalk, ring, a slow edge and
        // a floor of hiss. 0 % is EXACTLY the previous behaviour, so an untouched
        // card is byte-identical to before -- the same discipline every other
        // added parameter here follows. The default is not zero because a
        // simulator should look like a bench by default; it is zero because a
        // default that perturbs every existing measurement is not a default.
        public double NoisePercent;
        /// <summary>Seeded, so two captures of the same plan are identical even with
        /// noise on -- the property the whole plan model rests on.</summary>
        public uint NoiseSeed = 0x51E3D2A9u;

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
                Seed = Seed,
                // R295: a clone that forgets a field is a setting that does not
                // work -- this class has taught that lesson once already.
                EncodedPlanKey = EncodedPlanKey,
                EncodedWords = EncodedWords,
                EncodedWordRateHz = EncodedWordRateHz,
                EncodedIdleWord = EncodedIdleWord,
                NoisePercent = NoisePercent,
                NoiseSeed = NoiseSeed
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
            // R296b: EVERY FIELD IS INITIALISED BEFORE THE FIRST EARLY RETURN.
            //
            // The three refusal returns below sit ABOVE the assignment block at the
            // end of this constructor, so a refused plan used to carry null in ALL
            // SIX backing fields. Only Groups was noticed, because only Groups was
            // read by the caller that crashed -- but LinesAt, CoversEveryLane,
            // GroupForLane and WorstSamplesPerBit all index _groups, and the panel
            // draws with LinesAt. A refused plan is a NORMAL state (two cards on
            // one pin), so four methods were one keystroke from throwing.
            //
            // Seeding them here means "refused" is an EMPTY plan, which is exactly
            // what it is: no group was accepted, so nothing drives any lane and the
            // wire correctly reads as eight idle lines. The reason still travels in
            // the out-argument, so nothing is swallowed -- it is just no longer
            // delivered by an exception.
            _groups = EmptyGroups;
            _engines = new SimulatedDigitalEngine[0];
            _usesWire = new bool[0];
            _shifts = new int[0];
            _masks = new uint[0];
            _rate = sampleRateHz > 0.0 ? sampleRateHz : 1.0;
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
        /// <summary>The groups that were accepted. NEVER NULL.
        ///
        /// R296b (A SELF-TEST CAUGHT A REAL NULLReferenceException): the
        /// constructor returns EARLY on every refusal -- off the end of the bus,
        /// overlapping spans, a role this bench cannot generate -- and those three
        /// returns sit ABOVE `_groups = built.ToArray()`. So a refused plan had
        /// _groups == null and this property handed null to callers that read
        /// .Length on it:
        ///
        ///   LogicAnalyzerWindow.xaml.cs:4430   plan.Groups.Length
        ///   SimulatorWindow.xaml.cs             plan.Groups.Length
        ///
        /// A refused plan is a NORMAL, expected state -- it is what the panel shows
        /// when an operator places two cards on one pin -- so this crashed the
        /// analyzer exactly when it had something to say. The property now returns
        /// an empty array for a refused plan, which is the truth: no group was
        /// accepted. Callers still get the reason from the out-argument.
        /// </summary>
        public SimulatedLaneGroup[] Groups { get { return _groups ?? EmptyGroups; } }
        private static readonly SimulatedLaneGroup[] EmptyGroups = new SimulatedLaneGroup[0];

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
                SimulatedLaneGroup g = _groups[i];
                byte word = g.EncodedWords != null && g.EncodedWords.Length > 0
                    // R295: the encoder studio's own compiled plan, replayed. It
                    // is asked for a WORD per tick, exactly as the PWM hardware
                    // would, so the same plan the studio would put on pins lands
                    // on these simulated lanes unchanged.
                    ? EncodedWordAt(g, sample)
                    : _usesWire[i]
                        ? SimulatedProtocolWire.LinesAt(g.Role, sample, _rate,
                            g.BitRateHz, g.Payload)
                        : _engines[i].LinesAt(sample);
                // R295: the wire is not ideal. Applied AFTER the encoder, because
                // that is where the physics happens -- the noise is on the LINE,
                // not in the frame.
                if (g.NoisePercent > 0.0)
                {
                    uint noiseMask = unchecked((uint)((1 << g.LanesNeeded) - 1));
                    word = AddWireNoise(word, g, sample, noiseMask);
                }
                // Trim to the group's own span (local), then shift onto its pins.
                uint local = (uint)(word & _masks[i]);
                lanes |= _shifts[i] == 0 ? local : (local << _shifts[i]);
            }
            return (byte)(lanes & 0xFFu);
        }

        /// <summary>
        /// R295: one tick of a compiled encoder plan.
        ///
        /// The plan's PreviewWords are sampled at the plan's OWN carrier rate, not
        /// at the simulated board's sample rate -- that is what the PWM hardware
        /// does, and it is why a 100 kbit UART on a 2 GS/s capture is 20 000
        /// samples per bit while the word stream stays a few hundred entries. So
        /// the sample index is converted to a plan tick, then the frame is
        /// repeated by its measured period: a loop is a loop, and the capture can
        /// start mid-frame.
        /// </summary>
        private byte EncodedWordAt(SimulatedLaneGroup group, long sample)
        {
            uint[] words = group.EncodedWords;
            double rate = group.EncodedWordRateHz;
            if (words == null || words.Length == 0 || !(rate > 0.0) || !(_rate > 0.0))
                return (byte)(group.EncodedIdleWord & 0xFFu);
            double tick = sample * (rate / _rate);
            if (tick < 0.0) return (byte)(group.EncodedIdleWord & 0xFFu);
            long whole = (long)Math.Floor(tick);
            // The plan is a template; it repeats. Modulo into it rather than
            // pretending the capture always begins on a frame boundary.
            long index = whole % words.Length;
            if (index < 0) index += words.Length;
            return (byte)(words[index] & 0xFFu);
        }

        /// <summary>
        /// R295: NOISE ON THE WIRE, as a PERCENT.
        ///
        /// «یه پارامتر میخوام بهش اضافه کنی که از حالت ایدئال خارج میشه، درصد
        /// نویز ... نویزی که روی اون خط باید قرار بگیره ... که بتونم کم و زیادش
        /// کنم و بتونم وضعیت رو بررسی کنم.»
        ///
        /// A logic line is not an ideal square. What an analyser actually captures
        /// is an edge arriving a sample early or late, and occasionally a line
        /// pulled past its threshold by a neighbour's crosstalk. Both appear as the
        /// same observation -- an island of the wrong level -- so one knob models
        /// both honestly rather than pretending they are separable on a digital pin.
        ///
        /// The contract, in the order it matters:
        ///   * 0 % does not call this at all, so an untouched card is byte-identical
        ///     to before;
        ///   * the noise is IN THE LEVEL OF A LIVE GROUP'S SPAN and nowhere else --
        ///     it never invents a frame, never invents a lane, and never touches a
        ///     pin the card does not own;
        ///   * it is a pure function of (seed, group, sample), so a second capture
        ///     is identical -- the promise the whole plan model rests on;
        ///   * it is per SAMPLE because that is the instrument's resolution. A
        ///     percentage per bit would be invisible at high oversampling, which is
        ///     exactly where he would be looking for it.
        /// </summary>
        private static byte AddWireNoise(byte word, SimulatedLaneGroup group, long sample,
            uint mask)
        {
            double percent = group.NoisePercent;
            if (!(percent > 0.0)) return word;
            if (percent > 100.0) percent = 100.0;

            uint x = unchecked((uint)sample * 2654435761u) ^ group.NoiseSeed
                ^ unchecked((uint)group.StartLane * 0x9E3779B9u);
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;

            // percent of 100 is a 1-in-(100/percent) chance per sample.
            double threshold = percent * 0.01 * 4294967296.0;
            if (x >= threshold) return word;
            // Invert this group's whole span at once: a crosstalk burst hits the
            // wires together, and inverting one lane alone would be a simulator
            // artefact no probe would ever produce.
            return (byte)(word ^ mask);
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
