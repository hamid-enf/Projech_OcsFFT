using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class MixedEquilibriumIndexOptimizationTests
    {
        internal static void Compare(MixedElectrothermalReport actual,MixedElectrothermalReport expected)
        {
            bool same=actual.EquilibriumResidualMet==expected.EquilibriumResidualMet&&actual.ElectricalSolves==expected.ElectricalSolves&&
                actual.MaximumResidualKelvin==expected.MaximumResidualKelvin&&actual.StopReason==expected.StopReason&&
                actual.History.Count==expected.History.Count&&actual.FinalRows.Count==expected.FinalRows.Count&&actual.LinkHistory.Count==expected.LinkHistory.Count;
            for(int i=0;same&&i<actual.History.Count;i++) same&=Same(actual.History[i],expected.History[i]);
            for(int i=0;same&&i<actual.FinalRows.Count;i++) same&=Same(actual.FinalRows[i],expected.FinalRows[i]);
            for(int i=0;same&&i<actual.LinkHistory.Count;i++)
            {
                var a=actual.LinkHistory[i]; var b=expected.LinkHistory[i];
                same&=a.Iteration==b.Iteration&&a.LinkIndex==b.LinkIndex&&a.From==b.From&&a.To==b.To&&
                    a.FromKelvin==b.FromKelvin&&a.ToKelvin==b.ToKelvin&&a.FromToWatts==b.FromToWatts;
            }
            SelfTestHost.Check(same,"indexed mixed equilibrium: complete original iteration/final/heat-link histories and acceptance classification retained");
        }
        private static bool Same(MixedThermalRow a,MixedThermalRow b)
        {
            return a.Iteration==b.Iteration&&a.Component==b.Component&&a.Primitive==b.Primitive&&a.Kind==b.Kind&&
                a.SolvedKelvin==b.SolvedKelvin&&a.TargetKelvin==b.TargetKelvin&&a.ResidualKelvin==b.ResidualKelvin&&
                a.PowerWatts==b.PowerWatts&&a.ConductedOutWatts==b.ConductedOutWatts&&a.SurfaceOutWatts==b.SurfaceOutWatts&&
                a.Voltage==b.Voltage&&a.Current==b.Current&&a.ResistanceOhms==b.ResistanceOhms&&a.ElectricalResidual==b.ElectricalResidual;
        }
    }
}
