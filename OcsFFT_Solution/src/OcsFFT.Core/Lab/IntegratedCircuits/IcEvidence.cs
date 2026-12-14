using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public enum IcCategory { LinearRegulator,SwitchingRegulator,GeneralPurpose }
    public enum IcEvidenceState { Unknown,ManufacturerVerified,Estimated,NotApplicable }
    public enum IcLifecycle { Unknown,Active,Nrnd,Obsolete,Discontinued }
    public enum IcModelLevel { Functional,Behavioral,ManufacturerDevice }
    public enum IcComponentType { IntegratedCircuit,AssembledModule }
    public sealed class IcDocument
    {
        public string Id { get; }
        public string Manufacturer { get; }
        public string Url { get; }
        public string Number { get; }
        public string Revision { get; }
        public string PublishedDate { get; }
        public string RetrievedDate { get; }
        public IcEvidenceState State { get; }
        public IcDocument(string id,string manufacturer,string url,string number,string revision,string publishedDate,string retrievedDate,IcEvidenceState state)
        {
            IcGuard.Id(id);
            IcGuard.Text(manufacturer,200,false);
            IcGuard.Https(url);
            IcGuard.Text(number,200,true);
            IcGuard.Text(revision,200,true);
            IcGuard.Date(publishedDate,true);
            IcGuard.Date(retrievedDate,true);
            IcGuard.Enum(state);
            if(state==IcEvidenceState.NotApplicable) throw new ArgumentException("A retained source document cannot be not applicable.");
            if(state==IcEvidenceState.ManufacturerVerified&&(string.IsNullOrWhiteSpace(number)||string.IsNullOrWhiteSpace(revision)||string.IsNullOrWhiteSpace(retrievedDate)))
                throw new ArgumentException("Verified document requires exact document number, revision/date identifier and actual retrieval date.");
            if(state==IcEvidenceState.ManufacturerVerified&&!IcCandidateCatalog.IsManufacturerHost(manufacturer,url)) throw new ArgumentException("Verified source must use the retained original manufacturer domain, not a retailer or similarly named vendor.");
            Id=id;
            Manufacturer=manufacturer;
            Url=url;
            Number=number;
            Revision=revision;
            PublishedDate=publishedDate;
            RetrievedDate=retrievedDate;
            State=state;
        }
    }
    public sealed class IcCitation
    {
        public string DocumentId { get; }
        public string Pages { get; }
        public string TableOrFigure { get; }
        public string Conditions { get; }
        public IcCitation(string documentId,string pages,string tableOrFigure,string conditions)
        {
            IcGuard.Id(documentId);
            IcGuard.Text(pages,300,false);
            IcGuard.Text(tableOrFigure,600,false);
            IcGuard.Text(conditions,4000,false);
            DocumentId=documentId;
            Pages=pages;
            TableOrFigure=tableOrFigure;
            Conditions=conditions;
        }
    }
    public sealed class IcSpecification
    {
        public string Key { get; }
        public string Unit { get; }
        public double? Minimum { get; }
        public double? Typical { get; }
        public double? Maximum { get; }
        public IcEvidenceState State { get; }
        public string Explanation { get; }
        public IcCitation Citation { get; }
        public string Variant { get; }
        public IcSpecification(string key,string unit,double? minimum,double? typical,double? maximum,IcEvidenceState state,string explanation,IcCitation citation,string variant="all")
        {
            IcGuard.Id(key);
            IcGuard.Text(unit,80,false);
            IcGuard.Text(variant,200,false);
            IcGuard.Text(explanation,2000,false);
            IcGuard.Enum(state);
            foreach(double? value in new[] {minimum,typical,maximum})
                if(value.HasValue&&!double.IsFinite(value.Value)) throw new ArgumentException("Finite quoted specifications required; absent is null, never NaN.");
            if(minimum>maximum||minimum>typical||typical>maximum) throw new ArgumentException("Quoted min/typ/max ordering must be preserved, never silently repaired.");
            bool numeric=minimum.HasValue||typical.HasValue||maximum.HasValue;
            if((state==IcEvidenceState.Unknown||state==IcEvidenceState.NotApplicable)&&numeric) throw new ArgumentException("Unknown/not-applicable values cannot carry guessed numeric specifications.");
            if((state==IcEvidenceState.ManufacturerVerified||state==IcEvidenceState.Estimated)&&!numeric) throw new ArgumentException("A numeric specification must actually contain a quoted value.");
            if((state==IcEvidenceState.ManufacturerVerified||state==IcEvidenceState.NotApplicable)&&citation==null) throw new ArgumentException("Verified/not-applicable specification requires original pages/table/test conditions; absence cannot be hidden behind an unsupported applicability label.");
            Key=key;
            Unit=unit;
            Minimum=minimum;
            Typical=typical;
            Maximum=maximum;
            State=state;
            Explanation=explanation;
            Citation=citation;
            Variant=variant;
        }
        public double RequireQuotedLimit(bool upper)
        {
            if(State!=IcEvidenceState.ManufacturerVerified) throw new ArgumentException("A verified limit is required, not an estimate or typical value.");
            return (upper?Maximum:Minimum)??throw new ArgumentException("The requested original limit is unavailable; typical must not replace it.");
        }
    }
    public sealed class IcCurvePoint
    {
        public double Abscissa { get; }
        public double? Minimum { get; }
        public double? Typical { get; }
        public double? Maximum { get; }
        public IcCurvePoint(double x,double? minimum,double? typical,double? maximum)
        {
            IcGuard.Finite(x);
            foreach(var value in new[] {minimum,typical,maximum}) if(value.HasValue) IcGuard.Finite(value.Value);
            if(!minimum.HasValue&&!typical.HasValue&&!maximum.HasValue||minimum>maximum||minimum>typical||typical>maximum) throw new ArgumentException("Nonempty independently quoted curve sample with ordered bounds required.");
            Abscissa=x;
            Minimum=minimum;
            Typical=typical;
            Maximum=maximum;
        }
    }
    public sealed class IcCurve
    {
        public string Key { get; }
        public string XUnit { get; }
        public string YUnit { get; }
        public IcEvidenceState State { get; }
        public IcCitation Citation { get; }
        public IReadOnlyList<IcCurvePoint> Points { get; }
        public IcCurve(string key,string xUnit,string yUnit,IcEvidenceState state,IcCitation citation,IEnumerable<IcCurvePoint> points)
        {
            IcGuard.Id(key);
            IcGuard.Text(xUnit,80,false);
            IcGuard.Text(yUnit,80,false);
            IcGuard.Enum(state);
            var values=IcGuard.Inventory(points,2048,p=>p.Abscissa.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            if(values.Length<2||values.Zip(values.Skip(1),(a,b)=>b.Abscissa<=a.Abscissa).Any(v=>v)) throw new ArgumentException("At least two strictly ordered curve abscissae required; duplicate or implicit interpolation is refused.");
            if(state!=IcEvidenceState.ManufacturerVerified&&state!=IcEvidenceState.Estimated) throw new ArgumentException("Retained sampled curve is either explicitly estimated or manufacturer verified.");
            if(state==IcEvidenceState.ManufacturerVerified&&citation==null) throw new ArgumentException("Manufacturer curve needs exact original figure and test conditions.");
            Key=key;
            XUnit=xUnit;
            YUnit=yUnit;
            State=state;
            Citation=citation;
            Points=Array.AsReadOnly(values);
        }
    }
    internal static class IcGuard
    {
        public static void Id(string text)
        {
            Text(text,160,false);
            if(text.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='.'&&c!='_'&&c!='-')) throw new ArgumentException("Bounded stable ASCII component identity required.");
        }
        public static void Text(string text,int maximum,bool empty)
        {
            if(text==null||text.Length>maximum||!empty&&string.IsNullOrWhiteSpace(text)||text.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\t')) throw new ArgumentException("Bounded explicit human-readable text required.");
        }
        public static void Https(string text)
        {
            Text(text,2000,false);
            if(!Uri.TryCreate(text,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!string.IsNullOrEmpty(uri.UserInfo)||!string.IsNullOrEmpty(uri.Fragment)) throw new ArgumentException("Absolute HTTPS source URL without credentials or fragment required.");
        }
        public static void Date(string text,bool empty)
        {
            Text(text,10,empty);
            if(text.Length>0&&!DateTime.TryParseExact(text,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _)) throw new ArgumentException("Exact ISO calendar date required; missing dates remain empty.");
        }
        public static void Enum<T>(T value) where T:struct,System.Enum
        {
            if(!System.Enum.IsDefined(value)) throw new ArgumentException("Unknown enum token is not a supported library state.");
        }
        public static void Finite(double value)
        {
            if(!double.IsFinite(value)) throw new ArgumentException("Finite explicit value required.");
        }
        public static T[] Inventory<T>(IEnumerable<T> items,int maximum,Func<T,string> key) where T:class
        {
            var values=items?.Take(maximum+1).ToArray()??throw new ArgumentNullException(nameof(items));
            if(values.Length>maximum||values.Any(v=>v==null)||values.Select(key).Distinct(StringComparer.Ordinal).Count()!=values.Length) throw new ArgumentException("Bounded distinct complete inventory required.");
            return values;
        }
    }
}
