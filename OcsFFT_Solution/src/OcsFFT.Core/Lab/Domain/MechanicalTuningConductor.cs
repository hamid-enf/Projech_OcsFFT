using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class MechanicalTuningModel
    {
        public double MinimumInternalLeadLength(PartFootprint footprint)
        {
            RequireInsertedCore();
            if(footprint==null) throw new ArgumentNullException(nameof(footprint));
            double radius=this["windingRadius"].Typ,wire=this["wireDiameter"].Typ;
            double a=radius+footprint.PinPitchM*.5,b=footprint.BodyHeightM*.5-this["windingLength"].Typ;
            double start=Math.Sqrt(a*a+b*b);
            double outer=radius+2*wire;
            return start+2*wire+footprint.BodyHeightM*.48+Math.Sqrt(Math.Pow(outer-footprint.PinPitchM*.5,2)+Math.Pow(footprint.BodyHeightM*.02,2));
        }
        public double HelicalConductorLengthMetres()
        {
            RequireInsertedCore();
            double circumference=2*Math.PI*this["windingRadius"].Typ;
            double pitch=this["windingLength"].Typ/this["turns"].Typ;
            double length=this["turns"].Typ*Math.Sqrt(circumference*circumference+pitch*pitch);
            if(!double.IsFinite(length)||length<=0) throw new ArgumentException("Configured helical conductor length is nonfinite/nonpositive.");
            return length;
        }
        public double TotalConductorLengthMetres()
        {
            double length=HelicalConductorLengthMetres()+this["additionalLeadLength"].Typ;
            if(!double.IsFinite(length)||length<=0) throw new ArgumentException("Configured total conductor length exceeds supported finite range.");
            return length;
        }
        public double ConductorAreaSquareMetres()
        {
            RequireInsertedCore();
            double radius=this["conductorDiameter"].Typ*.5;
            double area=Math.PI*radius*radius;
            if(!double.IsFinite(area)||area<=0) throw new ArgumentException("Configured bare conductor cross-section is invalid.");
            return area;
        }
        public ParameterSpec WindingResistance()
        {
            RequireInsertedCore();
            double resistance=this["conductorResistivity"].Typ*TotalConductorLengthMetres()/ConductorAreaSquareMetres();
            if(!double.IsFinite(resistance)||resistance<=0||resistance>1e12)
                throw new ArgumentException("Configured wire DCR exceeds positive finite support; no arbitrary DCR is substituted.");
            return ParameterSpec.Exact("seriesR","ohm",resistance,new Provenance(SourceKind.UserDefined,
                "Computed 25 C winding resistance rho * (N sqrt((2 pi radius)^2 + pitch^2) + extra lead length) / bare conductor area",
                "Input conductor/geometry attribution is retained in mechanicalTuning. No copper grade, winding temperature, skin effect, proximity loss or insulation withstand rating inferred."));
        }
        public void RequireWindingResistance(ParameterSpec resistance)
        {
            double expected=WindingResistance().Typ;
            if(resistance==null||resistance.Unit!="ohm"||resistance.Min!=expected||resistance.Typ!=expected||resistance.Max!=expected)
                throw new ArgumentException("Inserted-core winding DCR is owned by explicit conductor geometry/resistivity. Edit those inputs, not an unrelated ESR/DCR coefficient.");
        }
        public PassiveModel BindPassive(PassiveModel equivalent,PartFootprint footprint)
        {
            if(equivalent==null||equivalent.Ideal||equivalent.Kind!=Kind||equivalent.DoubleLayer!=null||equivalent.Construction!=null||equivalent.Oxide!=null||equivalent.Thermal!=null||equivalent.Layered!=null||equivalent.FilmRoll!=null||equivalent.Winding!=null)
                throw new ArgumentException("Mechanical tuning binds to a compatible nonideal C/L equivalent, not an independent resistor thermal model.");
            ValidatePackage(footprint);
            var coefficients=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in PassiveModel.Keys)
                coefficients.Add(key,Law==MechanicalTuningKind.InsertedCoreInductor&&key=="seriesR"?WindingResistance():equivalent[key]);
            return new PassiveModel(Kind,equivalent.Technology,false,coefficients,temperature:equivalent.Temperature,
                nonlinearStorage:equivalent.NonlinearStorage,leakageAcrossPrimary:equivalent.LeakageAcrossPrimary,tuning:this);
        }
        public IReadOnlyDictionary<string,double> LocalResistanceDerivatives()
        {
            RequireInsertedCore();
            double area=ConductorAreaSquareMetres(),rho=this["conductorResistivity"].Typ;
            double helix=HelicalConductorLengthMetres(),radius=this["windingRadius"].Typ;
            double circumferenceFactor=2*Math.PI*this["turns"].Typ;
            var result=new Dictionary<string,double>(StringComparer.Ordinal)
            {
                {"conductorResistivity",TotalConductorLengthMetres()/area},
                {"conductorDiameter",-2*WindingResistance().Typ/this["conductorDiameter"].Typ},
                {"additionalLeadLength",rho/area},
                {"windingRadius",rho/area*circumferenceFactor*circumferenceFactor*radius/helix},
                {"windingLength",rho/area*this["windingLength"].Typ/helix},
                {"wireDiameter",0},
                {"position",0}
            };
            foreach(var derivative in result)
                if(!double.IsFinite(derivative.Value)) throw new ArgumentException("Nonfinite conductor-geometry resistance sensitivity.");
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(result);
        }
        public string DescribeConductorSensitivities()
        {
            var text=new StringBuilder("LOCAL DC CONDUCTOR DESIGN DERIVATIVES · OHM PER INPUT SI UNIT\n");
            foreach(var derivative in LocalResistanceDerivatives())
                text.Append("dR/d ").Append(derivative.Key).Append(" = ").Append(N(derivative.Value)).Append(" ohm / (")
                    .Append(this[derivative.Key].Unit).AppendLine("); other conductor inputs held fixed");
            text.AppendLine("The bare-metal diameter has a quadratic area effect. Insulated outside diameter changes legal packing but not metal area when bare diameter is held fixed. Core position does not change the conductor length. These local design derivatives do not supply correlated manufacturing tolerances, frequency loss or temperature response.");
            return text.ToString();
        }
        private void RequireInsertedCore()
        {
            if(Law!=MechanicalTuningKind.InsertedCoreInductor) throw new InvalidOperationException("A sector capacitor has no inserted-core helical winding law.");
        }
        public string DescribeConductor()
        {
            RequireInsertedCore();
            var text=new StringBuilder("GEOMETRY-OWNED DC WINDING LOSS AT THE 25 C REFERENCE\n");
            text.Append("Helical wire length ").Append(N(HelicalConductorLengthMetres())).Append(" m; additional conductor length ")
                .Append(N(this["additionalLeadLength"].Typ)).Append(" m; total ").Append(N(TotalConductorLengthMetres())).AppendLine(" m");
            text.Append("Bare conductor cross-section ").Append(N(ConductorAreaSquareMetres())).Append(" m²; explicit resistivity ")
                .Append(N(this["conductorResistivity"].Typ)).Append(" ohm m; derived winding DCR ").Append(N(WindingResistance().Typ)).AppendLine(" ohm");
            text.AppendLine("R is rho*l/A of the configured helix, not a fitted nameplate DCR. Winding resistance remains independent of core insertion because wire geometry does not move. Solver dissipation is I²R from this physical series branch. The renderer uses the insulated diameter; electrical area uses the separately declared bare diameter.");
            text.AppendLine(DescribeConductorSensitivities());
            text.AppendLine("Additional lead length includes the drawn internal winding-to-body exits plus explicit termination reserve. Package fitting refuses a reserve below the drawn path length. Any excess termination reserve is not rendered as invented microscopic loops; external breadboard lead length/resistance is not extracted from this static winding model.");
            text.AppendLine("Material rho is an explicit input at 25 C. There is no automatic conductor-temperature update, winding self-heating, interturn capacitance extraction, enamel-thickness inference, dielectric breakdown, skin effect or proximity-effect loss. Those omissions are not repaired by lowering DCR to a typical catalog number.");
            return text.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
