using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Discovery taxonomy only: does not merge definitions or change electrical models.</summary>
    public static class PartLibraryGrouping
    {
        public static string Family(PartTemplate part)
        {
            if(part.IsSource) return "Sources";
            if(part.IsDiode) return part.Definition.Value.StartsWith("led.",StringComparison.Ordinal) ? "LEDs" : "Diodes";
            switch(part.Kind)
            {
                case Solver.ElementKind.Resistor: return "Resistors";
                case Solver.ElementKind.Capacitor: return "Capacitors";
                case Solver.ElementKind.Inductor: return "Inductors and magnetics";
                default: return "Other analog parts";
            }
        }

        public static string Subgroup(PartTemplate part)
        {
            string id=part.Definition.Value;
            if(PotentiometerModel.Supports(id)) return "Variable resistors and potentiometers";
            if(part.Kind==Solver.ElementKind.Resistor&&!part.IsDiode&&!part.IsSource)
                return id=="resistor.jumper.ideal" ? "Jumpers" : "Fixed resistors";
            if(part.Kind==Solver.ElementKind.Capacitor&&!part.IsDiode&&!part.IsSource)
            {
                if(id.Contains("electroly",StringComparison.Ordinal)||id.Contains("oxide",StringComparison.Ordinal)||id.Contains("tantal",StringComparison.Ordinal)) return "Electrolytic and oxide";
                if(id.Contains("ceramic",StringComparison.Ordinal)||id.Contains("layer",StringComparison.Ordinal)) return "Ceramic and multilayer";
                if(id.Contains("double",StringComparison.Ordinal)||id.Contains("super",StringComparison.Ordinal)) return "Double-layer storage";
                return "Film and other capacitors";
            }
            if(part.Kind==Solver.ElementKind.Inductor&&!part.IsDiode&&!part.IsSource)
                return MagneticAssemblyModel.IsDefinition(id) ? "Coupled windings" : "Inductors";
            if(Family(part)=="LEDs") return RgbLedModel.IsDefinition(id) ? "RGB LEDs" : "Single-color LEDs";
            if(part.IsDiode)
            {
                if(id.Contains("photo",StringComparison.Ordinal)) return "Photodiodes";
                if(id.Contains("varactor",StringComparison.Ordinal)||id.Contains("depletion",StringComparison.Ordinal)) return "Variable capacitance";
                if(id.Contains("zener",StringComparison.Ordinal)||id.Contains("tvs",StringComparison.Ordinal)||id.Contains("avalanche",StringComparison.Ordinal)) return "Zener and protection";
                if(id.Contains("pin.",StringComparison.Ordinal)) return "PIN diodes";
                return "Rectifier and switching diodes";
            }
            return Family(part);
        }
    }
}
