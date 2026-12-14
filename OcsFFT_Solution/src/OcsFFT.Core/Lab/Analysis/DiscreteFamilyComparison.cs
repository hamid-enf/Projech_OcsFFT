using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DiscreteFamilyComparisonRow
    {
        public string Definition { get; }
        public string Technology { get; }
        public string Package { get; }
        public string Primary { get; }
        public string Pitch { get; }
        public string SeriesResistance { get; }
        public string SeriesInductance { get; }
        public string ShuntCapacitance { get; }
        public string ShuntResistance { get; }
        public string ImpedanceMagnitude { get; }
        public string ImpedancePhase { get; }
        public string Status { get; }
        public bool IsSelected { get; }
        public bool CommonPrimaryApplied { get; }
        public bool GeometryOwned { get; }
        internal DiscreteFamilyComparisonRow(PartTemplate template,double frequency,double? commonPrimary,string selected)
        {
            Definition=template.Definition.Value;
            Technology=template.TechnologyName;
            Package=template.Footprint.PackageId;
            Pitch=N(template.Footprint.PinPitchM*1000)+" mm";
            IsSelected=Definition==selected;
            var value=template.NewValue();
            GeometryOwned=value.Passive?.Construction!=null||value.Passive?.DoubleLayer!=null||value.Passive?.Oxide!=null||value.Passive?.Layered!=null||value.Passive?.FilmRoll!=null||value.Passive?.Tuning!=null||value.Passive?.Winding!=null;
            if(commonPrimary.HasValue&&!GeometryOwned)
            {
                CommonPrimaryApplied=true;
                var primary=ParameterSpec.Exact(value.Primary.Name,value.Primary.Unit,commonPrimary.Value,
                    new Provenance(SourceKind.UserDefined,"Explicit common primary for library comparison only; circuit is unchanged"));
                value=new PartValue(primary,value.Source,value.SeriesResistance,value.Passive,magnetic:value.Magnetic);
            }
            Primary=N(value.Primary.Typ)+" "+value.Primary.Unit;
            if(value.Magnetic!=null)
            {
                SeriesResistance=N(value.Magnetic.WindingResistance.Typ); SeriesInductance="shared matrix";
                ShuntCapacitance="not modelled"; ShuntResistance="not modelled"; ImpedanceMagnitude="load dependent"; ImpedancePhase="load dependent";
                Status=value.Magnetic.Describe(); return;
            }
            if(template.IsDiode)
            {
                SeriesResistance=value.SeriesResistance==null?"—":N(value.SeriesResistance.Typ);
                SeriesInductance="—"; ShuntCapacitance="—"; ShuntResistance="—";
                ImpedanceMagnitude="—"; ImpedancePhase="—";
                Status="پیوند غیرخطی؛ مقایسهٔ خطی بدون نقطهٔ بایاس معتبر نیست.";
                return;
            }
            var model=value.Passive;
            if(model==null)
            {
                SeriesResistance="—"; SeriesInductance="—"; ShuntCapacitance="—"; ShuntResistance="—";
                ImpedanceMagnitude="—"; ImpedancePhase="—";
                Status="مدار معادل پارازیتی صریح موجود نیست.";
                return;
            }
            SeriesResistance=N(model["seriesR"].Typ);
            SeriesInductance=N(model["seriesL"].Typ);
            ShuntCapacitance=N(model["parallelC"].Typ);
            ShuntResistance=model["parallelR"].Typ==0?"شاخه ندارد":N(model["parallelR"].Typ);
            try
            {
                var point=DiscreteImpedancePreview.AtFrequency(value,frequency);
                ImpedanceMagnitude=point.OpenCircuit?"باز":point.ShortCircuit?"صفر":N(point.MagnitudeOhms.Value);
                ImpedancePhase=point.PhaseDegrees.HasValue?N(point.PhaseDegrees.Value):"تعریف‌نشده";
                Status=GeometryOwned&&commonPrimary.HasValue?"Geometry-owned primary retained; the requested common primary was not fitted into a different physical winding. ":commonPrimary.HasValue?"مقدار اصلی مشترک؛ پارازیت‌های هر پروفایل دست‌نخورده‌اند.":"مقادیر اسمی پیش‌فرض هر پروفایل؛ مقایسه صرفاً اثر فناوری نیست.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                ImpedanceMagnitude="—"; ImpedancePhase="—"; Status=(GeometryOwned&&commonPrimary.HasValue?"Geometry-owned primary retained; common-primary normalization not applied. ":"")+ex.Message;
            }
        }
        private static string N(double value)
        {
            return value.ToString("G6",CultureInfo.InvariantCulture);
        }
    }
    public sealed class DiscreteFamilyComparison
    {
        public IReadOnlyList<DiscreteFamilyComparisonRow> Rows { get; }
        public double FrequencyHz { get; }
        public bool UsesCommonPrimary { get; }
        public DiscreteFamily Family { get; }
        public string Disclaimer { get; }
        private DiscreteFamilyComparison(DiscreteFamily family,double frequency,double? primary,string selected)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>1e9)
                throw new ArgumentException("Comparison frequency must be finite between DC and 1 GHz; this is not physical bandwidth qualification.");
            if(primary.HasValue&&(!double.IsFinite(primary.Value)||primary.Value<=0))
                throw new ArgumentException("Explicit common primary must be finite and positive in SI units.");
            if(primary.HasValue&&(family==DiscreteFamily.Diode||family==DiscreteFamily.Led))
                throw new ArgumentException("A nonlinear junction is not normalized by replacing its saturation current as if it were a passive primary.");
            Family=family; FrequencyHz=frequency; UsesCommonPrimary=primary.HasValue;
            var rows=new List<DiscreteFamilyComparisonRow>();
            foreach(var template in DiscretePartSelection.Models(family))
                rows.Add(new DiscreteFamilyComparisonRow(template,frequency,primary,selected));
            Rows=new ReadOnlyCollection<DiscreteFamilyComparisonRow>(rows);
            Disclaimer="ردیف‌هایی که مقدار اصلی آن‌ها از هندسه محاسبه می‌شود، برای رسیدن به مقدار مشترک تغییر داده نمی‌شوند. این جدول از پارامترهای ذخیره‌شدهٔ مدل‌های آموزشی محاسبه شده است، نه دیتاشیت سازنده. یک فرکانس نمونه، اعتبار فرکانسی، شکست، اشباع یا عمر قطعه را تعیین نمی‌کند. هیچ قطعه یا مقدار مدار با این مقایسه تغییر نمی‌کند.";
        }
        public static DiscreteFamilyComparison AtFrequency(DiscreteFamily family,double frequency,double? commonPrimary=null,string selectedDefinition=null)
        {
            return new DiscreteFamilyComparison(family,frequency,commonPrimary,selectedDefinition);
        }
    }
}
