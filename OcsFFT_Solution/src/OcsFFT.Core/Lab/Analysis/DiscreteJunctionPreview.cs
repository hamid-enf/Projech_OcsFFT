using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DiscreteJunctionPreviewPoint
    {
        public double TerminalVoltage { get; }
        public double JunctionVoltage { get; }
        public double CurrentAmps { get; }
        public double DifferentialConductance { get; }
        public bool UsesLinearContinuation { get; }
        public bool UsesBreakdownContinuation { get; }
        internal DiscreteJunctionPreviewPoint(double voltage,DiodeModel model)
        {
            model.CheckValidity(voltage);
            TerminalVoltage=voltage;
            CurrentAmps=model.Current(voltage,out double conductance);
            DifferentialConductance=conductance;
            JunctionVoltage=voltage-CurrentAmps*(model.SeriesResistance?.Typ??0);
            UsesLinearContinuation=model.Extension?.SymmetricBreakdown!=true&&model.CriticalVoltage>0&&JunctionVoltage>model.CriticalVoltage;
            if(model.Extension?.HasBreakdown==true)
                UsesBreakdownContinuation=(model.Extension.SymmetricBreakdown?Math.Abs(JunctionVoltage):-JunctionVoltage)>model.Extension.BreakdownAt(model.TemperatureKelvin,model.ReferenceTemperatureKelvin)+40*model.Extension.BreakdownSlope.Typ;
            if(!double.IsFinite(CurrentAmps)||!double.IsFinite(conductance)||!double.IsFinite(JunctionVoltage))
                throw new ArgumentException("Nonfinite junction preview; no saturated numeric substitute is published.");
        }
    }
    /// <summary>Calls the existing terminal law, including its documented
    /// continuation. Never presented as a datasheet curve or accepted run.</summary>
    public sealed class DiscreteJunctionPreview
    {
        public IReadOnlyList<DiscreteJunctionPreviewPoint> Points { get; }
        public double TemperatureKelvin { get; }
        public double ReferenceTemperatureKelvin { get; }
        public double CriticalJunctionVoltage { get; }
        public int ContinuationPointCount { get; }
        public double MinimumVoltage { get; }
        public double MaximumVoltage { get; }
        public string ModelLabel { get; }
        public string ExtensionSummary { get; }
        private DiscreteJunctionPreview(PartTemplate template,PartValue value,double minimum,double maximum,double temperature,int count)
        {
            if(template==null||!template.IsDiode||value?.Primary==null||value.Source==null||value.SeriesResistance==null)
                throw new ArgumentException("An explicit supported junction primary, emission and series resistance are required.");
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum>=maximum||Math.Abs(minimum)>1e6||Math.Abs(maximum)>1e6||(value.Junction==null&&(minimum< -5||maximum>5)))
                throw new ArgumentException("Preview needs finite ordered bounds in the explicit junction model interval. Legacy forward models retain a ±5 V numerical ceiling.");
            if(!double.IsFinite(temperature)||temperature<200||temperature>500)
                throw new ArgumentException("Preview temperature must be explicit between 200 and 500 K; this is a numerical/model budget, not a manufacturer temperature rating.");
            if(count<3||count>513) throw new ArgumentException("Junction preview requires 3 to 513 points.");
            var model=new DiodeModel(value.Primary,value.Source,value.SeriesResistance,temperature,extension:value.Junction);
            var points=new List<DiscreteJunctionPreviewPoint>();
            int continuation=0;
            for(int index=0;index<count;index++)
            {
                double voltage=index==0?minimum:index==count-1?maximum:minimum+(maximum-minimum)*index/(count-1);
                var point=new DiscreteJunctionPreviewPoint(voltage,model);
                if(point.UsesLinearContinuation||point.UsesBreakdownContinuation) continuation++;
                points.Add(point);
            }
            Points=new ReadOnlyCollection<DiscreteJunctionPreviewPoint>(points);
            ContinuationPointCount=continuation;
            MinimumVoltage=minimum; MaximumVoltage=maximum;
            TemperatureKelvin=temperature; ReferenceTemperatureKelvin=model.ReferenceTemperatureKelvin;
            CriticalJunctionVoltage=model.CriticalVoltage;
            ExtensionSummary=value.Junction?.Describe();
            ModelLabel=value.SourceDefinition==null?template.TechnologyName:value.SourceDefinition.Identity
                +(value.SourceDefinition.HasOriginalElectricalValues(value)?" [source asserted]":" [MODIFIED electrical values]");
        }
        public static DiscreteJunctionPreview Sample(PartTemplate template,PartValue value,double minimum,double maximum,double temperatureKelvin,int count=129)
        {
            return new DiscreteJunctionPreview(template,value,minimum,maximum,temperatureKelvin,count);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine("IMPLEMENTED TERMINAL JUNCTION LAW — NOT A DATASHEET FIT OR ACCEPTED CIRCUIT RESULT");
            text.AppendLine(ModelLabel);
            if(ExtensionSummary!=null) text.AppendLine(ExtensionSummary);
            text.Append("Temperature: ").Append(N(TemperatureKelvin)).Append(" K; reference: ").Append(N(ReferenceTemperatureKelvin)).AppendLine(" K");
            text.Append("Critical internal junction voltage: ").Append(N(CriticalJunctionVoltage)).AppendLine(" V");
            text.Append("Points using documented high-forward linear continuation: ").AppendLine(ContinuationPointCount.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("Temperature dependence uses the existing generic semiconductor law, not extracted per-material manufacturer coefficients. Only the explicit extension, if any, adds reverse breakdown or imposed optical DC current. Recovery/charge are not added. Negative current must not be mistaken for a calibrated reverse-leakage curve.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("terminal_voltage_v,junction_voltage_v,current_a,differential_conductance_s,uses_linear_continuation,uses_breakdown_continuation,temperature_k\r\n");
            foreach(var point in Points)
            {
                text.Append(N(point.TerminalVoltage)).Append(',').Append(N(point.JunctionVoltage));
                text.Append(',').Append(N(point.CurrentAmps)).Append(',').Append(N(point.DifferentialConductance));
                text.Append(',').Append(point.UsesLinearContinuation?"true":"false");
                text.Append(',').Append(point.UsesBreakdownContinuation?"true":"false");
                text.Append(',').Append(N(TemperatureKelvin)).Append("\r\n");
            }
            return text.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
