using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Temporary product scope; retained models and saved documents are not removed.</summary>
    public static class CircuitLabScope
    {
        public static bool AnalogOnly => true;
        public const string DeferredReason = "Deferred by owner: analog-only Circuit Lab 3D scope; retained code is not validated by this run.";

        public static bool Includes(FunctionalCircuitKind kind)
        {
            return !AnalogOnly || (kind != FunctionalCircuitKind.AdcDacLoop && kind != FunctionalCircuitKind.LogicRing);
        }

        public static bool Includes(GeneralIcFunction function)
        {
            if (!AnalogOnly) return true;
            return function == GeneralIcFunction.TimerLatch || function == GeneralIcFunction.OpenDrainComparator
                || function == GeneralIcFunction.BilateralSwitch || function == GeneralIcFunction.AnalogMux4
                || function == GeneralIcFunction.ExternalRampPwm || function == GeneralIcFunction.HBridgeDriver
                || function == GeneralIcFunction.FloatingPowerSwitch || function == GeneralIcFunction.PiecewisePowerRectifier;
        }

        public static bool Includes(AssemblyAnalogConstruction part)
        {
            if (!AnalogOnly || part == null) return true;
            return part.DigitalPot == null && part.WeightedDac == null && part.DifferentialLink == null
                && (part.GeneralIc == null || Includes(part.GeneralIc.Function));
        }
    }
}
