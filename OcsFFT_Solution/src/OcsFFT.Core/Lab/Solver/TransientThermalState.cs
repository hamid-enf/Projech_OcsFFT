using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TransientThermalState
    {
        public ComponentInstanceId Owner { get; }
        public ComponentInstanceId Primitive { get; }
        public double PhysicalSeconds { get; }
        public double AmbientCelsius { get; }
        public double TemperatureCelsius { get; }
        public double ResistanceAtAcceptedTemperatureOhms { get; }
        public double? ElectricalResistanceUsedAtThisEndpointOhms { get; }
        public double? ElectricalEndpointPowerWatts { get; }
        public double? ThermalEnergyRelativeToAmbientJoules { get; }
        public double? InstantaneousMassToAmbientWatts { get; }
        public double ThermalTimeConstantSeconds { get; }
        public double TemperatureCeilingCelsius { get; }
        public double RemainingModelTemperatureMarginKelvin { get; }
        public ParameterSpec NominalResistance { get; }
        public ParameterSpec Tcr { get; }
        public ParameterSpec ThermalResistance { get; }
        public ParameterSpec ThermalCapacity { get; }
        public ParameterSpec ModelTemperatureCeiling { get; }
        public bool ElectricalAndAcceptedTemperatureResistanceDiffer { get { return ElectricalResistanceUsedAtThisEndpointOhms.HasValue&&ElectricalResistanceUsedAtThisEndpointOhms.Value!=ResistanceAtAcceptedTemperatureOhms; } }
        public string Interpretation { get; }="One accepted thermal mass temperature with explicit parameter provenance. Relative thermal energy uses ambient as an accounting datum, not absolute thermodynamic energy. Electrical endpoint power/resistance describe the solved circuit; after a split thermal update they can differ from resistance evaluated at the new accepted temperature. No instantaneous electrical re-solve at that new temperature is implied. Model temperature margin is an extrapolation limit, not a safety, damage, insulation or manufacturer power-rating certificate.";

        internal TransientThermalState(ResistorThermalBinding binding,double time,double temperature,double? solvedResistance,double? power)
        {
            if(binding==null||!double.IsFinite(time)||time<0||!double.IsFinite(temperature))
                throw new ArgumentException("Thermal snapshot needs finite accepted time and temperature.");
            if(solvedResistance.HasValue&&(!double.IsFinite(solvedResistance.Value)||solvedResistance.Value<=0)
                ||power.HasValue&&(!double.IsFinite(power.Value)||power.Value<0))
                throw new ArgumentException("Known thermal electrical endpoint quantities must be finite physical values.");
            if(temperature<=-273.15||temperature>binding.Model.MaximumCelsius.Typ)
                throw new ArgumentException("Accepted mass temperature lies outside its declared physical/model range.");
            Owner=binding.Owner;
            Primitive=binding.Primitive;
            PhysicalSeconds=time;
            TemperatureCelsius=temperature;
            AmbientCelsius=binding.AmbientCelsius;
            NominalResistance=binding.Nominal;
            Tcr=binding.Tcr;
            ThermalResistance=binding.Model.Resistance;
            ThermalCapacity=binding.Model.Capacity;
            ModelTemperatureCeiling=binding.Model.MaximumCelsius;
            ResistanceAtAcceptedTemperatureOhms=binding.AtTemperature(temperature).Typ;
            ElectricalResistanceUsedAtThisEndpointOhms=solvedResistance;
            ElectricalEndpointPowerWatts=power;
            ThermalTimeConstantSeconds=binding.Model.TimeConstant;
            TemperatureCeilingCelsius=binding.Model.MaximumCelsius.Typ;
            RemainingModelTemperatureMarginKelvin=TemperatureCeilingCelsius-temperature;
            ThermalEnergyRelativeToAmbientJoules=Finite(ThermalRelaxationMath.ProductQuotient(temperature-AmbientCelsius,ThermalCapacity.Typ,1,1));
            InstantaneousMassToAmbientWatts=Finite((temperature-AmbientCelsius)/ThermalResistance.Typ);
        }
        private static double? Finite(double value) { return double.IsFinite(value)?value:(double?)null; }
    }
}
