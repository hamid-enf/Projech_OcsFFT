using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    internal static class DiscreteStorageDefaults
    {
        internal static NonlinearStorageModel Nonlinear(string definition,ElementKind kind)
        {
            double knee,floor,maximum;
            switch(definition)
            {
                case "capacitor.mlcc.x7r.carrier.educational":
                case "capacitor.mlcc.x5r.carrier.educational":
                case "capacitor.ceramic.x7r.educational":
                case "capacitor.ceramic.x5r.educational": knee=4; floor=.35; maximum=40; break;
                case "capacitor.ceramic.y5v.educational": knee=2; floor=.15; maximum=20; break;
                case "inductor.ferrite.toroid.educational":
                case "inductor.ferrite.rod.educational": knee=.08; floor=.08; maximum=.8; break;
                case "inductor.smd.ferrite.carrier.educational":
                case "inductor.ferrite.bobbin.educational": knee=.15; floor=.08; maximum=1.5; break;
                case "inductor.smd.composite.carrier.educational":
                case "inductor.powder.toroid.educational": knee=1; floor=.25; maximum=10; break;
                case "inductor.laminated.choke.educational": knee=.2; floor=.12; maximum=2; break;
                case "inductor.variable.slug.educational": knee=.06; floor=.1; maximum=.6; break;
                default: return null;
            }
            string unit=kind==ElementKind.Capacitor?"V":"A";
            var provenance=new Provenance(SourceKind.Estimated,
                "Explicit educational reversible differential storage curve for "+definition+"; not a manufacturer material calibration",null,100);
            return new NonlinearStorageModel(kind,ParameterSpec.Exact("knee",unit,knee,provenance),
                ParameterSpec.Exact("residualFraction","1",floor,provenance),ParameterSpec.Exact("maximumAbsoluteState",unit,maximum,provenance));
        }
        internal static PassiveTemperatureModel Temperature(string definition)
        {
            double coefficient;
            switch(definition)
            {
                case "capacitor.mlcc.x7r.carrier.educational":
                case "capacitor.mlcc.x5r.carrier.educational":
                case "capacitor.ceramic.x7r.educational":
                case "capacitor.ceramic.x5r.educational": coefficient=-.001; break;
                case "capacitor.ceramic.y5v.educational": coefficient=-.003; break;
                case "capacitor.mica.educational": coefficient=20e-6; break;
                case "inductor.ferrite.toroid.educational":
                case "inductor.ferrite.rod.educational":
                case "inductor.ferrite.bobbin.educational": coefficient=.001; break;
                case "inductor.powder.toroid.educational": coefficient=.0003; break;
                default: return null;
            }
            var provenance=new Provenance(SourceKind.Estimated,"Educational ambient linear coefficient for "+definition+"; not a certified dielectric/core temperature grade",null,100);
            return new PassiveTemperatureModel(ParameterSpec.Exact("temperatureCoefficient","1/K",coefficient,provenance),-20,70);
        }
    }
}
