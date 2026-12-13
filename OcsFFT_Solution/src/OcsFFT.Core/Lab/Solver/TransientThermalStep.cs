using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>One accepted mass update driven by constant electrical endpoint
    /// power. Analytic held-input heat terms are not the electrical waveform's
    /// exact integral; endpoint-temperature subtraction has separate rounding.</summary>
    public sealed class TransientThermalInterval
    {
        public ComponentInstanceId Owner { get; }
        public ComponentInstanceId Primitive { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double DurationSeconds { get { return EndSeconds-StartSeconds; } }
        public double AmbientCelsius { get; }
        public double StartCelsius { get; }
        public double EndCelsius { get; }
        public double HeldEndpointElectricalPowerWatts { get; }
        public double ElectricalResistanceUsedOhms { get; }
        public double ResistanceAtAcceptedEndTemperatureOhms { get; }
        public double ThermalResistanceKelvinPerWatt { get; }
        public double ThermalCapacityJoulesPerKelvin { get; }
        public double ThermalTimeConstantSeconds { get; }
        public double TemperatureCeilingCelsius { get; }
        public double TcrPerKelvin { get; }
        public double? HeldInputEnergyJoules { get; }
        public double? AnalyticHeldInputStorageChangeJoules { get; }
        public double? AnalyticAmbientHeatJoules { get; }
        public double? RoundedEndpointStorageChangeJoules { get; }
        public double? EndpointMinusAnalyticStorageChangeJoules { get; }
        public double? HeldInputBalanceResidualJoules { get; }
        public double? ElectricalEndpointQuadratureWorkJoules { get; }
        public double? HeldInputMinusElectricalQuadratureJoules { get; }
        public bool AcceptedTemperatureUnchanged { get { return StartCelsius==EndCelsius; } }
        public bool AnalyticIncrementSurvivesButTemperatureUnchanged { get { return AcceptedTemperatureUnchanged&&AnalyticHeldInputStorageChangeJoules.HasValue&&AnalyticHeldInputStorageChangeJoules.Value!=0; } }
        public bool CompleteHeatTerms { get { return HeldInputEnergyJoules.HasValue&&AnalyticHeldInputStorageChangeJoules.HasValue&&AnalyticAmbientHeatJoules.HasValue; } }
        public string Interpretation { get; }="Exact-in-time single-mass law for HELD endpoint input power under the declared linear thermal model, subject to floating-point representation. Not an exact integral of within-step electrical power and not fully coupled electrothermal LTE. Electrical resistance was evaluated at the previous accepted temperature; end-temperature resistance applies to the next solve. Ambient heat is signed mass-to-environment transfer, not automatically positive physical loss. Rounded endpoint storage and analytic held-input storage increments are distinct. Unrepresentable energy terms are unavailable, never silently zero. No radiation, shared-board heat, damage, aging or manufacturer calibration is implied.";

        internal TransientThermalInterval(ResistorThermalBinding binding,double start,double end,double before,double after,
            double power,double solvedResistance,double? electricalWork)
        {
            if(binding==null||!double.IsFinite(start)||!double.IsFinite(end)||end<=start||!double.IsFinite(end-start)
                ||!double.IsFinite(before)||!double.IsFinite(after)||!double.IsFinite(power)||power<0
                ||!double.IsFinite(solvedResistance)||solvedResistance<=0)
                throw new ArgumentException("Thermal evidence needs a finite accepted physical interval and nonnegative held dissipating power.");
            Owner=binding.Owner;
            Primitive=binding.Primitive;
            StartSeconds=start;
            EndSeconds=end;
            AmbientCelsius=binding.AmbientCelsius;
            StartCelsius=before;
            EndCelsius=after;
            HeldEndpointElectricalPowerWatts=power;
            ElectricalResistanceUsedOhms=solvedResistance;
            ResistanceAtAcceptedEndTemperatureOhms=binding.AtTemperature(after).Typ;
            ThermalResistanceKelvinPerWatt=binding.Model.Resistance.Typ;
            ThermalCapacityJoulesPerKelvin=binding.Model.Capacity.Typ;
            ThermalTimeConstantSeconds=binding.Model.TimeConstant;
            TemperatureCeilingCelsius=binding.Model.MaximumCelsius.Typ;
            TcrPerKelvin=binding.Tcr.Typ;
            double h=end-start,x=h/ThermalTimeConstantSeconds;
            double meanDecay=ThermalRelaxationMath.MeanDecay(x),meanRise=ThermalRelaxationMath.MeanRise(x);
            double input=ThermalRelaxationMath.ProductQuotient(power,h,1,1);
            double retainedInput=ThermalRelaxationMath.ProductQuotient(power,h,meanDecay,1);
            double releasedInitial=ThermalRelaxationMath.ProductQuotient(before-AmbientCelsius,h,meanDecay,ThermalResistanceKelvinPerWatt);
            // If h/tau overflows, meanDecay rounds to zero before a large
            // factor could restore its finite effect. Use C*theta*(1-exp)
            // and P*R*C*(1-exp) through scaled arithmetic in that regime.
            if(double.IsPositiveInfinity(x))
            {
                releasedInitial=ThermalRelaxationMath.ProductQuotient(before-AmbientCelsius,ThermalCapacityJoulesPerKelvin,1,1);
                retainedInput=ThermalRelaxationMath.ProductQuotient(power,ThermalResistanceKelvinPerWatt,ThermalCapacityJoulesPerKelvin,1);
            }
            double ambient=releasedInitial+ThermalRelaxationMath.ProductQuotient(power,h,meanRise,1);
            double storage=retainedInput-releasedInitial;
            double equilibriumRise=power*ThermalResistanceKelvinPerWatt;
            if(double.IsFinite(equilibriumRise)&&equilibriumRise==before-AmbientCelsius)
            { storage=0; ambient=input; }
            double rounded=ThermalRelaxationMath.ProductQuotient(after-before,ThermalCapacityJoulesPerKelvin,1,1);
            HeldInputEnergyJoules=Finite(input);
            AnalyticHeldInputStorageChangeJoules=Finite(storage);
            AnalyticAmbientHeatJoules=Finite(ambient);
            RoundedEndpointStorageChangeJoules=Finite(rounded);
            if(double.IsFinite(storage)&&double.IsFinite(rounded)) EndpointMinusAnalyticStorageChangeJoules=Finite(rounded-storage);
            if(double.IsFinite(input)&&double.IsFinite(storage)&&double.IsFinite(ambient)) HeldInputBalanceResidualJoules=Finite((input-storage)-ambient);
            ElectricalEndpointQuadratureWorkJoules=electricalWork.HasValue?Finite(electricalWork.Value):null;
            if(HeldInputEnergyJoules.HasValue&&ElectricalEndpointQuadratureWorkJoules.HasValue)
                HeldInputMinusElectricalQuadratureJoules=Finite(input-ElectricalEndpointQuadratureWorkJoules.Value);
        }
        private static double? Finite(double value) { return double.IsFinite(value)?value:(double?)null; }
    }

    public sealed class TransientThermalStep
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public IReadOnlyList<TransientThermalInterval> Masses { get; }
        public int IncompleteHeatMassCount { get; }
        public int RoundedAwayTemperatureIncrementMassCount { get; }
        public double? HeldInputEnergyJoules { get; }
        public double? AnalyticStorageChangeJoules { get; }
        public double? AnalyticAmbientHeatJoules { get; }
        public double? RoundedEndpointStorageChangeJoules { get; }
        public double? HeldInputBalanceResidualJoules { get; }
        public bool AggregateHeatSumsRepresentable { get { return HeldInputEnergyJoules.HasValue&&AnalyticStorageChangeJoules.HasValue&&AnalyticAmbientHeatJoules.HasValue; } }
        public string Interpretation { get; }="One accepted split electrothermal interval. Aggregate sums contain only available terms; counts disclose incompleteness. This does not add thermal energy to electrical capacitor/inductor storage, reinterpret thermal transfer as electrical conservation accuracy, or include initial ambient preparation work.";

        internal TransientThermalStep(double start,double end,IReadOnlyList<TransientThermalInterval> masses)
        {
            if(masses==null||masses.Count==0||!double.IsFinite(start)||!double.IsFinite(end)||end<=start)
                throw new ArgumentException("Thermal step evidence needs nonempty accepted mass intervals.");
            StartSeconds=start;
            EndSeconds=end;
            var copy=new List<TransientThermalInterval>(masses.Count);
            var owners=new HashSet<ComponentInstanceId>();
            var input=new TransientBalanceSum(); var storage=new TransientBalanceSum(); var ambient=new TransientBalanceSum();
            var rounded=new TransientBalanceSum(); var residual=new TransientBalanceSum();
            foreach(var mass in masses)
            {
                if(mass==null||mass.StartSeconds!=start||mass.EndSeconds!=end||!owners.Add(mass.Owner))
                    throw new ArgumentException("Thermal mass evidence must be unique and share the accepted interval.");
                copy.Add(mass);
                if(!mass.CompleteHeatTerms) IncompleteHeatMassCount++;
                if(mass.AnalyticIncrementSurvivesButTemperatureUnchanged) RoundedAwayTemperatureIncrementMassCount++;
                if(mass.HeldInputEnergyJoules.HasValue) input.Add(mass.HeldInputEnergyJoules.Value);
                if(mass.AnalyticHeldInputStorageChangeJoules.HasValue) storage.Add(mass.AnalyticHeldInputStorageChangeJoules.Value);
                if(mass.AnalyticAmbientHeatJoules.HasValue) ambient.Add(mass.AnalyticAmbientHeatJoules.Value);
                if(mass.RoundedEndpointStorageChangeJoules.HasValue) rounded.Add(mass.RoundedEndpointStorageChangeJoules.Value);
                if(mass.HeldInputBalanceResidualJoules.HasValue) residual.Add(mass.HeldInputBalanceResidualJoules.Value);
            }
            Masses=copy.AsReadOnly();
            HeldInputEnergyJoules=input.Count>0?input.Sum:null;
            AnalyticStorageChangeJoules=storage.Count>0?storage.Sum:null;
            AnalyticAmbientHeatJoules=ambient.Count>0?ambient.Sum:null;
            RoundedEndpointStorageChangeJoules=rounded.Count>0?rounded.Sum:null;
            HeldInputBalanceResidualJoules=residual.Count>0?residual.Sum:null;
        }
    }
}
