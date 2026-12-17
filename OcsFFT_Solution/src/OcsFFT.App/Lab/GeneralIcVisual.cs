using System;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class GeneralIcVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var model=part?.Analog?.GeneralIc??throw new ArgumentException("Actual retained GeneralIc construction required.");
            if(sample!=null&&run==null) throw new ArgumentException("Accepted sample requires its authoritative run.");
            var package=part.Analog.Package;
            // Exterior-only phase. Historical cutaway flags do not expose an
            // invented die, thermal field, optical barrier or bond topology.
            // Electrical/thermal/gate observations remain numerical evidence.
            // GeneralIcRecipes currently declares an inline single-row package.
            // The KiCad DIP mesh is a two-row body and would falsely imply a DIP
            // footprint/pin arrangement. Use the same molded, beveled educational
            // exterior as the other generic ICs; actual leads remain document-owned.
            return MoldedIcPackageVisual.Create(package.Length,package.Width,package.Height,Marking(model.Function));
        }

        private static string Marking(Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction function)
        {
            switch(function)
            {
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.TimerLatch: return "TIMER / LATCH";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.OpenDrainComparator: return "COMPARATOR";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.Nand: return "NAND GATE";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.Nor: return "NOR GATE";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.And: return "AND GATE";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.Or: return "OR GATE";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.Xor: return "XOR GATE";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.SchmittInverter: return "SCHMITT INV";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.DFlipFlop: return "D FLIP-FLOP";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.ShiftRegister8: return "8-BIT SHIFT REG";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.BilateralSwitch: return "BILATERAL SW";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.AnalogMux4: return "4:1 ANALOG MUX";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.ParallelAdc8: return "8-BIT ADC";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.ParallelDac8: return "8-BIT DAC";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.SpiSram256: return "256-BYTE SPI SRAM";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.ExternalRampPwm: return "PWM CONTROLLER";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.HBridgeDriver: return "H-BRIDGE DRIVER";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.FloatingPowerSwitch: return "POWER SWITCH";
                case Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.PiecewisePowerRectifier: return "POWER RECTIFIER";
                default: return "EDUCATIONAL IC";
            }
        }
    }
}
