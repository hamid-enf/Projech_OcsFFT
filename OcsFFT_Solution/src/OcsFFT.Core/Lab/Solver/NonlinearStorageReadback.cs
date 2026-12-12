using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class NonlinearStorageReadback
    {
        public ElementKind Kind { get; }
        public double State { get; }
        public double DifferentialValue { get; }
        public double StoredChargeOrFlux { get; }
        public double StoredEnergyJoules { get; }
        public NonlinearStorageReadback(NonlinearStorageBinding binding,double state)
        {
            binding.Model.ValidateState(state); Kind=binding.Model.Kind; State=state;
            DifferentialValue=binding.Model.Differential(binding.Nominal.Typ,state);
            StoredChargeOrFlux=binding.Model.Storage(binding.Nominal.Typ,state);
            StoredEnergyJoules=binding.Model.Energy(binding.Nominal.Typ,state);
        }
    }
}
