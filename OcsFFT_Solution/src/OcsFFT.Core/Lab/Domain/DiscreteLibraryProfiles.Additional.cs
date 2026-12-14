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
                "Short wide single-cell carbon/electrolyte double-layer roll. Retained opposing interfaces own C; separator transport, both collectors and contact inputs own ESR. No pore spectrum, chemistry or lifetime qualification.",bounds,
                Package("COIN-20X6",FootprintStyle.CoinCan,20,20,6,10.16,.6),DoubleLayerCapacitorModel.Educational("capacitor.supercap.coin.educational").Primary().Typ,0,new[]{20.0,15e-9,0,1e5,2000,.01,0},"supercap",true);
            yield return new DiscreteLibraryProfile("capacitor.supercap.cylindrical.educational",DiscreteFamily.Capacitor,"Cylindrical supercapacitor",
                "Tall single-cell carbon/electrolyte double-layer roll with retained SI coating inventory, accessible area and ionic transport. Not a balanced multi-cell module or a manufacturer-calibrated pore model.",bounds,
                Package("SUPERCAP-10X20",FootprintStyle.RadialCan,10,10,20,5.08,.6),DoubleLayerCapacitorModel.Educational("capacitor.supercap.cylindrical.educational").Primary().Typ,0,new[]{.5,20e-9,0,5e4,1000,.05,0},"supercap",true);
            yield return new DiscreteLibraryProfile("capacitor.variable.air.educational",DiscreteFamily.Capacitor,"Air variable capacitor",
                "Interleaved annular rotor/stator plates; explicit static angle, plate gap and dielectric geometry determine solver capacitance. No fringing, mechanical dynamics or manufacturer calibration.",bounds,
                Package("AIR-VARIABLE-18X14X12",FootprintStyle.AirVariable,18,14,12,10.16,.8),MechanicalTuningModel.Educational("capacitor.variable.air.educational").Primary().Typ,0,new[]{.02,12e-9,0,1e13,0,0,0},"air-variable");
            yield return new DiscreteLibraryProfile("capacitor.trimmer.ceramic.educational",DiscreteFamily.Capacitor,"Ceramic trimmer capacitor",
                "Ceramic base and rotating electrode; static overlap geometry and explicit dielectric thickness/permittivity determine capacitance. The adjustment shaft is not an extra electrical pin.",bounds,
                Package("TRIMMER-7X7X5",FootprintStyle.CeramicTrimmer,7,7,5,5.08,.5),MechanicalTuningModel.Educational("capacitor.trimmer.ceramic.educational").Primary().Typ,0,new[]{.1,5e-9,0,1e12,0,0,0},"trimmer");
            yield return new DiscreteLibraryProfile("inductor.air.solenoid.educational",DiscreteFamily.Inductor,"Air-core solenoid",
                "Visible unsupported helical winding; finite copper resistance and shunt capacitance. No ferromagnetic saturation law is attached to this air-core model.",bounds,
                Package("AIR-COIL-8X5",FootprintStyle.AirSolenoid,8,5,5,12.7,.5),WoundInductorModel.Educational("inductor.air.solenoid.educational").Primary().Typ,0,new[]{.15,0,1e-12,0,0,0,0},"air-coil");
            yield return new DiscreteLibraryProfile("inductor.ferrite.rod.educational",DiscreteFamily.Inductor,"Ferrite rod winding",
                "Winding around a visible ferrite rod, DCR, equivalent core loss and explicit reversible saturation curve. Not hysteresis or a manufacturer B-H curve.",bounds,
                Package("FERRITE-ROD-12X5",FootprintStyle.FerriteRod,12,5,5,17.78,.5),WoundInductorModel.Educational("inductor.ferrite.rod.educational").Primary().Typ,0,new[]{.7,0,8e-12,2e4,0,0,0},"ferrite");
            yield return new DiscreteLibraryProfile("inductor.ferrite.bobbin.educational",DiscreteFamily.Inductor,"Ferrite bobbin choke",
                "Retained centre limb, yokes, closed cylindrical return and complete rectangular-wire winding. Explicit small centre gap and mean magnetic-path reluctance own low-current L; conductor inventory owns DCR. Existing reversible saturation remains separately supplied.",bounds,
                Package("BOBBIN-12X10X14",FootprintStyle.Bobbin,12,10,14,7.62,.7),ConstructedInductorModel.Educational("inductor.ferrite.bobbin.educational").Primary().Typ,0,new[]{1.8,0,25e-12,3e4,0,0,0},"ferrite");
            yield return new DiscreteLibraryProfile("inductor.powder.toroid.educational",DiscreteFamily.Inductor,"Powdered-iron toroidal choke",
                "Powder-core toroid with visibly distinct finish, copper DCR and a softer explicit saturation curve than the generic ferrite example.",bounds,
                Package("POWDER-TOROID-14X7",FootprintStyle.Toroid,14,14,7,7.62,.7),WoundInductorModel.Educational("inductor.powder.toroid.educational").Primary().Typ,0,new[]{.18,0,12e-12,8e3,0,0,0},"powder");
            yield return new DiscreteLibraryProfile("inductor.laminated.choke.educational",DiscreteFamily.Inductor,"Laminated iron power choke",
                "Square laminated return frame, centre limb, yokes and complete winding. Retained iron stacking fraction and small centre gap enter a common-flux mean reluctance path. No corner field, eddy-current spectrum, mains isolation or thermal/current rating inferred.",bounds,
                Package("LAMINATED-20X16X20",FootprintStyle.LaminatedChoke,20,16,20,12.7,1),ConstructedInductorModel.Educational("inductor.laminated.choke.educational").Primary().Typ,0,new[]{15.0,0,60e-12,2e4,0,0,0},"laminated");
            yield return new DiscreteLibraryProfile("inductor.variable.slug.educational",DiscreteFamily.Inductor,"Adjustable ferrite-slug RF coil",
                "Bobbin winding and adjustable core insertion; an explicit uniform series-reluctance approximation determines static inductance. Saturation remains a separate reversible educational law, not a measured position-dependent core curve.",bounds,
                Package("SLUG-8X8X12",FootprintStyle.Bobbin,8,8,12,5.08,.5),MechanicalTuningModel.Educational("inductor.variable.slug.educational").Primary().Typ,0,new[]{.4,0,5e-12,3e4,0,0,0},"slug");
            yield return new DiscreteLibraryProfile("diode.zener.educational",DiscreteFamily.Diode,"Soft-knee Zener diode",
                "Axial glass-body educational controlled reverse-breakdown conduction and forward junction with series resistance.",bounds+" No switching charge, noise multiplication or thermal safety model.",
                Package("ZENER-4X2",FootprintStyle.Axial,4,2,2,7.62,.5),2e-9,0,new double[7],"glass",true,1.8,2);
            yield return new DiscreteLibraryProfile("diode.tvs.unidirectional.educational",DiscreteFamily.Diode,"Unidirectional TVS diode",
                "Larger axial surge-suppressor body with explicit reverse soft-knee clamping conduction. Not a validated pulse-energy device or bidirectional TVS.",bounds,
                Package("TVS-7X4",FootprintStyle.Axial,7,4,4,12.7,.8),8e-9,0,new double[7],"tvs",true,2,.15);
            yield return new DiscreteLibraryProfile("diode.photodiode.educational",DiscreteFamily.Diode,"Windowed photodiode",
                "Area-derived circular optical aperture, explicit stationary spectral irradiance/QE/transmission and nonlinear dark junction. Optional reverse depletion charge; no fabricated spectral calibration or dynamic optical response.",bounds,
                Package("PHOTO-5X5X3",FootprintStyle.PhotodiodeWindow,5,5,3,2.54,.5),1e-10,0,new double[7],"photo",true,1.5,5);
            yield return new DiscreteLibraryProfile("diode.tvs.bidirectional.educational",DiscreteFamily.Diode,"Bidirectional TVS clamp",
                "Symmetric soft-knee conduction in both directions; replaces forward PN current, not two incorrectly paralleled rectifiers. No anode/cathode polarity or pulse-energy rating.",bounds,
                Package("TVS-BI-7X4",FootprintStyle.Axial,7,4,4,12.7,.8),8e-9,0,new double[7],"tvs",false,2,.15);
            yield return new DiscreteLibraryProfile("diode.varactor.educational",DiscreteFamily.Diode,"Reverse-biased depletion varactor",
                "Glass-like axial diode with cathode marking. Reverse C(V), integrated Q(V) and field energy enter the actual transient and biased AC network. Forward injection and recovery are explicitly outside this model.",bounds,
                Package("VARACTOR-AXIAL-4X2",FootprintStyle.Axial,4,2,2,10.16,.5),1e-12,0,new double[7],"glass",true,1.5,0);
            yield return new DiscreteLibraryProfile("diode.varactor.carrier.educational",DiscreteFamily.Diode,"Reverse depletion varactor on explicit carrier",
                "Surface diode with cathode band and visible carrier, pads and traces. Same explicit reverse charge law as the leaded educational varactor; no bare SMD or commercial package qualification.",
                bounds+" Explicit SMD-on-leaded-carrier ASSEMBLY; dimensions describe the complete adapter.",
                Package("VARACTOR-CARRIER-12.7X7.6",FootprintStyle.SmdMoldedCarrier,12.7,7.6,4,7.62,.5),1e-12,0,new double[7],"switching",true,1.5,0);
            yield return new DiscreteLibraryProfile("capacitor.supercap.module.educational",DiscreteFamily.Capacitor,"Two matched-cell double-layer module",
                "Visible pair of cylindrical cells, carrier and end-terminal marks. Configured C/ESR/leakage describe the aggregate two-terminal module; individual-cell imbalance, balancing electronics and per-cell safety are not inferred.",bounds,
                Package("SUPERCAP-MODULE-30X17X22",FootprintStyle.SupercapModule,30,17,22,22.86,.8),DoubleLayerCapacitorModel.Educational("capacitor.supercap.module.educational").Primary().Typ,0,new[]{.08,25e-9,0,1e5,1e4,.02,0},"supercap",true);
            yield return new DiscreteLibraryProfile("capacitor.film.radial.pet.educational",DiscreteFamily.Capacitor,"Radial wound polyester film",
                "Horizontal wound-film body with both pins emerging downward, unlike opposite-end axial film leads; explicit terminal ESR/ESL, leakage and absorption.",bounds,
                Package("RADIAL-PET-9X6",FootprintStyle.RadialFilmCylinder,9,6,6,5.08,.5),100e-9,10,new[]{.12,8e-9,0,1e10,1e6,1e-9,0},"film");
            yield return new DiscreteLibraryProfile("capacitor.film.radial.pp.educational",DiscreteFamily.Capacitor,"Radial wound polypropylene film",
                "Radial downward-lead wound-film body with explicit lower-loss educational coefficients; no mains safety, ripple or pulse rating.",bounds,
                Package("RADIAL-PP-12X7",FootprintStyle.RadialFilmCylinder,12,7,7,7.62,.6),100e-9,5,new[]{.025,10e-9,0,1e11,2e6,1e-10,0},"film-pp");
            yield return new DiscreteLibraryProfile("inductor.ferrite.toroid.educational",DiscreteFamily.Inductor,"Ferrite toroid with explicit saturation",
                "Toroidal winding with actual reversible current-dependent flux linkage and field energy, plus DCR and lumped core-loss/shunt-capacitance equivalents. No hysteresis or inferred winding coupling.",bounds,
                Package("FERRITE-TOROID-12X6",FootprintStyle.Toroid,12,12,6,7.62,.6),WoundInductorModel.Educational("inductor.ferrite.toroid.educational").Primary().Typ,0,new[]{.8,0,18e-12,1e5,0,0,0},"toroid");
            yield return new DiscreteLibraryProfile("capacitor.ceramic.x7r.educational",DiscreteFamily.Capacitor,"Class 2 X7R-like disc with explicit bias curve",
                "Educational radial class-2 disc with finite absorption and explicitly decreasing differential capacitance under bias. X7R-like identity is not temperature-grade or manufacturer qualification.",bounds,
                Package("DISC-X7R-BIAS-8X3",FootprintStyle.RadialDisc,8,3,8,5.08,.5),100e-9,20,new[]{.12,5e-9,0,1e10,1e6,1e-9,0},"ceramic-class2");
            yield return new DiscreteLibraryProfile("diode.pin.carrier.educational",DiscreteFamily.Diode,"PIN diode with independent intrinsic-region carrier population",
                "Axial ceramic-body PIN illustration with metal end seals and cathode band. Actual carrier lifetime, charge extraction and charge-dependent intrinsic resistance; not a Q(V)-only PN capacitor.",bounds,
                Package("PIN-CERAMIC-5X2.5",FootprintStyle.Axial,5,2.5,2.5,10.16,.5),1e-12,0,new double[7],"pin-ceramic",true,2,0);
            foreach(bool switching in new[]{true,false})
                yield return new DiscreteLibraryProfile(switching?"diode.switching.diffusion.educational":"diode.rectifier.diffusion.educational",DiscreteFamily.Diode,
                    switching?"PN switching diode with explicit injection charge":"PN rectifier with explicit injection charge",
                    "Actual nonlinear Q(V) and conduction branches; extracted reverse charge is determined by the connected transient circuit. No fixed recovery-time animation or manufacturer rating.",bounds,
                    Package(switching?"AXIAL-DIFFUSION-4X2":"AXIAL-DIFFUSION-7X3",FootprintStyle.Axial,switching?4:7,switching?2:3,switching?2:3,switching?10.16:12.7,.5),1e-12,0,new double[7],switching?"glass":"rectifier",true,1.7,0);
            foreach(var carrier in SurfaceMountCarriers()) yield return carrier;
            foreach(bool anode in new[]{false,true})
                yield return new DiscreteLibraryProfile(anode?"led.rgb.common-anode.educational":"led.rgb.common-cathode.educational",DiscreteFamily.Led,
                    anode?"RGB LED, common anode":"RGB LED, common cathode",
                    "Four independently seated physical pins and three solved electrical junctions. Red/green/blue have separate Is/n/Rs. No calibrated color or luminous output.",bounds,
                    Package("RGB-4PIN-8MM",FootprintStyle.RgbLedRadial,8,8,10,7.62,.5),1e-20,0,new double[7],"rgb",true,2,10);
            foreach(string id in new[]{"inductor.coupled.educational","inductor.common-mode.educational","inductor.three-winding.educational"})
                yield return new DiscreteLibraryProfile(id,DiscreteFamily.Inductor,
                    id.Contains("three-winding")?"Three-winding shared-core assembly":id.Contains("common-mode")?"Two-winding common-mode choke":"Coupled two-winding inductor",
                    "Individually connected dot/end windings, explicit DCR, reciprocal mutual inductance and leakage. Common-mode behavior depends on wiring, not the family name.",bounds,
                    Package("MAGNETIC-INLINE-"+(id.Contains("three-winding")?6:4),FootprintStyle.MagneticAssembly,18,12,12,id.Contains("three-winding")?12.7:7.62,.6),1e-3,0,new double[7],"ferrite");
            foreach(string id in new[] {"transformer.power.educational","transformer.flyback.educational","transformer.audio.educational"})
            {
                var construction=TransformerPresets.Create(id);
                yield return new DiscreteLibraryProfile(id,DiscreteFamily.Inductor,
                    id.Contains("flyback")?"Flyback-use gapped transformer":id.Contains("audio")?"Audio-use three-winding transformer":"Power-use transformer",
                    "Explicit independent turns, dots, conductor-derived winding DCR, reluctance-derived L, terminal loss and capacitive paths. Actual behavior follows the connected circuit; no manufacturer or mains-safety qualification.",bounds,
                    Package("TRANSFORMER-EDUCATIONAL-"+construction.WindingCount,FootprintStyle.MagneticAssembly,24,18,18,construction.WindingCount==3?12.7:7.62,.6),construction.Primary().Typ,0,new double[7],"transformer");
            }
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
                "Closed ferrite-like return/yoke cutaway on a real leaded carrier; complete winding and gap dimensions determine reference L/DCR. Independent equivalent loss, parasitics and reversible saturation remain explicit, not manufacturer-calibrated.",carrier,
                Package("SHIELDED-CARRIER-15X10",FootprintStyle.SmdShieldedCarrier,15,10,7,10.16,.6),ConstructedInductorModel.Educational("inductor.smd.ferrite.carrier.educational").Primary().Typ,0,new[]{.08,0,20e-12,1e4,0,0,0},"ferrite");
            yield return new DiscreteLibraryProfile("inductor.smd.composite.carrier.educational",DiscreteFamily.Inductor,"Metal-composite SMD choke on explicit carrier",
                "Composite-like closed magnetic return and complete winding on a visible carrier. Supplied homogenized permeability differs from ferrite; any microscopic distributed gap is effective material input, not fabricated spatial pores. Separate explicit centre gap and reversible saturation remain declared.",carrier,
                Package("COMPOSITE-CARRIER-15X10",FootprintStyle.SmdShieldedCarrier,15,10,7,10.16,.6),ConstructedInductorModel.Educational("inductor.smd.composite.carrier.educational").Primary().Typ,0,new[]{.045,0,15e-12,8e3,0,0,0},"powder");
            yield return new DiscreteLibraryProfile("inductor.multilayer.rf.carrier.educational",DiscreteFamily.Inductor,"Multilayer RF chip inductor on explicit carrier",
                "Nonmagnetic long axial printed-layer stack with explicit planar arcs, mid-layer bridges and interlayer vias on a visible leaded carrier. Conductor length and rectangular metal area determine DCR; bounded long-solenoid approximation determines L. Not a short planar spiral, a specific commercial RF chip reconstruction or fixture de-embedding.",carrier,
                Package("RF-CHIP-CARRIER-12.7X7.6",FootprintStyle.SmdChipCarrier,12.7,7.6,3,7.62,.5),ConstructedInductorModel.Educational("inductor.multilayer.rf.carrier.educational").Primary().Typ,0,new[]{.3,4e-9,.5e-12,0,0,0,0},"ceramic-class1");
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
