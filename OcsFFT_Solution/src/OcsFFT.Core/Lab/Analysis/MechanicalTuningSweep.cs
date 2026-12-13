using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MechanicalTuningPoint
    {
        public double Position { get; }
        public double AngleRadians { get; }
        public double InsertionMetres { get; }
        public double GeometryPrimarySi { get; }
        public double AmbientPrimarySi { get; }
        public double DifferentialPrimarySi { get; }
        public double StoredChargeOrFlux { get; }
        public double FieldEnergyJoules { get; }
        public double CoenergyJoules { get; }
        public double GeometryDerivativePerRadianOrMetre { get; }
        public double StaticTorqueNmOrForceN { get; }
        internal MechanicalTuningPoint(MechanicalTuningModel model,PassiveModel passive,double position,double state,double ambient)
        {
            Position=position; AngleRadians=model.Law==MechanicalTuningKind.AnnularSectorCapacitor?Math.PI*position:0;
            InsertionMetres=model.Law==MechanicalTuningKind.InsertedCoreInductor?model["stroke"].Typ*position:0;
            GeometryPrimarySi=model.ValueAt(position);
            var primary=ParameterSpec.Exact(model.Kind==ElementKind.Capacitor?"C":"L",model.Kind==ElementKind.Capacitor?"F":"H",GeometryPrimarySi,model["position"].Provenance);
            AmbientPrimarySi=passive.Temperature==null?GeometryPrimarySi:passive.Temperature.AtAmbient(primary,ambient).Typ;
            double factor=AmbientPrimarySi/GeometryPrimarySi;
            GeometryDerivativePerRadianOrMetre=model.DerivativePerPhysicalTravel(position)*factor;
            var law=passive.NonlinearStorage;
            law?.ValidateState(state);
            DifferentialPrimarySi=law==null?AmbientPrimarySi:law.Differential(AmbientPrimarySi,state);
            StoredChargeOrFlux=law==null?AmbientPrimarySi*state:law.Storage(AmbientPrimarySi,state);
            FieldEnergyJoules=law==null?.5*AmbientPrimarySi*state*state:law.Energy(AmbientPrimarySi,state);
            CoenergyJoules=state*StoredChargeOrFlux-FieldEnergyJoules;
            if(CoenergyJoules<0||!double.IsFinite(CoenergyJoules)) throw new ArgumentException("Static tuning coenergy is negative/nonfinite; no force estimate is published.");
            StaticTorqueNmOrForceN=GeometryDerivativePerRadianOrMetre*CoenergyJoules/AmbientPrimarySi;
            foreach(double number in new[] {GeometryPrimarySi,AmbientPrimarySi,DifferentialPrimarySi,StoredChargeOrFlux,FieldEnergyJoules,GeometryDerivativePerRadianOrMetre,StaticTorqueNmOrForceN})
                if(!double.IsFinite(number)) throw new ArgumentException("Mechanical tuning preview arithmetic exceeds finite supported range.");
            if(GeometryPrimarySi<=0||AmbientPrimarySi<=0||DifferentialPrimarySi<=0||FieldEnergyJoules<0)
                throw new ArgumentException("Mechanical tuning preview violates positive field-storage contract.");
        }
    }
    /// <summary>A conditional prescribed-position sweep. Mechanical effort is
    /// a coenergy derivative at fixed imposed internal V/I, not accepted shaft
    /// motion, a work history, an actuator solve or a safety-rating result.</summary>
    public sealed class MechanicalTuningSweep
    {
        public MechanicalTuningModel Model { get; }
        public double ImposedInternalState { get; }
        public double AmbientCelsius { get; }
        public IReadOnlyList<MechanicalTuningPoint> Points { get; }
        public MechanicalTuningPoint Current { get; }
        public string StateUnit => Model.Kind==ElementKind.Capacitor?"V":"A";
        public string EffortUnit => Model.Kind==ElementKind.Capacitor?"N m":"N";
        public string PrimaryUnit => Model.Kind==ElementKind.Capacitor?"F":"H";
        private MechanicalTuningSweep(PartTemplate template,PartValue value,double state,double ambient,int count)
        {
            if(template==null||value?.Passive?.Tuning==null||value.SourceDefinition!=null||value.Junction!=null||value.Magnetic!=null)
                throw new ArgumentException("Explicit supported static mechanical tuning and its physical template are required.");
            var model=value.Passive.Tuning;
            model.ValidateDefinition(template.Definition.Value); model.ValidatePackage(template.Footprint); model.ValidatePrimary(value.Primary);
            if(!double.IsFinite(state)||Math.Abs(state)>1e6||!double.IsFinite(ambient)||ambient<=-273.15||ambient>2000)
                throw new ArgumentException("Finite imposed internal V/I within the 1e6 numeric ceiling and supported absolute temperature are required; not device ratings.");
            if(count<3||count>257) throw new ArgumentException("Static mechanical sweep supports 3 .. 257 explicit positions.");
            if(value.Passive.Thermal!=null) throw new ArgumentException("This is an ambient-only static geometry preview, not a self-heating solve.");
            Model=model; ImposedInternalState=state; AmbientCelsius=ambient;
            var points=new List<MechanicalTuningPoint>();
            for(int i=0;i<count;i++) points.Add(new MechanicalTuningPoint(model,value.Passive,i/(double)(count-1),state,ambient));
            Points=new ReadOnlyCollection<MechanicalTuningPoint>(points);
            Current=new MechanicalTuningPoint(model,value.Passive,model.Position,state,ambient);
        }
        public static MechanicalTuningSweep Create(PartTemplate template,PartValue value,double imposedInternalState,double ambientCelsius=25,int count=33)
        { return new MechanicalTuningSweep(template,value,imposedInternalState,ambientCelsius,count); }
        public string Describe()
        {
            var text=new StringBuilder(Model.Describe());
            text.Append("Imposed internal ").Append(N(ImposedInternalState)).Append(' ').Append(StateUnit).Append("; fixed ambient ").Append(N(AmbientCelsius)).AppendLine(" °C");
            text.Append("Current position ").Append(N(Current.Position)).Append("; ambient primary ").Append(N(Current.AmbientPrimarySi)).Append(' ').Append(PrimaryUnit)
                .Append("; local differential ").Append(N(Current.DifferentialPrimarySi)).Append(' ').AppendLine(PrimaryUnit);
            text.Append("Current field energy ").Append(N(Current.FieldEnergyJoules)).Append(" J; coenergy ").Append(N(Current.CoenergyJoules)).Append(" J; static effort ")
                .Append(N(Current.StaticTorqueNmOrForceN)).Append(' ').AppendLine(EffortUnit);
            text.AppendLine("Effort = (d primary/d physical travel) * coenergy/primary, at fixed internal V for C or I for L. Nonlinear storage uses its integrated field energy, not half differential C/L times state squared. Ambient scales primary/derivative together. Shape coefficients are held fixed versus position; this separability is an explicit approximation.");
            foreach(var point in Points) text.Append("position ").Append(N(point.Position)).Append("; primary ").Append(N(point.AmbientPrimarySi)).Append(' ').Append(PrimaryUnit)
                .Append("; energy ").Append(N(point.FieldEnergyJoules)).Append(" J; effort ").Append(N(point.StaticTorqueNmOrForceN)).Append(' ').AppendLine(EffortUnit);
            text.AppendLine("ESR, DCR, absorption, leakage and lead branches are separate circuit states. This conditional preview is not terminal bias, an accepted circuit waveform, a torque/current rating or proof of an assembled magnetic path. No force is applied to the 3-D scene and no electrical or mechanical time is advanced.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("position,angle_rad,insertion_m,imposed_internal_state,state_unit,ambient_c,geometry_primary_si,ambient_primary_si,differential_primary_si,charge_c_or_flux_wb,field_energy_j,coenergy_j,derivative_per_rad_or_m,effort_nm_or_n\r\n");
            foreach(var point in Points) text.Append(N(point.Position)).Append(',').Append(N(point.AngleRadians)).Append(',').Append(N(point.InsertionMetres)).Append(',')
                .Append(N(ImposedInternalState)).Append(',').Append(StateUnit).Append(',').Append(N(AmbientCelsius)).Append(',').Append(N(point.GeometryPrimarySi)).Append(',')
                .Append(N(point.AmbientPrimarySi)).Append(',').Append(N(point.DifferentialPrimarySi)).Append(',').Append(N(point.StoredChargeOrFlux)).Append(',')
                .Append(N(point.FieldEnergyJoules)).Append(',').Append(N(point.CoenergyJoules)).Append(',').Append(N(point.GeometryDerivativePerRadianOrMetre)).Append(',').Append(N(point.StaticTorqueNmOrForceN)).Append("\r\n");
            return text.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
