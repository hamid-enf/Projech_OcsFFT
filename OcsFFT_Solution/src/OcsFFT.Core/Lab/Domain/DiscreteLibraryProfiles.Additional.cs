using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static partial class DiscreteLibraryProfiles
    {
        private static IEnumerable<DiscreteLibraryProfile> AdditionalProfiles()
        {
            const string bounds="Editable educational equivalent, NOT manufacturer-calibrated. Explicit storage/temperature laws and equivalent losses are not full material curves, failure limits or safety ratings.";
            yield return new DiscreteLibraryProfile("capacitor.ceramic.x5r.educational",DiscreteFamily.Capacitor,"Class 2 X5R-like ceramic disc",
                "Non-polarized disc; explicit reversible differential capacitance decreases with bias. Values are educational, not an X5R qualification.",bounds,
                Package("DISC-X5R-8X3",FootprintStyle.RadialDisc,8,3,8,5.08,.5),100e-9,20,new[]{.15,6e-9,0,1e10,1e6,1e-9,0},"ceramic-class2");
            yield return new DiscreteLibraryProfile("capacitor.ceramic.y5v.educational",DiscreteFamily.Capacitor,"Class 2 Y5V-like ceramic disc",
                "Non-polarized high-permittivity educational equivalent with stronger explicit bias dependence and dielectric absorption.",bounds,
                Package("DISC-Y5V-9X3",FootprintStyle.RadialDisc,9,3,9,5.08,.5),1e-6,20,new[]{.25,7e-9,0,1e9,5e5,2e-8,0},"ceramic-class2");
            yield return new DiscreteLibraryProfile("capacitor.electrolytic.axial.educational",DiscreteFamily.Capacitor,"Axial aluminium electrolytic",
                "Horizontal sleeved can with axial opposite leads and negative-end marking; explicit ESR, lead inductance, leakage and absorption.",bounds,
                Package("AXIAL-CAN-16X8",FootprintStyle.AxialCan,16,8,8,20.32,.6),47e-6,20,new[]{.7,15e-9,0,2e6,2e5,1e-6,0},"electrolytic",true);
            yield return new DiscreteLibraryProfile("capacitor.electrolytic.snapin.educational",DiscreteFamily.Capacitor,"Snap-in aluminium electrolytic",
                "Larger radial can and wide lead spacing. Generic mounting geometry only; snap-lock mechanics and surge ratings are not inferred.",bounds,
                Package("SNAPIN-CAN-22X30",FootprintStyle.RadialCan,22,22,30,10.16,1),470e-6,20,new[]{.15,20e-9,0,3e5,1e5,1e-5,0},"electrolytic",true);
            yield return new DiscreteLibraryProfile("capacitor.film.axial.pet.educational",DiscreteFamily.Capacitor,"Axial polyester film",
                "Axial film cylinder, non-polarized, with explicit ESR/ESL and absorption. No commercial dielectric-grade certification.",bounds,
                Package("AXIAL-PET-10X5",FootprintStyle.Axial,10,5,5,15.24,.6),100e-9,10,new[]{.12,15e-9,0,1e10,1e6,1e-9,0},"film");
            yield return new DiscreteLibraryProfile("capacitor.film.axial.pp.educational",DiscreteFamily.Capacitor,"Axial polypropylene film",
                "Axial film cylinder with distinct explicit lower-loss educational coefficients; no mains X/Y safety class is claimed.",bounds,
                Package("AXIAL-PP-12X6",FootprintStyle.Axial,12,6,6,17.78,.6),100e-9,5,new[]{.025,18e-9,0,1e11,2e6,1e-10,0},"film-pp");
            yield return new DiscreteLibraryProfile("capacitor.mica.educational",DiscreteFamily.Capacitor,"Dipped silver-mica capacitor",
                "Small radial dipped rectangular body, explicit high leakage resistance and low absorption; stability is an educational comparison, not a manufacturer tolerance.",bounds,
                Package("MICA-8X3X7",FootprintStyle.RadialBox,8,3,7,5.08,.5),100e-12,2,new[]{.04,5e-9,0,1e12,1e8,1e-15,0},"mica");
            yield return new DiscreteLibraryProfile("capacitor.supercap.coin.educational",DiscreteFamily.Capacitor,"Coin-style supercapacitor",
                "Wide short polarized can. High capacitance, finite ESR/leakage and slow absorption explicitly reach the same storage solver; no cell balancing or life model.",bounds,
                Package("COIN-20X6",FootprintStyle.CoinCan,20,20,6,10.16,.6),.1,20,new[]{20.0,15e-9,0,1e5,2000,.01,0},"supercap",true);
            yield return new DiscreteLibraryProfile("capacitor.supercap.cylindrical.educational",DiscreteFamily.Capacitor,"Cylindrical supercapacitor",
                "Polarized radial cylindrical storage cell with finite ESR and leakage. Not an internally balanced multi-cell module.",bounds,
                Package("SUPERCAP-10X20",FootprintStyle.RadialCan,10,10,20,5.08,.6),1,20,new[]{.5,20e-9,0,5e4,1000,.05,0},"supercap",true);
            yield return new DiscreteLibraryProfile("capacitor.variable.air.educational",DiscreteFamily.Capacitor,"Air variable capacitor",
                "Interleaved rotor/stator plate illustration with two electrical terminals. The configured capacitance is the actual solver value; rotor mechanics/fringing are not inferred.",bounds,
                Package("AIR-VARIABLE-18X14X12",FootprintStyle.AirVariable,18,14,12,10.16,.8),100e-12,5,new[]{.02,12e-9,0,1e13,0,0,0},"air-variable");
            yield return new DiscreteLibraryProfile("capacitor.trimmer.ceramic.educational",DiscreteFamily.Capacitor,"Ceramic trimmer capacitor",
                "Ceramic base and adjustment slot, two-terminal equivalent. Edit capacitance directly; no hidden third terminal or mechanical tuning law.",bounds,
                Package("TRIMMER-7X7X5",FootprintStyle.CeramicTrimmer,7,7,5,5.08,.5),20e-12,10,new[]{.1,5e-9,0,1e12,0,0,0},"trimmer");
            yield return new DiscreteLibraryProfile("inductor.air.solenoid.educational",DiscreteFamily.Inductor,"Air-core solenoid",
                "Visible unsupported helical winding; finite copper resistance and shunt capacitance. No ferromagnetic saturation law is attached to this air-core model.",bounds,
                Package("AIR-COIL-8X5",FootprintStyle.AirSolenoid,8,5,5,12.7,.5),1e-6,10,new[]{.15,0,1e-12,0,0,0,0},"air-coil");
            yield return new DiscreteLibraryProfile("inductor.ferrite.rod.educational",DiscreteFamily.Inductor,"Ferrite rod winding",
                "Winding around a visible ferrite rod, DCR, equivalent core loss and explicit reversible saturation curve. Not hysteresis or a manufacturer B-H curve.",bounds,
                Package("FERRITE-ROD-12X5",FootprintStyle.FerriteRod,12,5,5,17.78,.5),100e-6,20,new[]{.7,0,8e-12,2e4,0,0,0},"ferrite");
            yield return new DiscreteLibraryProfile("inductor.ferrite.bobbin.educational",DiscreteFamily.Inductor,"Ferrite bobbin choke",
                "Vertical bobbin flanges and winding, two terminals, DCR and explicit saturation. No unexposed extra winding is simulated.",bounds,
                Package("BOBBIN-12X10X14",FootprintStyle.Bobbin,12,10,14,7.62,.7),1e-3,20,new[]{1.8,0,25e-12,3e4,0,0,0},"ferrite");
            yield return new DiscreteLibraryProfile("inductor.powder.toroid.educational",DiscreteFamily.Inductor,"Powdered-iron toroidal choke",
                "Powder-core toroid with visibly distinct finish, copper DCR and a softer explicit saturation curve than the generic ferrite example.",bounds,
                Package("POWDER-TOROID-14X7",FootprintStyle.Toroid,14,14,7,7.62,.7),100e-6,20,new[]{.18,0,12e-12,8e3,0,0,0},"powder");
            yield return new DiscreteLibraryProfile("inductor.laminated.choke.educational",DiscreteFamily.Inductor,"Laminated iron power choke",
                "Stacked lamination body, bobbin and winding; finite DCR/equivalent loss and explicit saturation. No mains isolation, heating or power rating inferred.",bounds,
                Package("LAMINATED-20X16X20",FootprintStyle.LaminatedChoke,20,16,20,12.7,1),.1,20,new[]{15.0,0,60e-12,2e4,0,0,0},"laminated");
            yield return new DiscreteLibraryProfile("inductor.variable.slug.educational",DiscreteFamily.Inductor,"Adjustable ferrite-slug RF coil",
                "Bobbin winding and adjustment slug; configured inductance reaches the solver. No automatic mechanical-position-to-inductance calibration.",bounds,
                Package("SLUG-8X8X12",FootprintStyle.Bobbin,8,8,12,5.08,.5),10e-6,10,new[]{.4,0,5e-12,3e4,0,0,0},"slug");
            yield return new DiscreteLibraryProfile("diode.zener.educational",DiscreteFamily.Diode,"Soft-knee Zener diode",
                "Axial glass-body educational controlled reverse-breakdown conduction and forward junction with series resistance.",bounds+" No switching charge, noise multiplication or thermal safety model.",
                Package("ZENER-4X2",FootprintStyle.Axial,4,2,2,7.62,.5),2e-9,0,new double[7],"glass",true,1.8,2);
            yield return new DiscreteLibraryProfile("diode.tvs.unidirectional.educational",DiscreteFamily.Diode,"Unidirectional TVS diode",
                "Larger axial surge-suppressor body with explicit reverse soft-knee clamping conduction. Not a validated pulse-energy device or bidirectional TVS.",bounds,
                Package("TVS-7X4",FootprintStyle.Axial,7,4,4,12.7,.8),8e-9,0,new double[7],"tvs",true,2,.15);
            yield return new DiscreteLibraryProfile("diode.photodiode.educational",DiscreteFamily.Diode,"Windowed photodiode",
                "Flat optical window, explicit externally imposed photocurrent and nonlinear dark junction. Optical watts/responsivity are owner inputs; no fabricated wavelength calibration.",bounds,
                Package("PHOTO-5X5X3",FootprintStyle.PhotodiodeWindow,5,5,3,2.54,.5),1e-10,0,new double[7],"photo",true,1.5,5);
            yield return new DiscreteLibraryProfile("diode.tvs.bidirectional.educational",DiscreteFamily.Diode,"Bidirectional TVS clamp",
                "Symmetric soft-knee conduction in both directions; replaces forward PN current, not two incorrectly paralleled rectifiers. No anode/cathode polarity or pulse-energy rating.",bounds,
                Package("TVS-BI-7X4",FootprintStyle.Axial,7,4,4,12.7,.8),8e-9,0,new double[7],"tvs",false,2,.15);
            foreach(var carrier in SurfaceMountCarriers()) yield return carrier;
            foreach(var led in AdditionalLeds()) yield return led;
        }
        private static IEnumerable<DiscreteLibraryProfile> SurfaceMountCarriers()
        {
            const string carrier="Explicit generic SMD-on-leaded-carrier ASSEMBLY. Footprint dimensions describe the complete carrier, not a bare standardized SMD package. Carrier traces and two bottom pins are intentional physical connections; not invisible through-hole leads added to a bare chip. No manufacturer part number or rating.";
            yield return new DiscreteLibraryProfile("capacitor.mlcc.c0g.carrier.educational",DiscreteFamily.Capacitor,"C0G-like MLCC on explicit carrier",
                "Surface ceramic chip and plated ends mounted on a visible two-pin adapter; low-absorption educational linear equivalent.",carrier,
                Package("MLCC-CARRIER-12.7X7.6",FootprintStyle.SmdChipCarrier,12.7,7.6,3,7.62,.5),100e-12,5,new[]{.05,4e-9,0,1e12,1e8,1e-15,0},"ceramic-class1");
            yield return new DiscreteLibraryProfile("capacitor.mlcc.x7r.carrier.educational",DiscreteFamily.Capacitor,"X7R-like MLCC on explicit carrier",
                "Surface ceramic chip assembly with explicit reversible bias dependence and temperature law; no X7R manufacturer qualification.",carrier,
                Package("MLCC-CARRIER-12.7X7.6",FootprintStyle.SmdChipCarrier,12.7,7.6,3,7.62,.5),1e-6,20,new[]{.08,4e-9,0,1e10,1e6,1e-8,0},"ceramic-class2");
            yield return new DiscreteLibraryProfile("capacitor.mlcc.x5r.carrier.educational",DiscreteFamily.Capacitor,"X5R-like MLCC on explicit carrier",
                "Surface ceramic chip assembly; explicit stronger bias derating in the differential Q(V) law, not a renamed linear capacitor.",carrier,
                Package("MLCC-CARRIER-12.7X7.6",FootprintStyle.SmdChipCarrier,12.7,7.6,3,7.62,.5),10e-6,20,new[]{.06,4e-9,0,1e9,5e5,2e-7,0},"ceramic-class2");
            yield return new DiscreteLibraryProfile("capacitor.electrolytic.smd.carrier.educational",DiscreteFamily.Capacitor,"SMD aluminium can on explicit carrier",
                "Short surface can and visible adapter traces; negative stripe follows terminal 2. Includes finite ESR/leakage and absorption.",carrier,
                Package("SMD-CAN-CARRIER-15X10",FootprintStyle.SmdCanCarrier,15,10,8,10.16,.6),47e-6,20,new[]{.3,7e-9,0,2e6,2e5,1e-6,0},"electrolytic",true);
            yield return new DiscreteLibraryProfile("capacitor.tantalum.molded.carrier.educational",DiscreteFamily.Capacitor,"Molded SMD tantalum on explicit carrier",
                "Molded polarized block, positive-side mark, visible adapter and explicit ESR/leakage. No surge/damage inference.",carrier,
                Package("TANTALUM-CARRIER-12.7X7.6",FootprintStyle.SmdMoldedCarrier,12.7,7.6,4,7.62,.5),10e-6,20,new[]{.6,5e-9,0,2e6,3e5,1e-7,0},"tantalum",true);
            yield return new DiscreteLibraryProfile("capacitor.tantalum.polymer.carrier.educational",DiscreteFamily.Capacitor,"Polymer tantalum on explicit carrier",
                "Polarized molded assembly with different explicit educational ESR and leakage; polymer is not a lifetime or reliability certificate.",carrier,
                Package("POLYMER-CARRIER-12.7X7.6",FootprintStyle.SmdMoldedCarrier,12.7,7.6,4,7.62,.5),47e-6,20,new[]{.06,5e-9,0,1e6,2e5,2e-7,0},"tantalum",true);
            yield return new DiscreteLibraryProfile("inductor.smd.ferrite.carrier.educational",DiscreteFamily.Inductor,"Shielded ferrite SMD choke on explicit carrier",
                "Shielded surface power-inductor body and real carrier pins; DCR, shunt capacitance and an explicit saturation curve.",carrier,
                Package("SHIELDED-CARRIER-15X10",FootprintStyle.SmdShieldedCarrier,15,10,7,10.16,.6),10e-6,20,new[]{.08,0,20e-12,1e4,0,0,0},"ferrite");
            yield return new DiscreteLibraryProfile("inductor.smd.composite.carrier.educational",DiscreteFamily.Inductor,"Metal-composite SMD choke on explicit carrier",
                "Molded composite-like enclosure, visible carrier, finite DCR and softer educational current-dependent differential inductance.",carrier,
                Package("COMPOSITE-CARRIER-15X10",FootprintStyle.SmdShieldedCarrier,15,10,7,10.16,.6),10e-6,20,new[]{.045,0,15e-12,8e3,0,0,0},"powder");
            yield return new DiscreteLibraryProfile("inductor.multilayer.rf.carrier.educational",DiscreteFamily.Inductor,"Multilayer RF chip inductor on explicit carrier",
                "Small chip with plated ends and a visible leaded adapter. Carrier inductance/parasitics are explicit generic equivalent coefficients, not RF fixture de-embedding.",carrier,
                Package("RF-CHIP-CARRIER-12.7X7.6",FootprintStyle.SmdChipCarrier,12.7,7.6,3,7.62,.5),100e-9,10,new[]{.3,4e-9,.5e-12,0,0,0,0},"ceramic-class1");
            yield return new DiscreteLibraryProfile("diode.schottky.smd.carrier.educational",DiscreteFamily.Diode,"SMD Schottky junction on explicit carrier",
                "Surface rectifier body with terminal-2 cathode band, plated pads, traces and actual carrier pins; forward electrical model only.",carrier,
                Package("DIODE-CARRIER-12.7X7.6",FootprintStyle.SmdMoldedCarrier,12.7,7.6,4,7.62,.5),1e-6,0,new double[7],"schottky",true,1.1,.08);
        }
        private static IEnumerable<DiscreteLibraryProfile> AdditionalLeds()
        {
            foreach(var item in new[]{new {Id="blue",Title="Blue",Finish="blue",Is=1e-25},new {Id="yellow",Title="Yellow",Finish="yellow",Is=1e-19},
                new {Id="white",Title="White",Finish="white",Is=1e-25},new {Id="infrared",Title="Infrared",Finish="infrared",Is=1e-12},
                new {Id="uv",Title="Ultraviolet",Finish="uv",Is=1e-27}})
                yield return new DiscreteLibraryProfile("led."+item.Id+".educational",DiscreteFamily.Led,item.Title+" LED junction",
                    "Dedicated illustrative lens finish with explicit forward-junction coefficients. Invisible-band devices are not shown as calibrated visible optical emission.",LedLimits,
                    Package("LED-"+item.Id+"-5",FootprintStyle.LedRadial,5,5,8,2.54,.5),item.Is,0,new double[7],item.Finish,true,2,10);
        }
    }
}
