namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>Round-62: the built-in example circuits, REBUILT
    /// as REAL WIRED LOOPS (round-39 built them from net labels
    /// only — no visible wire ever connected the parts, so the
    /// sheet read as floating symbols with text). The standard
    /// test set stays (1 kΩ / 470 Ω, 100 nF, 100 mH, 1.6 kHz
    /// sine ≈ every corner / resonance of the trio). Round-67
    /// instrumentation law: AC examples keep OSCILLOSCOPE
    /// PROBES (each feeds its Scope channel live; the reactive
    /// part gets its own channel and the series resistor's
    /// channel IS the branch current, V_R / R), while DC
    /// examples carry VOLTMETERS across the key parts plus an
    /// AMMETER in the main rail — a scope channel on a steady
    /// DC point only ever showed peak-to-peak noise.
    ///
    /// Layout law (clean, readable, Route45-legal; the round-66.3
    /// rewrite after the owner's «همه چیز تو هم» verdict — every
    /// example re-laid-out, topology and values untouched):
    /// the source stands at the left on its own column, the main
    /// series path runs along the TOP rail (y = -14, part pitch
    /// 16 so every junction is a short horizontal wire), shunt
    /// branches drop VERTICALLY (part rotated 90/270) on their own
    /// lanes to their OWN ground symbol on the bottom row
    /// (y = +14) — round-67 named-ground style: every return
    /// ends at its nearest GND symbol instead of travelling
    /// home along one long bottom bus. All example grounds
    /// keep the default name "GND", so the engine ties them
    /// to the single reference net exactly as before; a
    /// differently-named ground stays an isolated reference
    /// (the property the owner asked for). Drive/bias sources
    /// live on the
    /// middle/bottom-left, never inside the main loop; every
    /// probe sits turned to face the part it reads — over it for
    /// a horizontal part, beside it (rotated) for a vertical one —
    /// with two short stubs onto the part's own pin cells
    /// (StubP resolves the cell through TryPinWorld, so rotation
    /// can never misland a lead). Every wire is orthogonal by
    /// construction (explicit corners; WireM for multi-bend
    /// escapes) and no corner or lane ever shares a cell with an
    /// unrelated pin — the round-65.5/65.6 rail-short law.
    /// Component cells follow the engine's pin-offset law
    /// (passive pins at ±3 horizontally, probe tip/clip at ±3,
    /// ground at the cell, source + at (0,-3) / − at (0,+3)).
    ///
    /// Round-64 (the owner's completeness brief) widens the
    /// circle to the whole supported catalogue: DREC/BRG
    /// rectifiers, ZNR regulator, LED, TVS clamp, BJT/SPST
    /// switch demos, POT dimmer, VCAP tank, NOISE/PULSE
    /// generators, INDX package contrast, MTR meters — every
    /// sheet wired, instrumented and analytic-band checked in
    /// the self-test (ExamplesCoverTheCatalogue). Round-67
    /// adds the op-amp circle (OPA uA741 follower, OPB LM358
    /// x11) now that the 5-pin datasheet op-amps are modelled
    /// in the engine with real supply pins; the transformer
    /// stays example-less (unmodelled).
    ///
    /// Round-62 adds "SP": the owner's own bench test as an
    /// example — ONE sine source straight into CH1 (1 Vpk,
    /// 100 kHz, 50 Ω generator impedance), the sheet he sweeps
    /// 100 kHz → 800 kHz on. The probe is a real load there
    /// (1 MΩ // 10 pF), which is the point of the exercise.
    ///
    /// Round-85 (owner layout + honesty pass): every example
    /// re-audited one by one. Wire gauges sized to the current
    /// each path really carries (the switching-reg GND/CIN
    /// returns, the flyback CS sense and output return were
    /// still on the 10-mil default); three under-rated parts
    /// re-rated to their working dissipation (LM317 sense
    /// resistor, MC34063 load, UC3843 sense + NTC); the
    /// UC3843 GND pin wired at last (it floated) with its FB
    /// lane lifted clear; layouts relaxed throughout --
    /// series examples re-spread 16-to-20 pitch, the AC-amp
    /// input clusters drop below the divider foot, cramped
    /// probes re-seated. Topology and values unchanged
    /// (the analytic peak bands hold); the PMOS pair keeps
    /// its wire-R-pinned geometry exactly as measured.</summary>
    public static class PowerLabExamples
    {
        /// <summary>Stable ids, in tree order.</summary>
        public static readonly string[] Ids = { "RC", "RL", "RCL", "SP",
            "DREC", "BRG", "ZNR", "LED", "TVS", "BJT", "SW", "POT",
            "VCAP", "NOISE", "PULSE", "INDX", "MTR", "BCB", "BCE",
            "BCC", "BCF", "BJCB", "BDAR", "PNP", "MCS", "MCSA",
            "MCD", "MCDA", "MCG", "MCGA", "PMOS", "PMOSA",
            "IGB", "TRI", "DIA", "LMP", "OPA", "OPB", "OPF", "OPG",
            "OPH", "XFA", "FXB", "FUS", "R5V", "R12V", "RLDO", "RADJ", "RBUCK",
            "R2576", "R317I", "R15V", "RBOOST", "RFLY", "RFLYC",
            // R83: the new-family benches (relay + tact, trimmer,
            // MC34063 buck, LM2576-ADJ adjustable buck)
            "KREL", "RTRIM", "R340", "R257A" };

        public static string TitleOf(string id)
        {
            if (id == "RL") return "Example RL";
            if (id == "RCL") return "Example RCL";
            if (id == "SP") return "Example — sine source & probe";
            if (id == "DREC") return "Example — diode rectifier";
            if (id == "BRG") return "Example — bridge rectifier";
            if (id == "ZNR") return "Example — zener regulator";
            if (id == "LED") return "Example — LED + resistor";
            if (id == "TVS") return "Example — TVS clamp";
            if (id == "BJT") return "Example — NPN switch";
            if (id == "SW") return "Example — switch + RC";
            if (id == "POT") return "Example — potentiometer dimmer";
            if (id == "VCAP") return "Example — LC tank + varcap";
            if (id == "NOISE") return "Example — noise + RC filter";
            if (id == "PULSE") return "Example — pulse + RC";
            if (id == "INDX") return "Example — inductor packages";
            if (id == "MTR") return "Example — meters";
            if (id == "BCB") return "Example — BC547 CE bias point (DC)";
            if (id == "BCC") return "Example — BC337 emitter follower (DC)";
            if (id == "PNP") return "Example — PNP switch (DC)";
            if (id == "MCS") return "Example — MOSFET common-source (DC)";
            if (id == "MCD") return "Example — MOSFET common-drain (DC)";
            if (id == "MCG") return "Example — MOSFET common-gate (DC)";
            if (id == "PMOS") return "Example — PMOS common-source (DC)";
            if (id == "BCE") return "Example — BC547 CE amplifier (AC)";
            if (id == "BCF") return "Example — BC337 emitter follower (AC)";
            if (id == "BJCB") return "Example — 2N3904 common-base amplifier (AC)";
            if (id == "BDAR") return "Example — TIP120 Darlington follower (AC)";
            if (id == "MCSA") return "Example — 2N7000 CS amplifier (AC)";
            if (id == "MCDA") return "Example — IRFZ44N CD follower (AC)";
            if (id == "MCGA") return "Example — 2N7000 CG amplifier (AC)";
            if (id == "PMOSA") return "Example — AO3401 PMOS amplifier (AC)";
            if (id == "IGB") return "Example — IRGB20B60PD1 IGBT switch (DC)";
            if (id == "TRI") return "Example — BTA16-600B TRIAC latch (DC)";
            if (id == "DIA") return "Example — DB3 DIAC relaxation oscillator";
            if (id == "LMP") return "Example — incandescent lamp 12 V/21 W";
            if (id == "OPA") return "Example — uA741 voltage follower (AC)";
            if (id == "OPF") return "Example — OP07C precision follower";
            if (id == "OPG") return "Example — MCP6001 RRIO follower (5 V)";
            if (id == "OPH") return "Example — LM339 comparator + pull-up";
            if (id == "XFA") return "Example — EI48 transformer 230:12";
            if (id == "FXB") return "Example — EE16 pulse transformer";
            if (id == "FUS") return "Example — T1A slow-blow fuse";
            if (id == "R5V") return "Example — LM7805 5 V linear regulator";
            if (id == "R12V") return "Example — LM7812 12 V linear regulator";
            if (id == "RLDO") return "Example — LM1117-3.3 low-dropout regulator";
            if (id == "RADJ") return "Example — LM317 adjustable regulator";
            if (id == "RBUCK") return "Example — LM2596-5.0 switching buck";
            if (id == "R2576") return "Example — LM2576-5.0 switching buck";
            if (id == "R317I") return "Example — LM317 constant-current source";
            if (id == "R15V") return "Example — LM7815 15 V linear regulator";
            if (id == "RBOOST") return "Example — MT3608 boost 5 V to 12 V";
            if (id == "RFLY") return "Example — AC-DC flyback module 12 V";
            if (id == "RFLYC") return "Example — UC3843 controller flyback";
            if (id == "OPB") return "Example — LM358 non-inverting amp x11 (AC)";
            if (id == "KREL") return "Example — relay + 4-pin tact driver";
            if (id == "RTRIM") return "Example — multiturn trimmer divider";
            if (id == "R340") return "Example — MC34063 buck 5 V";
            if (id == "R257A") return "Example — LM2576-ADJ adjustable buck";
            return "Example RC";
        }

        /// <summary>The button label inside the EXAMPLES branch.</summary>
        public static string LabelOf(string id)
        {
            if (id == "RL") return "RL — series inductor";
            if (id == "RCL") return "RCL — series resonance";
            if (id == "SP") return "Sine + probe — source check";
            if (id == "DREC") return "Diode rectifier — half-wave";
            if (id == "BRG") return "Bridge rectifier — full-wave";
            if (id == "ZNR") return "Zener regulator — 5.1 V";
            if (id == "LED") return "LED — red, with resistor";
            if (id == "TVS") return "TVS — spike clamp";
            if (id == "BJT") return "NPN — saturated switch";
            if (id == "SW") return "SPST switch — RC charge";
            if (id == "POT") return "Potentiometer — LED dimmer";
            if (id == "VCAP") return "Variable cap — LC tank";
            if (id == "NOISE") return "Noise source — RC smoothing";
            if (id == "PULSE") return "Pulse source — RC integrator";
            if (id == "INDX") return "Inductors — package contrast";
            if (id == "MTR") return "Voltmeter + ammeter";
            if (id == "BCB") return "BC547 CE — DC bias point";
            if (id == "BCE") return "BC547 CE amplifier — AC gain";
            if (id == "BCC") return "BC337 emitter follower — DC";
            if (id == "BCF") return "BC337 emitter follower — AC";
            if (id == "BJCB") return "2N3904 common-base amplifier — AC";
            if (id == "BDAR") return "TIP120 Darlington follower — AC";
            if (id == "PNP") return "PNP switch — DC saturation";
            if (id == "MCS") return "2N7000 common-source — DC";
            if (id == "MCSA") return "2N7000 CS amplifier — AC gain";
            if (id == "MCD") return "IRFZ44N common-drain — DC";
            if (id == "MCDA") return "IRFZ44N CD follower — AC";
            if (id == "MCG") return "2N7000 common-gate — DC";
            if (id == "MCGA") return "2N7000 CG amplifier — AC gain";
            if (id == "PMOS") return "AO3401 PMOS — DC point";
            if (id == "PMOSA") return "AO3401 PMOS amplifier — AC gain";
            if (id == "IGB") return "IRGB20B60PD1 IGBT — DC switch";
            if (id == "TRI") return "BTA16-600B TRIAC — latch switch";
            if (id == "DIA") return "DB3 DIAC — relaxation flasher";
            if (id == "LMP") return "Lamp 12 V/21 W — filament glow";
            if (id == "OPA") return "uA741 follower — real supply pins";
            if (id == "OPF") return "OP07C follower — Vos 75 uV";
            if (id == "OPG") return "MCP6001 follower — RRIO 5 V";
            if (id == "OPH") return "LM339 comparator — open-collector";
            if (id == "XFA") return "EI48 transformer — 230:12 V";
            if (id == "FXB") return "EE16 pulse xfmr — 1:1 + diode";
            if (id == "FUS") return "T1A fuse — slow-blow melt";
            if (id == "R5V") return "LM7805 — 12 V to 5 V linear";
            if (id == "R12V") return "LM7812 — 18 V to 12 V linear";
            if (id == "RLDO") return "LM1117-3.3 — low-dropout LDO";
            if (id == "RADJ") return "LM317 — adjustable floating ref";
            if (id == "RBUCK") return "LM2596-5.0 — 150 kHz buck";
            if (id == "R2576") return "LM2576-5.0 — 52 kHz buck";
            if (id == "R317I") return "LM317 — constant-current source";
            if (id == "R15V") return "LM7815 — 18 V to 15 V linear";
            if (id == "RBOOST") return "MT3608 — 1.2 MHz boost";
            if (id == "RFLY") return "AC-DC flyback — 230 VAC to 12 V";
            if (id == "RFLYC") return "UC3843 flyback — controller level";
            if (id == "OPB") return "LM358 non-inverting amp x11";
            if (id == "KREL") return "Relay SRD — tact driver + bounce";
            if (id == "RTRIM") return "Trimmer 10k — 3-pin divider";
            if (id == "R340") return "MC34063 — 40 kHz buck";
            if (id == "R257A") return "LM2576-ADJ — adjustable buck";
            return "RC — low-pass at fc";
        }

        public static string DescriptionOf(string id)
        {
            if (id == "RL")
                return "1 kΩ + 100 mH at 1.6 kHz (f_L ≈ 1.59 kHz) — "
                    + "CH1 across the inductor, CH2 across the "
                    + "resistor (∝ branch current)";
            if (id == "RCL")
                return "470 Ω + 100 nF + 100 mH in series, driven at "
                    + "1.6 kHz (f₀ ≈ 1.59 kHz) — CH1 on the cap, CH2 "
                    + "on the inductor, CH3 across the resistor "
                    + "(∝ branch current)";
            if (id == "SP")
                return "1 Vpk sine at 100 kHz (50 Ω generator) "
                    + "straight into CH1 — the bench source check: "
                    + "sweep the frequency up toward 800 kHz+ and "
                    + "watch the probe channel (the probe loads "
                    + "the source 1 MΩ // 10 pF, like the real x1)";
            if (id == "DREC")
                return "10 Vpk sine -> 10 ohm inrush -> diode -> "
                    + "100 uF reservoir // 1 kOhm load: CH1 reads "
                    + "the ~8.4 V DC rail, CH2 across the diode "
                    + "shows its ~19 Vpk reverse stress";
            if (id == "BRG")
                return "AC into the bridge pack, DC out of P/N "
                    + "into the same reservoir: full-wave "
                    + "rectification (both half-cycles charge "
                    + "the cap) — CH1 across the reservoir, "
                    + "CH2 across the AC input";
            if (id == "ZNR")
                return "12 V through 470 ohm into a 5.1 V zener "
                    + "// 1 kOhm load: VM1 sits on the breakdown "
                    + "plateau (~5.15 V), VM2 across the dropper "
                    + "carries the excess, ammeter in the main "
                    + "rail — raise the input and watch who eats "
                    + "the difference";
            if (id == "LED")
                return "5 V through 220 ohm into a red LED: VM1 "
                    + "across the LED (~2 V class drop, it "
                    + "glows), VM2 across the resistor, ammeter "
                    + "in the main rail reads the diode current";
            if (id == "TVS")
                return "60 V Poisson spikes (25/s) through "
                    + "1 kOhm into a TVS to ground: CH1 catches "
                    + "the stiff ~5 V clamp plateau the spike "
                    + "collapses to, CH2 across the resistor "
                    + "carries the spike current — raise the "
                    + "spike amplitude and watch CH1 barely move";
            if (id == "BJT")
                return "5 V base drive through 10 kOhm saturates "
                    + "the BC547-class NPN: VM1 across the 1 kOhm "
                    + "collector resistor reads ~11.8 V (the "
                    + "collector sits near ground, Vce ~0.2 V), "
                    + "VM2 across the base resistor, ammeter in "
                    + "the collector rail — drop the 5 V source "
                    + "and the switch opens";
            if (id == "SW")
                return "The switch ships CLOSED: 10 V charges "
                    + "the 100 nF cap through 1 kOhm (VM1 across "
                    + "the cap). Flip the switch live — the cap "
                    + "holds its charge while VM2 across the "
                    + "open switch jumps to the full 10 V rail";
            if (id == "POT")
                return "10 V through the 10 kOhm potentiometer "
                    + "(rheostat) into a red LED: drag the pot "
                    + "slider (or its shortcut) and the LED "
                    + "current follows — VM1 across the LED, "
                    + "VM2 across the pot, ammeter in the main "
                    + "rail";
            if (id == "VCAP")
                return "Parallel LC tank (100 mH + variable "
                    + "100 nF, f0 ~ 1.59 kHz) driven at 1.6 kHz "
                    + "through 100 ohm; the coil is lossy "
                    + "(DCR 5 ohm) so it rings up fast — tune "
                    + "the varcap until CH1 peaks near the "
                    + "10 V drive";
            if (id == "NOISE")
                return "WHITE noise (0.3 Vrms, 10 kHz corner) "
                    + "into a 1 kOhm + 100 nF low-pass (fc "
                    + "1.6 kHz): CH2 across the resistor hears "
                    + "the raw hiss, CH1 across the cap is "
                    + "visibly smoothed";
            if (id == "PULSE")
                return "5 V square at 1 kHz into a tau = 1 ms "
                    + "RC integrator: CH1 (cap) slews between "
                    + "the rails without reaching them, CH2 "
                    + "(resistor) spikes at every edge";
            if (id == "INDX")
                return "The same 100 mH in two packages in "
                    + "series on a 100 ohm ballast (10 V DC): "
                    + "THT L6-8-3 (VM1) vs SMD XAL7070 (VM2) — "
                    + "identical inductance, but the "
                    + "turn-scaled winding resistance splits "
                    + "the DC drop ~8:1";
            if (id == "MTR")
                return "10 V across 10 kOhm + 10 kOhm: the "
                    + "voltmeter reads the 5 V midpoint, the "
                    + "series ammeter carries 0.5 mA — now add "
                    + "a scope probe across the lower resistor "
                    + "and watch BOTH readings sag (the probe "
                    + "is a real 1 MOhm load)";
            if (id == "BCB")
                return "BC547 common-emitter DC BIAS point: 10k/10k "
                    + "divider, 1k emitter resistor to the −5 V rail, "
                    + "470 ohm collector load — Vb 5.81 / Ve 5.11 / "
                    + "Vc 7.27 V at Ic 10.1 mA. VM1 across Rc, VM2 "
                    + "across Re, ammeter in the +12 V rail. "
                    + "(Small-signal AC twin: BCE.)";
            if (id == "BCE")
                return "BC547 CE small-signal AMPLIFIER: divider bias "
                    + "(Ic 0.60 mA) with 47 ohm emitter degeneration "
                    + "and a 4.7k collector load; 20 mVpk in at 1 kHz "
                    + "— CH1 (top divider) reads ~19 mVpk, CH2 (10k "
                    + "load) ~0.65 Vpk: gain ≈ −35× inverted. Raise "
                    + "the sine and watch it clip at the rails";
            if (id == "BCC")
                return "BC337 emitter follower DC point: 22k/10k "
                    + "divider, 1k emitter load, collector on +12 V "
                    + "— Vb 3.68 / Ve 2.99 V at Ic ~3 mA. VM1 across "
                    + "Re, VM2 across the top divider, ammeter in "
                    + "the main rail. (AC twin: BCF.)";
            if (id == "BCF")
                return "BC337 emitter follower with AC: same bias "
                    + "family as BCC (Ic 3.04 mA), 20 mVpk in at "
                    + "1 kHz — CH2 follows CH1 at ≈0.99× (no voltage "
                    + "gain, no inversion; the current gain is the "
                    + "point). CH1 across the top divider, CH2 "
                    + "across the 10k load";
            if (id == "BJCB")
                return "2N3904 common-base AMPLIFIER: base pinned at "
                    + "~6 V by a stiff 10k/10k divider, signal "
                    + "injected at the emitter (Ic 1.13 mA), 4.7k "
                    + "collector load — gain ≈ +63× NON-inverting. "
                    + "CH1 across Re is the emitter signal (~50 ohm "
                    + "input impedance — a weak source droops), CH2 "
                    + "across the 10k load";
            if (id == "BDAR")
                return "TIP120 Darlington follower with AC: the "
                    + "compound pair drops ~1.21 V (Ve 2.59 V at "
                    + "Ic 2.58 mA) where a single junction drops "
                    + "0.7 — output follows at ≈0.99× like BCF, but "
                    + "the base draws ~1000× less, so CH1 (top "
                    + "divider) barely sags. CH2 across the 10k load";
            if (id == "PNP")
                return "PNP switch: emitter on the +12 V rail, "
                    + "collector load to ground, base driven from "
                    + "5 V through 10k — hard saturation (Vec ~0.1 V, "
                    + "Ic ≈ −22 mA in into-C convention). VM1 across "
                    + "Rc, VM2 across the transistor, ammeter in "
                    + "the emitter rail. Drop the 5 V source and "
                    + "the switch opens";
            if (id == "MCS")
                return "2N7000 common-source DC point: gate at 4 V "
                    + "through 1k, 100 ohm drain load to +10 V, "
                    + "source grounded — Id ≈ 47 mA, Vd ≈ 5.3 V "
                    + "mid-swing. VM1 across Rd, VM2 across Rg, "
                    + "ammeter in the drain rail. (Small-signal "
                    + "AC twin: MCSA.)";
            if (id == "MCSA")
                return "2N7000 CS small-signal AMPLIFIER: 33k/10k "
                    + "gate divider (Id 3.63 mA, Vd 6.37 V), 1k "
                    + "drain load to +10 V, 10 mVpk in at 1 kHz — "
                    + "CH2 (10k load) reads ~0.21 Vpk: gain ≈ −21× "
                    + "inverted. CH1 across the top gate divider. "
                    + "Push the amplitude until the drain clips at "
                    + "the +10 V rail";
            if (id == "MCD")
                return "IRFZ44N common-drain DC point: drain on "
                    + "+12 V, gate at 8 V through 10k, 470 ohm "
                    + "source load — Vs ≈ 5.0 V, Id ≈ 10.5 mA "
                    + "(quietly just above threshold). VM1 across "
                    + "Rs, VM2 across the transistor, ammeter in "
                    + "the drain rail. (AC twin: MCDA.)";
            if (id == "MCDA")
                return "IRFZ44N source follower with AC: gate "
                    + "divider at 8.03 V (Id 10.8 mA, Vs 5.09 V — "
                    + "the MCD point), 20 mVpk in at 1 kHz — CH2 "
                    + "follows CH1 (top divider) at ≈0.99×, no "
                    + "inversion, and the gate draws no current "
                    + "so the source sees only the coupling cap";
            if (id == "MCG")
                return "2N7000 common-gate DC point: gate grounded, "
                    + "source fed from −5 V through 10k (Vgs ≈ "
                    + "Vth), drain load 1k to +10 V — Id ≈ 0.28 mA, "
                    + "Vs ≈ −2.2 V, Vd ≈ 9.7 V. VM1 across Rd, VM2 "
                    + "across Rs, ammeter in the drain rail. "
                    + "(AC twin below biases the gate up and "
                    + "drives the source: MCGA.)";
            if (id == "MCGA")
                return "2N7000 common-gate AMPLIFIER: gate pinned "
                    + "at ~3.1 V by a 22k/10k divider, signal at "
                    + "the SOURCE through 100 uF (Id 3.41 mA), 1k "
                    + "drain load — gain ≈ +20× NON-inverting. "
                    + "CH1 across Rs is the source signal (input "
                    + "impedance a few tens of ohms), CH2 across "
                    + "the 10k load";
            if (id == "PMOS")
                return "AO3401 high-side common-source DC point: "
                    + "source on +12 V, 47 ohm drain load, gate "
                    + "biased at 10.9 V by a 10k/100k divider — "
                    + "V(Rd) 8.50 V, Id −181 mA in saturation "
                    + "(Vsd 3.46 V). VM1 across Rd, VM2 across the "
                    + "top divider, ammeter in the +12 V rail. "
                    + "(AC twin: PMOSA.)";
            if (id == "PMOSA")
                return "AO3401 PMOS small-signal AMPLIFIER: the "
                    + "PMOS bias network (Id −171 mA saturated) "
                    + "with 5 mVpk AC coupled into the gate and "
                    + "out of the drain into 1k at 1 kHz — gain "
                    + "≈ −67× inverted (~0.33 Vpk out). CH1 across "
                    + "the top divider (input), CH2 across the 1k "
                    + "load. The 47 ohm drain resistor runs ~1.4 W";
            if (id == "IGB")
                return "IRGB20B60PD1 IGBT switch: 24 V through "
                    + "1.8 ohm, gate at 15 V through 100 ohm — the "
                    + "datasheet VCE(on) point (Ic ~12.2 A, "
                    + "VCE ~2.06 V). VM1 across the load, VM2 "
                    + "across C-E, ammeter in the collector "
                    + "rail. Drop the gate source under ~4 V "
                    + "and the channel pinches off";
            if (id == "TRI")
                return "BTA16-600B TRIAC latch: 24 V / 24 ohm "
                    + "(~1 A), gate at -5 V through 100 ohm "
                    + "(quadrant I, |Ig| ~36 mA). It fires and "
                    + "LATCHES — set the -5 V source to 0 and it "
                    + "keeps conducting; only dropping the main "
                    + "current turns it off. VM1 across the "
                    + "load, VM2 across MT2-MT1, ammeter in the "
                    + "main rail";
            if (id == "DIA")
                return "DB3 DIAC relaxation oscillator: 48 V "
                    + "charges 1 uF through 220k to the ~32 V "
                    + "breakover, the DIAC fires and dumps the "
                    + "cap through the LED + 330 ohm ballast, "
                    + "repeat. CH1 across the cap (the sawtooth), "
                    + "CH2 across the LED (the flash)";
            if (id == "OPA")
                return "uA741 VOLTAGE FOLLOWER on +-15 V rails: the "
                    + "2 V + 1 Vpk input at the non-inverting pin comes "
                    + "straight out (gain ~1.0000, GBW 1 MHz). CH1 across "
                    + "the input source, CH2 across the output. The v+ / "
                    + "v- pins are REAL — short the rails and the output "
                    + "collapses to the negative rail. (Round-67: named "
                    + "grounds — every return ends at its own GND symbol.)";
            if (id == "OPB")
                return "LM358 NON-INVERTING AMPLIFIER x11 on a single "
                    + "+12 V rail: 100 mVpk in, ~1.1 Vpk out, the v- pin "
                    + "tied to GND (inputs swing to ground on this part). "
                    + "CH1 across the input, CH2 across the output. "
                    + "Output saturates ~1.5 V below the +12 V rail";
            if (id == "OPF")
                return "OP07C PRECISION FOLLOWER on +-15 V: 1.5 V + "
                    + "0.5 Vpk in comes straight out — the 75 uV Vos "
                    + "is why this part exists (the 741 in OPA sits "
                    + "~2 mV off). CH1 across the input, CH2 across "
                    + "the output. (Round-69.)";
            if (id == "OPG")
                return "MCP6001 RAIL-TO-RAIL FOLLOWER on a single "
                    + "+5 V rail: the input swings 2..3 V (2.5 V + "
                    + "0.5 Vpk) and the output follows to within "
                    + "50 mV of either rail at 100 uA quiescent. "
                    + "CH1 across the input, CH2 across the output. "
                    + "(Round-69.)";
            if (id == "OPH")
                return "LM339 OPEN-COLLECTOR COMPARATOR: the sine "
                    + "input (2.5 V +- 1.5 V at 100 Hz) crosses the "
                    + "2.5 V reference twice a cycle; the output "
                    + "can only SINK — a 10k pull-up to +5 V makes "
                    + "the high state and the LED branch (out -> "
                    + "LED -> 330 ohm -> GND) lights on the low "
                    + "half. CH1 across the input, CH2 across the "
                    + "output. (Round-69.)";
            if (id == "XFA")
                return "EI48 5 VA TRANSFORMER: 230 Vrms (325 Vpk, "
                    + "50 Hz) on the primary, ~16 Vpk on the "
                    + "secondary into 12 ohm — the voltage sags "
                    + "under load through the winding resistances "
                    + "and the 91 mH leakage. CH1 across the "
                    + "primary, CH2 across the load. The secondary "
                    + "floats on its own SGND — galvanically "
                    + "isolated from the primary ground. Overdrive "
                    + "the source past ~400 Vrms and the "
                    + "insulation punctures. (Round-69.)";
            if (id == "FXB")
                return "EE16 PULSE TRANSFORMER 1:1: a 10 kHz "
                    + "+/-12 V square drives the primary through "
                    + "10 ohm; the secondary diode charges "
                    + "100 uF to ~12 V for the 1k load. The "
                    + "secondary floats on its own SGND, isolated "
                    + "from the primary ground. Mind "
                    + "the volt-second budget — too long a pulse "
                    + "saturates the EE16 and the primary current "
                    + "explodes. CH1 across the drive, CH2 across "
                    + "the reservoir. (Round-69.)";
            if (id == "R5V")
                return "LM7805 5 V LINEAR REGULATOR on a 12 V rail "
                    + "into 24 ohm (0.21 A): the pass device drops "
                    + "7 V as heat (~1.5 W; the TO-220 junction law "
                    + "runs near 100 C) and holds 5.0 V. Drag the "
                    + "source below ~6.8 V and VM1 falls out of "
                    + "regulation through the dropout knee; short "
                    + "the load (try 1 ohm) and the current folds "
                    + "back toward the 0.23 A floor. AM1 reads the "
                    + "input (load + Iq), AM2 the load. (Round-71.)";
            if (id == "R12V")
                return "LM7812 12 V LINEAR REGULATOR on an 18 V rail "
                    + "into 47 ohm (0.26 A, ~1.5 W of pass heat). "
                    + "Same silicon family as the 7805: 2 V-class "
                    + "dropout, foldback current limit, thermal "
                    + "shutdown with restart hysteresis at 150 C — "
                    + "starve it slowly (2.2 ohm) and watch the "
                    + "output cycle as the junction trips and "
                    + "cools. (Round-71.)";
            if (id == "RLDO")
                return "LM1117-3.3 LOW-DROPOUT REGULATOR: 5 V in, "
                    + "3.3 V out at 0.33 A (10 ohm). Only ~1.1 V of "
                    + "dropout — drag the source toward 4.4 V and "
                    + "the output starts following the input down "
                    + "the knee. The SOT-223 junction (62 C/W) "
                    + "runs warm; push the load toward 3 ohm and "
                    + "thermal shutdown cycles the rail. (Round-71.)";
            if (id == "RADJ")
                return "LM317 ADJUSTABLE REGULATOR: 240 ohm OUT-ADJ "
                    + "and 1.5k ADJ-GND set 1.25*(1+1500/240) = "
                    + "9.1 V from a 15 V rail; the 50 uA adjust "
                    + "current adds its I*R2 term like the real "
                    + "part. Change R2 and the rail follows the "
                    + "floating-reference law. Starve the divider "
                    + "(no load at all) and the output creeps up — "
                    + "the 3.5 mA minimum-load physics. (Round-71.)";
            if (id == "RBUCK")
                return "LM2596-5.0 SWITCHING BUCK: 12 V in, "
                    + "5 V out at 1 A (5 ohm) through a 47 uH "
                    + "inductor with a 1N5822 catch Schottky — "
                    + "the datasheet Fig 9-10 bench. The SW pin "
                    + "pulses 0 to ~11 V at 150 kHz (scope it: "
                    + "VM1 across the output reads the calm "
                    + "5.0 V rail, AM2 the load, AM1 the pulsed "
                    + "input draw). Drag VIN below ~7 V and the "
                    + "output falls through dropout; swap the "
                    + "load toward 1 ohm and the 4.5 A peak "
                    + "limit folds the frequency back. The "
                    + "ON/OFF pin is left open, which TI defines "
                    + "as ON — wire it to a logic high (1.3 V+) "
                    + "to shut the converter down. (Round-72.)";
            if (id == "R2576")
                return "TI LM2576 SIMPLE SWITCHER buck: 12 V in, "
                    + "5 V out at 1 A (5 ohm) through 68 uH with a "
                    + "1N5822 catch Schottky — the 52 kHz sibling "
                    + "of the LM2596 bench (RBUCK); the ON/OFF pin "
                    + "is left open, which TI defines as ON. The "
                    + "switching stamp is family-generic: "
                    + "different fsw and defaults, same law. "
                    + "(Round-74.)";
            if (id == "R317I")
                return "LM317 CONSTANT-CURRENT SOURCE: the load "
                    + "hangs OUT-ADJ and a 1.25 ohm sense resistor "
                    + "ADJ-GND sets I = 1.25/R + Iadj = ~1.0 A — "
                    + "the classic battery-charger topology (the "
                    + "4.7 ohm load stands in for the cell). Raise "
                    + "the load toward 10 ohm and OUT hits the "
                    + "compliance ceiling (VIN minus dropout) and "
                    + "the current folds; raise VIN toward 24 V "
                    + "instead and the pass device eats the "
                    + "difference as heat toward thermal "
                    + "shutdown. VM1 reads the compliance "
                    + "voltage. (Round-74.)";
            if (id == "R15V")
                return "LM7815 15 V LINEAR REGULATOR: 18 V in, "
                    + "15 V out into 47 ohm (0.32 A, ~1 W of pass "
                    + "heat) — the fixed-linear bench at a rail "
                    + "the catalog did not have before "
                    + "Round-74. (Round-74.)";
            if (id == "RBOOST")
                return "MT3608 BOOST: 5 V in, 12 V out at "
                    + "0.5 A (24 ohm) — 10 uH from VIN to SW, "
                    + "1N5822 catch diode SW-OUT, 22.8k/1.2k "
                    + "divider on the 0.6 V FB pin, 47 uF in / "
                    + "470 uF out, 24 ohm load. The slowest "
                    + "regulation bench (1.2 MHz switch forces "
                    + "~35 ns steps); drag VIN up toward 12 V "
                    + "and watch the duty fall to zero as the "
                    + "input passes straight through L+diode, "
                    + "and the current limit fold the frequency "
                    + "back into a short. (Round-74.)";
            if (id == "RFLY")
                return "ISOLATED AC-DC FLYBACK MODULE: 230 VAC "
                    + "mains (SINE 325 Vpk / 50 Hz) into the "
                    + "HLK-PM12-class module, regulated 12 V at "
                    + "1 A into 12 ohm on the floating output "
                    + "pair. The input ammeter shows the "
                    + "constant-power draw breathing with the "
                    + "line cycle; VM1 reads the calm 12 V rail. "
                    + "Feed it from below ~85 VAC (try "
                    + "SINE(0 100 50)) and the module refuses to "
                    + "start; push past ~430 Vpk and the input "
                    + "punctures. (Round-75.)";
            if (id == "RFLYC")
                return "UC3843 FLYBACK, CONTROLLER LEVEL: "
                    + "230 VAC -> bridge -> 47 uF bulk -> "
                    + "UC3843 + IRF540-class NMOS + 220 uH "
                    + "8:1 transformer -> 1N5822 -> regulated "
                    + "12 V / 1 A. The CS pin watches the 0.47 "
                    + "ohm source sense resistor (0.9 V peak "
                    + "limit, ~1.9 A); shorten the load toward "
                    + "a short and watch the frequency fold "
                    + "back. The transformer is the generic "
                    + "part re-fielded for flyback duty (Lm "
                    + "220 uH, ratio 1:8) — retune its fields "
                    + "in Properties to taste. The FB divider "
                    + "wires straight across the barrier for "
                    + "the bench; production boards use an "
                    + "optocoupler. (Round-76.)";
            if (id == "FUS")
                return "T1A SLOW-BLOW FUSE on a 24 V rail into "
                    + "4 ohm (6 A = 6x In): the element heats on "
                    + "I^2 and melts open in about a second — "
                    + "watch VM1 collapse and the ammeter fall "
                    + "to zero. Swap in the F1A fast fuse (or "
                    + "raise the rail) and it clears in tens of "
                    + "milliseconds. (Round-69.)";
            if (id == "LMP")
                return "Incandescent 12 V/21 W lamp on 6 V: a "
                    + "~14x switch-on surge settling to ~1.2 A / "
                    + "~7.2 W with glow ~0.34. VM1 across the "
                    + "filament, ammeter in the main rail (watch "
                    + "the ~14x cold surge). Set the source to "
                    + "30 V and watch it melt open";
            if (id == "KREL")
                return "RELAY BENCH (R83): the 4-pin tact feeds the "
                    + "2N3904 driver, the driver sinks the SRD-05VDC "
                    + "coil (~71 mA through 70 ohm — the L/R pull-in "
                    + "transient and the 53.6 mA pull-in / 7.1 mA "
                    + "drop-out hysteresis are the real physics), the "
                    + "1N4148 catches the opening spike, and the Form C "
                    + "contact switches the 12 V lamp (1.75 A warm). "
                    + "Press the tact: the coil charges, the armature "
                    + "pulls in at ~53 mA, the contact bounces ~5 ms, "
                    + "the lamp lights. Release: the coil decays to the "
                    + "drop-out floor and the contact opens. VM1 reads "
                    + "the contact, AM2 the switched current";
            if (id == "RTRIM")
                return "MULTITURN TRIMMER (R83): 12 V across the 10k "
                    + "3-terminal track (a-w-b) with a 10k load and "
                    + "VM1 on the wiper. Drag the wiper slider in "
                    + "Properties live — a→w carries PotPosition of "
                    + "the track, w→b the rest; the divider retunes "
                    + "mid-run like a real 3296 trimmer";
            if (id == "R340")
                return "MC34063 BUCK (R83): 12 V in, ~5 V out at 0.5 A "
                    + "(10 ohm) through the 100 uH ferrite drum with a "
                    + "1N5822 catch Schottky and the 15k/5.1k FB "
                    + "divider on the 1.25 V reference. The IPK pin is "
                    + "left open — the 1.5 A peak limit folds back "
                    + "internally; watch the 40 kHz switching ripple "
                    + "on VM1 and the inductor's soft saturation margin";
            if (id == "R257A")
                return "LM2576-ADJ ADJUSTABLE BUCK (R83): the 52 kHz "
                    + "family at 12 V in with the FB divider (8.2k/2.74k "
                    + "on the 1.23 V reference) setting ~4.9 V into 5 "
                    + "ohm — the SAME switching law as R2576 with the "
                    + "rail set by the divider instead of the internal "
                    + "tap. Retune either resistor live and the loop "
                    + "walks to the new rail";
            return "1 kΩ + 100 nF at 1.6 kHz (f_c ≈ 1.59 kHz) — the "
                + "classic RC low-pass; CH1 across the cap, CH2 "
                + "across the resistor (∝ branch current)";
        }

        /// <summary>Round-86: every example source ships current-
        /// limited (real supplies limit; the unlimited ideal let
        /// switch-on inrush cook bridges and exaggerate meter spikes).
        /// The generic preset is 5 A; FUS and the IGB datasheet bench
        /// carry their required 10 A and 15 A ceilings. Self-tests
        /// build their own ideal sources, so this shapes live benches
        /// only.</summary>
        private static void PresetSourceLimits(SchematicSheet sheet, string id)
        {
            if (sheet == null) return;
            for (int i = 0; i < sheet.Components.Count; i++)
            {
                SchematicComponent c = sheet.Components[i];
                if (c == null) continue;
                if (c.PartId == "vsource" || c.PartId == "isource"
                    || c.PartId == "pulse")
                {
                    c.SourceCurrentLimited = true;
                    // FUS needs 6 A by design; the IGB datasheet bench
                    // operates at 12.19 A, so its 5 A generic preset would
                    // fold the supply back before the part reaches the
                    // documented operating point.  Keep CC protection on
                    // every example, with the bench-specific ceiling.
                    c.SourceCurrentLimitA = id == "FUS" ? 10.0
                        : id == "IGB" ? 15.0 : 5.0;
                }
            }
        }

        /// <summary>Populate a fresh sheet with the example circuit.</summary>
        public static void Populate(string id, SchematicSheet sheet)
        {
            PopulateCore(id, sheet);
            PresetSourceLimits(sheet, id);
        }

        private static void PopulateCore(string id, SchematicSheet sheet)
        {
            if (sheet == null) return;
            if (id == "RL") { BuildRl(sheet); return; }
            if (id == "RCL") { BuildRcl(sheet); return; }
            if (id == "SP") { BuildSp(sheet); return; }
            if (id == "DREC") { BuildDrec(sheet); return; }
            if (id == "BRG") { BuildBrg(sheet); return; }
            if (id == "ZNR") { BuildZnr(sheet); return; }
            if (id == "LED") { BuildLed(sheet); return; }
            if (id == "TVS") { BuildTvs(sheet); return; }
            if (id == "BJT") { BuildBjt(sheet); return; }
            if (id == "SW") { BuildSw(sheet); return; }
            if (id == "POT") { BuildPot(sheet); return; }
            if (id == "VCAP") { BuildVcap(sheet); return; }
            if (id == "NOISE") { BuildNoise(sheet); return; }
            if (id == "PULSE") { BuildPulse(sheet); return; }
            if (id == "INDX") { BuildIndx(sheet); return; }
            if (id == "MTR") { BuildMtr(sheet); return; }
            if (id == "BCB") { BuildBcb(sheet); return; }
            if (id == "BCE") { BuildBce(sheet); return; }
            if (id == "BCC") { BuildBcc(sheet); return; }
            if (id == "BCF") { BuildBcf(sheet); return; }
            if (id == "BJCB") { BuildBjcb(sheet); return; }
            if (id == "BDAR") { BuildBdar(sheet); return; }
            if (id == "PNP") { BuildPnp(sheet); return; }
            if (id == "MCS") { BuildMcs(sheet); return; }
            if (id == "MCSA") { BuildMcsa(sheet); return; }
            if (id == "MCD") { BuildMcd(sheet); return; }
            if (id == "MCDA") { BuildMcda(sheet); return; }
            if (id == "MCG") { BuildMcg(sheet); return; }
            if (id == "MCGA") { BuildMcga(sheet); return; }
            if (id == "PMOS") { BuildPmos(sheet); return; }
            if (id == "PMOSA") { BuildPmosa(sheet); return; }
            if (id == "IGB") { BuildIgb(sheet); return; }
            if (id == "TRI") { BuildTri(sheet); return; }
            if (id == "DIA") { BuildDia(sheet); return; }
            if (id == "LMP") { BuildLmp(sheet); return; }
            if (id == "OPA") { BuildOpa(sheet); return; }
            if (id == "OPB") { BuildOpb(sheet); return; }
            if (id == "OPF") { BuildOpf(sheet); return; }
            if (id == "OPG") { BuildOpg(sheet); return; }
            if (id == "OPH") { BuildOph(sheet); return; }
            if (id == "XFA") { BuildXfa(sheet); return; }
            if (id == "FXB") { BuildFxb(sheet); return; }
            if (id == "FUS") { BuildFus(sheet); return; }
            if (id == "R5V") { BuildRegFixed(sheet, "lm7805", "12", "24", 10.0); return; }
            if (id == "R12V") { BuildRegFixed(sheet, "lm7812", "18", "47", 10.0); return; }
            if (id == "RLDO") { BuildRegFixed(sheet, "lm1117-3.3", "5", "10", 5.0); return; }
            if (id == "RADJ") { BuildRegAdj(sheet); return; }
            if (id == "RBUCK") { BuildBuck(sheet, "lm2596-5.0", "47u"); return; }
            if (id == "R2576") { BuildBuck(sheet, "lm2576-5.0", "68u"); return; }
            if (id == "R317I") { BuildLm317Current(sheet); return; }
            if (id == "R15V") { BuildRegFixed(sheet, "lm7815", "18", "47", 10.0); return; }
            if (id == "RBOOST") { BuildBoost(sheet); return; }
            if (id == "RFLY") { BuildFlyback(sheet); return; }
            if (id == "RFLYC") { BuildFlybackCtrl(sheet); return; }
            if (id == "KREL") { BuildKrel(sheet); return; }
            if (id == "RTRIM") { BuildRtrim(sheet); return; }
            if (id == "R340") { BuildR340(sheet); return; }
            if (id == "R257A") { BuildR257adj(sheet); return; }
            BuildRc(sheet);
        }

        /// <summary>RC: V1 → R1 → C1 → GND along the rails. CH1
        /// across the cap (the low-pass output), CH2 across the
        /// resistor (branch current). 7 parts, 8 wires.</summary>
        private static void BuildRc(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent c1 = sheet.AddComponent("cap", 40, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 43, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 40, -26);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 20, -26);
            Source(v1, "1600");
            r1.Value = "1k";
            c1.Value = "100n";

            Wire(sheet, v1, "pos", r1, "1", 0, -14);   // top rail out
            Wire(sheet, r1, "2", c1, "1");            // chain
            Wire(sheet, c1, "2", g2, "g");            // right drop to its own GND (round-67)
            Wire(sheet, v1, "neg", g1, "g");          // return leg
            StubP(sheet, ch1, "1", c1, "1");          // CH1 across the cap
            StubP(sheet, ch1, "2", c1, "2");
            StubP(sheet, ch2, "1", r1, "1");          // CH2 across the resistor
            StubP(sheet, ch2, "2", r1, "2");
        }

        /// <summary>RL: the same rails with L1 in the capacitor's
        /// place — CH1 across the inductor, CH2 across the
        /// resistor. 7 parts, 8 wires.</summary>
        private static void BuildRl(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent l1 = sheet.AddComponent("ind", 40, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 43, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 40, -26);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 20, -26);
            Source(v1, "1600");
            r1.Value = "1k";
            l1.Value = "100m";

            Wire(sheet, v1, "pos", r1, "1", 0, -14);
            Wire(sheet, r1, "2", l1, "1");
            Wire(sheet, l1, "2", g2, "g");            // own GND (round-67)
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, ch1, "1", l1, "1");
            StubP(sheet, ch1, "2", l1, "2");
            StubP(sheet, ch2, "1", r1, "1");
            StubP(sheet, ch2, "2", r1, "2");
        }

        /// <summary>RCL: V1 → R1 → C1 → L1 → GND in series along
        /// the top rail (each part its own cell, each junction a
        /// short horizontal wire). CH1 across the capacitor, CH2
        /// across the inductor, CH3 across the resistor (the
        /// branch current). 9 parts, 11 wires.</summary>
        private static void BuildRcl(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent c1 = sheet.AddComponent("cap", 40, -14);
            SchematicComponent l1 = sheet.AddComponent("ind", 60, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 63, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 40, -26);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 60, -26);
            SchematicComponent ch3 = sheet.AddComponent("ch3", 20, -26);
            Source(v1, "1600");
            r1.Value = "470";
            c1.Value = "100n";
            l1.Value = "100m";

            Wire(sheet, v1, "pos", r1, "1", 0, -14);
            Wire(sheet, r1, "2", c1, "1");
            Wire(sheet, c1, "2", l1, "1");
            Wire(sheet, l1, "2", g2, "g");
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, ch1, "1", c1, "1");
            StubP(sheet, ch1, "2", c1, "2");
            StubP(sheet, ch2, "1", l1, "1");
            StubP(sheet, ch2, "2", l1, "2");
            StubP(sheet, ch3, "1", r1, "1");
            StubP(sheet, ch3, "2", r1, "2");
        }

        /// <summary>SP (round-62): the owner's bench test — one
        /// sine source straight into CH1. 1 Vpk at 100 kHz behind
        /// a real 50 Ω generator impedance; CH1 (1 MΩ // 10 pF x1
        /// loading, its own ground clip to the source's return)
        /// reads the terminals. The frequency slider window opens
        /// at the example's own 100 kHz so the sweep the owner
        /// runs (100 kHz → 800 kHz+) starts where the sheet
        /// starts. 4 parts, 3 wires.</summary>
        private static void BuildSp(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 29, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 26, -14);
            v1.Value = "SINE(0 1 100000)";
            v1.SourceNoise = 0.0;
            v1.SourceRipple = 0.0;
            v1.SourceRpOhm = 50.0;   // a function generator, honestly
            v1.SourceRnOhm = 0.0;
            v1.SourceVarFreqHz = 100000.0;

            Wire(sheet, v1, "pos", ch1, "1", 0, -14);  // top rail to the tip
            Wire(sheet, ch1, "2", g2, "g");            // clip to its own GND (round-67)
            Wire(sheet, v1, "neg", g1, "g");           // source return
        }

        /// <summary>Clean DC rail (no ripple, no noise).</summary>
        private static void Dc(SchematicComponent v1, string volts)
        {
            v1.Value = volts;
            v1.SourceNoise = 0.0;
            v1.SourceRipple = 0.0;
        }

        /// <summary>DREC (round-64): half-wave rectifier — sine
        /// through a 10 ohm inrush limiter and a standard diode
        /// into a 100 uF electrolytic reservoir with a 1 kOhm
        /// load. CH1 across the reservoir (the DC rail), CH2
        /// across the diode (forward drops vs ~19 Vpk reverse).
        /// 10 parts.</summary>
        private static void BuildDrec(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent rin = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent d1 = sheet.AddComponent("diode", 40, -14);
            SchematicComponent c1 = sheet.AddComponent("cap-pol", 56, -6);
            c1.Rotation = 90;    // vertical reservoir: + up, - down
            SchematicComponent rl = sheet.AddComponent("resistor", 76, -6);
            rl.Rotation = 90;    // vertical shunt beside it
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 56, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 76, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 44, -6);
            ch1.Rotation = 90;   // turned to face the vertical reservoir
            SchematicComponent ch2 = sheet.AddComponent("ch2", 40, -26);
            Source(v1, "1000");
            rin.Value = "10";
            rin.RatedPowerW = 5.0;
            c1.Value = "100u";
            rl.Value = "1k";
            rl.RatedPowerW = 2.0;

            Wire(sheet, v1, "pos", rin, "1", 0, -14);
            Wire(sheet, rin, "2", d1, "a");
            Wire(sheet, d1, "k", c1, "1", 56, -14);
            Wire(sheet, c1, "2", g2, "g");
            Wire(sheet, v1, "neg", g1, "g");
            Wire(sheet, rl, "1", c1, "1");
            Wire(sheet, rl, "2", g3, "g");
            StubP(sheet, ch1, "1", c1, "1");   // CH1 across the reservoir
            StubP(sheet, ch1, "2", c1, "2");
            StubP(sheet, ch2, "1", d1, "a");   // CH2 across the diode
            StubP(sheet, ch2, "2", d1, "k");
        }

        /// <summary>BRG (round-64): bridge rectifier — AC into
        /// AC1/AC2, DC out of P/N into the same reservoir/load.
        /// CH1 across the reservoir, CH2 across the AC input.
        /// 9 parts.</summary>
        private static void BuildBrg(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent brg = sheet.AddComponent("d-bridge", 36, -6);
            SchematicComponent c1 = sheet.AddComponent("cap-pol", 56, -6);
            c1.Rotation = 270;   // vertical reservoir: "1" (+) down to P
            SchematicComponent rl = sheet.AddComponent("resistor", 76, -6);
            rl.Rotation = 270;   // vertical shunt beside it ("1" down)
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 48, 0);
            SchematicComponent g3 = sheet.AddComponent("gnd", 120, -12);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 44, -6);
            ch1.Rotation = 270;  // tip ("1") down onto the P net
            SchematicComponent ch2 = sheet.AddComponent("ch2", 48, -32);
            Source(v1, "1000");
            c1.Value = "100u";
            rl.Value = "1k";
            rl.RatedPowerW = 2.0;

            WireM(sheet, v1, "pos", brg, "AC1", 3, -6);
            WireM(sheet, brg, "AC2", g2, "g", 39, -3, 42, 0);
            WireM(sheet, brg, "P", c1, "1", 44, 5, 51, 5, 56, 0);
            WireM(sheet, brg, "N", c1, "2", 38, -11, 54, -11);
            Wire(sheet, c1, "1", rl, "1");
            Wire(sheet, c1, "2", rl, "2");
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, ch1, "1", c1, "1");
            StubP(sheet, ch1, "2", c1, "2");
            WireM(sheet, ch2, "1", brg, "AC1", 33, -20);
            WireM(sheet, ch2, "2", g3, "g", 71, -12);   // R85: drops past the bridge flank instead of crossing the AC lane
        }

        /// <summary>ZNR (round-64): zener regulator — 12 V
        /// through 470 ohm into the 5.1 V zener (breakdown,
        /// cathode up) paralleled by a 1 kOhm load. VM1 across
        /// the zener, VM2 across the dropper. Ammeter in the main rail. 10 parts.</summary>
        private static void BuildZnr(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent dz = sheet.AddComponent("d-zener", 40, 0);
            dz.Rotation = 270;   // cathode up, anode down (vertical shunt)
            SchematicComponent rl = sheet.AddComponent("resistor", 64, 0);
            rl.Rotation = 90;    // vertical shunt beside the zener
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 40, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 64, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 52, 0);
            vm1.Rotation = 270;   // probe turned to face the vertical zener
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 20, -26);
            Dc(v1, "12");
            r1.Value = "470";
            r1.RatedPowerW = 2.0;
            rl.Value = "1k";
            rl.RatedPowerW = 1.0;

            Wire(sheet, v1, "pos", am1, "1");
            Wire(sheet, am1, "2", r1, "1", 0, -14);
            Wire(sheet, r1, "2", dz, "K", 40, -14);
            Wire(sheet, dz, "A", g2, "g");
            WireM(sheet, rl, "1", dz, "K", 64, -14, 40, -14);
            Wire(sheet, rl, "2", g3, "g");
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, vm1, "2", dz, "K");
            StubP(sheet, vm1, "1", dz, "A");
            StubP(sheet, vm2, "1", r1, "1");
            StubP(sheet, vm2, "2", r1, "2");
        }

        /// <summary>LED (round-64): 5 V through 220 ohm into a
        /// red LED. VM1 across the LED, VM2 across the resistor. Ammeter in the main rail.
        /// 8 parts.</summary>
        private static void BuildLed(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent d1 = sheet.AddComponent("d-led-red", 40, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 43, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 40, -26);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 20, -26);
            Dc(v1, "5");
            r1.Value = "220";
            r1.RatedPowerW = 1.0;

            Wire(sheet, v1, "pos", am1, "1");
            Wire(sheet, am1, "2", r1, "1", 0, -14);
            Wire(sheet, r1, "2", d1, "A");
            Wire(sheet, d1, "K", g2, "g");
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, vm1, "1", d1, "A");
            StubP(sheet, vm1, "2", d1, "K");
            StubP(sheet, vm2, "1", r1, "1");
            StubP(sheet, vm2, "2", r1, "2");
        }

        /// <summary>TVS (round-64): 60 V Poisson spikes through
        /// 1 kOhm into a TVS clamp to ground. CH1 across the
        /// TVS (the clamp plateau), CH2 across the series
        /// resistor (the spike current). 7 parts.</summary>
        private static void BuildTvs(SchematicSheet sheet)
        {
            SchematicComponent pg = sheet.AddComponent("pulse", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent tv = sheet.AddComponent("d-tvs", 40, 0);
            tv.Rotation = 270;   // cathode up, anode down (vertical shunt)
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 40, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 54, 0);
            ch1.Rotation = 270;
            SchematicComponent ch2 = sheet.AddComponent("ch2", 20, -26);
            pg.Value = "SPIKES(60 25 0.5m)";
            pg.SourceNoise = 0.0;
            pg.SourceRipple = 0.0;
            r1.Value = "1k";
            r1.RatedPowerW = 5.0;

            Wire(sheet, pg, "pos", r1, "1", 0, -14);
            Wire(sheet, r1, "2", tv, "K", 40, -14);
            Wire(sheet, tv, "A", g2, "g");
            Wire(sheet, pg, "neg", g1, "g");
            StubP(sheet, ch1, "2", tv, "K");
            StubP(sheet, ch1, "1", tv, "A");
            StubP(sheet, ch2, "1", r1, "1");
            StubP(sheet, ch2, "2", r1, "2");
        }

        /// <summary>BJT (round-64): NPN saturated switch — 12 V
        /// collector rail through 1 kOhm, 5 V base drive through
        /// 10 kOhm, emitter grounded. VM1 across the collector
        /// resistor, VM2 across the base resistor. Ammeter in the main rail. 11 parts.</summary>
        private static void BuildBjt(SchematicSheet sheet)
        {
            SchematicComponent vcc = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent vbb = sheet.AddComponent("vsource", 4, 10);
            SchematicComponent rc = sheet.AddComponent("resistor", 16, -14);
            SchematicComponent rb = sheet.AddComponent("resistor", 16, 0);
            SchematicComponent q1 = sheet.AddComponent("npn", 32, -8);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 35, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 4, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 16, -24);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 16, 10);
            Dc(vcc, "12");
            Dc(vbb, "5");
            rc.Value = "1k";
            rc.RatedPowerW = 2.0;
            rb.Value = "10k";
            rb.RatedPowerW = 1.0;

            Wire(sheet, vcc, "pos", am1, "1");
            Wire(sheet, am1, "2", rc, "1", 0, -14);
            Wire(sheet, rc, "2", q1, "c", 35, -14);
            Wire(sheet, q1, "e", g2, "g");
            Wire(sheet, rb, "2", q1, "b", 29, 0);
            Wire(sheet, vbb, "pos", rb, "1", 4, 0);
            Wire(sheet, vbb, "neg", g3, "g");
            Wire(sheet, vcc, "neg", g1, "g");
            StubP(sheet, vm1, "1", rc, "1");
            StubP(sheet, vm1, "2", rc, "2");
            StubP(sheet, vm2, "1", rb, "1");
            StubP(sheet, vm2, "2", rb, "2");
        }

        /// <summary>BCB (round-65): BC547 common-emitter stage —
        /// 10k/10k divider bias, 1k emitter resistor to the −5 V
        /// rail, 470 collector load. The analytic point (engine
        /// laws): Vb 5.81, Ve 5.11, Vc 7.27, Ic 10.1 mA. VM1
        /// across Rc, VM2 across Re. Ammeter in the main rail. 13 parts.</summary>
        private static void BuildBcb(SchematicSheet sheet)
        {
            SchematicComponent vcc = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent vee = sheet.AddComponent("vsource", 32, 20);
            SchematicComponent rc = sheet.AddComponent("resistor", 16, -14);
            SchematicComponent r1 = sheet.AddComponent("resistor", 16, -6);
            r1.Rotation = 90;    // divider column, vertical
            SchematicComponent r2 = sheet.AddComponent("resistor", 16, 2);
            r2.Rotation = 270;
            SchematicComponent q1 = sheet.AddComponent("q-bc547", 32, -8);
            SchematicComponent re = sheet.AddComponent("resistor", 35, 6);
            re.Rotation = 270;    // emitter drop, vertical
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 16, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 38, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 16, -24);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 47, 6);
            vm2.Rotation = 270;
            Dc(vcc, "12");
            Dc(vee, "-5");
            rc.Value = "470";
            rc.RatedPowerW = 1.0;
            r1.Value = "10k";
            r1.RatedPowerW = 0.5;
            r2.Value = "10k";
            r2.RatedPowerW = 0.5;
            re.Value = "1k";
            re.RatedPowerW = 0.5;

            Wire(sheet, vcc, "pos", am1, "1");
            Wire(sheet, am1, "2", rc, "1", 0, -14);
            WireM(sheet, am1, "1", r1, "1", 0, -10, 10, -10, 10, -9);
            Wire(sheet, rc, "2", q1, "c", 35, -14);
            Wire(sheet, r1, "2", r2, "2");
            WireM(sheet, r1, "2", q1, "b", 29, -3);
            Wire(sheet, r2, "1", g2, "g");
            Wire(sheet, q1, "e", re, "2");
            Wire(sheet, re, "1", vee, "pos", 35, 17);
            // Round-66.3: the vee return detours EAST of the vent
            // pos pin lane so it never taps the -5 V node.
            WireM(sheet, vee, "neg", g3, "g", 38, 23);
            Wire(sheet, vcc, "neg", g1, "g");
            StubP(sheet, vm1, "1", rc, "1");
            StubP(sheet, vm1, "2", rc, "2");
            StubP(sheet, vm2, "2", re, "2");
            StubP(sheet, vm2, "1", re, "1");
        }

        /// <summary>BCC (round-65): BC337 emitter follower —
        /// 22k/10k divider, 1k emitter load, collector on the
        /// +12 rail. Analytic: Vb 3.68, Ve 2.99, Ic 2.98 mA.
        /// VM1 across Re, VM2 across the top divider (R1). Ammeter in the main rail.
        /// 11 parts.</summary>
        private static void BuildBcc(SchematicSheet sheet)
        {
            SchematicComponent vcc = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent r1 = sheet.AddComponent("resistor", 16, -7);
            r1.Rotation = 90;    // divider column, vertical
            SchematicComponent r2 = sheet.AddComponent("resistor", 16, 2);
            r2.Rotation = 270;
            SchematicComponent q1 = sheet.AddComponent("q-bc337", 36, -4);
            SchematicComponent re = sheet.AddComponent("resistor", 39, 6);
            re.Rotation = 270;    // emitter drop, vertical
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 16, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 39, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 51, 6);
            vm1.Rotation = 270;
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 28, -6);
            vm2.Rotation = 90;   // turned to face the vertical divider
            Dc(vcc, "12");
            r1.Value = "22k";
            r1.RatedPowerW = 0.5;
            r2.Value = "10k";
            r2.RatedPowerW = 0.5;
            re.Value = "1k";
            re.RatedPowerW = 0.5;

            Wire(sheet, vcc, "pos", am1, "1");
            WireM(sheet, am1, "2", r1, "1", 0, -14, 16, -14);
            WireM(sheet, am1, "2", q1, "c", 0, -14, 39, -14);
            Wire(sheet, r1, "2", r2, "2");
            Wire(sheet, r1, "2", q1, "b");
            Wire(sheet, r2, "1", g2, "g");
            Wire(sheet, q1, "e", re, "2");
            Wire(sheet, re, "1", g3, "g");
            Wire(sheet, vcc, "neg", g1, "g");
            StubP(sheet, vm1, "2", re, "2");
            StubP(sheet, vm1, "1", re, "1");
            StubP(sheet, vm2, "1", r1, "1");
            StubP(sheet, vm2, "2", r1, "2");
        }

        /// <summary>PNP (round-65): the PNP switch — emitter on
        /// the +12 rail, collector load to ground, base driven
        /// from 5 V through 10k (hard saturation: Vec ~0.1 V,
        /// |Ic| ~22 mA; Ic reads negative — into-C convention).
        /// VM1 across Rc, VM2 across the transistor. Ammeter in the main rail. 11 parts.</summary>
        private static void BuildPnp(SchematicSheet sheet)
        {
            SchematicComponent vcc = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent vbb = sheet.AddComponent("vsource", 48, 10);
            SchematicComponent rb = sheet.AddComponent("resistor", 48, -14);
            rb.Rotation = 180;   // 66.3: pin polarity as drawn before
            SchematicComponent rc = sheet.AddComponent("resistor", 32, 2);
            rc.Rotation = 270;   // vertical collector load ("1" down)
            SchematicComponent q1 = sheet.AddComponent("pnp", 32, -8);
            q1.Rotation = 180;   // emitter up-left to the rail, collector down
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 32, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 48, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 20, 2);
            vm1.Rotation = 270;  // tip to the grounded end, clip to the collector
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 20, -9);
            vm2.Rotation = 270;  // tip to the collector, clip to the emitter
            Dc(vcc, "12");
            Dc(vbb, "5");
            rb.Value = "10k";
            rb.RatedPowerW = 1.0;
            rc.Value = "1k";
            rc.RatedPowerW = 2.0;

            Wire(sheet, vcc, "pos", am1, "1");
            WireM(sheet, am1, "2", q1, "e", 0, -14, 29, -14);
            Wire(sheet, rc, "2", q1, "c", 32, -6);
            Wire(sheet, rc, "1", g2, "g");
            Wire(sheet, q1, "b", rb, "2", 35, -14);
            WireM(sheet, rb, "1", vbb, "pos", 51, 7);
            Wire(sheet, vbb, "neg", g3, "g");
            Wire(sheet, vcc, "neg", g1, "g");
            StubP(sheet, vm1, "1", rc, "1");
            StubP(sheet, vm1, "2", rc, "2");
            Wire(sheet, vm2, "1", q1, "c");
            Wire(sheet, vm2, "2", q1, "e", 20, -10);
        }

        /// <summary>MCS (round-65): 2N7000 common-source stage —
        /// 100 ohm drain load to +10 V, gate biased at 4 V
        /// through 1k, source/bulk grounded. Analytic: Id
        /// 46.9 mA, Vd 5.31 V (saturated square-law). VM1 across
        /// Rd, VM2 across Rg. Ammeter in the main rail. 11 parts.</summary>
        private static void BuildMcs(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent vg = sheet.AddComponent("vsource", 4, 10);
            SchematicComponent rd = sheet.AddComponent("resistor", 16, -14);
            SchematicComponent rg = sheet.AddComponent("resistor", 16, 0);
            SchematicComponent m1 = sheet.AddComponent("m-2n7000", 32, -8);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 32, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 4, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 16, -24);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 16, 10);
            Dc(vdd, "10");
            Dc(vg, "4");
            rd.Value = "100";
            rd.RatedPowerW = 1.0;
            rg.Value = "1k";
            rg.RatedPowerW = 0.5;

            Wire(sheet, vdd, "pos", am1, "1");
            Wire(sheet, am1, "2", rd, "1", 0, -14);
            Wire(sheet, rd, "2", m1, "d", 32, -14);
            WireM(sheet, m1, "b", m1, "s", 38, -8, 38, -5);
            Wire(sheet, m1, "s", g2, "g");
            Wire(sheet, rg, "2", m1, "g", 29, 0);
            Wire(sheet, vg, "pos", rg, "1", 4, 0);
            Wire(sheet, vg, "neg", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            StubP(sheet, vm1, "1", rd, "1");
            StubP(sheet, vm1, "2", rd, "2");
            StubP(sheet, vm2, "1", rg, "1");
            StubP(sheet, vm2, "2", rg, "2");
        }

        /// <summary>MCD (round-65): IRFZ44N common-drain
        /// (source-follower) stage — drain on +12 V, gate at 8 V
        /// through 10k, 470 ohm source load. Analytic: Vs 4.95 V,
        /// Id 10.5 mA (Vgs rides one threshold above Vs). VM1
        /// across Rs, VM2 across the transistor. Ammeter in the main rail. 11 parts.</summary>
        private static void BuildMcd(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent vg = sheet.AddComponent("vsource", 8, 8);
            SchematicComponent rg = sheet.AddComponent("resistor", 16, 0);
            SchematicComponent m1 = sheet.AddComponent("m-irfz44n", 32, -8);
            SchematicComponent rs = sheet.AddComponent("resistor", 32, 6);
            rs.Rotation = 270;   // source drop, vertical ("2" up)
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 32, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 8, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 44, 6);
            vm1.Rotation = 270;  // tip to the grounded end, clip to the source
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 44, -8);
            vm2.Rotation = 270;
            Dc(vdd, "12");
            Dc(vg, "8");
            rg.Value = "10k";
            rg.RatedPowerW = 0.5;
            rs.Value = "470";
            rs.RatedPowerW = 1.0;

            Wire(sheet, vdd, "pos", am1, "1");
            WireM(sheet, am1, "2", m1, "d", 0, -14, 32, -14);
            Wire(sheet, vg, "pos", rg, "1", 8, 0);
            Wire(sheet, rg, "2", m1, "g", 29, 0);
            WireM(sheet, m1, "b", m1, "s", 38, -8, 38, -5);
            Wire(sheet, m1, "s", rs, "2");
            Wire(sheet, rs, "1", g2, "g");
            Wire(sheet, vg, "neg", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            StubP(sheet, vm1, "1", rs, "1");
            StubP(sheet, vm1, "2", rs, "2");
            StubP(sheet, vm2, "2", m1, "d");
            StubP(sheet, vm2, "1", m1, "s");
        }

        /// <summary>MCG (round-65): 2N7000 common-gate stage —
        /// gate grounded, source fed from −5 V through 10k (sets
        /// Vgs ≈ Vth), drain load 1k to +10 V. Analytic: Id
        /// 0.28 mA, Vs −2.24 V, Vd 9.72 V. VM1 across Rd, VM2
        /// across Rs. Ammeter in the main rail. 11 parts.</summary>
        private static void BuildMcg(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent vee = sheet.AddComponent("vsource", 32, 20);
            SchematicComponent rd = sheet.AddComponent("resistor", 16, -14);
            SchematicComponent m1 = sheet.AddComponent("m-2n7000", 32, -8);
            SchematicComponent rs = sheet.AddComponent("resistor", 32, 6);
            rs.Rotation = 270;   // source drop, vertical ("2" up)
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 29, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 38, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 16, -24);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 44, 6);
            vm2.Rotation = 270;
            Dc(vdd, "10");
            Dc(vee, "-5");
            rd.Value = "1k";
            rd.RatedPowerW = 0.5;
            rs.Value = "10k";
            rs.RatedPowerW = 0.5;

            Wire(sheet, vdd, "pos", am1, "1");
            Wire(sheet, am1, "2", rd, "1", 0, -14);
            Wire(sheet, rd, "2", m1, "d", 32, -14);
            WireM(sheet, m1, "b", m1, "s", 38, -8, 38, -5);
            Wire(sheet, m1, "s", rs, "2");
            Wire(sheet, rs, "1", vee, "pos", 32, 17);
            Wire(sheet, m1, "g", g2, "g");
            WireM(sheet, vee, "neg", g3, "g", 38, 23);
            Wire(sheet, vdd, "neg", g1, "g");
            StubP(sheet, vm1, "1", rd, "1");
            StubP(sheet, vm1, "2", rd, "2");
            StubP(sheet, vm2, "1", rs, "1");
            StubP(sheet, vm2, "2", rs, "2");
        }

        /// <summary>PMOS (round-65): AO3401 P-channel common-
        /// source — source on +12 V, 47 ohm drain load to ground,
        /// gate biased at 10.9 V by a 10k/100k divider (Vsg ~1.06 V
        /// after the routed legs' wire resistance). Measured
        /// (round-65.6, wire-R-inclusive mirror): V(Rd) 8.50 V,
        /// Id −181 mA into D (the channel
        /// current exits the drain), saturated at Vsd 3.46 V —
        /// the routed +12 V leg's wire resistance (~0.09 ohm)
        /// is part of the operating point (a stiff-rail knee
        /// would read 233 mA at Vsd 1.06 V).
        /// VM1 across Rd, VM2 across the top divider. Ammeter in the main rail. 11 parts.</summary>
        private static void BuildPmos(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent rup = sheet.AddComponent("resistor", 16, -6);
            rup.Rotation = 90;   // divider column, vertical
            SchematicComponent rdn = sheet.AddComponent("resistor", 16, 2);
            rdn.Rotation = 270;
            SchematicComponent rd = sheet.AddComponent("resistor", 36, 6);
            rd.Rotation = 90;    // drain drop, vertical
            SchematicComponent m1 = sheet.AddComponent("m-ao3401", 36, -8);
            m1.Rotation = 180;
            m1.Mirrored = true;  // s up to the rail, d down to rd, g left
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 16, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 36, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 48, 6);
            vm1.Rotation = 90;
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 28, -6);
            vm2.Rotation = 90;   // turned to face the vertical divider
            Dc(vdd, "12");
            rup.Value = "10k";
            rup.RatedPowerW = 0.5;
            rdn.Value = "100k";
            rdn.RatedPowerW = 0.5;
            rd.Value = "47";
            // Round-65.5/65.6: Id -181 mA makes rd a 1.54 W
            // load — the old 1.0 W rating cooked it open in
            // live use (EMA + 10 ms hold) long before a demo
            // settles. (R65.5's 2.55 W was the stiff-rail
            // mirror; the wired point dissipates 1.54 W.)
            rd.RatedPowerW = 5.0;

            Wire(sheet, vdd, "pos", am1, "1");
            WireM(sheet, am1, "2", rup, "1", 0, -14, 16, -14);
            // Round-66.6: the source lead is a 44-cell lane, not
            // the 62-cell y=-20 jog — at Id ~ -180 mA its wire
            // resistance (~0.0033 ohm/cell) degenerates Vsg enough
            // to miss the pinned Vsd band (owner: -160.8 mA /
            // Vsd -4.39 vs band -4.2; HEAD's routed leg ~27 cells).
            WireM(sheet, am1, "1", m1, "s", 0, -6, -4, -6, -4, -18, 30, -18, 30, -11);
            Wire(sheet, rup, "2", rdn, "2");
            WireM(sheet, rup, "2", m1, "g", 33, -3);
            Wire(sheet, rdn, "1", g2, "g");
            WireM(sheet, m1, "b", m1, "s", 42, -8, 42, -14, 36, -14);
            Wire(sheet, m1, "d", rd, "1");
            Wire(sheet, rd, "2", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            StubP(sheet, vm1, "1", rd, "1");
            StubP(sheet, vm1, "2", rd, "2");
            StubP(sheet, vm2, "1", rup, "1");
            StubP(sheet, vm2, "2", rup, "2");
        }

        /// <summary>BCE (round-65.7): BC547 common-emitter small-signal
        /// amplifier — 12k/680 divider bias (Ic 0.60 mA; the 47 ohm
        /// emitter degeneration sets Ve ~0.03 V, so the gain is
        /// Rc/(re'+Re) ≈ 35), 4.7k collector load to +12 V, AC in/
        /// out through 1 uF at 1 kHz (20 mVpk in). Wire-R-inclusive
        /// transient mirror: gain −35× (20 mVpk → 0.65 Vpk at the
        /// 10k load). CH1 across the top divider (the input), CH2
        /// across the output load. 17 parts.
        /// </summary>
        private static void BuildBce(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 24, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 39, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 8, 21);
            SchematicComponent g5 = sheet.AddComponent("gnd", 67, 14);
            SchematicComponent vin = sheet.AddComponent("vsource", 8, 17);
            SchematicComponent cin = sheet.AddComponent("cap", 16, 17);
            SchematicComponent r1 = sheet.AddComponent("resistor", 16, -6);
            r1.Rotation = 90;    // divider column, vertical
            SchematicComponent r2 = sheet.AddComponent("resistor", 16, 2);
            r2.Rotation = 270;
            SchematicComponent q1 = sheet.AddComponent("q-bc547", 36, -8);
            SchematicComponent re = sheet.AddComponent("resistor", 39, 6);
            re.Rotation = 270;    // emitter drop, vertical
            SchematicComponent rc = sheet.AddComponent("resistor", 16, -14);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 48, -14);
            SchematicComponent rl = sheet.AddComponent("resistor", 64, -14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 24, -6);
            ch1.Rotation = 90;   // turned to face the vertical divider
            SchematicComponent ch2 = sheet.AddComponent("ch2", 64, -24);

            Dc(vdd, "12");
            vin.Value = "SINE(0 0.02 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            cin.Value = "1u";
            r1.Value = "12k";
            r1.RatedPowerW = 0.5;
            r2.Value = "680";
            r2.RatedPowerW = 0.25;
            re.Value = "47";
            re.RatedPowerW = 0.25;
            rc.Value = "4.7k";
            rc.RatedPowerW = 0.5;
            cout.Value = "1u";
            rl.Value = "10k";
            rl.RatedPowerW = 0.5;

            Wire(sheet, vdd, "pos", rc, "1", 0, -14);
            WireM(sheet, vdd, "pos", r1, "1", 10, -3, 10, -9);
            Wire(sheet, rc, "2", q1, "c", 39, -14);
            Wire(sheet, r1, "2", r2, "2");
            WireM(sheet, r1, "2", q1, "b", 33, -3);
            WireM(sheet, r2, "1", g2, "g", 16, 12, 24, 12);
            Wire(sheet, q1, "e", re, "2");
            Wire(sheet, re, "1", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            Wire(sheet, vin, "neg", g4, "g");
            Wire(sheet, vin, "pos", cin, "1", 8, 17);
            Wire(sheet, cin, "2", q1, "b", 33, 17);
            WireM(sheet, q1, "c", cout, "1", 39, -14, 45, -14);
            Wire(sheet, cout, "2", rl, "1");
            Wire(sheet, rl, "2", g5, "g");
            StubP(sheet, ch1, "1", r1, "1");
            StubP(sheet, ch1, "2", r1, "2");
            StubP(sheet, ch2, "1", rl, "1");
            StubP(sheet, ch2, "2", rl, "2");
        }

        /// <summary>BCF (round-65.7): BC337 emitter follower with AC — the
        /// BCC bias family (22k/10k divider, Vb 3.73 V; Ic 3.04 mA
        /// into the 1k emitter load, collector on +12 V) driven by
        /// 20 mVpk at 1 kHz through 1 uF. Mirror gain +0.99×: the
        /// output follows the base (no inversion, no voltage gain —
        /// the current gain is the point). CH1 across the top
        /// divider, CH2 across the 10k output load. 16 parts.
        /// </summary>
        private static void BuildBcf(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 24, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 39, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 8, 21);
            SchematicComponent g5 = sheet.AddComponent("gnd", 74, 14);
            SchematicComponent vin = sheet.AddComponent("vsource", 8, 17);
            SchematicComponent cin = sheet.AddComponent("cap", 16, 17);
            SchematicComponent r1 = sheet.AddComponent("resistor", 16, -7);
            r1.Rotation = 90;    // divider column, vertical
            SchematicComponent r2 = sheet.AddComponent("resistor", 16, 2);
            r2.Rotation = 270;
            SchematicComponent q1 = sheet.AddComponent("q-bc337", 36, -4);
            SchematicComponent re = sheet.AddComponent("resistor", 39, 6);
            re.Rotation = 270;    // emitter drop, vertical
            SchematicComponent cout = sheet.AddComponent("cap-pol", 55, -2);
            SchematicComponent rl = sheet.AddComponent("resistor", 71, -2);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 24, -6);
            ch1.Rotation = 90;   // turned to face the vertical divider
            SchematicComponent ch2 = sheet.AddComponent("ch2", 71, -12);

            Dc(vdd, "12");
            vin.Value = "SINE(0 0.02 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            cin.Value = "1u";
            r1.Value = "22k";
            r1.RatedPowerW = 0.5;
            r2.Value = "10k";
            r2.RatedPowerW = 0.5;
            re.Value = "1k";
            re.RatedPowerW = 0.5;
            cout.Value = "1u";
            rl.Value = "10k";
            rl.RatedPowerW = 0.5;

            WireM(sheet, vdd, "pos", r1, "1", 0, -14, 16, -14);
            WireM(sheet, vdd, "pos", q1, "c", 0, -14, 39, -14);
            Wire(sheet, r1, "2", r2, "2");
            Wire(sheet, r1, "2", q1, "b");
            WireM(sheet, r2, "1", g2, "g", 16, 12, 24, 12);
            Wire(sheet, q1, "e", re, "2");
            Wire(sheet, re, "1", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            Wire(sheet, vin, "neg", g4, "g");
            Wire(sheet, vin, "pos", cin, "1", 8, 17);
            WireM(sheet, cin, "2", q1, "b", 33, 17);
            WireM(sheet, q1, "e", cout, "1", 52, -2);
            Wire(sheet, cout, "2", rl, "1");
            Wire(sheet, rl, "2", g5, "g");
            StubP(sheet, ch1, "1", r1, "1");
            StubP(sheet, ch1, "2", r1, "2");
            StubP(sheet, ch2, "1", rl, "1");
            StubP(sheet, ch2, "2", rl, "2");
        }

        /// <summary>BJCB (round-65.7): 2N3904 common-base amplifier — the
        /// base pinned at 5.97 V by a stiff 10k/10k divider, the
        /// signal injected at the EMITTER through 10 uF (5 mVpk at
        /// 1 kHz), 4.7k collector load to +12 V. Mirror: Ic
        /// 1.13 mA, Ve 5.31 V, gain +63× NON-inverting — and the
        /// ~50 ohm emitter input impedance droops a weak source
        /// (CH1 across Re is the emitter signal). CH2 across the
        /// 10k output load. 17 parts.
        /// </summary>
        private static void BuildBjcb(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 24, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 41, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 8, 21);
            SchematicComponent g5 = sheet.AddComponent("gnd", 67, 14);
            SchematicComponent vin = sheet.AddComponent("vsource", 8, 17);
            SchematicComponent cin = sheet.AddComponent("cap", 16, 17);
            SchematicComponent rb1 = sheet.AddComponent("resistor", 16, -13);
            rb1.Rotation = 90;   // divider column, vertical
            SchematicComponent rb2 = sheet.AddComponent("resistor", 16, -4);
            rb2.Rotation = 270;
            SchematicComponent q1 = sheet.AddComponent("q-2n3904", 32, -10);
            SchematicComponent re = sheet.AddComponent("resistor", 41, 2);
            re.Rotation = 270;   // emitter drop, vertical ("2" up)
            SchematicComponent rc = sheet.AddComponent("resistor", 16, -20);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 48, -20);
            SchematicComponent rl = sheet.AddComponent("resistor", 64, -20);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 53, 2);
            ch1.Rotation = 270;  // tip to the grounded end, clip to the emitter
            SchematicComponent ch2 = sheet.AddComponent("ch2", 64, -28);

            Dc(vdd, "12");
            // Offset preset at the emitter bias (5.3 V): with a
            // zero-centered sine the cold-start charge of cin
            // slams the base node and the first Newton steps
            // diverge (owner run: output 4e11 Vpk). Presetting
            // the source DC at the operating bias makes the
            // t=0 cap state consistent; mirror-verified cold.
            vin.Value = "SINE(5.3 0.005 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            cin.Value = "10u";
            rb1.Value = "10k";
            rb1.RatedPowerW = 0.5;
            rb2.Value = "10k";
            rb2.RatedPowerW = 0.5;
            re.Value = "4.7k";
            re.RatedPowerW = 0.5;
            rc.Value = "4.7k";
            rc.RatedPowerW = 0.5;
            cout.Value = "1u";
            rl.Value = "10k";
            rl.RatedPowerW = 0.5;

            Wire(sheet, vdd, "pos", rc, "1", 0, -20);
            WireM(sheet, vdd, "pos", rb1, "1", 10, -3, 10, -16);
            Wire(sheet, rc, "2", q1, "c", 35, -20);
            Wire(sheet, rb1, "2", rb2, "2");
            Wire(sheet, rb1, "2", q1, "b");
            WireM(sheet, rb2, "1", g2, "g", 16, 12, 24, 12);
            WireM(sheet, q1, "e", re, "2", 41, -8);
            Wire(sheet, re, "1", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            Wire(sheet, vin, "neg", g4, "g");
            Wire(sheet, vin, "pos", cin, "1", 8, 17);
            WireM(sheet, cin, "2", re, "2", 38, 17, 38, -1);
            WireM(sheet, q1, "c", cout, "1", 35, -20, 45, -20);
            Wire(sheet, cout, "2", rl, "1");
            Wire(sheet, rl, "2", g5, "g");
            StubP(sheet, ch1, "1", re, "1");
            StubP(sheet, ch1, "2", re, "2");
            StubP(sheet, ch2, "1", rl, "1");
            StubP(sheet, ch2, "2", rl, "2");
        }

        /// <summary>BDAR (round-65.7): TIP120 Darlington follower with AC —
        /// the BCF divider family, but the compound pair drops
        /// ~1.21 V (Ve 2.59 V at Ic 2.58 mA into the 1k load);
        /// 20 mVpk in at 1 kHz, mirror gain +0.99× like the single
        /// BC337 — except the base draws ~1000× less current, so
        /// the divider (CH1) barely sags. CH1 across the top
        /// divider, CH2 across the 10k output load. 16 parts.
        /// </summary>
        private static void BuildBdar(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 24, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 39, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 8, 21);
            SchematicComponent g5 = sheet.AddComponent("gnd", 74, 14);
            SchematicComponent vin = sheet.AddComponent("vsource", 8, 17);
            SchematicComponent cin = sheet.AddComponent("cap", 16, 17);
            SchematicComponent r1 = sheet.AddComponent("resistor", 16, -7);
            r1.Rotation = 90;    // divider column, vertical
            SchematicComponent r2 = sheet.AddComponent("resistor", 16, 2);
            r2.Rotation = 270;
            SchematicComponent q1 = sheet.AddComponent("q-tip120", 36, -4);
            SchematicComponent re = sheet.AddComponent("resistor", 39, 6);
            re.Rotation = 270;    // emitter drop, vertical
            SchematicComponent cout = sheet.AddComponent("cap-pol", 55, -2);
            SchematicComponent rl = sheet.AddComponent("resistor", 71, -2);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 24, -6);
            ch1.Rotation = 90;   // turned to face the vertical divider
            SchematicComponent ch2 = sheet.AddComponent("ch2", 71, -12);

            Dc(vdd, "12");
            vin.Value = "SINE(0 0.02 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            cin.Value = "1u";
            r1.Value = "22k";
            r1.RatedPowerW = 0.5;
            r2.Value = "10k";
            r2.RatedPowerW = 0.5;
            re.Value = "1k";
            re.RatedPowerW = 0.5;
            cout.Value = "1u";
            rl.Value = "10k";
            rl.RatedPowerW = 0.5;

            WireM(sheet, vdd, "pos", r1, "1", 0, -14, 16, -14);
            WireM(sheet, vdd, "pos", q1, "c", 0, -14, 39, -14);
            Wire(sheet, r1, "2", r2, "2");
            Wire(sheet, r1, "2", q1, "b");
            WireM(sheet, r2, "1", g2, "g", 16, 12, 24, 12);
            Wire(sheet, q1, "e", re, "2");
            Wire(sheet, re, "1", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            Wire(sheet, vin, "neg", g4, "g");
            Wire(sheet, vin, "pos", cin, "1", 8, 17);
            WireM(sheet, cin, "2", q1, "b", 33, 17);
            WireM(sheet, q1, "e", cout, "1", 52, -2);
            Wire(sheet, cout, "2", rl, "1");
            Wire(sheet, rl, "2", g5, "g");
            StubP(sheet, ch1, "1", r1, "1");
            StubP(sheet, ch1, "2", r1, "2");
            StubP(sheet, ch2, "1", rl, "1");
            StubP(sheet, ch2, "2", rl, "2");
        }

        /// <summary>MCSA (round-65.7): 2N7000 common-source small-signal
        /// amplifier — 33k/10k gate divider (Vg 2.38 V; Id 3.63 mA,
        /// Vd 6.37 V into the 1k drain load to +10 V), 10 mVpk in
        /// at 1 kHz through 1 uF. Mirror gain −21× (10 mVpk →
        /// 0.21 Vpk). CH1 across the top gate divider (the input),
        /// CH2 across the 10k output load. 16 parts.
        /// </summary>
        private static void BuildMcsa(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 24, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 32, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 8, 21);
            SchematicComponent g5 = sheet.AddComponent("gnd", 67, 14);
            SchematicComponent vin = sheet.AddComponent("vsource", 8, 17);
            SchematicComponent cin = sheet.AddComponent("cap", 16, 17);
            SchematicComponent rg1 = sheet.AddComponent("resistor", 16, -6);
            rg1.Rotation = 90;   // divider column, vertical
            SchematicComponent rg2 = sheet.AddComponent("resistor", 16, 2);
            rg2.Rotation = 270;
            SchematicComponent m1 = sheet.AddComponent("m-2n7000", 32, -8);
            SchematicComponent rd = sheet.AddComponent("resistor", 16, -14);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 48, -14);
            SchematicComponent rl = sheet.AddComponent("resistor", 64, -14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 24, -6);
            ch1.Rotation = 90;   // turned to face the vertical divider
            SchematicComponent ch2 = sheet.AddComponent("ch2", 64, -24);

            Dc(vdd, "10");
            vin.Value = "SINE(0 0.01 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            cin.Value = "1u";
            rg1.Value = "33k";
            rg1.RatedPowerW = 0.5;
            rg2.Value = "10k";
            rg2.RatedPowerW = 0.5;
            rd.Value = "1k";
            rd.RatedPowerW = 0.5;
            cout.Value = "1u";
            rl.Value = "10k";
            rl.RatedPowerW = 0.5;

            Wire(sheet, vdd, "pos", rd, "1", 0, -14);
            WireM(sheet, vdd, "pos", rg1, "1", 10, -3, 10, -9);
            Wire(sheet, rd, "2", m1, "d", 32, -14);
            Wire(sheet, rg1, "2", rg2, "2");
            WireM(sheet, rg1, "2", m1, "g", 29, -3);
            WireM(sheet, rg2, "1", g2, "g", 16, 12, 24, 12);
            WireM(sheet, m1, "b", m1, "s", 38, -8, 38, -5);
            Wire(sheet, m1, "s", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            Wire(sheet, vin, "neg", g4, "g");
            Wire(sheet, vin, "pos", cin, "1", 8, 17);
            WireM(sheet, cin, "2", m1, "g", 30, 17, 30, -12);
            WireM(sheet, m1, "d", cout, "1", 32, -14, 45, -14);
            Wire(sheet, cout, "2", rl, "1");
            Wire(sheet, rl, "2", g5, "g");
            StubP(sheet, ch1, "1", rg1, "1");
            StubP(sheet, ch1, "2", rg1, "2");
            StubP(sheet, ch2, "1", rl, "1");
            StubP(sheet, ch2, "2", rl, "2");
        }

        /// <summary>MCDA (round-65.7): IRFZ44N common-drain follower with
        /// AC — gate divider holds 8.03 V (the MCD DC twin's
        /// point: Id 10.8 mA, Vs 5.09 V into the 470 ohm source
        /// load), 20 mVpk in at 1 kHz. Mirror gain +0.99×: the
        /// source follows the gate without inverting it, and the
        /// gate draws nothing. CH1 across the top divider, CH2
        /// across the 10k output load. 16 parts.
        /// </summary>
        private static void BuildMcda(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 24, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 32, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 8, 21);
            SchematicComponent g5 = sheet.AddComponent("gnd", 67, 14);
            SchematicComponent vin = sheet.AddComponent("vsource", 8, 17);
            SchematicComponent cin = sheet.AddComponent("cap", 16, 17);
            SchematicComponent rg1 = sheet.AddComponent("resistor", 16, -6);
            rg1.Rotation = 90;   // divider column, vertical
            SchematicComponent rg2 = sheet.AddComponent("resistor", 16, 2);
            rg2.Rotation = 270;
            SchematicComponent m1 = sheet.AddComponent("m-irfz44n", 32, -8);
            SchematicComponent rs = sheet.AddComponent("resistor", 32, 6);
            rs.Rotation = 270;   // source drop, vertical ("2" up)
            SchematicComponent cout = sheet.AddComponent("cap-pol", 48, -5);
            SchematicComponent rl = sheet.AddComponent("resistor", 64, -5);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 24, -6);
            ch1.Rotation = 90;   // turned to face the vertical divider
            SchematicComponent ch2 = sheet.AddComponent("ch2", 64, -15);

            Dc(vdd, "12");
            vin.Value = "SINE(0 0.02 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            cin.Value = "1u";
            rg1.Value = "10k";
            rg1.RatedPowerW = 0.5;
            rg2.Value = "20k";
            rg2.RatedPowerW = 0.5;
            rs.Value = "470";
            rs.RatedPowerW = 1.0;
            cout.Value = "1u";
            rl.Value = "10k";
            rl.RatedPowerW = 0.5;

            WireM(sheet, vdd, "pos", rg1, "1", 0, -14, 16, -14);
            WireM(sheet, vdd, "pos", m1, "d", 0, -14, 32, -14);
            Wire(sheet, rg1, "2", rg2, "2");
            WireM(sheet, rg1, "2", m1, "g", 29, -3);
            WireM(sheet, rg2, "1", g2, "g", 16, 12, 24, 12);
            WireM(sheet, m1, "b", m1, "s", 38, -8, 38, -5);
            WireM(sheet, m1, "s", cout, "1", 45, -5);
            Wire(sheet, cout, "2", rl, "1");
            Wire(sheet, rl, "2", g5, "g");
            Wire(sheet, m1, "s", rs, "2");
            Wire(sheet, rs, "1", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            Wire(sheet, vin, "neg", g4, "g");
            Wire(sheet, vin, "pos", cin, "1", 8, 17);
            WireM(sheet, cin, "2", m1, "g", 30, 17, 30, -12);
            StubP(sheet, ch1, "1", rg1, "1");
            StubP(sheet, ch1, "2", rg1, "2");
            StubP(sheet, ch2, "1", rl, "1");
            StubP(sheet, ch2, "2", rl, "2");
        }

        /// <summary>MCGA (round-65.7): 2N7000 common-gate amplifier — the
        /// gate pinned at 3.13 V by a 22k/10k divider, the signal
        /// injected at the SOURCE through 100 uF (10 mVpk at
        /// 1 kHz), 1k drain load to +10 V. Mirror: Id 3.41 mA,
        /// Vs 0.75 V, gain +20× NON-inverting; the source input
        /// impedance is a few tens of ohms (CH1 across Rs is the
        /// source signal). CH2 across the 10k output load.
        /// 17 parts.
        /// </summary>
        private static void BuildMcga(SchematicSheet sheet)
        {
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 24, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 32, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 8, 21);
            SchematicComponent g5 = sheet.AddComponent("gnd", 67, 14);
            SchematicComponent vin = sheet.AddComponent("vsource", 8, 17);
            SchematicComponent cin = sheet.AddComponent("cap", 16, 17);
            SchematicComponent rg1 = sheet.AddComponent("resistor", 16, -13);
            rg1.Rotation = 90;   // divider column, vertical
            SchematicComponent rg2 = sheet.AddComponent("resistor", 16, -4);
            rg2.Rotation = 270;
            SchematicComponent m1 = sheet.AddComponent("m-2n7000", 32, -10);
            SchematicComponent rs = sheet.AddComponent("resistor", 32, 2);
            rs.Rotation = 270;   // source drop, vertical ("2" up)
            SchematicComponent rd = sheet.AddComponent("resistor", 16, -20);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 48, -20);
            SchematicComponent rl = sheet.AddComponent("resistor", 64, -20);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 44, 2);
            ch1.Rotation = 270;  // tip to the grounded end, clip to the source
            SchematicComponent ch2 = sheet.AddComponent("ch2", 64, -28);

            Dc(vdd, "10");
            vin.Value = "SINE(0 0.01 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            cin.Value = "100u";
            rg1.Value = "22k";
            rg1.RatedPowerW = 0.5;
            rg2.Value = "10k";
            rg2.RatedPowerW = 0.5;
            rs.Value = "220";
            rs.RatedPowerW = 0.5;
            rd.Value = "1k";
            rd.RatedPowerW = 0.5;
            cout.Value = "1u";
            rl.Value = "10k";
            rl.RatedPowerW = 0.5;

            Wire(sheet, vdd, "pos", rd, "1", 0, -20);
            WireM(sheet, vdd, "pos", rg1, "1", 10, -3, 10, -16);
            WireM(sheet, rd, "2", m1, "d", 32, -20);
            Wire(sheet, rg1, "2", rg2, "2");
            Wire(sheet, rg1, "2", m1, "g");
            WireM(sheet, rg2, "1", g2, "g", 16, 12, 24, 12);
            WireM(sheet, m1, "b", m1, "s", 38, -10, 38, -7);
            Wire(sheet, m1, "s", rs, "2");
            Wire(sheet, rs, "1", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            Wire(sheet, vin, "neg", g4, "g");
            Wire(sheet, vin, "pos", cin, "1", 8, 17);
            WireM(sheet, cin, "2", rs, "2", 26, 17, 26, -1);
            WireM(sheet, m1, "d", cout, "1", 32, -20, 45, -20);
            Wire(sheet, cout, "2", rl, "1");
            Wire(sheet, rl, "2", g5, "g");
            StubP(sheet, ch1, "1", rs, "1");
            StubP(sheet, ch1, "2", rs, "2");
            StubP(sheet, ch2, "1", rl, "1");
            StubP(sheet, ch2, "2", rl, "2");
        }

        /// <summary>PMOSA (round-65.7): AO3401 PMOS small-signal amplifier
        /// — the PMOS example's bias network (10k/100k divider,
        /// saturated Id −171 mA, V(Rd) 8.1 V at 47 ohm) with AC
        /// coupled into the gate (5 mVpk at 1 kHz through 1 uF)
        /// and out of the drain through 1 uF into 1k. Mirror gain
        /// −67× (5 mVpk → 0.33 Vpk). CH1 across the top divider
        /// (the input), CH2 across the 1k output load. 15 parts.
        /// </summary>
        private static void BuildPmosa(SchematicSheet sheet)
        {
            // Round-70 layout: one shared +12 rail (the divider top
            // and the source tap the same straight run), the input
            // cap stands directly under the gate pin (one straight
            // vertical), and every ground sits just below its pin
            // instead of on a far shared row.
            SchematicComponent vdd = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent rup = sheet.AddComponent("resistor", 16, -6);
            rup.Rotation = 90;   // divider column, vertical
            SchematicComponent rdn = sheet.AddComponent("resistor", 16, 2);
            rdn.Rotation = 270;
            SchematicComponent rd = sheet.AddComponent("resistor", 48, 6);
            rd.Rotation = 90;    // drain drop, vertical
            SchematicComponent m1 = sheet.AddComponent("m-ao3401", 32, -8);
            m1.Rotation = 180;
            m1.Mirrored = true;  // s up to the rail, d down to rd, g left
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 8);
            SchematicComponent g2 = sheet.AddComponent("gnd", 16, 10);
            SchematicComponent g3 = sheet.AddComponent("gnd", 48, 14);
            SchematicComponent g5 = sheet.AddComponent("gnd", 77, -9);
            SchematicComponent vin = sheet.AddComponent("vsource", 0, 20);
            SchematicComponent cin = sheet.AddComponent("cap", 26, 20);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 64, -14);
            SchematicComponent rl = sheet.AddComponent("resistor", 74, -14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 24, -6);
            ch1.Rotation = 90;   // turned to face the vertical divider
            SchematicComponent ch2 = sheet.AddComponent("ch2", 74, -24);

            Dc(vdd, "12");
            vin.Value = "SINE(0 0.005 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            rup.Value = "10k";
            rup.RatedPowerW = 0.5;
            rdn.Value = "100k";
            rdn.RatedPowerW = 0.5;
            rd.Value = "47";
            rd.RatedPowerW = 5.0;
            cin.Value = "1u";
            cout.Value = "1u";
            rl.Value = "1k";
            rl.RatedPowerW = 0.5;

            WireM(sheet, vdd, "pos", rup, "1", 0, -14, 16, -14);
            WireM(sheet, vdd, "pos", m1, "s", 0, -14, 32, -14);
            Wire(sheet, rup, "2", rdn, "2");
            WireM(sheet, rup, "2", m1, "g", 29, -3);
            Wire(sheet, rdn, "1", g2, "g");
            WireM(sheet, m1, "b", m1, "s", 36, -8, 36, -11);
            WireM(sheet, m1, "d", rd, "1", 48, -5);
            Wire(sheet, rd, "2", g3, "g");
            Wire(sheet, vdd, "neg", g1, "g");
            WireM(sheet, vin, "neg", g1, "g", -6, 23, -6, 8);
            WireM(sheet, vin, "pos", cin, "1", 0, 20);
            Wire(sheet, cin, "2", m1, "g");
            WireM(sheet, m1, "d", cout, "1", 58, -5, 58, -14);
            Wire(sheet, cout, "2", rl, "1");
            Wire(sheet, rl, "2", g5, "g");
            StubP(sheet, ch1, "1", rup, "1");
            StubP(sheet, ch1, "2", rup, "2");
            StubP(sheet, ch2, "1", rl, "1");
            StubP(sheet, ch2, "2", rl, "2");
        }
        /// <summary>SW (round-64): SPST switch + RC — the switch
        /// ships CLOSED so the cap charges to the rail; flip it
        /// live to watch the cap hold its charge. VM1 across the
        /// cap, VM2 across the switch. Ammeter in the main rail. 9 parts.</summary>
        private static void BuildSw(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent sw = sheet.AddComponent("switch", 20, -14);
            SchematicComponent r1 = sheet.AddComponent("resistor", 40, -14);
            SchematicComponent c1 = sheet.AddComponent("cap", 60, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 63, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 60, -26);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 20, -26);
            Dc(v1, "10");
            sw.SwitchClosed = true;
            r1.Value = "1k";
            r1.RatedPowerW = 2.0;
            c1.Value = "100n";

            Wire(sheet, v1, "pos", am1, "1");
            Wire(sheet, am1, "2", sw, "1", 0, -14);
            Wire(sheet, sw, "2", r1, "1");
            Wire(sheet, r1, "2", c1, "1");
            Wire(sheet, c1, "2", g2, "g");
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, vm1, "1", c1, "1");
            StubP(sheet, vm1, "2", c1, "2");
            StubP(sheet, vm2, "1", sw, "1");
            StubP(sheet, vm2, "2", sw, "2");
        }

        /// <summary>POT (round-64): potentiometer (rheostat)
        /// dimming a red LED from 10 V. VM1 across the LED,
        /// VM2 across the pot. Ammeter in the main rail. 8 parts.</summary>
        private static void BuildPot(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent pot = sheet.AddComponent("potentiometer", 20, -14);
            SchematicComponent d1 = sheet.AddComponent("d-led-red", 40, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 43, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 40, -26);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 20, -26);
            Dc(v1, "10");
            pot.Value = "10k";
            pot.ResVariable = true;
            pot.ResVarValue = 10000.0;

            Wire(sheet, v1, "pos", am1, "1");
            Wire(sheet, am1, "2", pot, "1", 0, -14);
            Wire(sheet, pot, "2", d1, "A");
            Wire(sheet, d1, "K", g2, "g");
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, vm1, "1", d1, "A");
            StubP(sheet, vm1, "2", d1, "K");
            StubP(sheet, vm2, "1", pot, "1");
            StubP(sheet, vm2, "2", pot, "2");
        }

        /// <summary>VCAP (round-64): parallel LC tank — the
        /// variable capacitor bridges the inductor. The coil
        /// runs lossy (DCR 5 ohm) so the tank rings up quickly
        /// on the example timescale. CH1 across the tank, CH2
        /// across the 100 ohm feeder. 8 parts.</summary>
        private static void BuildVcap(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent cv = sheet.AddComponent("cap-var", 40, -14);
            SchematicComponent l1 = sheet.AddComponent("ind", 40, 0);
            l1.Rotation = 90;    // vertical tank partner under the cap
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 43, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 40, -26);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 20, -26);
            Source(v1, "1600");
            r1.Value = "100";
            r1.RatedPowerW = 2.0;
            cv.Value = "100n";
            cv.CapVariable = true;
            cv.CapVarValue = 100e-9;
            l1.Value = "100m";
            l1.IndDcrOhm = 5.0;

            Wire(sheet, v1, "pos", r1, "1", 0, -14);
            Wire(sheet, r1, "2", cv, "1");
            Wire(sheet, cv, "2", g2, "g");
            Wire(sheet, v1, "neg", g1, "g");
            WireM(sheet, l1, "1", cv, "1", 37, -3);
            WireM(sheet, l1, "2", cv, "2", 43, 3);
            StubP(sheet, ch1, "1", cv, "1");
            StubP(sheet, ch1, "2", cv, "2");
            StubP(sheet, ch2, "1", r1, "1");
            StubP(sheet, ch2, "2", r1, "2");
        }

        /// <summary>NOISE (round-64): WHITE noise source into
        /// the standard 1 kOhm + 100 nF low-pass. CH1 across the
        /// cap (smoothed), CH2 across the resistor (raw). 7
        /// parts.</summary>
        private static void BuildNoise(SchematicSheet sheet)
        {
            SchematicComponent ns = sheet.AddComponent("noise", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent c1 = sheet.AddComponent("cap", 40, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 43, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 40, -26);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 20, -26);
            ns.Value = "WHITE(0.3 10k)";
            ns.SourceNoise = 0.0;
            ns.SourceRipple = 0.0;
            r1.Value = "1k";
            r1.RatedPowerW = 1.0;
            c1.Value = "100n";

            Wire(sheet, ns, "pos", r1, "1", 0, -14);
            Wire(sheet, r1, "2", c1, "1");
            Wire(sheet, c1, "2", g2, "g");
            Wire(sheet, ns, "neg", g1, "g");
            StubP(sheet, ch1, "1", c1, "1");
            StubP(sheet, ch1, "2", c1, "2");
            StubP(sheet, ch2, "1", r1, "1");
            StubP(sheet, ch2, "2", r1, "2");
        }

        /// <summary>PULSE (round-64): pulse-train source into
        /// an RC integrator (tau = 1 ms at 1 kHz). CH1 across
        /// the cap, CH2 across the resistor. 7 parts.</summary>
        private static void BuildPulse(SchematicSheet sheet)
        {
            SchematicComponent pg = sheet.AddComponent("pulse", 0, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent c1 = sheet.AddComponent("cap", 40, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 43, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 40, -26);
            SchematicComponent ch2 = sheet.AddComponent("ch2", 20, -26);
            pg.Value = "SQUARE(0 5 1k 50)";
            pg.SourceNoise = 0.0;
            pg.SourceRipple = 0.0;
            r1.Value = "1k";
            r1.RatedPowerW = 1.0;
            c1.Value = "1u";

            Wire(sheet, pg, "pos", r1, "1", 0, -14);
            Wire(sheet, r1, "2", c1, "1");
            Wire(sheet, c1, "2", g2, "g");
            Wire(sheet, pg, "neg", g1, "g");
            StubP(sheet, ch1, "1", c1, "1");
            StubP(sheet, ch1, "2", c1, "2");
            StubP(sheet, ch2, "1", r1, "1");
            StubP(sheet, ch2, "2", r1, "2");
        }

        /// <summary>INDX (round-64): the same 100 mH in two
        /// packages (THT L6-8-3 vs SMD XAL7070) in series on a
        /// 100 ohm ballast from 10 V DC — the turn-scaled
        /// winding resistance splits the drop. VM1 across the
        /// THT coil, VM2 across the XAL. Ammeter in the main rail. 9 parts.</summary>
        private static void BuildIndx(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -14);
            SchematicComponent l1 = sheet.AddComponent("ind", 40, -14);
            SchematicComponent l2 = sheet.AddComponent("ind", 60, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 63, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 40, -26);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 60, -26);
            Dc(v1, "10");
            r1.Value = "100";
            r1.RatedPowerW = 5.0;
            l1.Value = "100m";
            l2.Value = "100m";
            l2.Model3D = "XAL7070";
            PowerLabInductorModels.Apply(l2);

            Wire(sheet, v1, "pos", am1, "1");
            Wire(sheet, am1, "2", r1, "1", 0, -14);
            Wire(sheet, r1, "2", l1, "1");
            Wire(sheet, l1, "2", l2, "1");
            Wire(sheet, l2, "2", g2, "g");
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, vm1, "1", l1, "1");
            StubP(sheet, vm1, "2", l1, "2");
            StubP(sheet, vm2, "1", l2, "1");
            StubP(sheet, vm2, "2", l2, "2");
        }

        /// <summary>MTR (round-64): the meter pair in a 10 kOhm
        /// + 10 kOhm divider on 10 V — voltmeter across the
        /// lower half, ammeter in series. 7 parts.</summary>
        private static void BuildMtr(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am = sheet.AddComponent("ammeter", 20, -14);
            SchematicComponent r1 = sheet.AddComponent("resistor", 40, -14);
            SchematicComponent r2 = sheet.AddComponent("resistor", 60, -14);
            SchematicComponent vm = sheet.AddComponent("voltmeter", 60, -26);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 63, 14);
            Dc(v1, "10");
            r1.Value = "10k";
            r1.RatedPowerW = 1.0;
            r2.Value = "10k";
            r2.RatedPowerW = 1.0;

            Wire(sheet, v1, "pos", am, "1", 0, -14);
            Wire(sheet, am, "2", r1, "1");
            Wire(sheet, r1, "2", r2, "1");
            Wire(sheet, r2, "2", g2, "g");
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, vm, "1", r2, "1");
            StubP(sheet, vm, "2", r2, "2");
        }

        /// <summary>IGB (round-66): IRGB20B60PD1 switch — 24 V
        /// through 1.8 ohm into the collector, gate driven at
        /// 15 V through 100 ohm (the datasheet VCE(on) point:
        /// 2.05 V typ at 15 V/13 A; the mirror lands at Ic
        /// 12.19 A, VCE 2.06 V). VM1 across the load, VM2
        /// across C-E. Ammeter in the main rail. 11 parts.</summary>
        private static void BuildIgb(SchematicSheet sheet)
        {
            SchematicComponent vcc = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent rl = sheet.AddComponent("resistor", 16, -14);
            SchematicComponent vg = sheet.AddComponent("vsource", 8, 8);
            SchematicComponent rg = sheet.AddComponent("resistor", 16, 0);
            SchematicComponent q1 = sheet.AddComponent("ig-irgb20b60pd1", 32, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 35, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 8, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 16, -24);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 44, -16);
            vm2.Rotation = 90;   // turned to face the C/E pins
            Dc(vcc, "24");
            Dc(vg, "15");
            rl.Value = "1.8";
            rl.RatedPowerW = 500.0;
            rg.Value = "100";
            rg.RatedPowerW = 0.5;

            // Round-68: the main rail carries the 12.19 A datasheet
            // point sustained — gauge it (700 mil = 18.3 A rating,
            // stress 0.44 Ok; the 10-mil default melts in seconds).
            Fat(Wire(sheet, vcc, "pos", am1, "1"), 700.0);
            Fat(Wire(sheet, am1, "2", rl, "1", 0, -14), 700.0);
            Fat(WireM(sheet, rl, "2", q1, "c", 19, -16, 35, -16), 700.0);   // jogs over the gate pin cell
            Wire(sheet, vg, "pos", rg, "1", 8, 0);
            Wire(sheet, rg, "2", q1, "g", 29, 0);
            Fat(Wire(sheet, q1, "e", g2, "g"), 700.0);
            Wire(sheet, vg, "neg", g3, "g");
            Fat(Wire(sheet, vcc, "neg", g1, "g"), 700.0);
            StubP(sheet, vm1, "1", rl, "1");
            StubP(sheet, vm1, "2", rl, "2");
            Wire(sheet, vm2, "1", q1, "c", 44, -16);
            WireM(sheet, vm2, "2", q1, "e", 44, -10, 35, -10);
        }

        /// <summary>TRI (round-66): BTA16-600B latch switch —
        /// 24 V / 24 ohm load (~1 A), gate driven NEGATIVE
        /// (quadrant I) at -5 V through 100 ohm (|Ig| ~36 mA
        /// over the 25 mA class IGT): the TRIAC fires, then
        /// LATCHES — zero the gate source and it keeps
        /// conducting; zero the main source and it drops out.
        /// VM1 across the load, VM2 across MT2-MT1. Ammeter in the main rail. 11 parts.</summary>
        private static void BuildTri(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;   // main-rail current (round-67 DC meters)
            SchematicComponent rl = sheet.AddComponent("resistor", 16, -15);
            SchematicComponent q1 = sheet.AddComponent("tr-bta16-600b", 32, -12);
            SchematicComponent vg = sheet.AddComponent("vsource", 8, 8);
            SchematicComponent rg = sheet.AddComponent("resistor", 16, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 32, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 8, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 16, -24);
            SchematicComponent vm2 = sheet.AddComponent("voltmeter", 44, -12);
            vm2.Rotation = 90;   // turned to face MT2/MT1
            Dc(v1, "24");
            Dc(vg, "-5");
            rl.Value = "24";
            rl.RatedPowerW = 50.0;
            rg.Value = "100";
            rg.RatedPowerW = 0.5;

            // Round-68: latched path carries 24 V / 24 ohm = 1.0 A
            // sustained — 40 mil (2.3 A rating, stress 0.19); the
            // 10-mil default melts (stress target 1.41).
            Fat(Wire(sheet, v1, "pos", am1, "1"), 40.0);
            Fat(Wire(sheet, am1, "2", rl, "1", 0, -15), 40.0);
            Fat(Wire(sheet, rl, "2", q1, "mt2"), 40.0);
            Fat(Wire(sheet, q1, "mt1", g2, "g"), 40.0);
            Wire(sheet, vg, "pos", rg, "1", 8, 0);
            Wire(sheet, rg, "2", q1, "g", 29, 0);
            Wire(sheet, vg, "neg", g3, "g");
            Fat(Wire(sheet, v1, "neg", g1, "g"), 40.0);
            StubP(sheet, vm1, "1", rl, "1");
            StubP(sheet, vm1, "2", rl, "2");
            StubP(sheet, vm2, "1", q1, "mt2");
            StubP(sheet, vm2, "2", q1, "mt1");
        }

        /// <summary>DIA (round-66): DB3 relaxation oscillator —
        /// 48 V charges 1 uF through 220k until the DIAC breaks
        /// over at ~32 V and dumps the cap through the LED +
        /// 330 ohm ballast (mirror: 32.0 V peak, 17 fires in
        /// 1.5 s). CH1 across the cap, CH2 across the LED.
        /// 11 parts.</summary>
        private static void BuildDia(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent rchg = sheet.AddComponent("resistor", 16, -14);
            SchematicComponent c1 = sheet.AddComponent("cap", 32, 0);
            c1.Rotation = 90;    // vertical charge reservoir to ground
            SchematicComponent x1 = sheet.AddComponent("diac-db3", 56, -14);
            SchematicComponent d1 = sheet.AddComponent("d-led-red", 72, -14);
            SchematicComponent rbal = sheet.AddComponent("resistor", 88, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 32, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 91, 14);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 44, 0);
            ch1.Rotation = 90;   // turned to face the vertical cap
            SchematicComponent ch2 = sheet.AddComponent("ch2", 72, -26);
            Dc(v1, "48");
            rchg.Value = "220k";
            rchg.RatedPowerW = 0.5;
            c1.Value = "1u";
            rbal.Value = "330";
            rbal.RatedPowerW = 1.0;

            Wire(sheet, v1, "pos", rchg, "1", 0, -14);
            Wire(sheet, rchg, "2", c1, "1", 32, -14);
            WireM(sheet, rchg, "2", x1, "a", 32, -14);
            Wire(sheet, c1, "2", g2, "g");
            Wire(sheet, x1, "k", d1, "A");
            Wire(sheet, d1, "K", rbal, "1");
            Wire(sheet, rbal, "2", g3, "g");
            Wire(sheet, v1, "neg", g1, "g");
            StubP(sheet, ch1, "1", c1, "1");
            StubP(sheet, ch1, "2", c1, "2");
            StubP(sheet, ch2, "1", d1, "A");
            StubP(sheet, ch2, "2", d1, "K");
        }

        /// <summary>OPA (round-67): uA741 voltage follower on
        /// +-15 V rails — the first op-amp example, and the first
        /// built in the named-ground style: every return ends at
        /// its OWN ground symbol (same default name "GND", tied by
        /// the engine) instead of one long bottom bus. Input
        /// 2 V + 1 Vpk at 1 kHz; CH1 across the source, CH2 across
        /// the output into a 10k load.</summary>
        private static void BuildOpa(SchematicSheet sheet)
        {
            // Round-70 layout: every rail is a straight run — the
            // +15 V top rail, the input line and the output line sit
            // exactly on their pin rows (no corner hops).
            SchematicComponent vp1 = sheet.AddComponent("vsource", 0, -12);
            SchematicComponent vn1 = sheet.AddComponent("vsource", 20, 12);
            SchematicComponent vin = sheet.AddComponent("vsource", 6, 1);
            SchematicComponent u1 = sheet.AddComponent("ua741", 32, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 44, 3);
            r1.Rotation = 90;   // vertical load: "1" up, "2" down
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent g2 = sheet.AddComponent("gnd", 6, 6);
            SchematicComponent g3 = sheet.AddComponent("gnd", 44, 10);
            SchematicComponent ch1 = sheet.AddComponent("ch1", -8, 1);
            ch1.Rotation = 90;   // turned to face the input source
            SchematicComponent ch2 = sheet.AddComponent("ch2", 44, -8);
            Dc(vp1, "15");
            Dc(vn1, "15");   // pos grounded: the neg terminal sits at -15 V
            vin.Value = "SINE(2 1 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            r1.Value = "10k";

            WireM(sheet, vp1, "pos", u1, "v+", 32, -15);
            WireM(sheet, vp1, "neg", g1, "g", -12, -9, -12, 6);
            WireM(sheet, vn1, "pos", g1, "g", 16, 9, 16, 10, 4, 10, 4, 6);
            WireM(sheet, vn1, "neg", u1, "v-", 24, 15, 24, 3, 32, 3);
            WireM(sheet, vin, "pos", u1, "in+", 26, -3, 26, -2);
            Wire(sheet, vin, "neg", g2, "g");
            Wire(sheet, u1, "out", r1, "1");
            Wire(sheet, r1, "2", g3, "g");
            WireM(sheet, u1, "out", u1, "in-", 36, 8, 34, 8, 34, 2);
            StubP(sheet, ch1, "1", vin, "pos");
            StubP(sheet, ch1, "2", vin, "neg");
            StubP(sheet, ch2, "1", r1, "1");
            WireM(sheet, ch2, "2", g3, "g", 47, 10);
        }

        /// <summary>OPB (round-67): LM358 non-inverting amplifier
        /// x11 on a single +12 V rail — v- tied straight to its own
        /// GND symbol (the 358's inputs swing to ground). 100 mVpk
        /// in at 1 kHz; CH1 across the input, CH2 across the output.</summary>
        private static void BuildOpb(SchematicSheet sheet)
        {
            // Round-70 layout: straight rails; Rf stands on top with
            // its right drop landing exactly on the output pin
            // column and its left drop one cell clear of in+.
            SchematicComponent vp1 = sheet.AddComponent("vsource", 0, -12);
            SchematicComponent vin = sheet.AddComponent("vsource", 6, 1);
            SchematicComponent u1 = sheet.AddComponent("lm358", 32, 0);
            SchematicComponent rf = sheet.AddComponent("resistor", 33, -7);
            SchematicComponent rg = sheet.AddComponent("resistor", 29, 10);
            rg.Rotation = 90;   // vertical divider leg: "1" up, "2" down
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent g2 = sheet.AddComponent("gnd", 6, 6);
            SchematicComponent g3 = sheet.AddComponent("gnd", 32, 8);
            SchematicComponent g4 = sheet.AddComponent("gnd", 29, 17);
            SchematicComponent ch1 = sheet.AddComponent("ch1", -8, 1);
            ch1.Rotation = 90;
            SchematicComponent ch2 = sheet.AddComponent("ch2", 46, -8);
            Dc(vp1, "12");
            vin.Value = "SINE(0 0.1 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            rf.Value = "10k";
            rg.Value = "1k";

            WireM(sheet, vp1, "pos", u1, "v+", 31, -15, 31, -3);
            WireM(sheet, vp1, "neg", g1, "g", -12, -9, -12, 6);
            WireM(sheet, vin, "pos", u1, "in+", 26, -3, 26, -2);
            Wire(sheet, vin, "neg", g2, "g");
            Wire(sheet, u1, "v-", g3, "g");
            WireM(sheet, u1, "out", rf, "2", 36, -7);
            WireM(sheet, rf, "1", u1, "in-", 33, 2);
            Wire(sheet, u1, "in-", rg, "1");
            Wire(sheet, rg, "2", g4, "g");
            StubP(sheet, ch1, "1", vin, "pos");
            StubP(sheet, ch1, "2", vin, "neg");
            StubP(sheet, ch2, "1", rf, "2");
            WireM(sheet, ch2, "2", g3, "g", 49, 8, 32, 8);
        }


        /// <summary>OPF (round-69): OP07C precision follower —
        /// OPA's follower geometry with the precision part and a
        /// 1.5 V + 0.5 Vpk input. Vos typ 75 uV lives in the
        /// model's diff law (round-69).</summary>
        private static void BuildOpf(SchematicSheet sheet)
        {
            // Round-70 layout: same straight-rail follower sheet as
            // OPA (the precision OP07C follower).
            SchematicComponent vp1 = sheet.AddComponent("vsource", 0, -12);
            SchematicComponent vn1 = sheet.AddComponent("vsource", 20, 12);
            SchematicComponent vin = sheet.AddComponent("vsource", 6, 1);
            SchematicComponent u1 = sheet.AddComponent("op07", 32, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 44, 3);
            r1.Rotation = 90;   // vertical load: "1" up, "2" down
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent g2 = sheet.AddComponent("gnd", 6, 6);
            SchematicComponent g3 = sheet.AddComponent("gnd", 44, 10);
            SchematicComponent ch1 = sheet.AddComponent("ch1", -8, 1);
            ch1.Rotation = 90;   // turned to face the input source
            SchematicComponent ch2 = sheet.AddComponent("ch2", 44, -8);
            Dc(vp1, "15");
            Dc(vn1, "15");   // pos grounded: the neg terminal sits at -15 V
            vin.Value = "SINE(1.5 0.5 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            r1.Value = "10k";

            WireM(sheet, vp1, "pos", u1, "v+", 32, -15);
            WireM(sheet, vp1, "neg", g1, "g", -12, -9, -12, 6);
            WireM(sheet, vn1, "pos", g1, "g", 16, 9, 16, 10, 4, 10, 4, 6);
            WireM(sheet, vn1, "neg", u1, "v-", 24, 15, 24, 3, 32, 3);
            WireM(sheet, vin, "pos", u1, "in+", 26, -3, 26, -2);
            Wire(sheet, vin, "neg", g2, "g");
            Wire(sheet, u1, "out", r1, "1");
            Wire(sheet, r1, "2", g3, "g");
            WireM(sheet, u1, "out", u1, "in-", 36, 8, 34, 8, 34, 2);
            StubP(sheet, ch1, "1", vin, "pos");
            StubP(sheet, ch1, "2", vin, "neg");
            StubP(sheet, ch2, "1", r1, "1");
            WireM(sheet, ch2, "2", g3, "g", 47, 10);
        }

        /// <summary>OPG (round-69): MCP6001 rail-to-rail follower
        /// on a single +5 V rail (v- grounded through its own
        /// symbol): 2.5 V + 0.5 Vpk in, out follows rail-close at
        /// 100 uA quiescent. Same named-ground geometry as OPA.</summary>
        private static void BuildOpg(SchematicSheet sheet)
        {
            // Round-70 layout: same straight-rail follower sheet as
            // OPA (the single-rail MCP6001 follower; the negative
            // source sits at 0 V so v- rests on ground).
            SchematicComponent vp1 = sheet.AddComponent("vsource", 0, -12);
            SchematicComponent vn1 = sheet.AddComponent("vsource", 20, 12);
            SchematicComponent vin = sheet.AddComponent("vsource", 6, 1);
            SchematicComponent u1 = sheet.AddComponent("mcp6001", 32, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 44, 3);
            r1.Rotation = 90;   // vertical load: "1" up, "2" down
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent g2 = sheet.AddComponent("gnd", 6, 6);
            SchematicComponent g3 = sheet.AddComponent("gnd", 44, 10);
            SchematicComponent ch1 = sheet.AddComponent("ch1", -8, 1);
            ch1.Rotation = 90;   // turned to face the input source
            SchematicComponent ch2 = sheet.AddComponent("ch2", 44, -8);
            Dc(vp1, "5");
            Dc(vn1, "0");
            vin.Value = "SINE(2.5 0.5 1000)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            r1.Value = "10k";

            WireM(sheet, vp1, "pos", u1, "v+", 32, -15);
            WireM(sheet, vp1, "neg", g1, "g", -12, -9, -12, 6);
            WireM(sheet, vn1, "pos", g1, "g", 16, 9, 16, 10, 4, 10, 4, 6);
            WireM(sheet, vn1, "neg", u1, "v-", 24, 15, 24, 3, 32, 3);
            WireM(sheet, vin, "pos", u1, "in+", 26, -3, 26, -2);
            Wire(sheet, vin, "neg", g2, "g");
            Wire(sheet, u1, "out", r1, "1");
            Wire(sheet, r1, "2", g3, "g");
            WireM(sheet, u1, "out", u1, "in-", 36, 8, 34, 8, 34, 2);
            StubP(sheet, ch1, "1", vin, "pos");
            StubP(sheet, ch1, "2", vin, "neg");
            StubP(sheet, ch2, "1", r1, "1");
            WireM(sheet, ch2, "2", g3, "g", 47, 10);
        }

        /// <summary>OPH (round-69): LM339 open-collector
        /// comparator — sine in (2.5 +- 1.5 V, 100 Hz) against a
        /// 2.5 V reference; the 10k pull-up to +5 V makes the
        /// high state (the output can only sink), and the LED
        /// branch lights on each low half-cycle. CH1 across the
        /// input source, CH2 across the output.</summary>
        private static void BuildOph(SchematicSheet sheet)
        {
            // Round-70 layout: the input source and its reference
            // stack on the left (vref rises one clean column to in-),
            // the pull-up stands vertical at the output pin, and
            // the LED branch runs straight out to ground.
            SchematicComponent vp1 = sheet.AddComponent("vsource", 0, -12);
            SchematicComponent vin = sheet.AddComponent("vsource", 6, 1);
            SchematicComponent vref = sheet.AddComponent("vsource", 20, 12);
            SchematicComponent u1 = sheet.AddComponent("lm339", 32, 0);
            SchematicComponent rpu = sheet.AddComponent("resistor", 40, -3);
            rpu.Rotation = 90;   // vertical pull-up: "1" up to +5, "2" down to out
            SchematicComponent led1 = sheet.AddComponent("led", 46, 0);
            SchematicComponent rled = sheet.AddComponent("resistor", 55, 0);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 6);
            SchematicComponent g2 = sheet.AddComponent("gnd", 6, 6);
            SchematicComponent g3 = sheet.AddComponent("gnd", 20, 19);
            SchematicComponent g4 = sheet.AddComponent("gnd", 32, 8);
            SchematicComponent g5 = sheet.AddComponent("gnd", 58, 6);
            SchematicComponent g6 = sheet.AddComponent("gnd", 44, 15);
            SchematicComponent ch1 = sheet.AddComponent("ch1", -8, 1);
            ch1.Rotation = 90;
            SchematicComponent ch2 = sheet.AddComponent("ch2", 44, 8);
            ch2.Rotation = 90;
            Dc(vp1, "5");
            Dc(vref, "2.5");
            vin.Value = "SINE(2.5 1.5 100)";
            vin.SourceNoise = 0.0;
            vin.SourceRipple = 0.0;
            rpu.Value = "10k";
            rled.Value = "330";
            rled.RatedPowerW = 1.0;

            WireM(sheet, vp1, "pos", u1, "v+", 32, -15);
            WireM(sheet, vp1, "neg", g1, "g", -12, -9, -12, 6);
            WireM(sheet, u1, "v+", rpu, "1", 40, -3);
            WireM(sheet, vin, "pos", u1, "in+", 26, -3, 26, -2);
            Wire(sheet, vin, "neg", g2, "g");
            WireM(sheet, vref, "pos", u1, "in-", 24, 9, 24, 2);
            Wire(sheet, vref, "neg", g3, "g");
            Wire(sheet, u1, "v-", g4, "g");
            Wire(sheet, rpu, "2", u1, "out");
            Wire(sheet, u1, "out", led1, "a");
            Wire(sheet, led1, "k", rled, "1");
            Wire(sheet, rled, "2", g5, "g");
            StubP(sheet, ch1, "1", vin, "pos");
            StubP(sheet, ch1, "2", vin, "neg");
            StubP(sheet, ch2, "1", led1, "a");
            Wire(sheet, ch2, "2", g6, "g");
        }

        /// <summary>XFA (round-69): EI48 230:12 mains transformer
        /// — 325 Vpk at 50 Hz in, ~16 Vpk across the 12 ohm load
        /// (regulation through DCR + leakage). The secondary
        /// carries ~1.3 A: its wires are gauged to 40 mil
        /// (round-68 law). CH1 across the primary, CH2 across
        /// the load.</summary>
        private static void BuildXfa(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 6, 1);
            v1.Value = "SINE(0 325 50)";
            v1.SourceNoise = 0.0;
            v1.SourceRipple = 0.0;
            SchematicComponent t1 = sheet.AddComponent("tx-ei48-5va", 24, 0);
            SchematicComponent r1 = sheet.AddComponent("resistor", 40, 1);
            r1.Rotation = 90;
            r1.Value = "12";
            r1.RatedPowerW = 25.0;
            SchematicComponent g1 = sheet.AddComponent("gnd", 20, 8);
            SchematicComponent g2 = sheet.AddComponent("gnd", 28, 8);
            SchematicComponent g3 = sheet.AddComponent("gnd", 40, 8);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 0, -3);
            ch1.Rotation = 90;
            SchematicComponent ch2 = sheet.AddComponent("ch2", 52, 1);
            ch2.Rotation = 90;
            g2.GroundName = "SGND";
            g3.GroundName = "SGND";

            WireM(sheet, v1, "pos", t1, "p1");
            WireM(sheet, v1, "neg", t1, "p2", 6, 2);
            WireM(sheet, t1, "p2", g1, "g");
            Fat(WireM(sheet, t1, "s1", r1, "1"), 40.0);
            Fat(WireM(sheet, r1, "2", g3, "g"), 40.0);
            WireM(sheet, t1, "s2", g2, "g");
            WireM(sheet, v1, "pos", ch1, "1", 2, -2, 2, -6);
            WireM(sheet, ch1, "2", v1, "neg", 4, 0, 4, 4);
            StubP(sheet, ch2, "1", r1, "1");
            StubP(sheet, ch2, "2", r1, "2");
        }

        /// <summary>FXB (round-69): EE16 pulse transformer 1:1 —
        /// 10 kHz square through 10 ohm into the primary; the
        /// secondary diode charges 100 uF for a 1k load. Primary
        /// peaks run ~1 A: gauged 40 mil (round-68 law). CH1
        /// across the drive, CH2 across the reservoir.</summary>
        private static void BuildFxb(SchematicSheet sheet)
        {
            SchematicComponent pg = sheet.AddComponent("pulse", 6, 1);
            pg.Value = "SQUARE(0 12 10k 50)";
            pg.SourceNoise = 0.0;
            pg.SourceRipple = 0.0;
            SchematicComponent rs = sheet.AddComponent("resistor", 16, -2);
            rs.Value = "10";
            rs.RatedPowerW = 15.0;   // Round-86: primary charge pulses ~1 A peak -- 5 W specimen cooked at switch-on (owner burn report)
            SchematicComponent t1 = sheet.AddComponent("tx-ee16-pulse", 30, 0);
            SchematicComponent d1 = sheet.AddComponent("d-1n4148", 44, -2);
            d1.DiodePowerW = 4.0;   // Round-86: the 1N4148's 0.5 W sheet rating burned on the reservoir charge pulses; R87: crest duty still tripped 2 W -- 4 W specimen
            d1.RatedPowerW = 4.0;
            SchematicComponent c1 = sheet.AddComponent("cap-pol", 56, -2);
            c1.Value = "100u";
            // Put the load on its own lower row.  A horizontal C1->load
            // wire would otherwise run through C1.2 and short the reservoir.
            SchematicComponent rl = sheet.AddComponent("resistor", 68, 8);
            rl.Value = "1k";
            SchematicComponent g1 = sheet.AddComponent("gnd", 26, 8);
            SchematicComponent g2 = sheet.AddComponent("gnd", 6, 8);
            SchematicComponent g3 = sheet.AddComponent("gnd", 71, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 34, 8);
            SchematicComponent g5 = sheet.AddComponent("gnd", 59, 4);
            SchematicComponent ch1 = sheet.AddComponent("ch1", 0, 0);
            ch1.Rotation = 90;
            // Both probe leads approach the reservoir from above, on
            // separate columns, so neither lead becomes a T-tap on the
            // other lead or on a power wire.
            SchematicComponent ch2 = sheet.AddComponent("ch2", 56, -14);
            g3.GroundName = "SGND";
            g4.GroundName = "SGND";
            g5.GroundName = "SGND";

            Fat(WireM(sheet, pg, "pos", rs, "1"), 40.0);
            Fat(WireM(sheet, rs, "2", t1, "p1"), 40.0);
            WireM(sheet, t1, "p2", g1, "g");
            WireM(sheet, pg, "neg", g2, "g");
            Fat(WireM(sheet, t1, "s1", d1, "A"), 40.0);
            Fat(WireM(sheet, d1, "K", c1, "1"), 40.0);
            // The load is across the reservoir: pin 1 is the
            // diode-charged node and pin 2 is the grounded return.
            WireM(sheet, c1, "1", rl, "1", 53, 8);
            WireM(sheet, c1, "2", g5, "g");
            WireM(sheet, rl, "2", g3, "g");
            WireM(sheet, t1, "s2", g4, "g");
            StubP(sheet, ch1, "1", pg, "pos");
            StubP(sheet, ch1, "2", pg, "neg");
            StubP(sheet, ch2, "1", c1, "1");
            StubP(sheet, ch2, "2", c1, "2");
        }

        /// <summary>FUS (round-69): T1A slow-blow fuse on a 24 V
        /// main rail into 4 ohm — 6 A through the element (6x
        /// In) melts it open in about a second; VM1 across the
        /// load and the main-rail ammeter tell the story
        /// (the LMP meter geometry). At 6 A sustained every
        /// wire in the loop is gauged to 200 mil (round-68
        /// law); the load is a 200 W part.</summary>
        private static void BuildFus(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent f1 = sheet.AddComponent("fuse-5x20-t1a", 16, -14);
            SchematicComponent r1 = sheet.AddComponent("resistor", 32, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 35, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 32, -24);
            Dc(v1, "24");
            r1.Value = "4";
            r1.RatedPowerW = 200.0;

            Fat(Wire(sheet, v1, "pos", am1, "1"), 200.0);
            Fat(Wire(sheet, am1, "2", f1, "1", 0, -14), 200.0);
            Fat(Wire(sheet, f1, "2", r1, "1"), 200.0);
            Fat(Wire(sheet, r1, "2", g2, "g"), 200.0);
            Fat(Wire(sheet, v1, "neg", g1, "g"), 200.0);
            StubP(sheet, vm1, "1", r1, "1");
            StubP(sheet, vm1, "2", r1, "2");
        }

        /// <summary>Round-71 (R5V/R12V/RLDO): a fixed linear
        /// regulator on a straight top rail — source, input
        /// ammeter, the part (adj tied to ground), output
        /// ammeter, reservoir cap and load, all loads dropping
        /// vertically to the ground row. VM1 reads the output
        /// straight off the part's own pins. 11 parts.</summary>
        /// <summary>Round-74: LM317 bench current source (R317I) —
        /// the regulator wired as a constant-current source, the
        /// classic battery-charger topology. The load (4.7 ohm
        /// standing in for the cell) hangs between OUT and ADJ
        /// and carries the full regulated current; the 1.25 ohm
        /// sense resistor ADJ-GND sets I = 1.25/R + Iadj ~ 1.0 A.
        /// VM1 reads the compliance voltage (OUT-GND).</summary>
        private static void BuildLm317Current(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, "8");
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent u1 = sheet.AddComponent("lm317", 20, -14);
            SchematicComponent rsense = sheet.AddComponent("resistor", 26, -10);
            rsense.Rotation = 90;
            rsense.Value = "1.25";
            rsense.RatedPowerW = 5.0;   // R85: carries the full ~1.05 A (1.38 W) -- the 0.25 W default burned it
            SchematicComponent rload = sheet.AddComponent("resistor", 32, -2);
            rload.Rotation = 90;
            rload.Value = "4.7";
            rload.RatedPowerW = 10.0;
            SchematicComponent c1 = sheet.AddComponent("cap-pol", 38, -8);
            c1.Rotation = 90;
            c1.Value = "100u";
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 32, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 38, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 45, 14);
            // The compliance meter sits beside COUT, with a short route to
            // the output-capacitor node rather than a lead across the input.
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 45, 4);
            vm1.Rotation = 90;

            Fat(WireM(sheet, v1, "pos", am1, "1"), 40.0);
            Fat(WireM(sheet, am1, "2", u1, "in", 0, -16), 40.0);
            Fat(WireM(sheet, u1, "out", c1, "1", 38, -14), 40.0);
            Fat(WireM(sheet, u1, "out", rsense, "1", 26, -14), 40.0);
            Fat(WireM(sheet, rsense, "2", u1, "adj", 13, -7, 13, -12), 60.0);
            Fat(WireM(sheet, rsense, "2", rload, "1", 32, -7), 60.0);
            Fat(WireM(sheet, rload, "2", g2, "g"), 60.0);
            Fat(WireM(sheet, c1, "2", g3, "g"), 40.0);
            Fat(WireM(sheet, v1, "neg", g1, "g"), 40.0);
            WireM(sheet, vm1, "1", u1, "out", 45, -16, 23, -16);
            WireM(sheet, vm1, "2", g4, "g");
        }

        /// <summary>Round-74: MT3608 boost bench (RBOOST) — 5 V
        /// to 12 V / 0.5 A. The inductor runs VIN->SW over the
        /// top of the part (the FB pin cell sits between them on
        /// the row), the catch diode bridges SW->OUT below, and
        /// the FB sense wire exits left and runs under the part
        /// to the divider (the in/gnd pins sandwich FB on the
        /// left column, so no straight exit exists).</summary>
        private static void BuildBoost(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, "5");
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent cin = sheet.AddComponent("cap-pol", 9, -8);
            cin.Rotation = 90;
            cin.Value = "47u";
            SchematicComponent l1 = sheet.AddComponent("ind", 11, -21);
            l1.Value = "10u";
            SchematicComponent u1 = sheet.AddComponent("mt3608", 20, -14);
            SchematicComponent d1 = sheet.AddComponent("d-1n5822", 27, -8);
            d1.Rotation = 270;
            SchematicComponent am2 = sheet.AddComponent("ammeter", 36, -14);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 45, -8);
            cout.Rotation = 90;
            cout.Value = "470u";
            SchematicComponent rload = sheet.AddComponent("resistor", 51, -14);
            rload.Value = "24";
            rload.RatedPowerW = 10.0;
            SchematicComponent rfb1 = sheet.AddComponent("resistor", 36, -6);
            rfb1.Rotation = 90;
            rfb1.Value = "22.8k";
            SchematicComponent rfb2 = sheet.AddComponent("resistor", 36, 3);
            rfb2.Rotation = 90;
            rfb2.Value = "1.2k";
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 9, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 15, 14);
            SchematicComponent g5 = sheet.AddComponent("gnd", 42, 14);
            SchematicComponent g6 = sheet.AddComponent("gnd", 58, 14);
            SchematicComponent g7 = sheet.AddComponent("gnd", 36, 14);
            SchematicComponent g8 = sheet.AddComponent("gnd", 50, 14);
            // The output meter is vertical beside the load, leaving the
            // feedback divider's sense column free of meter leads.
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 44, 20);
            vm1.Rotation = 270;

            Fat(WireM(sheet, v1, "pos", am1, "1"), 100.0);
            Fat(WireM(sheet, am1, "2", u1, "in", 0, -16, 9, -16, 11, -16), 100.0);
            Fat(WireM(sheet, am1, "1", cin, "1", 0, -6, 6, -6, 6, -11), 100.0);
            Fat(WireM(sheet, cin, "2", g2, "g"), 100.0);
            Fat(WireM(sheet, u1, "in", l1, "1", 11, -16, 11, -21), 60.0);
            Fat(WireM(sheet, l1, "2", u1, "sw", 23, -21), 60.0);
            Fat(WireM(sheet, u1, "gnd", g3, "g", 15, -12), 100.0);
            // FB leaves the sandwiched left pin, passes below the local
            // ground returns, and approaches the divider from its own
            // column.  The catch-diode lead stays to the right of that
            // column instead of crossing the feedback sense wire.
            WireM(sheet, u1, "fb", rfb1, "2", 18, -14, 18, -6, 33, -6, 33, -3);
            // 2027-01-05 sweep: the catch diode was wired
            // backwards for a boost (K at SW, A at OUT — the buck
            // pattern copied over): no charge path existed, FB
            // stayed 0 and duty wound to the 0.92 ceiling. Boost
            // needs A at SW, K at OUT.
            // 2027-01-16: route LEFT of the diode column. The
            // old via (27,-14) ran the copper straight through
            // the K pin cell (27,-11); SplitWire taps every
            // vertex cell on the path, so the catch diode was
            // shorted A-K by its own lead wire and never
            // conducted (vd=0, branch=0 at every falling edge
            // capture, 01-13..16 logs). Via x=25 keeps every
            // cell on the path pin-free until the A cell.
            Fat(WireM(sheet, u1, "sw", d1, "A", 25, -14, 25, -3), 100.0);
            Fat(WireM(sheet, d1, "K", am2, "1", 29, -5, 29, -14), 100.0);
            Fat(WireM(sheet, am2, "2", rload, "1", 45, -14), 60.0);
            Fat(WireM(sheet, am2, "2", cout, "1", 45, -14), 60.0);
            Fat(WireM(sheet, cout, "2", g5, "g", 45, 0, 42, 0), 60.0);
            Fat(WireM(sheet, rload, "2", g6, "g"), 60.0);
            WireM(sheet, rfb1, "1", am2, "2", 39, -9);
            WireM(sheet, rfb1, "2", rfb2, "1");
            WireM(sheet, rfb2, "2", g7, "g");
            Fat(WireM(sheet, v1, "neg", g1, "g"), 100.0);
            WireM(sheet, vm1, "1", am2, "2", 62, 23, 62, -17, 39, -17);
            WireM(sheet, vm1, "2", g8, "g");
        }

        /// <summary>Round-75: isolated AC-DC flyback module bench
        /// (RFLY) — 230 VAC mains (325 Vpk sine) into the module,
        /// 12 V / 1 A on the floating output pair. The output
        /// return ties to a lab ground term only so the meters
        /// have a datum; electrically the pair floats.</summary>
        private static void BuildFlyback(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            v1.Value = "SINE(0 325 50)";
            v1.SourceNoise = 0.0;
            v1.SourceRipple = 0.0;
            v1.SourceRpOhm = 0.0;
            v1.SourceRnOhm = 0.0;
            v1.SourceVarFreqHz = 50.0;
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent u1 = sheet.AddComponent("acdc-flyback-12", 20, -14);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 38, -8);
            cout.Rotation = 90;
            cout.Value = "470u";
            SchematicComponent rload = sheet.AddComponent("resistor", 47, -16);
            rload.Value = "12";
            rload.RatedPowerW = 25.0;
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 23, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 38, 14);
            SchematicComponent g5 = sheet.AddComponent("gnd", 50, 14);
            SchematicComponent g6 = sheet.AddComponent("gnd", 41, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 44, 0);

            Fat(WireM(sheet, v1, "pos", am1, "1"), 60.0);
            Fat(WireM(sheet, am1, "2", u1, "l", 0, -16), 60.0);
            Fat(WireM(sheet, v1, "neg", u1, "n", 6, 3, 6, -12), 60.0);
            Fat(WireM(sheet, u1, "ognd", g3, "g"), 60.0);
            Fat(WireM(sheet, u1, "out", rload, "1", 38, -16), 60.0);
            Fat(WireM(sheet, u1, "out", cout, "1", 38, -16), 60.0);
            Fat(WireM(sheet, cout, "2", g4, "g"), 60.0);
            Fat(WireM(sheet, rload, "2", g5, "g"), 60.0);
            Fat(WireM(sheet, v1, "neg", g1, "g"), 60.0);
            WireM(sheet, vm1, "1", cout, "1", 41, -11);
            WireM(sheet, vm1, "2", g6, "g");
        }

        /// <summary>Round-76: controller-level flyback bench
        /// (RFLYC) — bridge + bulk cap, UC3843 driving an
        /// external NMOS through a re-fielded generic
        /// transformer (Lm 220 uH, 8:1), 0.47 ohm CS sense,
        /// Schottky secondary, 38k/10k divider on the 2.5 V FB.
        /// The FB sense wire exits left from the controller
        /// (vin/gnd sandwich it) and runs under the primary
        /// to the secondary divider.</summary>
        private static void BuildFlybackCtrl(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            v1.Value = "SINE(0 325 50)";
            v1.SourceNoise = 0.0;
            v1.SourceRipple = 0.0;
            v1.SourceRpOhm = 0.0;
            v1.SourceRnOhm = 0.0;
            v1.SourceVarFreqHz = 50.0;
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent f1 = sheet.AddComponent("fuse-5x20-t1a", 8, -16);   // R85: was 4 cells from the NTC -- bodies overlapped
            SchematicComponent ntc = sheet.AddComponent("resistor", 17, -16);
            ntc.Value = "10";
            ntc.RatedPowerW = 250.0;   // R85: inrush-surge rated (the limiter job); R87: 5 W still tripped on the first bulk charge (owner) -- 25 W surge specimen (MF72-class I2t); 2027-01-08 sweep3: 25 W STILL tripped at t=20 ms -- the sustained-AvgW law (>limit for 10 ms sim) sees the bulk-charge pulses, borderline vs step path (burned run1, clean runs3/4). A 10D-class limiter's surge I2t is ~5 J class vs the law's 0.25 J-equivalent at 25 W; rate the specimen 250 W so the law judges steady overload, not the charge transient.
            SchematicComponent brg = sheet.AddComponent("d-bridge", 26, -16);
            brg.DiodePowerW = 3.0;   // Round-86: 2 A-class bridge specimen (the 1.5 W generic cooked on bulk-charge inrush -- owner report)
            brg.RatedPowerW = 3.0;
            SchematicComponent cbulk = sheet.AddComponent("cap-pol", 38, -10);
            cbulk.Rotation = 90;
            cbulk.Value = "47u";
            // 2027-01-05 sweep: the bulk cap sits on rectified
            // 230 VAC (~325 Vpk) but carried the 50 V default
            // rating — the puncture law (Engine cap loop,
            // |dv| > RatedVoltageV) failed it short at t=1.4 ms
            // in every run. A 400 V specimen is the part this
            // bench actually uses.
            cbulk.RatedVoltageV = 400.0;
            SchematicComponent u1 = sheet.AddComponent("uc3843-fly", 54, -13);
            SchematicComponent q1 = sheet.AddComponent("nmos", 70, -16);
            // 2027-01-06 sweep2: the generic nmos part carries
            // the 0.25 W field-default rating, so the primary
            // switch "burned" on its first hard conduction
            // points (|Vds*Id| > 0.25 W at converged march
            // points). The library describes this part as the
            // generic IRF540-class device; rate this specimen
            // at that headline class (100 W, as m-irf540n).
            q1.RatedPowerW = 100.0;
            SchematicComponent rsense = sheet.AddComponent("resistor", 70, -6);
            rsense.Rotation = 90;
            rsense.Value = "0.47";
            rsense.RatedPowerW = 2.0;   // R85: primary-peak sense dissipation
            SchematicComponent xf = sheet.AddComponent("transformer", 84, -16);
            xf.Value = "8:1";
            xf.XfRatioN = 0.125;
            xf.XfLmH = 220e-6;
            xf.XfIsatA = 2.5;
            xf.XfR1Ohm = 0.35;
            xf.XfR2Ohm = 0.02;
            xf.XfLlk1H = 2e-6;
            SchematicComponent d2 = sheet.AddComponent("d-1n5822", 96, -16);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 108, -10);
            cout.Rotation = 90;
            cout.Value = "470u";
            SchematicComponent rload = sheet.AddComponent("resistor", 118, -16);
            rload.Value = "12";
            rload.RatedPowerW = 25.0;
            SchematicComponent rfb1 = sheet.AddComponent("resistor", 118, -2);
            rfb1.Rotation = 90;
            rfb1.Value = "38k";
            SchematicComponent rfb2 = sheet.AddComponent("resistor", 118, 8);
            rfb2.Rotation = 90;
            rfb2.Value = "10k";
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 32, -24);
            g2.Rotation = 180;
            SchematicComponent g3 = sheet.AddComponent("gnd", 38, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 48, 14);
            SchematicComponent g5 = sheet.AddComponent("gnd", 70, 14);
            SchematicComponent g6 = sheet.AddComponent("gnd", 88, 14);
            SchematicComponent g7 = sheet.AddComponent("gnd", 108, 14);
            SchematicComponent g8 = sheet.AddComponent("gnd", 121, -24);
            g8.Rotation = 180;
            SchematicComponent g9 = sheet.AddComponent("gnd", 118, 14);
            SchematicComponent g10 = sheet.AddComponent("gnd", 109, -34);
            g10.Rotation = 180;
            SchematicComponent g11 = sheet.AddComponent("gnd", 16, -24);
            g11.Rotation = 180;
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 106, -24);
            // 2027-01-06 sweep: UC3843 VIN was wired straight to
            // the rectified bulk (~325 Vpk) — far past the 30 V
            // abs-max — so U1 burned at t~12 ms in every run.
            // Offline controllers feed VCC through an HV startup
            // resistor with a zener clamp (15 V here, holding the
            // operating draw while the bulk is rectified mains);
            // cvin stiffens the rail.
            SchematicComponent rvin = sheet.AddComponent("resistor", 45, -15);
            rvin.Value = "15k";
            rvin.RatedPowerW = 25.0;
            SchematicComponent dzv = sheet.AddComponent("d-zener", 51, -6);
            dzv.Rotation = 270;   // cathode up (to VIN), anode down
            dzv.DiodeBreakdownV = 15.0;
            dzv.DiodeMaxReverseV = 15.0;
            SchematicComponent cvin = sheet.AddComponent("cap-pol", 54, -6);
            cvin.Rotation = 90;
            cvin.Value = "10u";

            Fat(WireM(sheet, v1, "pos", am1, "1"), 60.0);
            Fat(WireM(sheet, am1, "2", f1, "1", 4, -16), 60.0);
            Fat(WireM(sheet, f1, "2", ntc, "1"), 60.0);
            Fat(WireM(sheet, ntc, "2", brg, "AC1"), 60.0);
            Fat(WireM(sheet, brg, "AC2", g2, "g", 32, -19), 60.0);
            Fat(WireM(sheet, brg, "N", g11, "g", 21, -24), 60.0);
            Fat(WireM(sheet, brg, "P", cbulk, "1"), 60.0);
            Fat(WireM(sheet, cbulk, "1", rvin, "1", 40, -15), 60.0);
            Fat(WireM(sheet, rvin, "2", u1, "vin", 51, -15), 60.0);
            WireM(sheet, u1, "vin", dzv, "K", 51, -9);
            WireM(sheet, dzv, "A", g4, "g", 51, -3, 48, -3);
            WireM(sheet, u1, "vin", cvin, "1", 54, -9);
            WireM(sheet, cvin, "2", g4, "g", 54, -3, 48, -3);
            Fat(WireM(sheet, cbulk, "2", g3, "g"), 60.0);
            Fat(WireM(sheet, u1, "gnd", g4, "g", 48, -8), 60.0);
            WireM(sheet, u1, "gate", q1, "g", 58, -16);
            Fat(WireM(sheet, u1, "cs", q1, "s", 59, -13), 60.0);
            Fat(WireM(sheet, q1, "s", rsense, "1"), 60.0);
            WireM(sheet, q1, "b", q1, "s", 73, -13);
            Fat(WireM(sheet, rsense, "2", g5, "g"), 60.0);
            Fat(WireM(sheet, q1, "d", xf, "p1", 76, -19, 76, -18), 60.0);
            // Primary return stays on the BULK node (upstream
            // of the startup resistor), not the clamped VIN pin.
            Fat(WireM(sheet, xf, "p2", cbulk, "1", 81, -15, 81, -18, 78, -21, 40, -21, 40, -15), 60.0);
            WireM(sheet, u1, "fb", rfb1, "2", 44, -13, 44, 19, 122, 19, 122, 5);
            Fat(WireM(sheet, xf, "s1", d2, "A", 91, -18, 91, -16), 60.0);
            Fat(WireM(sheet, xf, "s2", g6, "g"), 60.0);
            Fat(WireM(sheet, d2, "K", rload, "1"), 60.0);
            Fat(WireM(sheet, d2, "K", cout, "1", 102, -13), 60.0);
            Fat(WireM(sheet, rload, "1", rfb1, "1", 115, -5), 60.0);
            Fat(WireM(sheet, cout, "2", g7, "g"), 60.0);
            WireM(sheet, rfb1, "2", rfb2, "1");
            WireM(sheet, rfb2, "2", g9, "g");
            Fat(WireM(sheet, rload, "2", g8, "g"), 60.0);
            Fat(WireM(sheet, v1, "neg", g1, "g"), 60.0);
            WireM(sheet, vm1, "1", d2, "K", 99, -20);
            WireM(sheet, vm1, "2", g10, "g");
        }

        private static void BuildRegFixed(SchematicSheet sheet,
            string partId, string vin, string rload, double rWatts)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, vin);
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent u1 = sheet.AddComponent(partId, 20, -14);
            SchematicComponent am2 = sheet.AddComponent("ammeter", 30, -14);
            SchematicComponent c1 = sheet.AddComponent("cap-pol", 38, -8);
            c1.Rotation = 90;
            c1.Value = "100u";
            SchematicComponent r1 = sheet.AddComponent("resistor", 47, -14);
            r1.Value = rload;
            r1.RatedPowerW = rWatts;
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 17, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 38, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 30, 14);
            SchematicComponent g5 = sheet.AddComponent("gnd", 50, 14);
            // A vertical meter sits between the output rail and its local
            // ground return, instead of sending two long horizontal leads
            // across the regulator sheet.
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 30, 4);
            vm1.Rotation = 90;

            Fat(WireM(sheet, v1, "pos", am1, "1"), 40.0);
            Fat(WireM(sheet, am1, "2", u1, "in", 0, -16), 40.0);
            Fat(WireM(sheet, u1, "out", am2, "1"), 40.0);
            Fat(WireM(sheet, am2, "2", r1, "1"), 40.0);
            Fat(WireM(sheet, am2, "2", c1, "1", 38, -14), 40.0);
            Fat(WireM(sheet, c1, "2", g3, "g"), 40.0);
            Fat(WireM(sheet, r1, "2", g5, "g"), 40.0);
            Fat(WireM(sheet, v1, "neg", g1, "g"), 40.0);
            WireM(sheet, u1, "adj", g4, "g");
            WireM(sheet, vm1, "1", am2, "1", 27, 1);
            WireM(sheet, vm1, "2", g2, "g");
        }

        /// <summary>Round-71 (RADJ): the LM317 floating-reference
        /// divider — R1 (240 ohm) OUT-ADJ, R2 (1.5k) ADJ-GND,
        /// output cap + 100 ohm load on the same straight rail.
        /// VM1 reads the true output against ground. 12 parts.</summary>
        private static void BuildRegAdj(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, "15");
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent u1 = sheet.AddComponent("lm317", 20, -14);
            SchematicComponent r1 = sheet.AddComponent("resistor", 26, -10);
            r1.Rotation = 90;
            r1.Value = "240";
            SchematicComponent r2 = sheet.AddComponent("resistor", 13, 0);
            r2.Rotation = 90;
            r2.Value = "1.5k";
            SchematicComponent c1 = sheet.AddComponent("cap-pol", 30, -8);
            c1.Rotation = 90;
            c1.Value = "100u";
            SchematicComponent rload = sheet.AddComponent("resistor", 39, -14);
            rload.Value = "100";
            rload.RatedPowerW = 10.0;
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 13, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 30, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 42, 14);
            SchematicComponent g5 = sheet.AddComponent("gnd", 36, 14);
            // Keep the meter directly above the load; both leads are short
            // verticals and the positive lead reads the same output node as
            // U1.out through RLOAD.1.
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 48, 8);
            vm1.Rotation = 180;

            Fat(WireM(sheet, v1, "pos", am1, "1"), 40.0);
            Fat(WireM(sheet, am1, "2", u1, "in", 0, -16), 40.0);
            Fat(WireM(sheet, u1, "out", rload, "1", 30, -14), 40.0);
            WireM(sheet, u1, "out", r1, "1", 26, -14);
            WireM(sheet, r1, "2", u1, "adj", 26, -12);
            WireM(sheet, u1, "adj", r2, "1", 13, -12);
            WireM(sheet, r2, "2", g4, "g");
            Fat(WireM(sheet, rload, "1", c1, "1", 30, -14), 40.0);
            Fat(WireM(sheet, c1, "2", g3, "g"), 40.0);
            Fat(WireM(sheet, rload, "2", g2, "g"), 40.0);
            Fat(WireM(sheet, v1, "neg", g1, "g"), 40.0);
            WireM(sheet, vm1, "1", u1, "out", 51, -17, 23, -17);
            WireM(sheet, vm1, "2", g5, "g", 43, 8, 43, 20, 40, 20, 40, 10, 36, 10);
        }

        /// <summary>Round-72 (RBUCK): the LM2596-5.0 buck bench
        /// per datasheet Fig 9-10 — input ammeter, CIN shunt,
        /// the part with FB routed OVER THE TOP to the output
        /// (away from the switch node, as the datasheet begs),
        /// catch Schottky dropping from SW, 47 uH, output
        /// ammeter, COUT and the 5 ohm load on the straight
        /// output rail. 16 parts.</summary>
        private static void BuildBuck(SchematicSheet sheet,
            string partId, string indVal)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, "12");
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent cin = sheet.AddComponent("cap-pol", 9, -8);
            cin.Rotation = 90;
            cin.Value = "470u";
            SchematicComponent u1 = sheet.AddComponent(partId, 20, -14);
            SchematicComponent d1 = sheet.AddComponent("d-1n5822", 26, -8);
            d1.Rotation = 270;
            SchematicComponent l1 = sheet.AddComponent("ind", 32, -14);
            l1.Value = indVal;
            l1.IndDcrOhm = 0.05;
            SchematicComponent am2 = sheet.AddComponent("ammeter", 41, -14);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 50, -8);
            cout.Rotation = 90;
            cout.Value = "220u";
            SchematicComponent r1 = sheet.AddComponent("resistor", 56, -14);
            r1.Value = "5";
            r1.RatedPowerW = 10.0;
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 9, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 13, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 26, 14);
            SchematicComponent g5 = sheet.AddComponent("gnd", 50, 14);
            SchematicComponent g6 = sheet.AddComponent("gnd", 59, 14);
            SchematicComponent g8 = sheet.AddComponent("gnd", 44, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 44, 4);
            vm1.Rotation = 90;

            Fat(WireM(sheet, v1, "pos", am1, "1"), 60.0);
            Fat(WireM(sheet, am1, "2", u1, "in", 0, -16, 9, -16), 60.0);
            Fat(WireM(sheet, am1, "1", cin, "1", 0, -6, 6, -6, 6, -11), 60.0);
            Fat(WireM(sheet, cin, "2", g2, "g"), 60.0);   // R85: CIN return pulse current
            Fat(WireM(sheet, u1, "gnd", g3, "g", 13, -12), 60.0);   // R85: switch return current (west escape clears the ONOFF/IPK pin)
            WireM(sheet, u1, "fb", l1, "2", 18, -14, 18, -20, 31, -20, 31, -14);
            Fat(WireM(sheet, u1, "sw", l1, "1", 26, -14), 60.0);
            Fat(WireM(sheet, u1, "sw", d1, "K", 26, -14), 60.0);
            Fat(WireM(sheet, d1, "A", g4, "g"), 60.0);
            Fat(WireM(sheet, l1, "2", am2, "1"), 60.0);
            Fat(WireM(sheet, am2, "2", r1, "1", 50, -14), 60.0);
            Fat(WireM(sheet, am2, "2", cout, "1", 50, -14), 60.0);
            Fat(WireM(sheet, cout, "2", g5, "g"), 60.0);
            Fat(WireM(sheet, r1, "2", g6, "g"), 60.0);
            Fat(WireM(sheet, v1, "neg", g1, "g"), 60.0);
            WireM(sheet, vm1, "1", am2, "2");
            WireM(sheet, vm1, "2", g8, "g");
        }

        /// <summary>LMP (round-66): 12 V/21 W incandescent lamp
        /// on 6 V — cold surge ~14x rated current on switch-on,
        /// settling to ~1.2 A / ~7.2 W with a warm glow
        /// (DiodeLight ~0.34). Overdrive it (try 30 V) and the
        /// filament melts open. VM1 across the filament,
        /// ammeter in the main rail (round-67 DC meters).
        /// 6 parts.</summary>
        private static void BuildLmp(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, "6");
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent l1 = sheet.AddComponent("lamp-12v21w", 20, -14);
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 23, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 24, -24);

            Fat(WireM(sheet, v1, "pos", am1, "1"), 60.0);
            Fat(WireM(sheet, am1, "2", l1, "1", 0, -14), 60.0);
            Fat(WireM(sheet, l1, "2", g2, "g"), 60.0);
            Fat(WireM(sheet, v1, "neg", g1, "g"), 60.0);
            WireM(sheet, vm1, "1", l1, "1", 17, -24);
            WireM(sheet, vm1, "2", l1, "2", 27, -14);
        }

        /// <summary>KREL (R83): the relay bench — the 4-pin tact
        /// feeds the 2N3904 driver, the driver sinks the SRD-05VDC
        /// coil (the L/R pull-in transient and the pull-in/drop-out
        /// hysteresis are the real physics), the 1N4148 catches the
        /// opening spike, and the Form C contact switches the 12 V
        /// lamp. Press and release the tact; watch the pull-in at
        /// ~53 mA, the ~5 ms contact bounce on AM2, and the drop-out
        /// release. Coil side ~71 mA: 10 mil wires never warm.
        /// Contact side 1.75 A warm / ~14x cold surge: 100 mil.</summary>
        private static void BuildKrel(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, "5");
            SchematicComponent s1 = sheet.AddComponent("sw-tact4", 12, -8);
            SchematicComponent r1 = sheet.AddComponent("resistor", 20, -8);
            r1.Value = "1k";
            SchematicComponent q1 = sheet.AddComponent("q-2n3904", 30, -4);
            SchematicComponent k1 = sheet.AddComponent("relay-srd-5v", 44, -6);
            SchematicComponent d1 = sheet.AddComponent("d-1n4148", 38, -10);
            d1.Rotation = 270;
            SchematicComponent v2 = sheet.AddComponent("vsource", 0, 12);
            Dc(v2, "12");
            SchematicComponent am2 = sheet.AddComponent("ammeter", 30, 12);
            SchematicComponent l1 = sheet.AddComponent("lamp-12v21w", 66, 12);
            SchematicComponent g1 = sheet.AddComponent("gnd", -4, 16);
            SchematicComponent gq = sheet.AddComponent("gnd", 24, 16);
            SchematicComponent g3 = sheet.AddComponent("gnd", 69, 16);
            SchematicComponent g4 = sheet.AddComponent("gnd", 0, 16);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 60, 2);

            // the coil side (~71 mA) -- the tact's pair jumpers and
            // its ONE contact live inside the part (pins 1-2 / 3-4)
            WireM(sheet, v1, "pos", s1, "1", 0, -9);
            WireM(sheet, s1, "3", r1, "1", 9, -4, 17, -4);
            WireM(sheet, r1, "2", q1, "b", 27, -8);
            WireM(sheet, q1, "c", k1, "a2", 38, -6, 38, -4);
            WireM(sheet, q1, "e", gq, "g", 24, -2);
            WireM(sheet, k1, "a1", v1, "pos", 41, -12, 0, -12);
            WireM(sheet, d1, "K", k1, "a1", 43, -13, 43, -8);
            WireM(sheet, d1, "A", k1, "a2", 38, -4);
            WireM(sheet, v1, "neg", g1, "g", -4, 3);
            Fat(WireM(sheet, v2, "pos", am2, "2", 6, 9, 6, 19, 33, 19), 100.0);
            Fat(WireM(sheet, am2, "1", k1, "c", 27, 0, 44, 0, 44, -6), 100.0);
            Fat(WireM(sheet, k1, "no", l1, "1", 50, -4, 50, 12), 100.0);
            Fat(WireM(sheet, l1, "2", g3, "g"), 100.0);
            Fat(WireM(sheet, v2, "neg", g4, "g"), 100.0);
            WireM(sheet, vm1, "1", l1, "1", 56, 2, 56, 12);
            WireM(sheet, vm1, "2", l1, "2", 69, 2);
        }

        /// <summary>RTRIM (R83): the multiturn trimmer divider —
        /// 12 V across the 10k 3-terminal track, a 10k load and VM1
        /// on the wiper. Drag the TRIMMER slider in Properties and
        /// the divider retunes LIVE (the PotSplit law reads the
        /// wiper position every sub-step). ~1.2 mA everywhere:
        /// 10 mil wires never warm.</summary>
        private static void BuildRtrim(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, "12");
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent t1 = sheet.AddComponent("trim-mt10k", 18, -12);
            t1.PotPosition = 0.5;   // Round-86: explicit mid-track -- the part default left the wiper at the grounded end (owner read ~230 uV)
            SchematicComponent r2 = sheet.AddComponent("resistor", 18, 2);
            r2.Rotation = 90;
            r2.Value = "10k";
            SchematicComponent g1 = sheet.AddComponent("gnd", 27, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 18, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 7, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 10, -6);
            vm1.Rotation = 180;

            WireM(sheet, v1, "pos", am1, "1");
            WireM(sheet, am1, "2", t1, "a", 0, -12);
            WireM(sheet, t1, "b", g1, "g", 27, -12);
            WireM(sheet, t1, "w", r2, "1");
            WireM(sheet, r2, "2", g3, "g");
            WireM(sheet, v1, "neg", g2, "g");
            WireM(sheet, vm1, "1", r2, "1", 15, -6, 15, -1);
            WireM(sheet, vm1, "2", g4, "g");
        }

        /// <summary>R340 (R83): the MC34063 buck bench — 12 V in,
        /// ~5 V out at 0.5 A (10 ohm) through the 100 uH ferrite
        /// drum (ind-drum-100u) with a 1N5822 catch Schottky and
        /// the 15k/5.1k divider on the 1.25 V reference. The IPK
        /// pin is left open — the ~1.5 A peak limit runs inside the
        /// switching law. Input ~0.2 A + ripple, output 0.5 A:
        /// 40 mil everywhere (stress <= ~0.25).</summary>
        private static void BuildR340(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, "12");
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent cin = sheet.AddComponent("cap-pol", 9, -8);
            cin.Rotation = 90;
            cin.Value = "470u";
            SchematicComponent u1 = sheet.AddComponent("mc34063", 20, -14);
            SchematicComponent d1 = sheet.AddComponent("d-1n5822", 26, -8);
            d1.Rotation = 270;
            SchematicComponent l1 = sheet.AddComponent("ind-drum-100u", 32, -14);
            SchematicComponent am2 = sheet.AddComponent("ammeter", 41, -14);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 50, -8);
            cout.Rotation = 90;
            cout.Value = "220u";
            SchematicComponent r1 = sheet.AddComponent("resistor", 56, -14);
            r1.Value = "10";
            r1.RatedPowerW = 5.0;   // R85: 5 V into 10 ohm = 2.5 W working -- 2 W was under-rated
            SchematicComponent rf1 = sheet.AddComponent("resistor", 34, -20);
            rf1.Value = "15k";
            SchematicComponent rf2 = sheet.AddComponent("resistor", 48, -20);
            rf2.Value = "5.1k";
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 9, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 13, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 26, 14);
            SchematicComponent g5 = sheet.AddComponent("gnd", 50, 14);
            SchematicComponent g6 = sheet.AddComponent("gnd", 59, 14);
            SchematicComponent g7 = sheet.AddComponent("gnd", 64, 14);
            SchematicComponent g8 = sheet.AddComponent("gnd", 44, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 44, 4);
            vm1.Rotation = 90;

            Fat(WireM(sheet, v1, "pos", am1, "1"), 60.0);
            Fat(WireM(sheet, am1, "2", u1, "in", 0, -16, 9, -16), 60.0);
            Fat(WireM(sheet, am1, "1", cin, "1", 0, -6, 6, -6, 6, -11), 60.0);
            Fat(WireM(sheet, cin, "2", g2, "g"), 60.0);   // R85: CIN return pulse current
            Fat(WireM(sheet, u1, "gnd", g3, "g", 13, -12), 60.0);   // R85: switch return current (west escape clears the ONOFF/IPK pin)
            WireM(sheet, u1, "fb", rf1, "2", 18, -14, 18, -23, 37, -23);
            WireM(sheet, rf1, "1", l1, "2", 31, -14);
            WireM(sheet, rf1, "2", rf2, "1");
            WireM(sheet, rf2, "2", g7, "g", 51, -24, 64, -24);
            Fat(WireM(sheet, u1, "sw", l1, "1", 26, -14), 60.0);
            Fat(WireM(sheet, u1, "sw", d1, "K", 26, -14), 60.0);
            Fat(WireM(sheet, d1, "A", g4, "g"), 60.0);
            Fat(WireM(sheet, l1, "2", am2, "1"), 60.0);
            Fat(WireM(sheet, am2, "2", r1, "1", 50, -14), 60.0);
            Fat(WireM(sheet, am2, "2", cout, "1", 50, -14), 60.0);
            Fat(WireM(sheet, cout, "2", g5, "g"), 60.0);
            Fat(WireM(sheet, r1, "2", g6, "g"), 60.0);
            Fat(WireM(sheet, v1, "neg", g1, "g"), 60.0);
            WireM(sheet, vm1, "1", am2, "2");
            WireM(sheet, vm1, "2", g8, "g");
        }

        /// <summary>R257A (R83): the LM2576-ADJ adjustable buck —
        /// the SAME 52 kHz switching law as R2576 with the rail set
        /// by the external FB divider (8.2k/2.74k on the 1.23 V
        /// reference -> ~4.9 V into 5 ohm). Retune either divider
        /// resistor live and the loop walks to the new rail. 1 A
        /// class: 60 mil everywhere (stress <= ~0.37).</summary>
        private static void BuildR257adj(SchematicSheet sheet)
        {
            SchematicComponent v1 = sheet.AddComponent("vsource", 0, 0);
            Dc(v1, "12");
            SchematicComponent am1 = sheet.AddComponent("ammeter", 0, -9);
            am1.Rotation = 270;
            SchematicComponent cin = sheet.AddComponent("cap-pol", 9, -8);
            cin.Rotation = 90;
            cin.Value = "470u";
            SchematicComponent u1 = sheet.AddComponent("lm2576-adj", 20, -14);
            SchematicComponent d1 = sheet.AddComponent("d-1n5822", 26, -8);
            d1.Rotation = 270;
            SchematicComponent l1 = sheet.AddComponent("ind", 32, -14);
            l1.Value = "68u";
            l1.IndDcrOhm = 0.05;
            SchematicComponent am2 = sheet.AddComponent("ammeter", 41, -14);
            SchematicComponent cout = sheet.AddComponent("cap-pol", 50, -8);
            cout.Rotation = 90;
            cout.Value = "220u";
            SchematicComponent r1 = sheet.AddComponent("resistor", 56, -14);
            r1.Value = "5";
            r1.RatedPowerW = 10.0;
            SchematicComponent rf1 = sheet.AddComponent("resistor", 34, -20);
            rf1.Value = "8.2k";
            SchematicComponent rf2 = sheet.AddComponent("resistor", 48, -20);
            rf2.Value = "2.74k";
            SchematicComponent g1 = sheet.AddComponent("gnd", 0, 14);
            SchematicComponent g2 = sheet.AddComponent("gnd", 9, 14);
            SchematicComponent g3 = sheet.AddComponent("gnd", 13, 14);
            SchematicComponent g4 = sheet.AddComponent("gnd", 26, 14);
            SchematicComponent g5 = sheet.AddComponent("gnd", 50, 14);
            SchematicComponent g6 = sheet.AddComponent("gnd", 59, 14);
            SchematicComponent g7 = sheet.AddComponent("gnd", 64, 14);
            SchematicComponent g8 = sheet.AddComponent("gnd", 44, 14);
            SchematicComponent vm1 = sheet.AddComponent("voltmeter", 44, 4);
            vm1.Rotation = 90;

            Fat(WireM(sheet, v1, "pos", am1, "1"), 60.0);
            Fat(WireM(sheet, am1, "2", u1, "in", 0, -16, 9, -16), 60.0);
            Fat(WireM(sheet, am1, "1", cin, "1", 0, -6, 6, -6, 6, -11), 60.0);
            Fat(WireM(sheet, cin, "2", g2, "g"), 60.0);   // R85: CIN return pulse current
            Fat(WireM(sheet, u1, "gnd", g3, "g", 13, -12), 60.0);   // R85: switch return current (west escape clears the ONOFF/IPK pin)
            WireM(sheet, u1, "fb", rf1, "2", 18, -14, 18, -23, 37, -23);
            WireM(sheet, rf1, "1", l1, "2", 31, -14);
            WireM(sheet, rf1, "2", rf2, "1");
            WireM(sheet, rf2, "2", g7, "g", 51, -24, 64, -24);
            Fat(WireM(sheet, u1, "sw", l1, "1", 26, -14), 60.0);
            Fat(WireM(sheet, u1, "sw", d1, "K", 26, -14), 60.0);
            Fat(WireM(sheet, d1, "A", g4, "g"), 60.0);
            Fat(WireM(sheet, l1, "2", am2, "1"), 60.0);
            Fat(WireM(sheet, am2, "2", r1, "1", 50, -14), 60.0);
            Fat(WireM(sheet, am2, "2", cout, "1", 50, -14), 60.0);
            Fat(WireM(sheet, cout, "2", g5, "g"), 60.0);
            Fat(WireM(sheet, r1, "2", g6, "g"), 60.0);
            Fat(WireM(sheet, v1, "neg", g1, "g"), 60.0);
            WireM(sheet, vm1, "1", am2, "2");
            WireM(sheet, vm1, "2", g8, "g");
        }

        /// <summary>Clean deterministic source: no ripple, no noise —
        /// the probes (and his readings) should show the waveform,
        /// not the generator's imperfections. All three RLC
        /// examples run at 1.6 kHz — the shared corner/resonance
        /// of the standard R/L/C set (f = 1/(2πRC) = R/(2πL) =
        /// 1/(2π√LC) ≈ 1.59 kHz).</summary>
        private static void Source(SchematicComponent v1, string hz)
        {
            v1.Value = "SINE(0 10 " + hz + ")";
            v1.SourceNoise = 0.0;
            v1.SourceRipple = 0.0;
        }

        /// <summary>Round-66.3: a component pin's world cell,
        /// resolved through the same TryPinWorld law the engine
        /// uses — rotation- and mirror-proof by construction.</summary>
        private static GridPoint PinCell(SchematicComponent comp,
            string pinId)
        {
            LibraryPart part = PowerLabLibrary.Find(comp.PartId);
            double wx, wy;
            comp.TryPinWorld(part, pinId, out wx, out wy);
            return PowerLabGeometry.Snap(wx, wy);
        }

        /// <summary>Round-66.3: a probe lead from the probe's pin
        /// straight onto the measured part's pin cell (the stub
        /// twin of Wire — geometry-proof under rotation).</summary>
        private static void StubP(SchematicSheet sheet,
            SchematicComponent probe, string pin,
            SchematicComponent target, string targetPin)
        {
            GridPoint cell = PinCell(target, targetPin);
            sheet.AddWire(WireEndpoint.OnPin(probe.Id, pin),
                WireEndpoint.OnCell(cell.X, cell.Y));
        }

        /// <summary>Round-66.3: a pin-to-pin wire through several
        /// corners (x,y pairs) — the multi-corner twin of Wire for
        /// the orthogonal escapes the clean layouts need
        /// (Route45Chain still guarantees angle-legal legs).</summary>
        private static SchematicWire WireM(SchematicSheet sheet,
            SchematicComponent a, string pinA,
            SchematicComponent b, string pinB, params int[] corners)
        {
            var pts = new GridPoint[corners.Length / 2];
            for (int i = 0; i < pts.Length; i++)
                pts[i] = new GridPoint(corners[2 * i], corners[2 * i + 1]);
            return sheet.AddWire(WireEndpoint.OnPin(a.Id, pinA),
                WireEndpoint.OnPin(b.Id, pinB), pts);
        }

        /// <summary>Round-68: gauge a power-carrying example wire to
        /// the current the circuit actually carries (IPC-2221 stress
        /// target &lt;= ~0.5, so example wires never enter the melt
        /// path). Null-safe: an unresolved endpoint already failed
        /// honestly inside AddWire.</summary>
        private static SchematicWire Fat(SchematicWire w, double diameterMils)
        {
            if (w != null) w.DiameterMils = diameterMils;
            return w;
        }

        /// <summary>One pin-to-pin wire, optionally through ONE
        /// user corner (the L-shaped rail turns). Route45Chain
        /// inside AddWire keeps every leg angle-legal.</summary>
        private static SchematicWire Wire(SchematicSheet sheet,
            SchematicComponent a, string pinA,
            SchematicComponent b, string pinB, int cornerX, int cornerY)
        {
            return sheet.AddWire(WireEndpoint.OnPin(a.Id, pinA),
                WireEndpoint.OnPin(b.Id, pinB),
                new GridPoint[] { new GridPoint(cornerX, cornerY) });
        }

        private static SchematicWire Wire(SchematicSheet sheet,
            SchematicComponent a, string pinA,
            SchematicComponent b, string pinB)
        {
            return sheet.AddWire(WireEndpoint.OnPin(a.Id, pinA),
                WireEndpoint.OnPin(b.Id, pinB));
        }

        /// <summary>A probe lead: pin-attached at the probe,
        /// free-ended exactly ON the measured part's pin cell —
        /// the engine's vertex law joins them into one net.</summary>
        private static void Stub(SchematicSheet sheet,
            SchematicComponent probe, string pin, int x, int y)
        {
            sheet.AddWire(WireEndpoint.OnPin(probe.Id, pin),
                WireEndpoint.OnCell(x, y));
        }
    }
}
