using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static partial class DiscreteLibraryProfiles
    {
        private const string PassiveLimits="Editable lumped approximation only. No verified frequency/temperature/power envelope, damage prediction or manufacturer calibration. Thermal/nonlinear laws remain explicit separate choices.";
        private const string DiodeLimits="Forward Shockley junction with series resistance only. No reverse breakdown/avalanche, charge-storage/recovery, junction capacitance, self-heating feedback or calibrated leakage-temperature law. Not a Zener model.";
        private const string LedLimits="Forward electrical junction only; lens color is identity/illustration, not calibrated light output. No radiant flux, wavelength spectrum, efficiency, optical power or lifetime model. Use a current-limiting circuit.";
        private static PartFootprint Package(string name,FootprintStyle style,double length,double width,double height,double pitch,double lead)
        {
            return new PartFootprint("GENERIC-"+name,style,length*.001,width*.001,height*.001,pitch*.001,lead*.001);
        }
        // Every row is deliberately a generic technology, not a renamed
        // commercial part. Coefficient order is PassiveModel.Keys.
        private static readonly DiscreteLibraryProfile[] BaseRows=
        {
            new DiscreteLibraryProfile("resistor.wirewound.generic",DiscreteFamily.Resistor,"Wirewound axial resistor",
                "Wound resistive element with explicit series inductance and terminal capacitance.",PassiveLimits,
                Package("AXIAL-WOUND-9X3",FootprintStyle.Axial,9,3,3,12.7,.6),10,5,new[]{0.0,100e-9,1e-12,0,0,0,50e-6},"wound"),
            new DiscreteLibraryProfile("resistor.cement.generic",DiscreteFamily.Resistor,"Cement wirewound resistor",
                "Rectangular ceramic enclosure, axial leads and a nonzero wound-element inductance; no wattage inferred from size.",PassiveLimits,
                Package("CEMENT-22X9X9",FootprintStyle.AxialBox,22,9,9,30.48,.8),100,5,new[]{0.0,300e-9,2e-12,0,0,0,100e-6},"cement"),
            new DiscreteLibraryProfile("capacitor.ceramic.c0g.generic",DiscreteFamily.Capacitor,"Class 1 ceramic disc",
                "Non-polarized small capacitance with explicit ESR/ESL, leakage and small dielectric absorption. C0G-like topology is not a temperature certification.",PassiveLimits,
                Package("DISC-6X2",FootprintStyle.RadialDisc,6,2,6,5.08,.5),1e-9,5,new[]{.1,4e-9,0,1e11,1e7,1e-13,0},"ceramic-class1"),
            new DiscreteLibraryProfile("capacitor.film.polyester.generic",DiscreteFamily.Capacitor,"Polyester film box capacitor",
                "Non-polarized radial film package with leakage, ESR/ESL and an explicit dielectric-absorption branch.",PassiveLimits,
                Package("FILM-7.2X3X6",FootprintStyle.RadialBox,7.2,3,6,5.08,.5),100e-9,10,new[]{.15,8e-9,0,1e10,1e6,1e-9,0},"film"),
            new DiscreteLibraryProfile("capacitor.film.polypropylene.generic",DiscreteFamily.Capacitor,"Polypropylene film box capacitor",
                "Non-polarized radial film educational profile; reduced estimated ESR/absorption does not certify a dielectric grade.",PassiveLimits,
                Package("FILM-10X4X8",FootprintStyle.RadialBox,10,4,8,7.62,.6),100e-9,5,new[]{.03,10e-9,0,1e11,2e6,1e-10,0},"film-pp"),
            new DiscreteLibraryProfile("capacitor.tantalum.generic",DiscreteFamily.Capacitor,"Polarized tantalum bead capacitor",
                "Polarized radial bead with ESR, ESL, leakage and dielectric absorption. Reverse-voltage failure and surge damage are not modeled.",PassiveLimits,
                Package("BEAD-4X3X6",FootprintStyle.RadialBead,4,3,6,2.54,.45),1e-6,20,new[]{1.5,6e-9,0,1e7,1e6,1e-8,0},"tantalum",true),
            new DiscreteLibraryProfile("inductor.radial.drum.generic",DiscreteFamily.Inductor,"Radial drum-core inductor",
                "Vertical complete retained winding around an effective rod-like drum core determines reference L/DCR. Effective permeability includes the supplied open return/demagnetizing approximation; flanges are not a closed magnetic circuit. No saturation/core-loss spectrum is inferred.",PassiveLimits,
                Package("DRUM-6X8",FootprintStyle.RadialDrum,6,6,8,2.54,.6),WoundInductorModel.Educational("inductor.radial.drum.generic").Primary().Typ,0,new[]{.6,0,15e-12,1e5,0,0,0},"drum"),
            new DiscreteLibraryProfile("inductor.toroid.generic",DiscreteFamily.Inductor,"Toroidal wound inductor",
                "Complete retained toroidal winding and rectangular core section determine low-field L and copper resistance. Effective permeability is supplied, not inferred from finish; independent loss and shunt C remain explicit.",PassiveLimits,
                Package("TOROID-10X5",FootprintStyle.Toroid,10,10,5,5.08,.6),WoundInductorModel.Educational("inductor.toroid.generic").Primary().Typ,0,new[]{1.0,0,20e-12,2e5,0,0,0},"toroid"),
            new DiscreteLibraryProfile("diode.rectifier.generic",DiscreteFamily.Diode,"Silicon rectifier diode",
                "Larger axial rectifier family, cathode band at pin 2; parameters are editable educational forward-junction estimates.",DiodeLimits,
                Package("RECTIFIER-5.2X2.7",FootprintStyle.Axial,5.2,2.7,2.7,10.16,.7),8e-9,0,new double[7],"rectifier",true,2,.04),
            new DiscreteLibraryProfile("diode.schottky.generic",DiscreteFamily.Diode,"Schottky rectifier diode",
                "Lower-forward-drop educational metal-semiconductor junction approximation; not a silicon PN reverse-recovery model.",DiodeLimits,
                Package("SCHOTTKY-5.2X2.7",FootprintStyle.Axial,5.2,2.7,2.7,10.16,.7),1e-6,0,new double[7],"schottky",true,1.1,.08),
            new DiscreteLibraryProfile("diode.switching.glass.generic",DiscreteFamily.Diode,"Glass switching diode",
                "Small axial glass-body switching-junction illustration, cathode band at pin 2. Speed/recovery is not inferred from the family name.",DiodeLimits,
                Package("GLASS-3.6X1.9",FootprintStyle.Axial,3.6,1.9,1.9,7.62,.45),2.52e-9,0,new double[7],"glass",true,1.752,.568),
            new DiscreteLibraryProfile("led.green.generic",DiscreteFamily.Led,"Green 5 mm LED junction",
                "Green radial lens and forward electrical junction; no optical calibration.",DiodeLimits+" "+LedLimits,
                Package("LED-GREEN-5",FootprintStyle.LedRadial,5,5,8,2.54,.5),3e-20,0,new double[7],"green",true,2,10),
            new DiscreteLibraryProfile("led.amber.generic",DiscreteFamily.Led,"Amber 3 mm LED junction",
                "Smaller amber radial lens and forward electrical junction; no optical calibration.",DiodeLimits+" "+LedLimits,
                Package("LED-AMBER-3",FootprintStyle.LedRadial,3,3,5,2.54,.45),1e-19,0,new double[7],"amber",true,2,10)
        };
        private static readonly DiscreteLibraryProfile[] Rows=CombineProfiles();
        private static DiscreteLibraryProfile[] CombineProfiles()
        {
            var rows=new List<DiscreteLibraryProfile>(BaseRows);
            rows.AddRange(AdditionalProfiles());
            return rows.ToArray();
        }
        public static IReadOnlyList<DiscreteLibraryProfile> All { get; }=Array.AsReadOnly(Rows);
        public static DiscreteLibraryProfile Find(string definition)
        {
            foreach(var row in Rows)
                if(row.DefinitionId==definition) return row;
            return null;
        }
        public static IReadOnlyList<DiscreteLibraryProfile> Family(DiscreteFamily family)
        {
            var rows=new List<DiscreteLibraryProfile>();
            foreach(var row in Rows)
                if(row.Family==family) rows.Add(row);
            return rows.AsReadOnly();
        }
        internal static PartTemplate[] Extend(PartTemplate[] existing)
        {
            var result=new List<PartTemplate>(existing);
            var identities=new HashSet<string>(StringComparer.Ordinal);
            foreach(var template in existing) identities.Add(template.Definition.Value);
            foreach(var profile in Rows)
            {
                if(!identities.Add(profile.DefinitionId)) throw new InvalidOperationException("Duplicate built-in discrete model identity.");
                result.Add(profile.CreateTemplate());
            }
            return result.ToArray();
        }
    }
}
