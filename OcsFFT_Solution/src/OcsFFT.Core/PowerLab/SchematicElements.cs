// =====================================================================
// ENF OcsFFT — Core / PowerLab / SchematicElements.cs
// ---------------------------------------------------------------------
// The four editable things on a Power Lab sheet: a component instance,
// a wire (a polyline with two ATTACHED endpoints), a net label, and the
// endpoint value object that says "this end is on pin X of Y" or "this
// end is a free cell".
//
// Endpoint attachment is EXPLICIT, never geometric guesswork at load
// time: a wire remembers which pin it was dropped on. Moving a component
// re-resolves its attached endpoints (SchematicSheet.RebindWires), so a
// drag cannot silently detach a wire — the same law the Circuit Lab 3D
// graph enforces, restated for a 2D sheet.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>A placed part: identity, catalog link, value, cell origin,
    /// orientation. Id is unique across the sheet ("R1", "GND2"); Designator
    /// is what a human reads (ground symbols all read "GND").</summary>
    public sealed class SchematicComponent
    {
        public string Id { get; set; }
        public string Designator { get; set; }
        public string PartId { get; set; }
        public string Value { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Rotation { get; set; }
        public bool Mirrored { get; set; }

        /// <summary>Every switch family — the base SPST plus the
        /// ChilaBoard types (sw-tact, sw-toggle, sw-slide, sw-dip,
        /// sw-rocker). The ONE gate the contact model trusts: stamp
        /// state machine, burn bypass, canvas events and the live
        /// symbol all ask this, never a raw id comparison.</summary>
        public static bool IsSwitchPartId(string partId)
        {
            return partId == "switch"
                || (partId != null
                    && partId.StartsWith("sw-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsSwitch
        {
            get { return IsSwitchPartId(PartId); }
        }

        /// <summary>The ONE gate the diode physics trusts (round-30f,
        /// run-3): the base PN part and every family id (d-zener,
        /// d-schottky, d-led …). Stamp, burn, readbacks, netlist and
        /// the properties panel all ask this, never a raw id.</summary>
        public static bool IsDiodePartId(string partId)
        {
            return partId == "diode"
                || partId == "led"     // round-39F: the palette LED
                || (partId != null
                    && partId.StartsWith("d-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsDiode
        {
            get { return IsDiodePartId(PartId); }
        }

        /// <summary>The ONE gate run-14's varistor physics trusts:
        /// the base "varistor" class id and every MOV family id
        /// (mov-14d471k, mov-07d201k …). Stamp, burn, the state
        /// commit and the readbacks all ask this, never a raw id —
        /// the same contract the diode gate carries.</summary>
        public static bool IsVaristorPartId(string partId)
        {
            return partId == "varistor"
                || (partId != null
                    && partId.StartsWith("mov-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsVaristor
        {
            get { return IsVaristorPartId(PartId); }
        }

        /// <summary>The ONE gate the BJT physics trusts (round-65):
        /// the base npn/pnp parts and every exact-part-number family
        /// id (q-2n3904, q-bc547, q-tip120 …). Stamp, burn, readbacks
        /// and panels all ask this, never a raw id — the same
        /// contract the diode gate carries.</summary>
        public static bool IsBjtPartId(string partId)
        {
            return partId == "npn" || partId == "pnp"
                || (partId != null
                    && partId.StartsWith("q-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsBjt
        {
            get { return IsBjtPartId(PartId); }
        }

        /// <summary>The MOSFET gate (round-65): the base nmos/pmos
        /// parts and every exact family id (m-irf540n, m-2n7000,
        /// m-ao3401 …).</summary>
        public static bool IsMosfetPartId(string partId)
        {
            return partId == "nmos" || partId == "pmos"
                || (partId != null
                    && partId.StartsWith("m-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsMosfet
        {
            get { return IsMosfetPartId(PartId); }
        }

        [JsonIgnore]
        public bool IsTransistor
        {
            get { return IsBjt || IsMosfet; }
        }

        /// <summary>The IGBT gate (round-66): the base "igbt" part
        /// and every exact family id (ig-gb20b60pd1 …). The engine's
        /// IGBT stamp (MOSFET-core channel law + pn-drop offset +
        /// co-pack diode) asks this, never a raw id — the same
        /// contract the BJT/MOS gates carry.</summary>
        public static bool IsIgbtPartId(string partId)
        {
            return partId == "igbt"
                || (partId != null
                    && partId.StartsWith("ig-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsIgbt
        {
            get { return IsIgbtPartId(PartId); }
        }

        /// <summary>The TRIAC gate (round-66): MT2/G/MT1 thyristor —
        /// the base "triac" part and every exact family id
        /// (tr-bta16-600b …).</summary>
        public static bool IsTriacPartId(string partId)
        {
            return partId == "triac"
                || (partId != null
                    && partId.StartsWith("tr-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsTriac
        {
            get { return IsTriacPartId(PartId); }
        }

        /// <summary>The DIAC gate (round-66): the bidirectional
        /// breakover switch (diac, diac-db3 …) that fires TRIAC
        /// gates in phase-control circuits.</summary>
        public static bool IsDiacPartId(string partId)
        {
            return partId == "diac"
                || (partId != null
                    && partId.StartsWith("diac-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsDiac
        {
            get { return IsDiacPartId(PartId); }
        }

        /// <summary>The lamp gate (round-66): the incandescent
        /// filament load (lamp, lamp-230v60w, lamp-12v21w …) — a
        /// temperature-driven resistor with visible glow and a
        /// melt-open failure.</summary>
        public static bool IsLampPartId(string partId)
        {
            return partId == "lamp"
                || (partId != null
                    && partId.StartsWith("lamp-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsLamp
        {
            get { return IsLampPartId(PartId); }
        }

        /// <summary>Round-67 named grounds: the ground symbol's
        /// reference-net name. Every gnd glyph looks identical on
        /// the sheet; this text property decides the wiring —
        /// same-named grounds are ONE reference net (SPICE node 0
        /// semantics, tied with a near-zero resistance), differently
        /// named grounds are galvanically isolated references
        /// (PGND vs SGND). Empty = the default "GND" (SPICE 0).</summary>
        public string GroundName { get; set; }

        /// <summary>The comparison form of GroundName: trimmed,
        /// empty maps to "GND". Compare OrdinalIgnoreCase.</summary>
        [JsonIgnore]
        public string GroundNameNormalized
        {
            get
            {
                string n = GroundName != null ? GroundName.Trim() : "";
                return n.Length == 0 ? "GND" : n;
            }
        }

        /// <summary>The ground-symbol gate (round-67).</summary>
        public static bool IsGroundPartId(string partId)
        {
            return partId == "gnd";
        }

        [JsonIgnore]
        public bool IsGround
        {
            get { return IsGroundPartId(PartId); }
        }

        /// <summary>The op-amp gate (round-67): the generic part and
        /// the exact-number families (ua741, lm358, ne5532, tl072).
        /// One engine law (StampOpamp) reads the per-part fields
        /// below — datasheet typ values set by
        /// SchematicSheet.ApplyOpampDefaults at placement.</summary>
        public static bool IsOpampPartId(string partId)
        {
            return partId == "opamp" || partId == "ua741"
                || partId == "lm358" || partId == "ne5532"
                || partId == "tl072" || partId == "op07"
                || partId == "mcp6001" || partId == "lm339"
                || partId == "lm393" || partId == "opa2134"
                || partId == "ca3140";
        }

        [JsonIgnore]
        public bool IsOpamp
        {
            get { return IsOpampPartId(PartId); }
        }

        // ---- Op-amp datasheet fields (round-67) -------------------
        /// <summary>Open-loop DC gain (V/V) — 741: 2e5 (106 dB).</summary>
        public double OpGainAol { get; set; } = 200000.0;
        /// <summary>Gain-bandwidth product (Hz) — dominant pole at
        /// GBW/Aol; the march integrates it per sub-step.</summary>
        public double OpGbxHz { get; set; } = 1.0e6;
        /// <summary>Slew rate (V/us) — the output state's speed cap.</summary>
        public double OpSlewVUs { get; set; } = 0.5;
        /// <summary>High saturation headroom (V below the + rail).</summary>
        public double OpSatHiDropV { get; set; } = 2.5;
        /// <summary>Low saturation headroom (V above the - rail).</summary>
        public double OpSatLoDropV { get; set; } = 2.5;
        /// <summary>Closed-loop output resistance (ohm).</summary>
        public double OpRoOhm { get; set; } = 75.0;
        /// <summary>Differential input resistance (ohm).</summary>
        public double OpRinOhm { get; set; } = 2.0e6;
        /// <summary>Input bias current per input (A) — drawn from
        /// the + rail through each input stage when powered.</summary>
        public double OpIbiasA { get; set; } = 80e-9;
        /// <summary>Quiescent supply current of ONE amplifier (A).</summary>
        public double OpIqA { get; set; } = 1.7e-3;
        /// <summary>Minimum total supply (V, V+ minus V-) for the
        /// part to live at all — below it the output collapses to
        /// the negative rail. The rails are REAL pins: an unpowered
        /// op-amp does nothing (owner's round-67 demand).</summary>
        public double OpMinSupplyV { get; set; } = 10.0;
        /// <summary>Absolute maximum total supply (V) — beyond it
        /// the part burns (741: 36 V total).</summary>
        public double OpMaxSupplyV { get; set; } = 36.0;
        /// <summary>Input common-mode high limit: V+ minus this.</summary>
        public double OpCmHiDropV { get; set; } = 3.0;
        /// <summary>Input common-mode low limit: V- plus this.</summary>
        public double OpCmLoDropV { get; set; } = 3.0;
        /// <summary>Round-69: input offset voltage Vos (V, typ) —
        /// the differential input the output nulls around:
        /// Vo = Aol·(diff − Vos). OP07C typ 75 µV is the reason
        /// the part exists; 741-class parts sit at millivolts.</summary>
        public double OpVosV { get; set; } = 0.0;
        /// <summary>Round-69: open-collector output (LM339/LM393
        /// comparators): the output stage can only PULL DOWN —
        /// the high state is a true open circuit and needs an
        /// external pull-up. Set by ApplyOpampDefaults.</summary>
        public bool OpOpenCollector { get; set; }

        /// <summary>The transformer/choke gate (round-69): the
        /// generic part and the catalog families (tx-ei…, tx-ee…,
        /// choke-cm-…). One engine law (StampXfmr) reads the
        /// per-part fields below — coupled-winding 2-port stamps
        /// around a committed magnetizing-flux state; catalog
        /// frame values land via ApplyXfmrDefaults at placement.</summary>
        public static bool IsXfmrPartId(string partId)
        {
            return partId == "transformer"
                || (partId != null
                    && (partId.StartsWith("tx-", StringComparison.Ordinal)
                        || partId.StartsWith("choke-", StringComparison.Ordinal)));
        }

        [JsonIgnore]
        public bool IsXfmr
        {
            get { return IsXfmrPartId(PartId); }
        }

        // ---- Transformer / choke datasheet fields (round-69) -----
        /// <summary>Turns ratio Ns/Np — the secondary voltage per
        /// magnetizing-branch volt (n·Vm).</summary>
        public double XfRatioN { get; set; } = 1.0;
        /// <summary>Magnetizing inductance Lm (H) at low flux.</summary>
        public double XfLmH { get; set; } = 0.01;
        /// <summary>Magnetizing saturation knee (A): past it Lm
        /// collapses on the soft law Lm/(1+(Im/Isat)^2), floored
        /// at 2% (the air-core residue).</summary>
        public double XfIsatA { get; set; } = 1.0;
        /// <summary>Primary winding DCR at 25 °C (ohm); the stamp
        /// rides the copper tempco with the body temperature.</summary>
        public double XfR1Ohm { get; set; } = 2.0;
        /// <summary>Secondary winding DCR at 25 °C (ohm).</summary>
        public double XfR2Ohm { get; set; } = 2.0;
        /// <summary>Primary-referred leakage inductance (H) —
        /// the flux that does NOT link the other winding.</summary>
        public double XfLlk1H { get; set; } = 100e-6;
        /// <summary>Core-loss resistance across the magnetizing
        /// branch (ohm): eddy + hysteresis loss Pm = Vm²/Rc.</summary>
        public double XfRcOhm { get; set; } = 100000.0;
        /// <summary>Winding self-capacitances (F): across p1-p2
        /// and s1-s2 — the SRF/resonance physics.</summary>
        public double XfCp1F { get; set; } = 50e-12;
        public double XfCp2F { get; set; } = 50e-12;
        /// <summary>Primary rated voltage (Vrms): sustained past
        /// ~1.75× the insulation punctures (winding opens).</summary>
        public double XfVratedV { get; set; } = 230.0;
        /// <summary>Winding thermal resistance (degC/W) and the
        /// insulation-class ceiling (degC: A=105, B=130, F=155) —
        /// past the ceiling the winding insulation fails open.</summary>
        public double XfRthCW { get; set; } = 30.0;
        public double XfMaxTempC { get; set; } = 130.0;
        /// <summary>3D body kind (EI30/EI38/EI48/EI66/EI86/EE16/
        /// EE25/EE42/CMC) — drives the cube's procedural cores.</summary>
        public string XfmrBodyKind { get; set; }
        /// <summary>Turns counts for the readback (display; the
        /// live number is XfRatioN = Ns/Np).</summary>
        public double XfNp { get; set; }
        public double XfNs { get; set; }

        /// <summary>The fuse gate (round-69): the generic part
        /// and the catalog glass/SMD parts (fuse-…). One engine
        /// law (StampFuse + the thermal advance) reads the fields
        /// below: the element heats on I² toward the datasheet
        /// time-current curve and melts open at FuseMeltC.</summary>
        public static bool IsFusePartId(string partId)
        {
            return partId == "fuse"
                || (partId != null
                    && partId.StartsWith("fuse-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsFuse
        {
            get { return IsFusePartId(PartId); }
        }

        // ---- Fuse datasheet fields (round-69) --------------------
        /// <summary>Rated current In (A) — the time-current curve
        /// scales from here (IEC 60127 bands).</summary>
        public double FuseInA { get; set; } = 1.0;
        /// <summary>Slow-blow (T, time-lag) vs fast (F): the T
        /// element's thermal mass and rated rise are the slow
        /// band of the mirror law (docs/power-lab-r69.md).</summary>
        public bool FuseSlowBlow { get; set; }
        /// <summary>Rated voltage (V) — the arc-clearing rating.</summary>
        public double FuseVratedV { get; set; } = 250.0;
        /// <summary>Cold element resistance (ohm); 0 = the catalog
        /// law Rcold ≈ 0.09·In^-0.9 across the glass range.</summary>
        public double FuseRcoldOhm { get; set; } = 0.0;
        /// <summary>Element melting temperature (degC) — silver/
        /// copper element alloys land near 300 °C in this model.</summary>
        public double FuseMeltC { get; set; } = 300.0;
        /// <summary>3D body kind: GLASS52 (5×20 mm glass tube) or
        /// SMD1206 (chip fuse).</summary>
        public string FuseBodyKind { get; set; }

        /// <summary>The regulator gate (round-71): the generic
        /// parts and the datasheet-modeled series (lm78xx,
        /// lm317, lm1117, ams1117, mcp1700) plus the switching
        /// infrastructure parts (lm2596 family — behavior lands
        /// in the next round; the element exists so placement,
        /// persistence and the row are complete now). Field
        /// meaning by topology class (RegTopologyClass): LINEAR
        /// fixed/adjustable reads the datasheet straight; the
        /// physics lives in StampReg + the thermal advance.</summary>
        public static bool IsRegPartId(string partId)
        {
            return partId == "regulator"
                || partId == "regulator-adj"
                || partId == "lm2596"
                || partId == "lm317"
                || partId == "lm337"
                || partId == "tps5430"
                || partId == "mp1584"
                || partId == "mt3608"
                || partId == "xl6009"
                || partId == "tl431"
                || partId == "b0505s-1w"
                || partId == "icl7660"
                || partId == "acdc-flyback-12"
                || partId == "uc3843-fly"
                || (partId != null
                    && (partId.StartsWith("lm78", StringComparison.Ordinal)
                        || partId.StartsWith("lm79", StringComparison.Ordinal)
                        || partId.StartsWith("lm1117", StringComparison.Ordinal)
                        || partId.StartsWith("ams1117", StringComparison.Ordinal)
                        || partId.StartsWith("mcp1700", StringComparison.Ordinal)
                        || partId.StartsWith("lm2576-", StringComparison.Ordinal)
                        || partId.StartsWith("lm2596-", StringComparison.Ordinal)
                        // R83: the family-gap rows
                        || partId == "mc34063"
                        || partId.StartsWith("lp2985", StringComparison.Ordinal)));
        }

        [JsonIgnore]
        public bool IsReg
        {
            get { return IsRegPartId(PartId); }
        }

        /// <summary>The inductor gate (round-70): the generic
        /// "ind" part and every catalog inductor family
        /// (ind-drum-…). The engine's ElL element carries Iprev
        /// as the committed branch current.</summary>
        public static bool IsInductorPartId(string partId)
        {
            return partId == "ind"
                || (partId != null
                    && partId.StartsWith("ind-", StringComparison.Ordinal));
        }

        [JsonIgnore]
        public bool IsInductor
        {
            get { return IsInductorPartId(PartId); }
        }

        /// <summary>Round-77: optocoupler parts (PC817 class) —
        /// an LED input pair gains a transistor output pair
        /// across the barrier (StampOpto).</summary>
        public static bool IsOptoPartId(string partId)
        {
            return partId == "pc817-opto"
                || partId == "opto-4n35"
                || partId == "opto-6n137";
        }

        [JsonIgnore]
        public bool IsOpto
        {
            get { return IsOptoPartId(PartId); }
        }

        // ---- Regulator datasheet fields (round-71) ---------------
        /// <summary>Topology class: 0 = linear fixed, 1 = linear
        /// adjustable (floating reference; ADJ pin steers the
        /// output), 2 = switching buck infrastructure (the stamp
        /// is a placeholder regulator until the switching round).</summary>
        public int RegTopologyClass { get; set; } = 0;
        /// <summary>Fixed output voltage (V) for fixed parts
        /// (0 for adjustable).</summary>
        public double RegVoutV { get; set; } = 5.0;
        /// <summary>Round-73: output-voltage temperature
        /// coefficient (V/degC, typ) — the LM78xx datasheets
        /// specify about -0.8 mV/degC output drift; the stamp
        /// shifts the rail by Tc*(Tj-25). Zero = temperature-free
        /// (the LDO/317 classes within their trimmed bands).</summary>
        public double RegVoutTcV { get; set; } = 0.0;
        /// <summary>Reference voltage of the adjustable class
        /// (VREF between OUT and ADJ: LM317/LM1117 1.25 V).</summary>
        public double RegVrefV { get; set; } = 1.25;
        /// <summary>Adjust-pin bias current (A): LM317 typ 50 µA
        /// flows OUT -> ADJ and adds Iadj·R2 to the output.</summary>
        public double RegIadjA { get; set; } = 0.0;
        /// <summary>Minimum load current (A) the part needs to
        /// hold regulation (LM317 3.5 mA typ; LDOs 0).</summary>
        public double RegIminLoadA { get; set; } = 0.0;
        /// <summary>Quiescent ground current (A) at no load
        /// (78xx 5 mA, LM1117 5 mA, MCP1700 1.6 µA).</summary>
        public double RegIqA { get; set; } = 0.0;
        /// <summary>Long/short-circuit foldback FLOOR (A) — the
        /// shorted-output current the datasheet specifies
        /// (lm7805 230 mA @ 35 V; lm1117 cont. 800 mA min /
        /// 1.2 A typ; lm317 cont. folded 2.2 A typ; MCP1700
        /// 408 mA). The limit CROPS from RegIlimitA toward this
        /// floor as VIN-VOUT grows (the 78xx constant-power
        /// foldback shape); adjustable parts hold flat.</summary>
        public double RegIscFloorA { get; set; } = 0.0;
        /// <summary>Current limit at small differentials (A):
        /// lm7805 peaks ~1.6 A then folds; lm317 2.2 A typ.</summary>
        public double RegIlimitA { get; set; } = 0.0;
        /// <summary>Current-sense resistor (ohm) for current-mode
        /// controllers (UC3843 class).  CS voltage divided by this
        /// value is the switch-current readback; zero disables that
        /// readback rather than assuming an undocumented resistor.</summary>
        public double RegCsSenseOhm { get; set; } = 0.1;
        /// <summary>Foldback on/off: fixed 78xx/LDO parts fold,
        /// adjustable parts hold the flat limit
        /// (RegIscFloorA == RegIlimitA then).</summary>
        public bool RegFoldback { get; set; }
        /// <summary>Closed-loop output resistance (ohm): the
        /// load-regulation slope (lm1117 15 mV/0.8A ≈ 19 mΩ,
        /// lm7805 9 mV typ over 1 A ≈ 9 mΩ; lm317 ~13 mΩ).</summary>
        public double RegRoutOhm { get; set; } = 0.01;
        /// <summary>Series pass resistance (ohm): the dropout
        /// slope — Vdrop(I) ≈ Vdrop0 + I·Rseries once the pass
        /// device saturates (lm1117 1.2 V @ 0.8 A).</summary>
        public double RegRseriesOhm { get; set; } = 0.3;
        /// <summary>Dropout voltage at ZERO load (V): the
        /// saturation knee of the pass device (lm1117 ≈ 1.0 V,
        /// lm7805 ≈ 1.7 V, MCP1700 ≈ 0.1 V).</summary>
        public double RegVdrop0V { get; set; } = 1.0;
        /// <summary>Absolute-maximum input-to-output differential
        /// (V): past it the silicon punctures and the part dies
        /// (lm7805 35 V, lm1117/lm317 40 V, MCP1700 6 V).</summary>
        public double RegVdmaxV { get; set; } = 40.0;
        /// <summary>Absolute-maximum input voltage to ground
        /// (V, 0 = no separate limit beyond the differential).</summary>
        public double RegVinAbsMaxV { get; set; } = 0.0;
        /// <summary>Shutdown (thermal) trip temperature (°C):
        /// the junction shuts the pass device OFF here and
        /// restarts ~20 K below (hysteresis memory state);
        /// sustained past the ceiling the part burns.</summary>
        public double RegTshutdownC { get; set; } = 150.0;
        /// <summary>Junction temperature at which the regulator
        /// fails open (°C).  Zero derives the ceiling as shutdown
        /// plus 25 K, preserving the usual 150/175 °C default while
        /// allowing each part's editable thermal limits to control it.</summary>
        public double RegMaxTempC { get; set; } = 0.0;
        /// <summary>Thermal shutdown restart temperature (°C) —
        /// the hysteresis memory: output returns here after a
        /// trip (0 = Tshutdown - 20).</summary>
        public double RegTstartC { get; set; } = 0.0;
        /// <summary>Package junction-to-ambient thermal
        /// resistance (°C/W) and the junction time constant
        /// (s) of the thermal march (TO-220 free-air ≈ 50,
        /// SOT-223 ≈ 62, SOT-23 ≈ 230-336).</summary>
        public double RegRthJA { get; set; } = 50.0;
        public double RegTauS { get; set; } = 8.0;
        /// <summary>Switching infrastructure: oscillator
        /// frequency (Hz, LM2596 150 kHz), feedback voltage
        /// (1.23 V) and switch saturation (the next round's
        /// stamp reads these; the fields exist now).</summary>
        public double RegFswHz { get; set; } = 0.0;
        public double RegVfbV { get; set; } = 0.0;
        public double RegVsatV { get; set; } = 0.0;
        /// <summary>Round-74: negative-output linear part (79xx,
        /// LM337) — the StampReg law runs mirrored about the
        /// return node; RegVoutV carries the positive magnitude.</summary>
        public bool RegNegative { get; set; }
        /// <summary>Round-74: switching UVLO rising threshold (V);
        /// 0 = class default (buck 3.5 V, boost 2.0 V).</summary>
        public double RegVuvloV { get; set; } = 0.0;
        /// <summary>Round-74: operating quiescent current (A) in
        /// the switching commit accounting; 0 = legacy 17.5 mA
        /// (the LM2596 operating point, Fig 7-7).</summary>
        public double RegIqOpA { get; set; } = 0.0;
        // Round-75: soft-start ramp (ms; 0 = none / instant).
        public double RegSoftMs { get; set; } = 0.0;
        // Round-75: synchronous-rectifier low-side FET stamp.
        public bool RegSync { get; set; }
        // Round-75: LS-FET drop at 3 A for the sync stamp (V).
        public double RegVsatLsV { get; set; } = 0.0;
        // Round-77: UVLO falling-edge hysteresis (V below the
        // start threshold; TPS5430 330 mV, UC3843 ~0.9 V).
        public double RegUvloHysV { get; set; } = 0.0;
        // Round-78: hiccup off-time (ms; 0 = no hiccup mode).
        public double RegHiccupOffMs { get; set; } = 0.0;
        // Round-78: burst/PFM engages below this load current
        // as a fraction of Ilimit (0 = off).
        public double RegBurstDuty { get; set; } = 0.0;
        // Round-84: PI-gain multiplier on the switcher's
        // voltage-mode loop (1.0 = legacy law; 0/negative reads
        // as 1.0). The MP1584 family needs ~8x silicon gain to
        // close its loop inside the 3 ms the self-test allows.
        public double RegKiMult { get; set; } = 1.0;
        // Round-84: force duty 0 whenever FB is at/above the
        // reference (no switching while the rail is over-target;
        // the boost pass-through law). The MT3608 never boosts
        // an already-high rail.
        public bool RegZeroAboveRef { get; set; }
        // Round-77: optocoupler current transfer ratio (typ
        // 1.0 = 100% CTR for the generic PC817 rank).
        public double OptoCtr { get; set; } = 1.0;

        // ---- R83: the relay family + multi-pin parts -----------
        /// <summary>The electromagnetic relay (K): a coil with real
        /// L/R transient and pull-in/hold/drop-out hysteresis driving
        /// its contacts. Set by the relay part rows.</summary>
        public bool IsRelay { get; set; }
        /// <summary>Pure multi-pin terminals (pin headers, screw
        /// terminal blocks) — no internal elements; the copper is
        /// whatever the user wires between the pins.</summary>
        public bool IsHeader { get; set; }
        /// <summary>Three-terminal trimmer/potentiometer: the wiper
        /// splits the track by PotPosition (0..1).</summary>
        public bool IsPot3 { get; set; }
        /// <summary>The trimmer wiper position, 0 = end A.</summary>
        public double PotPosition { get; set; } = 0.5;
        /// <summary>Coil DC resistance at ambient (copper).</summary>
        public double RelayCoilROhm { get; set; } = 70.0;
        /// <summary>Coil inductance (the armature-off value; the
        /// pulled-in value is lower but the coil transient dominates
        /// through the L/R time constant either way).</summary>
        public double RelayCoilH { get; set; } = 0.05;
        /// <summary>Must-operate (pull-in) coil current — the
        /// datasheet's "must operate" voltage over Rcoil.</summary>
        public double RelayPullInA { get; set; } = 0.053;
        /// <summary>Hold current (stays pulled below pull-in).</summary>
        public double RelayHoldA { get; set; } = 0.015;
        /// <summary>Must-release (drop-out) coil current — the
        /// hysteresis anchor: OFF only below this.</summary>
        public double RelayDropOutA { get; set; } = 0.007;
        /// <summary>Contact resistance per pole (closed).</summary>
        public double RelayContactROhm { get; set; } = 0.05;
        /// <summary>Contact bounce window after each transition
        /// (real relays bounce 1-10 ms; the chatter alternates the
        /// contact every 0.4 ms inside the window).</summary>
        public double RelayBounceS { get; set; } = 0.005;

        /// <summary>Polarity is a property of the exact part number
        /// (round-65): the PNP BJT ids. The engine's equivalent-NPN
        /// mirroring asks here, never a raw id comparison.</summary>
        public static bool TransistorIsPnpPartId(string partId)
        {
            return partId == "pnp"
                || partId == "q-2n3906" || partId == "q-bc557"
                || partId == "q-bc327" || partId == "q-2n2907"
                || partId == "q-tip32c" || partId == "q-bd140";
        }

        /// <summary>The P-channel MOSFET ids (round-65).</summary>
        public static bool TransistorIsPChannelPartId(string partId)
        {
            return partId == "pmos"
                || partId == "m-ao3401" || partId == "m-irf4905"
                || partId == "m-irf9530n";
        }

        /// <summary>Show this instance's designator text (R1/C1) on
        /// the sheet. Per-part, persisted with the document — the
        /// Properties checkbox toggles it (round-13).</summary>
        public bool DesignatorVisible { get; set; } = true;

        /// <summary>Where the designator text sits, as an offset from
        /// its default spot above the part, in cells (fractional — the
        /// text is dragged freely so it never sits in the way). The
        /// offset is RELATIVE, so the text travels with the part on
        /// every move, rotate and mirror.</summary>
        public double DesignatorDx { get; set; }
        public double DesignatorDy { get; set; }

        /// <summary>Round-23: BJT current gain hFE (β) — LIVE in the
        /// solver (the companion reads it every sub-step, so edits
        /// reach a running simulation); default 100, the classic
        /// small-signal figure. Old documents keep the default.</summary>
        public double BetaHfe { get; set; } = 100.0;

        // ---- round-65: TRANSISTOR datasheet families. Defaults =
        // the generic BC547-class / IRF540-class behaviour so legacy
        // npn/pnp/nmos/pmos placements keep working; exact part
        // numbers overwrite via ApplyTransistorDefaults at placement.
        /// <summary>BJT saturation current Is (A) at 25 °C — the
        /// datasheet Vbe(on) point in exponential form. The defaults
        /// ARE the legacy generic device (Is 1e-14, no Early, no
        /// breakdown) so npn/pnp placements keep the pre-round-65
        /// behaviour bit-for-bit; exact part numbers overwrite.</summary>
        public double BjtIsA { get; set; } = 1e-14;
        /// <summary>Early voltage VA (V); 0 = ideal (no Early).</summary>
        public double BjtEarlyV { get; set; } = 0.0;
        /// <summary>Collector-emitter breakdown BVceo (V); 0 = none.</summary>
        public double BjtVceoV { get; set; } = 0.0;
        /// <summary>Base-emitter depletion capacitance (F).</summary>
        public double BjtCjeF { get; set; } = 3e-12;
        /// <summary>Base-collector depletion capacitance (F).</summary>
        public double BjtCjcF { get; set; } = 2.5e-12;
        /// <summary>Round-65.2: forward transit time τF (s) — the
        /// diffusion-charge storage (fT ≈ 1/(2πτF)). 0 = none
        /// (legacy generics).</summary>
        public double BjtTauF { get; set; } = 0.0;
        /// <summary>Reverse transit time τR (s), the reverse
        /// diffusion charge. 0 = none.</summary>
        public double BjtTauR { get; set; } = 0.0;
        /// <summary>Base series resistance rb (Ω).</summary>
        public double BjtRbOhm { get; set; } = 0.0;
        /// <summary>Collector series resistance rc (Ω).</summary>
        public double BjtRcOhm { get; set; } = 0.0;
        /// <summary>Emitter series resistance re (Ω).</summary>
        public double BjtReOhm { get; set; } = 0.0;
        /// <summary>High-injection knee Ikf (A): β rolls off as
        /// 1/(1+Ic/Ikf) past it (the Gummel–Poon qb factor).
        /// 0 = ideal.</summary>
        public double BjtIkfA { get; set; } = 0.0;
        /// <summary>β temperature coefficient (relative /°C):
        /// β(T) = β·(1+tc·(T−25)). Datasheets run ≈ +0.5 %/°C.</summary>
        public double BjtBetaTcPerC { get; set; } = 0.0;
        /// <summary>Junction thermal resistance (°C/W) for the
        /// self-heating law (Tj = Tamb + P·Rth) and the TjMax
        /// trip. τ stays the shared 8 s body constant.</summary>
        public double BjtRthCW { get; set; } = 60.0;
        /// <summary>Junction temperature ceiling (°C); the part
        /// burns when its body temperature crosses it.
        /// 0 = no thermal trip.</summary>
        public double BjtTjMaxC { get; set; } = 0.0;

        /// <summary>MOSFET threshold voltage magnitude (V).</summary>
        public double MosVth { get; set; } = 3.5;
        /// <summary>MOSFET level-1 transconductance parameter Kp
        /// (A/V²), fitted so Rds(on) at the datasheet Vgs matches:
        /// Kp ≈ 1/(Rds(on)·(Vgs−Vth)).</summary>
        public double MosKp { get; set; } = 3.50;
        /// <summary>Channel-length modulation lambda (1/V).</summary>
        public double MosLambda { get; set; } = 0.001;
        /// <summary>Gate-source capacitance (F, ≈ Ciss−Crss).</summary>
        public double MosCgsF { get; set; } = 1.77e-9;
        /// <summary>Gate-drain capacitance (F, ≈ Crss).</summary>
        public double MosCgdF { get; set; } = 180e-12;
        /// <summary>Body-junction capacitance (F, ≈ Coss−Crss).</summary>
        public double MosCbdF { get; set; } = 720e-12;
        /// <summary>Body-diode saturation current (A).</summary>
        public double MosBodyIs { get; set; } = 1e-11;
        /// <summary>Drain-source breakdown BVdss (V, magnitude).</summary>
        public double MosBodyBv { get; set; } = 100.0;
        /// <summary>Bulk-effect coefficient gamma (√V); 0 for
        /// discrete parts whose bulk is the source terminal.</summary>
        public double MosGamma { get; set; } = 0.0;
        /// <summary>Surface potential phi (V) for the gamma law.</summary>
        public double MosPhi { get; set; } = 0.6;
        /// <summary>Round-65.2: mobility-degradation θ (1/V):
        /// Id divides by (1+θ·a).</summary>
        public double MosTheta { get; set; } = 0.0;
        /// <summary>Drain series resistance rd (Ω).</summary>
        public double MosRdOhm { get; set; } = 0.0;
        /// <summary>Source series resistance rs (Ω).</summary>
        public double MosRsOhm { get; set; } = 0.0;
        /// <summary>Velocity-saturation critical overdrive vc (V):
        /// the effective overdrive compresses to a = vov/(1+vov/vc).
        /// 0 = off (pure level-1 square law).</summary>
        public double MosVcV { get; set; } = 0.0;
        /// <summary>Threshold temperature coefficient (V/°C,
        /// negative: Vth falls ≈ −2 mV/°C).</summary>
        public double MosVthTcPerC { get; set; } = -0.002;
        /// <summary>Transconductance temperature coefficient
        /// (relative /°C, negative ≈ −0.45 %/°C).</summary>
        public double MosKpTcPerC { get; set; } = -0.0045;
        /// <summary>Subthreshold swing factor n (the additive
        /// windowed leakage below Vth).</summary>
        public double MosSubN { get; set; } = 1.5;
        /// <summary>Junction thermal resistance (°C/W), the
        /// MOSFET twin of BjtRthCW.</summary>
        public double MosRthCW { get; set; } = 60.0;
        /// <summary>Junction temperature ceiling (°C);
        /// 0 = no thermal trip.</summary>
        public double MosTjMaxC { get; set; } = 0.0;

        // ---- round-24: CAPACITOR reality (defaults = common X7R
        // ceramic; the Type presets in the panel overwrite them).
        /// <summary>Ceramic / Electrolytic / Tantalum — drives the
        /// preset values and the graphic.</summary>
        public string CapType { get; set; } = "Ceramic";
        /// <summary>Equivalent series resistance, ohm.</summary>
        public double CapEsrOhm { get; set; } = 0.05;
        /// <summary>Equivalent series inductance, henry.</summary>
        public double CapEslH { get; set; } = 1e-9;
        /// <summary>DC leakage path, ohm (parallel).</summary>
        public double CapLeakOhm { get; set; } = 1e9;
        /// <summary>Rated DC voltage — over it the dielectric
        /// punctures (honest short, round-24).</summary>
        public double RatedVoltageV { get; set; } = 50.0;
        /// <summary>Capacitance temperature coefficient, ppm/°C.</summary>
        public double CapTempcoPpm { get; set; } = 150.0;
        /// <summary>Maximum body temperature — over it the part
        /// fails open (thermal runaway, round-24).</summary>
        public double CapMaxTempC { get; set; } = 125.0;
        /// <summary>Dissipation factor tan δ (round-25): the
        /// dielectric's own AC loss — p ≈ tanδ·|v·i| heats the body
        /// alongside I²·ESR and V²/leak. 0 = off (legacy fixtures);
        /// the capacitor families set their real value (ceramic
        /// ~0.025, film ~0.005, electrolytic ~0.10 …).</summary>
        public double CapTanDelta { get; set; }
        /// <summary>Punctured dielectric (over-voltage / reverse):
        /// the part is a SHORT now, not an open. Cleared by Repair.</summary>
        public bool FailedShort { get; set; }

        // -------------------------------------------------------
        // Switch contact reality (round-30): the part is a CONTACT,
        // not a resistor body. The canvas owns the DESIRED state
        // (press / release / toggle), the engine owns the CLOSED
        // state (it chatters randomly inside the bounce window),
        // and they meet when the window settles. A break over the
        // rated current welds the contacts shut; a loaded break
        // leaves a decaying arc across the open gap.
        // -------------------------------------------------------

        /// <summary>The user's request (canvas press/release):
        /// true = close. Momentary switches follow the button,
        /// latching switches toggle it on every press.</summary>
        public bool SwitchDesired { get; set; }
        /// <summary>The engine's actual contact state — what the
        /// symbol draws and the solve stamps. It flickers through
        /// the bounce chatter, then settles on SwitchDesired.
        /// Round-38 (the owner's placement law): both flags default
        /// OPEN — a freshly placed switch ships isolating; the first
        /// press closes it (momentary switches follow the button).</summary>
        public bool SwitchClosed { get; set; }
        /// <summary>Momentary (pushbutton): closed only while the
        /// button is held. False = latching/maintained — it keeps
        /// the last toggled state.</summary>
        public bool SwitchMomentary { get; set; }
        /// <summary>Per-closed-contact resistance stamped by the
        /// solve (Ω) — the real datasheet contact resistance.</summary>
        public double SwitchContactROhm { get; set; } = 0.001;
        /// <summary>Rated switching voltage (V) — breaking across
        /// more than this arcs even with no current.</summary>
        public double SwitchRatedVoltageV { get; set; } = 120.0;
        /// <summary>Rated switching current (A) — breaking more
        /// than this welds the contacts shut (repairable).</summary>
        public double SwitchRatedCurrentA { get; set; } = 5.0;
        /// <summary>Contact-bounce window after every make/break
        /// (ms) — inside it the contact flips completely at random.</summary>
        public double SwitchBounceMs { get; set; } = 3.0;
        /// <summary>Fused shut by an over-rated break — no request
        /// opens it until Repair clears the flag.</summary>
        public bool SwitchWelded { get; set; }
        /// <summary>Random chatter flips counted in the current
        /// bounce window (live readback for the lab).</summary>
        public int SwitchChatterCount { get; set; }
        /// <summary>Multi-throw support (round-30e): 0 = the legacy
        /// two-terminal contact (the bools above are the whole
        /// truth); 2 = SPDT (throws A/B), 3 = ON-OFF-ON (A/OFF/B).
        /// The handle moves by SwitchPositionDesired; each throw is
        /// its own contact slot (0 = common–A, 1 = common–B) with
        /// its own chatter, weld and arc.</summary>
        public int SwitchPositions { get; set; }
        /// <summary>The actual handle position (0..SwitchPositions-1)
        /// — what the symbol draws; the CONTACTS chatter separately
        /// during a transfer (break-before-make, randomly).</summary>
        public int SwitchPosition { get; set; }
        /// <summary>The user's handle request — the canvas cycles it
        /// on every press (A → OFF → B → A …).</summary>
        public int SwitchPositionDesired { get; set; }
        /// <summary>The second throw's actual contact state (common–B);
        /// SwitchClosed is the first throw (common–A).</summary>
        public bool SwitchClosedB { get; set; }
        /// <summary>Which throw fused shut on an over-rated break
        /// (0 = common–A, 1 = common–B); -1 = no weld. A welded
        /// throw stays closed even when the handle moves away — the
        /// other throw still follows the handle.</summary>
        public int SwitchWeldedSlot { get; set; } = -1;
        /// <summary>Current interrupted by the last break (A) —
        /// the weld/arc diagnostic.</summary>
        public double SwitchInterruptedCurrent { get; set; }
        /// <summary>Bounce schedule (engine-internal): next random
        /// flip and window end on the engine clock; -1 = steady.</summary>
        public double SwitchNextFlipS { get; set; } = -1.0;
        public double SwitchBounceEndS { get; set; } = -1.0;
        /// <summary>Arc residue of a loaded break: 1 = clean, over
        /// 1 = the open gap still conducts, decaying with τ = 50 ms.</summary>
        public double SwitchArcFactor { get; set; } = 1.0;

        // -------------------------------------------------------
        // Diode family physics (run-3, round-30f): the Shockley
        // junction with family parameters — every value below is
        // read LIVE by the solve (like the BJT's BetaHfe), so a
        // Properties edit reaches a running simulation. Defaults
        // land in SchematicSheet.ApplyDiodeDefaults per family;
        // docs/power-lab-diodes.md holds the family table and the
        // laws. Old documents keep the base-diode numbers.
        // -------------------------------------------------------

        /// <summary>Family tag: "std" (base rectifier), "signal",
        /// "schottky", "zener", "tvs", "led", "bridge" — decides
        /// clamp-vs-burn in reverse breakdown and LED emission.</summary>
        public string DiodeKind { get; set; } = "std";
        /// <summary>Shockley saturation current Is (A). The one
        /// number that sets the forward drop: std1e-12 ≈ 0.65 V at
        /// 10 mA, schottky 1e-7 ≈ 0.30 V, LED 1e-19 with n = 2
        /// ≈ 2.1 V at 20 mA.</summary>
        public double DiodeIs { get; set; } = 1e-12;
        /// <summary>Emission coefficient n (ideality). 1 = silicon
        /// junction, 2 = the LED's recombination-dominated slope.</summary>
        public double DiodeN { get; set; } = 1.0;
        /// <summary>Series (bulk) resistance Ω — stamped as a real
        /// series element, the high-current droop of every family.</summary>
        public double DiodeRsOhm { get; set; }
        /// <summary>Reverse breakdown knee V (magnitude). 0 = no
        /// breakdown modelled; zener/tvs = the clamp voltage itself
        /// (their rating IS the knee).</summary>
        public double DiodeBreakdownV { get; set; }
        /// <summary>Dynamic resistance Ω inside breakdown — the
        /// zener/tvs clamp slope (a stiff knee, not an ideal V).</summary>
        public double DiodeBreakdownR { get; set; } = 5.0;
        /// <summary>Maximum reverse working voltage V. Beyond it a
        /// NON-clamp family (std/signal/schottky/led) punctures and
        /// burns; zener/tvs live in breakdown by design and burn on
        /// HEAT instead (their clamp power).</summary>
        public double DiodeMaxReverseV { get; set; }

        // ------------------------------------------------ round-66:
        // IGBT power law (IRGB20B60PD1-class defaults; per-part
        // presets in ApplyIgbtDefaults). MOS-core channel with a
        // hard pn-drop offset: IC = kp·soft(vge−vth−vp)·(1+λ·vce)
        // ·(1+θ·eff)·… + vce/vc saturation, plus the co-pack
        // freewheel diode (IgDiode*) and the avalanche knee IgBvV.
        /// <summary>Gate-emitter threshold voltage V.</summary>
        public double IgVthV { get; set; } = 4.0;
        /// <summary>Channel transconductance coefficient A/V² —
        /// the level-1 square-law gain (kp·VovE² form).</summary>
        public double IgKp { get; set; } = 3.54;
        /// <summary>Vth temperature coefficient V/°C.</summary>
        public double IgVthTcPerC { get; set; } = -0.008;
        /// <summary>Kp temperature coefficient 1/°C.</summary>
        public double IgKpTcPerC { get; set; } = -0.0045;
        /// <summary>Channel-length modulation 1/V.</summary>
        public double IgLambda { get; set; } = 0.003;
        /// <summary>Mobility theta 1/V (degradation at high Vov).</summary>
        public double IgTheta { get; set; } = 0.02;
        /// <summary>Velocity-saturation voltage Vc V — the gm→gds
        /// morph (eff overdrive folds to VovE²/(2·Vc) beyond it).</summary>
        public double IgVcV { get; set; } = 6.0;
        /// <summary>Subthreshold swing factor n.</summary>
        public double IgSubN { get; set; } = 1.5;
        /// <summary>Constant pn-drop the channel current must
        /// overcome before leaving the drift region (the IGBT
        /// "knee" that flattens VCE(on) at low current).</summary>
        public double IgVpV { get; set; } = 0.85;
        /// <summary>Drain (collector) series resistance Ω.</summary>
        public double IgRdOhm { get; set; } = 0.004;
        /// <summary>Source (emitter) series resistance Ω.</summary>
        public double IgRsOhm { get; set; } = 0.004;
        /// <summary>Collector-emitter breakdown (avalanche) V.</summary>
        public double IgBvV { get; set; } = 600.0;
        /// <summary>Co-pack diode saturation current A.</summary>
        public double IgDiodeIs { get; set; } = 1e-11;
        /// <summary>Co-pack diode series resistance Ω.</summary>
        public double IgDiodeRsOhm { get; set; } = 0.06;
        /// <summary>Gate-emitter capacitance F (linear).</summary>
        public double IgCgeF { get; set; } = 40e-12;
        /// <summary>Gate-collector capacitance F (the Miller
        /// charge — nonlinear junction charge in VG−VC).</summary>
        public double IgCgcF { get; set; } = 34e-12;
        /// <summary>Collector-emitter output capacitance F
        /// (linear, the Coes remainder).</summary>
        public double IgCceF { get; set; } = 21e-12;
        /// <summary>Junction thermal resistance (°C/W).</summary>
        public double IgRthCW { get; set; } = 0.58;
        /// <summary>Junction temperature ceiling (°C); 0 = no trip.</summary>
        public double IgTjMaxC { get; set; } = 150.0;

        // ------------------------------------------------ round-66:
        // TRIAC quadrant law (BTA16-600B defaults; per-part
        // presets in ApplyTriacDefaults). Four-quadrant gate
        // sensitivity, latching current IL, holding current IH,
        // the on-state Voff+rd·I drop, off-state leak, the
        // capacitive dV/dt retrigger and the breakover trip.
        /// <summary>Gate trigger current A — quadrant I (and
        /// III by symmetry; the mirror's igt/igtq3).</summary>
        public double TriIgtA { get; set; } = 0.025;
        /// <summary>Gate trigger current A — quadrant II (the
        /// datasheet's worst case).</summary>
        public double TriIgtQ3A { get; set; } = 0.035;
        /// <summary>Gate trigger current A — quadrant IV.</summary>
        public double TriIgtQ4A { get; set; } = 0.050;
        /// <summary>Latching current A (datasheet max class).</summary>
        public double TriIlA { get; set; } = 0.055;
        /// <summary>Latching current A — quadrants II/IV (the
        /// mirror's lower il class; datasheet IL max differs by
        /// quadrant pair).</summary>
        public double TriIlQ2A { get; set; } = 0.035;
        /// <summary>Holding current A (datasheet max class).</summary>
        public double TriIhA { get; set; } = 0.030;
        /// <summary>On-state offset voltage V (the VT0 of
        /// Vak = VT0 + rd·I).</summary>
        public double TriVt0V { get; set; } = 0.90;
        /// <summary>On-state slope resistance Ω.</summary>
        public double TriRdOhm { get; set; } = 0.016;
        /// <summary>Gate series resistance Ω (the external
        /// trigger path's internal drop).</summary>
        public double TriRgOhm { get; set; } = 15.0;
        /// <summary>Gate junction fixed drop V.</summary>
        public double TriVg0V { get; set; } = 0.85;
        /// <summary>Breakover voltage V (off-state |Vak| trip).</summary>
        public double TriVboV { get; set; } = 700.0;
        /// <summary>Off-state leak conductance S.</summary>
        public double TriLeakS { get; set; } = 5e-9;
        /// <summary>MT2-MT1 capacitance F (BE companion).</summary>
        public double TriCakF { get; set; } = 300e-12;
        /// <summary>Commutating dV/dt retrigger threshold V/s.</summary>
        public double TriDvdtVps { get; set; } = 400e6;
        /// <summary>Peak gate current rating A (burn gate).</summary>
        public double TriIgmA { get; set; } = 2.0;
        /// <summary>Junction thermal resistance (°C/W).</summary>
        public double TriRthCW { get; set; } = 1.67;
        /// <summary>Junction temperature ceiling (°C); 0 = no trip.</summary>
        public double TriTjMaxC { get; set; } = 125.0;

        // ------------------------------------------------ round-66:
        // DIAC breakover switch (DB3 defaults; per-part presets in
        // ApplyDiacDefaults). Bidirectional sawtooth device: off
        // to ±VBO at ≤IBO, on-state V = ±Vo + R·I down to the
        // holding current IH.
        /// <summary>Breakover voltage V (typ 32 for DB3).</summary>
        public double DiacVboV { get; set; } = 32.0;
        /// <summary>On-state offset voltage V (the Vo knee).</summary>
        public double DiacVf0V { get; set; } = 25.5;
        /// <summary>On-state slope resistance Ω.</summary>
        public double DiacROhm { get; set; } = 120.0;
        /// <summary>Holding (drop-out) current A.</summary>
        public double DiacIhA { get; set; } = 0.0004;
        /// <summary>Device capacitance F (BE companion).</summary>
        public double DiacCapF { get; set; } = 40e-12;
        /// <summary>Guaranteed-max leakage at breakover A.</summary>
        public double DiacLeakA { get; set; } = 10e-6;
        /// <summary>Average power rating W (the pulse law's
        /// EMA+hold reference; the device is a pulse part).</summary>
        public double DiacPowerW { get; set; } = 0.5;
        /// <summary>Peak repetetive current rating A (gross
        /// overcurrent burn).</summary>
        public double DiacMaxCurrentA { get; set; } = 2.0;

        // ------------------------------------------------ round-66:
        // Incandescent lamp (per-part presets in
        // ApplyLampDefaults). R = Rcold·(T/Tamb)^1.2 with a
        // first-order thermal mass; glow = (T/Trated)^4 clamped;
        // melts open above LampMeltK sustained. The engine owns
        // ThermalTempC for a lamp (no generic thermal target).
        /// <summary>Rated power W at LampVratedV.</summary>
        public double LampPratedW { get; set; } = 21.0;
        /// <summary>Rated voltage V.</summary>
        public double LampVratedV { get; set; } = 12.0;
        /// <summary>Cold resistance Ω (the switch-on surge).</summary>
        public double LampRcoldOhm { get; set; } = 0.49;
        /// <summary>Filament thermal time constant s.</summary>
        public double LampTauS { get; set; } = 0.03;
        /// <summary>Melt-open temperature K.</summary>
        public double LampMeltK { get; set; } = 3400.0;
        /// <summary>Emit temperature K behind the glow law.</summary>
        public double LampTratedK { get; set; } = 2700.0;
        /// <summary>Continuous forward current rating A — the LED
        /// light normalization and the gross-overcurrent burn.</summary>
        public double DiodeMaxCurrentA { get; set; } = 1.0;
        /// <summary>Power rating W for the fuse-style burn law
        /// (0 = not chosen = never burns, like RatedPowerW).</summary>
        public double DiodePowerW { get; set; }
        /// <summary>Zero-bias junction capacitance F — depletion
        /// capacitance (reverse-bias varactor-style C(V)); 0 = no
        /// junction C (the ideal-diode shortcut).</summary>
        public double DiodeCj0F { get; set; }
        /// <summary>Junction potential V for the depletion law
        /// Cj = Cj0 / (1 + |Vd|/Vj)^m.</summary>
        public double DiodeVjV { get; set; } = 0.75;
        /// <summary>Grading coefficient m (0.33 abrupt-ish … 0.5
        /// graded); with Vj it shapes C(V).</summary>
        public double DiodeCjExp { get; set; } = 0.33;
        /// <summary>LED emission state, 0..1 (engine-written): the
        /// forward current over the family's rating — 0 when
        /// reverse-biased or burned. Run-4 goes into optics.</summary>
        public double DiodeLight { get; set; }
        /// <summary>Round-39F: display-side temporal smoothing of
        /// DiodeLight. The canvas repaints ~60 times per second —
        /// sampling a ≥10 Hz blink at that rate with a drifting
        /// frame phase aliases into a wandering, random-looking
        /// flicker. The canvas eases this toward the live value
        /// one step per repaint (τ ≈ 6 frames), so fast blinks
        /// settle to their duty average — a steady, correctly
        /// glowing LED like the eye sees — while slow blinks keep
        /// nearly full depth. Reset/burn snap it to 0 together
        /// with DiodeLight.</summary>
        public double DiodeLightSmooth { get; set; }
        /// <summary>Emission colour for the LED families (round-4):
        /// "red" / "green" / "yellow" / "amber" / "blue" / "white" —
        /// the canvas halo's hue; empty reads green.</summary>
        public string DiodeColor { get; set; } = "";
        /// <summary>Bandgap (eV) behind the Is(T) law: silicon1.12,
        /// the LED colours≈ their photon energy (red 1.95 … blue
        /// 2.65). Drives the quantitative Vf temperature coefficient
        /// (≈ −2 mV/°C emergent, not a fudge).</summary>
        public double DiodeEgEv { get; set; }
        /// <summary>Knee temperature coefficient (V/°C): NEGATIVE is
        /// the zener signature (field emission below ~5 V), positive
        /// the avalanche (TVS, high-voltage classes). 0 = stiff knee.</summary>
        public double DiodeBvTempcoVC { get; set; }
        /// <summary>Reverse-recovery (storage) time s — the
        /// qualitative switching signature: soft rectifier classes
        /// tens of µs, fast signal ns, schottky/LED zero (no
        /// minority storage). Feeds the diffusion capacitance
        /// Cd = τ·g.</summary>
        public double DiodeTauRevS { get; set; }
        /// <summary>Datasheet reverse leakage at the RATING (A,
        /// 25 °C) — the generation component the ideal Is cannot
        /// carry (1N400x IR = 5 µA @ VRRM while Is ≈ 7 nA sets the
        /// forward curve). Stamped as a smooth ohmic companion
        /// G = IR/VRRM across the junction (continuous at 0 V);
        /// 0 = ideal-Is leakage only.</summary>
        public double DiodeLeakA { get; set; }

        // -------------------------------------------------------
        // Run-14 protection physics: the three resistor families
        // that are NOT ohmic. MOV (varistor) stamps a ZnO power
        // law; PTC/NTC swap the linear body for a temperature law
        // the shared ResEffectiveOhm helper applies. All values
        // are datasheet numbers, set per part by
        // ApplyProtectionDefaults in SchematicSheet.
        // -------------------------------------------------------

        /// <summary>Varistor reference: voltage at IRef (the
        /// datasheet V1mA point, e.g. 470 V for a 14D471K).</summary>
        public double VaristorVRef { get; set; }
        /// <summary>Varistor reference current at VRef (1 mA DC
        /// class — the standard varistor-voltage test point).</summary>
        public double VaristorIRef { get; set; }
        /// <summary>Varistor clamping exponent α — two-point fit of
        /// i = IRef·(|V|/VRef)^α through (V1mA, 1 mA) and the
        /// datasheet's clamping point (VC @ IPP). ~17–22 for a
        /// real ZnO disc.</summary>
        public double VaristorAlpha { get; set; }
        /// <summary>Varistor leakage budget (A) at 83 % of VRef —
        /// the datasheet IR ≤ 50 µA test condition. Split between
        /// the power law and a smooth ohmic companion so the TOTAL
        /// equals the spec at the test voltage.</summary>
        public double VaristorLeakA { get; set; }
        /// <summary>Varistor junction capacitance (F) — the disc's
        /// typical 300–430 pF, stamped as ElR's parallel Cp.</summary>
        public double VaristorCjF { get; set; }

        /// <summary>Thermistor law selector for resistor-family
        /// parts: 0 = linear (ResTcrPpm ppm/°C, the round-29 film
        /// law), 1 = NTC (exp of B·(1/T − 1/298.15) in kelvin),
        /// 2 = PTC polymer (flat R25 up to the switch
        /// temperature, exp(k·(T−Ts)) above it).</summary>
        public int ResThermMode { get; set; }
        /// <summary>NTC beta value (K), e.g. 3977 for
        /// NTCLE100E3103 (B25/85).</summary>
        public double ResThermB { get; set; }
        /// <summary>PTC polymer switch temperature (°C) — below it
        /// the body sits at R25, above it resistance climbs the
        /// exponential knee.</summary>
        public double ResPtcTsC { get; set; }
        /// <summary>PTC knee slope (1/°C) — ~0.184 ≈ one decade of
        /// resistance per 12.5 °C above the switch temperature
        /// (the polymer curve shape; the datasheet curve is not
        /// tabulated, so the knee is calibrated to Ihold/Itrip).</summary>
        public double ResPtcK { get; set; }

        // -------------------------------------------------------
        // Inductor reality (round-25): the coil's own datasheet
        // numbers, read live by the solver — DCR heats the body,
        // saturation collapses the inductance, over-temperature
        // fails the winding open. All repairable like the rest.
        // -------------------------------------------------------

        /// <summary>Winding DC resistance (Ω) — i²·DCR heat and the
        /// series drop that sets the real DC current.</summary>
        public double IndDcrOhm { get; set; } = 0.1;
        /// <summary>Saturation current (A) — past it the core
        /// saturates and the inductance collapses toward air-core
        /// (L / (1 + (I/Isat)²)), so current rushes up like the
        /// real part.</summary>
        public double IndIsatA { get; set; } = 2.0;
        /// <summary>Continuous rated current (A) — the thermal law
        /// (i²·DCR → body heat) is what actually burns it; this is
        /// the datasheet number shown next to it.</summary>
        public double IndIratedA { get; set; } = 1.0;
        /// <summary>Copper winding tempco (ppm/°C, ~+3900 for Cu) —
        /// DCR grows with heat, the positive feedback of a real coil.
        /// </summary>
        public double IndTempcoPpm { get; set; } = 3900.0;
        /// <summary>Maximum winding temperature (°C) — over it the
        /// enamel fails and the inductor opens (repairable).</summary>
        public double IndMaxTempC { get; set; } = 125.0;
        /// <summary>Winding self-capacitance (F, round-28) — the
        /// parallel C that gives a real coil its self-resonant
        /// frequency; above SRF it behaves like a capacitor. Applied
        /// per model by PowerLabInductorModels.</summary>
        public double IndCpF { get; set; } = 8e-12;
        /// <summary>Round-64: the reference inductance (H) at which
        /// the shelf's DCR/Isat are quoted for this package. The
        /// engine scales them by the fixed-core turn law
        /// (x = √(L/RefH), clamped [0.2, 5]: DCR×x, Isat/x) — a
        /// 100× larger L in the same package really is more turns
        /// of wire. 0 = unscaled (direct field edits, legacy
        /// sheets: bit-identical to the pre-64 law).</summary>
        public double IndRefH { get; set; } = 0.0;

        // -------------------------------------------------------
        // Real-source physics (round-14): every source ships with
        // STANDARD non-ideal defaults — no ideal parts. All values
        // are canonical SI (V, A, Ω, F, Hz); the Advanced panel in
        // Properties edits them with unit boxes. Old documents load
        // with these defaults (absent JSON members keep them).
        // -------------------------------------------------------

        /// <summary>Series output impedance on the pos terminal (Ω).
        /// The load-regulation / R_out effect: terminal voltage sags
        /// under load. For a current source this is the SHUNT output
        /// impedance across the terminals.</summary>
        public double SourceRpOhm { get; set; } = 0.002;

        /// <summary>Output impedance of a CURRENT source across its
        /// terminals (Ω). High by nature — the standard default is
        /// 1 MΩ, so a fresh current source behaves nearly ideally
        /// while staying physically finite.</summary>
        public double SourceShuntOhm { get; set; } = 1e6;

        /// <summary>Series output impedance on the neg terminal (Ω) —
        /// voltage sources only (the "both ends" impedance).</summary>
        public double SourceRnOhm { get; set; } = 0.002;

        /// <summary>Differential output capacitance (F).0 = none —
        /// a capacitor changes the step size, so the standard default
        /// stays off until the user asks for it.</summary>
        public double SourceCapF { get; set; }

        /// <summary>Additive noise RMS at the terminals (V or A) —
        /// white, drawn fresh every solver step, deterministic per
        /// run. Standard default: 100 µV (quiet linear supply).</summary>
        public double SourceNoise { get; set; } = 0.0001;

        /// <summary>Output temperature coefficient (ppm/°C) about a
        /// 20 °C reference — the heat effect on the OUTPUT value.</summary>
        public double SourceTempcoPpm { get; set; } = 50.0;

        /// <summary>DC ripple, peak-to-peak (V or A). Ignored while
        /// the waveform is SINE. Standard default: 0.5 mVpp at 100 Hz
        /// (full-wave rectified mains).</summary>
        public double SourceRipple { get; set; } = 0.0005;
        public double SourceRippleHz { get; set; } = 100.0;

        /// <summary>Generator edge time (s) — the finite rise/fall
        /// of a real function generator's square/saw/burst/pulse
        /// edges (round-15). 30 ns is the bench class; the edge is
        /// a smoothstep over this duration, so a zoomed-in view
        /// shows the slope, not a mathematical cliff. Sine and
        /// triangle are naturally continuous and ignore it.</summary>
        public double SourceRiseTimeS { get; set; } = 30e-9;

        /// <summary>Insulation leakage across the terminals (Ω) —
        /// scaled by ambient humidity (±10 % over 0..100 %RH). The
        /// humidity effect on a real source's output.</summary>
        public double SourceLeakOhm { get; set; } = 1e9;

        /// <summary>Live instrument reading (round-15): volts for a
        /// voltmeter, amps for an ammeter. The engine refreshes it
        /// after every solve snapshot; it is TRANSIENT and never
        /// serialized — a saved document reloads at 0 until the
        /// simulation runs again.</summary>
        [JsonIgnore]
        public double MeterReading { get; set; }

        /// <summary>P0 instruments (2027-01-01 consolidated plan):
        /// windowed DC mean and RMS published by the engine's
        /// per-sub-step meter accumulator. MeterReading carries
        /// the mean (the DMM number); these keep the pair the
        /// Properties panel shows next to it. TRANSIENT.</summary>
        [JsonIgnore]
        public double MeterMean { get; set; }

        [JsonIgnore]
        public double MeterRms { get; set; }

        /// <summary>Engine-owned accumulator state for the window
        /// above: ∫i·dt, ∫i²·dt and the window's elapsed simulated
        /// seconds. Written only by CommitHistory (once per
        /// committed sub-step, off the committed solution);
        /// published and rolled over every 200 ms of simulated
        /// time by UpdateMeterReadings. TRANSIENT — zeroed on
        /// engine Reset.</summary>
        [JsonIgnore]
        public double MeterAccSum { get; set; }

        [JsonIgnore]
        public double MeterAccSq { get; set; }

        [JsonIgnore]
        public double MeterAccT { get; set; }

        /// <summary>Drag offset of the live reading pill (cells) —
        /// the meter's display text moves like a designator
        /// (round-16) and persists with the document.</summary>
        public double MeterDx { get; set; }

        /// <summary>Vertical drag offset of the reading pill (cells).</summary>
        public double MeterDy { get; set; }

        // ---- round-17: variable mode + current limit (LIVE: the
        // engine reads these every solve, so the sliders and the
        // clamp work mid-run without a restart) ----

        /// <summary>Variable mode: the source is commanded by the
        /// Properties slider (or the automatic sweep).</summary>
        public bool SourceVariable { get; set; }

        /// <summary>The slider's commanded value (canonical units).</summary>
        public double SourceVarValue { get; set; }

        /// <summary>Sweep window (round-17), canonical units.</summary>
        public double SourceVarMin { get; set; }
        public double SourceVarMax { get; set; } = 12.0;
        public double SourceVarStep { get; set; } = 0.5;
        public double SourceVarIntervalS { get; set; } = 0.5;

        /// <summary>Automatic saw-tooth sweep vs. manual slider.</summary>
        public bool SourceVarAuto { get; set; }

        /// <summary>Live frequency command for AC sources (Hz).</summary>
        public double SourceVarFreqHz { get; set; } = 50.0;

        /// <summary>The frequency SLIDER's window (round-32 — the
        /// owner's "min/max/step" ask): the doc-panel slider and the
        /// on-sheet frequency track both ride this range instead of
        /// a hard-coded 0.1…1000 Hz that silently clamped a 1592 Hz
        /// RC bench back to 1000 ("the frequency didn't apply until
        /// I re-selected the option").</summary>
        public double SourceFreqMin { get; set; } = 0.1;
        public double SourceFreqMax { get; set; } = 10e6;
        public double SourceFreqStep { get; set; } = 1.0;

        // ==== round-39: keyboard shortcuts + variable passives ====
        // A shortcut is ONE key (A–Z / 0–9): tap = one step, hold =
        // smooth linear ramp (PowerLabWindow's app-wide input hook —
        // it fires even while the scope window has focus). Shift+key
        // steps DOWN. Empty = unbound. Set in the properties panel.
        public string SourceShortcutValue { get; set; } = "";
        public string SourceShortcutFreq { get; set; } = "";
        /// <summary>Variable capacitor: live farads channel (the
        /// engine mirrors it into the element at every Step start —
        /// same law as SourceVarValue for sources).</summary>
        public bool CapVariable { get; set; }
        public double CapVarValue { get; set; }
        public string CapShortcutValue { get; set; } = "";
        /// <summary>Variable resistor / potentiometer (rheostat
        /// view): live ohms channel, same per-Step mirror.</summary>
        public bool ResVariable { get; set; }
        public double ResVarValue { get; set; }
        public string ResShortcutValue { get; set; } = "";
        /// <summary>Round-40: the DOWN key of the two-key pair (tap
        /// = one step lower, hold = ramp down) — the owner's «دو
        /// تا کلید» for pots and variable caps.</summary>
        public string ResShortcutDown { get; set; } = "";
        public string CapShortcutDown { get; set; } = "";
        /// <summary>Round-40: switch shortcut keys drive the
        /// contact exactly like the canvas press/release; Not
        /// inverts the drive (press = OPEN, release restores) so
        /// ONE key can run two switches opposite each other.</summary>
        public string SwitchShortcutValue { get; set; } = "";
        public string SwitchShortcutBValue { get; set; } = "";
        public bool SwitchShortcutNot { get; set; }
        public bool SwitchShortcutSaved { get; set; }
        /// <summary>Round-40: the passive panel's range — min/max/
        /// step, the source panel's pattern (0 step = auto 2%).</summary>
        public double CapVarMin { get; set; } = 1e-15;
        public double CapVarMax { get; set; } = 10.0;
        public double CapVarStep { get; set; }
        public double ResVarMin { get; set; } = 0.001;
        public double ResVarMax { get; set; } = 1e9;
        public double ResVarStep { get; set; }

        /// <summary>CC-style current limit (round-17): when on, the
        /// source never pushes more than the setpoint into the
        /// circuit — the voltage falls to whatever keeps it there.</summary>
        public bool SourceCurrentLimited { get; set; }
        // Round-86 (owner 2026-12-30): a real bench supply is
        // always current-limited -- the preset value is 5 A, and
        // example/placed sources ship LIMITED at this value (the
        // unlimited ideal source let inrush spikes cook input
        // bridges and read 10 A on innocent ammeters).
        public double SourceCurrentLimitA { get; set; } = 5.0;

        // ---------------------------------------------------------- round-19
        // The PHYSICAL part behind the symbol (library phase, resistors
        // first): Mount "" = not chosen yet — no rating, no burn (the
        // test suite's nominal resistors stay ideal). Picking DIP/SMD
        // gives the part its real power rating; the tolerance class
        // scales the burn threshold with the worst-case weak part
        // (P_limit = rating * (1 - tol)) — exactly where the owner's
        // «خطای سوختگی» enters the game. Model3D is the ChilaBoard 3D
        // id that later resolves to the STEP model: schematic and 3D
        // stay the same part, one identity.
        // Round-21: a FRESH resistor is a real standard part — axial
        // 0207 body, 1/4 W. It burns the moment dissipation passes
        // rating x (1 - tolerance); the owner's «وات نداره» is closed.
        public string Mount { get; set; } = "DIP";
        public int BandCount { get; set; } = 4;
        public double TolerancePercent { get; set; } = 5.0;
        public string Model3D { get; set; } = "0207";
        public double RatedPowerW { get; set; } = 0.25;
        /// <summary>Round-29 (physics audit): the film/wirewound
        /// temperature coefficient in ppm/°C against the 25 °C
        /// reference every other tempco in the engine uses. The
        /// solver scales the value by the body's live temperature —
        /// at the 25 °C power-up state the factor is exactly 1, so
        /// no steady-state bar moves; heat is what changes it
        /// (docs/power-lab-resistor-fields.md).</summary>
        public double ResTcrPpm { get; set; } = 100.0;
        /// <summary>Round-67 thermal normalization: body thermal
        /// resistance (°C/W). 0 = automatic from RatedPowerW — a
        /// part dissipating its full rating rises ~130 K (the
        /// real datasheet derating class), so Rθ = 130/P_rated,
        /// clamped [0.1, 800] (the floor is a numeric guard —
        /// round-67 final: a 2.0 floor burned the IGB example's
        /// 500 W resistor at its datasheet point). The pre-67
        /// fixed 60 °C/W made a 20 W
        /// wirewound read 1200 °C at rating and a small film part
        /// read cold at 13x overload. Explicit value wins.</summary>
        public double ResRthCW { get; set; } = 0.0;
        /// <summary>Round-67: body thermal time constant (s).
        /// 0 = automatic — 8 s at 1/4 W scaling with sqrt(P_rated)
        /// (bigger bodies, more copper/ceramic mass), clamped
        /// [2, 120]. Explicit value wins.</summary>
        public double ResTauS { get; set; } = 0.0;
        /// <summary>Round-67: sustained body temperature (°C) at
        /// which the part thermally fails open (film char ~350 °C,
        /// wirewound enamel ~300-400). 0 = automatic 350. The
        /// τ-filtered body state makes this a sustained-overload
        /// law, never a spike detector — the instantaneous power
        /// law in DetectBurns still owns spikes.</summary>
        public double ResMaxTempC { get; set; } = 0.0;
        public bool Burned { get; set; }

        /// <summary>Body temperature in °C — runtime memory: rises
        /// with dissipation, cools toward ambient, survives Pause,
        /// resets with a full Stop (fresh engine). Never persisted.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public double ThermalTempC { get; set; } = 25.0;

        /// <summary>World position of one of this instance's pins, in cells.
        /// Needs the catalog part; returns false for an unknown part id.</summary>
        public bool TryPinWorld(LibraryPart part, string pinId, out double wx, out double wy)
        {
            wx = 0;
            wy = 0;
            if (part == null) return false;
            PartPin pin = part.FindPin(pinId);
            if (pin == null) return false;
            double ox, oy;
            PowerLabGeometry.TransformLocal(pin.Dx, pin.Dy, Rotation, Mirrored, out ox, out oy);
            wx = X + ox;
            wy = Y + oy;
            return true;
        }
    }

    /// <summary>One end of a wire. When <see cref="ComponentId"/> is set the
    /// end is attached to that component's <see cref="PinId"/> and X/Y are
    /// refreshed from the pin; otherwise X/Y is the free cell.</summary>
    public sealed class WireEndpoint
    {
        public string ComponentId { get; set; }
        public string PinId { get; set; }
        public int X { get; set; }
        public int Y { get; set; }

        [JsonIgnore]
        public bool Attached { get { return ComponentId != null; } }

        public static WireEndpoint OnPin(string componentId, string pinId)
        {
            return new WireEndpoint { ComponentId = componentId, PinId = pinId };
        }

        public static WireEndpoint OnCell(int x, int y)
        {
            return new WireEndpoint { X = x, Y = y };
        }
    }

    /// <summary>A wire: the full polyline (first and last points ARE the
    /// endpoints' resolved positions) plus the two attachments.</summary>
    public sealed class SchematicWire
    {
        public string Id { get; set; }
        public WireEndpoint Start { get; set; }
        public WireEndpoint End { get; set; }
        public List<GridPoint> Points { get; set; }

        /// <summary>The USER's corner anchors, in order — not the routed
        /// path. Points is always re-derived from (start, Corners, end)
        /// by Route45Chain, so a rebind can never mistake an old routed
        /// bend for a chosen corner (that confusion made drags GROW the
        /// wire: the "paint" bug). Empty for a direct pin-to-pin wire.</summary>
        public List<GridPoint> Corners { get; set; }

        /// <summary>Track width in mils — the wire's "diameter"
        /// (0 = take the sheet's WireDefaults). Mil and mm are both
        /// first-class units (Altium carries both; so do we — convert
        /// through PowerLabWirePhysics).</summary>
        public double DiameterMils { get; set; }

        /// <summary>R83: the user-set copper length override (mm) —
        /// 0 = the routed geometry decides. The panel's compact length
        /// field writes it; the physics reads it through WireLengthMm
        /// so a user-set 300 mm of real wire carries its honest
        /// resistance regardless of the drawing.</summary>
        public double LengthMmOverride { get; set; }

        /// <summary>Visual colour as ARGB (null = default wire colour).
        /// COSMETIC ONLY — colour never enters the netlist, the
        /// physics, or the engine. It exists so the user can tell
        /// their nets apart at a glance.</summary>
        public int? ColorArgb { get; set; }

        /// <summary>Open circuit after a thermal overload melted the
        /// wire in half — it PERSISTS (a cut wire stays cut until the
        /// user fixes it); the netlist skips it and warns, exactly
        /// like a real blown track.</summary>
        public bool Broken { get; set; }

        /// <summary>Accumulated thermal stress (>= 1 = melted). The
        /// engine ticks it through PowerLabWirePhysics.ThermalStep
        /// with its own dt; runtime state, never persisted.</summary>
        [JsonIgnore]
        public double ThermalStress { get; set; }

        public SchematicWire()
        {
            Points = new List<GridPoint>();
            Corners = new List<GridPoint>();
        }
    }

    /// <summary>Per-sheet wire style defaults: the width every NEW
    /// wire takes until the user overrides it, and the default
    /// colour. Round-trips with the document (schema-3 additive
    /// field); older files load with the standard 10-mil default.</summary>
    public sealed class WireStyleDefaults
    {
        public double DiameterMils { get; set; }
        public int? ColorArgb { get; set; }

        public static WireStyleDefaults CreateStandard()
        {
            return new WireStyleDefaults
            {
                DiameterMils = PowerLabWirePhysics.DefaultDiameterMils
            };
        }
    }

    /// <summary>A named net anchor. Every label with the same (sanitized)
    /// text is the same net — the SPICE net-name convention, drawn.</summary>
    public sealed class NetLabel
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public int X { get; set; }
        public int Y { get; set; }

        /// <summary>Probe lead (round-17): the copper LENGTH this
        /// label contributes to its link. Two labels with the SAME
        /// text bridge their nets through their leads' resistance —
        /// the probe plays the wire without drawing one.</summary>
        public double LengthMm { get; set; } = 10.0;

        /// <summary>Probe lead diameter in mils — the wire law.</summary>
        public double DiameterMils { get; set; } = 10.0;

        /// <summary>Probe head direction (round-18): 0/90/180/270 —
        /// graphic only; the pad always connects at its cell.</summary>
        public int Rotation { get; set; }
    }

    /// <summary>What kind of sheet drawing a SheetMarkup is. These are
    /// GRAPHICS, not circuit: they never enter the netlist and never
    /// carry a net (unlike NetLabel).</summary>
    public enum SheetMarkupKind
    {
        Line = 0,
        Rectangle = 1,
        Text = 2
    }

    /// <summary>A sheet drawing: a straight line (solid or dashed), a
    /// hollow rectangle, or a free-text note. Coordinates are cells.
    /// Line uses (X,Y)->(X2,Y2); Rectangle uses (X,Y) as one corner and
    /// (X2,Y2) as the opposite; Text anchors at (X,Y) with (X2,Y2) as
    /// its hit box (grows down-right from the anchor).</summary>
    public sealed class SheetMarkup
    {
        public string Id { get; set; }
        public SheetMarkupKind Kind { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int X2 { get; set; }
        public int Y2 { get; set; }
        public bool Dashed { get; set; }
        public string Text { get; set; }

        /// <summary>Polyline vertices for a Line (Altium's line IS a
        /// polyline): [start, …, end]. Null/empty = the legacy
        /// two-point line stored in X/Y..X2/Y2. The box fields always
        /// hold the bounding box so hit-testing and marquee keep
        /// working unchanged.</summary>
        public List<GridPoint> Points { get; set; }

        /// <summary>Rectangle solid fill (the Altium Fill property);
        /// false = hollow outline.</summary>
        public bool Fill { get; set; }

        /// <summary>Text height in device px at zoom 1 (0 = the 11 px
        /// default) — Altium's Height property for a text string.</summary>
        public int TextHeight { get; set; }

        public SheetMarkup()
        {
            Text = string.Empty;
        }
    }
}
