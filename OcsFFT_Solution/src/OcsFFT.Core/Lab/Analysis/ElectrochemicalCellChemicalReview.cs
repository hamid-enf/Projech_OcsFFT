using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellChemicalPoint
    {
        public double Fraction { get; }
        public double OpenCircuit { get; }
        public double Slope { get; }
        public double ChemicalEnergy { get; }
        public double EnergyDerivative { get; }
        public double ExpectedDerivative { get; }
        public double DerivativeResidual => EnergyDerivative-ExpectedDerivative;
        public double IntegralEnergy { get; }
        public double IntegralResidual => IntegralEnergy-ChemicalEnergy;
        public double ChemicalFarads { get; }
        internal ElectrochemicalCellChemicalPoint(ElectrochemicalCellModel m,double fraction,int panels)
        {
            m.RequireFraction(fraction);
            double margin=Math.Min(fraction-m.V("minimumFraction"),m.V("maximumFraction")-fraction);
            if(margin<=0) throw new ArgumentException("Interior charge fraction required for centered chemical derivative receipt.");
            Fraction=fraction;
            OpenCircuit=m.OpenCircuitVolts(fraction);
            Slope=m.OpenCircuitSlope(fraction);
            ChemicalEnergy=m.ChemicalEnergy(fraction);
            double ds=Math.Min(margin*.2,1e-5);
            EnergyDerivative=(m.ChemicalEnergy(fraction+ds)-m.ChemicalEnergy(fraction-ds))/(2*ds);
            ExpectedDerivative=m.V("capacityCoulombs")*OpenCircuit;
            ChemicalFarads=m.V("capacityCoulombs")/Slope;
            double sum=0;
            for(int i=0;i<=panels;i++)
            {
                double s=fraction*i/panels;
                double ocv=m.V("baseVolts")+m.V("slopeVolts")*s+m.V("plateauVolts")*Math.Tanh((s-.5)/m.V("plateauWidth"));
                int weight=i==0||i==panels?1:i%2==0?2:4;
                sum+=weight*ocv;
            }
            IntegralEnergy=m.V("capacityCoulombs")*fraction*sum/(3*panels);
        }
    }
    public sealed class ElectrochemicalCellChemicalReview
    {
        public IReadOnlyList<ElectrochemicalCellChemicalPoint> Points { get; }
        public double LowerSupportEnergy { get; }
        public double UpperSupportEnergy { get; }
        public double SupportedChargeCoulombs { get; }
        public double SupportedReversibleEnergy => UpperSupportEnergy-LowerSupportEnergy;
        public double ReversibleMeanVolts => SupportedReversibleEnergy/SupportedChargeCoulombs;
        public ElectrochemicalCellChemicalReview(ElectrochemicalCellModel model,IEnumerable<double> fractions,int panels=256)
        {
            if(model==null||fractions==null) throw new ArgumentNullException();
            if(panels<4||panels>10000||panels%2!=0) throw new ArgumentException("Bounded even Simpson panel inventory required.");
            var values=fractions.Take(1001).ToArray();
            if(values.Length<1||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit chemical probes required.");
            LowerSupportEnergy=model.ChemicalEnergy(model.V("minimumFraction"));
            UpperSupportEnergy=model.ChemicalEnergy(model.V("maximumFraction"));
            SupportedChargeCoulombs=model.V("capacityCoulombs")*(model.V("maximumFraction")-model.V("minimumFraction"));
            Points=Array.AsReadOnly(values.Select(s=>new ElectrochemicalCellChemicalPoint(model,s,panels)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared OCV / chemical-energy differential and integral review\n");
            text.AppendLine("Maximum dE/dFraction-Qcapacity*OCV difference "+N(Points.Max(p=>Math.Abs(p.DerivativeResidual)))+" J");
            text.AppendLine("Maximum independent OCV quadrature minus analytic energy "+N(Points.Max(p=>Math.Abs(p.IntegralResidual)))+" J");
            text.AppendLine("Declared support-window reversible charge / energy "+N(SupportedChargeCoulombs)+" C / "+N(SupportedReversibleEnergy)+" J; reversible mean OCV "+N(ReversibleMeanVolts)+" V. These exclude actual loss and are not extractable terminal capacity ratings.");
            text.AppendLine("Minimum OCV slope "+N(Points.Min(p=>p.Slope))+" V per charge fraction; differential chemical capacitance range "+N(Points.Min(p=>p.ChemicalFarads))+" .. "+N(Points.Max(p=>p.ChemicalFarads))+" F");
            text.AppendLine("Energy is the mathematical integral from zero charge; quadrature below minimumFraction defines an energy origin, not permission to operate there. Convexity follows from positive OCV slope. Nominal voltage times charge is not substituted. Temperature-independent OCV deliberately omits reversible entropic heat; no hidden thermodynamic chemistry model is inferred. Local finite differences/quadrature have no automatic pass threshold and do not validate capacity, chemistry, cycle efficiency or numerical trajectory accuracy.");
            return text.ToString();
        }
        public string SupportInventoryCsv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("lower_support_chemical_J,upper_support_chemical_J,supported_charge_C,supported_reversible_J,reversible_mean_OCV_V\n");
            text.AppendLine(string.Join(",",N(LowerSupportEnergy),N(UpperSupportEnergy),N(SupportedChargeCoulombs),N(SupportedReversibleEnergy),N(ReversibleMeanVolts)));
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("fraction,OCV_V,slope_V_per_fraction,chemical_J,dEdfraction_J,expected_dEdfraction_J,derivative_residual_J,independent_integral_J,integral_residual_J,chemical_F\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Fraction),N(p.OpenCircuit),N(p.Slope),N(p.ChemicalEnergy),N(p.EnergyDerivative),N(p.ExpectedDerivative),N(p.DerivativeResidual),N(p.IntegralEnergy),N(p.IntegralResidual),N(p.ChemicalFarads)));
            return text.ToString();
        }
    }
}
