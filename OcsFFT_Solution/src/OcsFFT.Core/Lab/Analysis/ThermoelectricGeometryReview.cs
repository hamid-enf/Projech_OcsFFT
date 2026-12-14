using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricGeometryReview
    {
        public double PlateArea { get; }
        public double EnvelopeVolume { get; }
        public double Thickness { get; }
        public double HotArealCapacity { get; }
        public double ColdArealCapacity { get; }
        public double EffectiveThroughConductivity { get; }
        public double HotContactPerArea { get; }
        public double ColdContactPerArea { get; }
        public double ElectricalResistance { get; }
        public double HotLocalZ { get; }
        public double ColdLocalZ { get; }
        public ThermoelectricGeometryReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent ceramic sandwich required.");
            var package=part.Analog.Package;
            PlateArea=package.Length*package.Width;
            Thickness=package.Height;
            EnvelopeVolume=PlateArea*Thickness;
            HotArealCapacity=m.V("hotCapacity")/PlateArea;
            ColdArealCapacity=m.V("coldCapacity")/PlateArea;
            EffectiveThroughConductivity=m.V("conductance")*Thickness/PlateArea;
            HotContactPerArea=m.V("hotAmbientConductance")/PlateArea;
            ColdContactPerArea=m.V("coldAmbientConductance")/PlateArea;
            ElectricalResistance=m.V("resistance");
            HotLocalZ=Thickness*.4;
            ColdLocalZ=-Thickness*.4;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual fixed geometry / independent coefficient normalization\n");
            text.AppendLine("Plate area "+N(PlateArea)+" m²; envelope thickness "+N(Thickness)+" m; bounding volume "+N(EnvelopeVolume)+" m³");
            text.AppendLine("Explanatory local hot/cold ceramic centers "+N(HotLocalZ)+" / "+N(ColdLocalZ)+" m");
            text.AppendLine("Declared hot/cold capacity per envelope area "+N(HotArealCapacity)+" / "+N(ColdArealCapacity)+" J/(m² K)");
            text.AppendLine("Declared hot/cold contact conductance per envelope area "+N(HotContactPerArea)+" / "+N(ColdContactPerArea)+" W/(m² K)");
            text.AppendLine("Equivalent homogeneous through-plane K*thickness/area "+N(EffectiveThroughConductivity)+" W/(m K); independently declared reference electrical R "+N(ElectricalResistance)+" ohm");
            text.AppendLine("These are diagnostic normalizations of independent package dimensions and lumped coefficients. They do not derive a material, leg count, ceramic density, thermocouple series count, contact pressure or actual spatial temperature distribution. Changing package dimensions alone must not silently change R, alpha, K or heat capacity. Explanatory graphics place the hot face at positive local Z and cold face at negative local Z; a pose rotates both without changing the physical state names. Electrical lead geometry and thermal face contacts remain distinct, and no electrical continuity is inferred from graphic proximity.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,value\n");
            void Row(string name,string unit,double value) => text.AppendLine(name+","+unit+","+N(value));
            Row("plate_area","m2",PlateArea);
            Row("envelope_volume","m3",EnvelopeVolume);
            Row("envelope_thickness","m",Thickness);
            Row("hot_areal_capacity","Jpm2pK",HotArealCapacity);
            Row("cold_areal_capacity","Jpm2pK",ColdArealCapacity);
            Row("hot_contact_per_area","Wpm2pK",HotContactPerArea);
            Row("cold_contact_per_area","Wpm2pK",ColdContactPerArea);
            Row("equivalent_homogeneous_through_conductivity","WpmK",EffectiveThroughConductivity);
            Row("independent_reference_electrical_R","ohm",ElectricalResistance);
            Row("explanatory_hot_local_Z","m",HotLocalZ);
            Row("explanatory_cold_local_Z","m",ColdLocalZ);
            return text.ToString();
        }
    }
}
