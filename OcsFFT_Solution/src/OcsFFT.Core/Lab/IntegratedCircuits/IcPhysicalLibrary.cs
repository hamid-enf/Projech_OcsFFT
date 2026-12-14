using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public enum IcPackageStyle { Dip,Soic,Sot,To220,To252,Sot223,Tssop,Qfn,Other }
    public sealed class IcDimension
    {
        public double MinimumMetres { get; }
        public double NominalMetres { get; }
        public double MaximumMetres { get; }
        public IcDimension(double minimum,double nominal,double maximum)
        {
            foreach(double value in new[] {minimum,nominal,maximum}) IcGuard.Finite(value);
            if(minimum<=0||minimum>nominal||nominal>maximum||maximum>.3) throw new ArgumentException("Positive ordered physical dimension bounds in metres required.");
            MinimumMetres=minimum;
            NominalMetres=nominal;
            MaximumMetres=maximum;
        }
    }
    public sealed class IcPhysicalPin
    {
        public string Number { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double EndX { get; }
        public double EndY { get; }
        public double EndZ { get; }
        public IcDimension Width { get; }
        public IcDimension Thickness { get; }
        public bool IsExposedPad { get; }
        public IcPhysicalPin(string number,double x,double y,double z,double endX,double endY,double endZ,IcDimension width,IcDimension thickness,bool exposedPad)
        {
            IcGuard.Text(number,32,false);
            foreach(double value in new[] {x,y,z,endX,endY,endZ})
            {
                IcGuard.Finite(value);
                if(Math.Abs(value)>.3) throw new ArgumentException("Package-local physical coordinates exceed retained library support.");
            }
            if(width==null||thickness==null) throw new ArgumentException("Actual independent pin cross-section dimensions required.");
            if(exposedPad&&(x!=endX||y!=endY||z!=endZ)) throw new ArgumentException("Exposed pad is a local surface, not a hidden projecting lead segment.");
            Number=number;
            X=x;
            Y=y;
            Z=z;
            EndX=endX;
            EndY=endY;
            EndZ=endZ;
            Width=width??throw new ArgumentNullException(nameof(width));
            Thickness=thickness??throw new ArgumentNullException(nameof(thickness));
            IsExposedPad=exposedPad;
        }
    }
    public sealed class IcPackageGeometry
    {
        public string Id { get; }
        public string ManufacturerPackageCode { get; }
        public IcPackageStyle Style { get; }
        public IcDimension Length { get; }
        public IcDimension Width { get; }
        public IcDimension Height { get; }
        public IcDimension Pitch { get; }
        public IReadOnlyList<IcPhysicalPin> Pins { get; }
        public string Orientation { get; }
        public string PinOneNumber { get; }
        public string Material { get; }
        public string CadUrl { get; }
        public IcEvidenceState State { get; }
        public IcCitation Citation { get; }
        public IcPackageGeometry(string id,string manufacturerPackageCode,IcPackageStyle style,IcDimension length,IcDimension width,IcDimension height,IcDimension pitch,IEnumerable<IcPhysicalPin> pins,string pinOne,string orientation,string material,string cadUrl,IcEvidenceState state,IcCitation citation)
        {
            IcGuard.Id(id);
            IcGuard.Text(manufacturerPackageCode,200,false);
            IcGuard.Text(pinOne,32,false);
            IcGuard.Text(orientation,1000,false);
            IcGuard.Text(material,500,false);
            IcGuard.Enum(style);
            IcGuard.Enum(state);
            if(cadUrl!=null) IcGuard.Https(cadUrl);
            if(state!=IcEvidenceState.Estimated&&state!=IcEvidenceState.ManufacturerVerified) throw new ArgumentException("Physical geometry must be explicitly estimated or verified, never an unknown shape with guessed dimensions.");
            if(state==IcEvidenceState.ManufacturerVerified&&citation==null) throw new ArgumentException("Verified physical geometry requires original package drawing evidence.");
            var inventory=IcGuard.Inventory(pins,256,p=>p.Number);
            if(inventory.Length<2||!inventory.Any(p=>p.Number==pinOne&&!p.IsExposedPad)) throw new ArgumentException("Complete distinct package leads and actual pin-one identity required.");
            Id=id;
            ManufacturerPackageCode=manufacturerPackageCode;
            Style=style;
            Length=length??throw new ArgumentNullException(nameof(length));
            Width=width??throw new ArgumentNullException(nameof(width));
            Height=height??throw new ArgumentNullException(nameof(height));
            Pitch=pitch;
            Pins=Array.AsReadOnly(inventory);
            PinOneNumber=pinOne;
            Orientation=orientation;
            Material=material;
            CadUrl=cadUrl;
            State=state;
            Citation=citation;
        }
    }
    public sealed class IcPinFunction
    {
        public string Number { get; }
        public string Name { get; }
        public string Function { get; }
        public string ModelTerminal { get; }
        public bool NoConnect { get; }
        public IcPinFunction(string number,string name,string function,string terminal,bool noConnect)
        {
            IcGuard.Text(number,32,false);
            IcGuard.Text(name,160,false);
            IcGuard.Text(function,1500,false);
            if(terminal!=null) IcGuard.Id(terminal);
            if(noConnect&&terminal!=null) throw new ArgumentException("An explicit no-connect pin cannot be silently attached to a model terminal.");
            Number=number;
            Name=name;
            Function=function;
            ModelTerminal=terminal;
            NoConnect=noConnect;
        }
    }
    public sealed class IcPinout
    {
        public string Id { get; }
        public string GeometryId { get; }
        public string OrderingCode { get; }
        public IcEvidenceState State { get; }
        public IcCitation Citation { get; }
        public IReadOnlyList<IcPinFunction> Pins { get; }
        public IcPinout(string id,string geometryId,string orderingCode,IcEvidenceState state,IcCitation citation,IEnumerable<IcPinFunction> pins)
        {
            IcGuard.Id(id);
            IcGuard.Id(geometryId);
            IcGuard.Text(orderingCode,160,false);
            IcGuard.Enum(state);
            if(state!=IcEvidenceState.Estimated&&state!=IcEvidenceState.ManufacturerVerified) throw new ArgumentException("A concrete pinout needs explicit estimated or verified pin-function data.");
            if(state==IcEvidenceState.ManufacturerVerified&&citation==null) throw new ArgumentException("Verified pinout needs original package-specific pin function evidence.");
            var inventory=IcGuard.Inventory(pins,256,p=>p.Number);
            if(inventory.Length<2) throw new ArgumentException("At least two independently numbered pins required.");
            Id=id;
            GeometryId=geometryId;
            OrderingCode=orderingCode;
            State=state;
            Citation=citation;
            Pins=Array.AsReadOnly(inventory);
        }
        public void RequireGeometry(IcPackageGeometry geometry)
        {
            if(geometry==null||geometry.Id!=GeometryId||!Pins.Select(p=>p.Number).OrderBy(p=>p,StringComparer.Ordinal).SequenceEqual(geometry.Pins.Select(p=>p.Number).OrderBy(p=>p,StringComparer.Ordinal)))
                throw new ArgumentException("Package-specific pin function inventory must exactly match independent numbered geometry, including pads and no-connects.");
        }
        public void RequireTerminals(IEnumerable<string> modelPins)
        {
            var expected=modelPins?.ToArray()??throw new ArgumentNullException(nameof(modelPins));
            if(expected.Length==0||expected.Distinct(StringComparer.Ordinal).Count()!=expected.Length) throw new ArgumentException("Distinct explicit constitutive model terminal inventory required.");
            var actual=Pins.Where(p=>p.ModelTerminal!=null).Select(p=>p.ModelTerminal).Distinct(StringComparer.Ordinal).OrderBy(p=>p,StringComparer.Ordinal);
            if(!actual.SequenceEqual(expected.OrderBy(p=>p,StringComparer.Ordinal))) throw new ArgumentException("Every model terminal requires explicit package-pin mapping; undocumented package pins cannot be treated as supply or ground.");
        }
    }
}
