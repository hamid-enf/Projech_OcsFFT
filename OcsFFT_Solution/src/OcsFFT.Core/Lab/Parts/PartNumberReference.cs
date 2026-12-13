using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public enum PartEvidenceKind { SecondaryCadLibrary, ManufacturerDatasheet, ManufacturerModel }

    public sealed class PartEvidenceSource
    {
        public string Id { get; }
        public string Publisher { get; }
        public PartEvidenceKind Kind { get; }
        public string Url { get; }
        public string Revision { get; }
        public string Sha256 { get; }
        public string License { get; }
        public string LicenseUrl { get; }
        public string RetrievedUtc { get; }
        internal PartEvidenceSource(string id,string publisher,PartEvidenceKind kind,string url,string revision,string hash,string license,string licenseUrl,string date)
        {
            Id=id;
            Publisher=publisher;
            Kind=kind;
            Url=url;
            Revision=revision;
            Sha256=hash;
            License=license;
            LicenseUrl=licenseUrl;
            RetrievedUtc=date;
        }
    }

    public sealed class PartCadPad
    {
        public string Number { get; }
        public double Xmm { get; }
        public double Ymm { get; }
        public double WidthMm { get; }
        public double HeightMm { get; }
        internal PartCadPad(string number,double x,double y,double width,double height)
        {
            Number=number;
            Xmm=x;
            Ymm=y;
            WidthMm=width;
            HeightMm=height;
        }
    }

    public sealed class PartCadLine
    {
        public double X1mm { get; }
        public double Y1mm { get; }
        public double X2mm { get; }
        public double Y2mm { get; }
        public double WidthMm { get; }
        public int Layer { get; }
        internal PartCadLine(double x1,double y1,double x2,double y2,double width,int layer)
        {
            X1mm=x1;
            Y1mm=y1;
            X2mm=x2;
            Y2mm=y2;
            WidthMm=width;
            Layer=layer;
        }
    }

    public sealed class PartCadCircle
    {
        public double Xmm { get; }
        public double Ymm { get; }
        public double RadiusMm { get; }
        public double WidthMm { get; }
        public int Layer { get; }
        internal PartCadCircle(double x,double y,double radius,double width,int layer)
        {
            Xmm=x;
            Ymm=y;
            RadiusMm=radius;
            WidthMm=width;
            Layer=layer;
        }
    }

    public sealed class PartCadSymbolPin
    {
        public string Signal { get; }
        public double Xmm { get; }
        public double Ymm { get; }
        public int RotationDegrees { get; }
        internal PartCadSymbolPin(string signal,double x,double y,int rotation)
        {
            Signal=signal;
            Xmm=x;
            Ymm=y;
            RotationDegrees=rotation;
        }
    }

    public sealed class PartCadConnection
    {
        public string Pad { get; }
        public string Gate { get; }
        public string Signal { get; }
        internal PartCadConnection(string pad,string gate,string signal)
        {
            Pad=pad;
            Gate=gate;
            Signal=signal;
        }
    }

    public sealed class PartCadGate
    {
        public string Name { get; }
        public string Symbol { get; }
        public double Xmm { get; }
        public double Ymm { get; }
        public IReadOnlyList<PartCadLine> Lines { get; }
        public IReadOnlyList<PartCadSymbolPin> Pins { get; }
        internal PartCadGate(string name,string symbol,double x,double y,List<PartCadLine> lines,List<PartCadSymbolPin> pins)
        {
            Name=name;
            Symbol=symbol;
            Xmm=x;
            Ymm=y;
            Lines=Array.AsReadOnly(lines.ToArray());
            Pins=Array.AsReadOnly(pins.ToArray());
        }
    }

    /// <summary>Reference identity and extracted CAD facts, deliberately not a
    /// two-terminal PartTemplate or an implied supported electrical model.</summary>
    public sealed class PartNumberReference
    {
        public string Manufacturer { get; }
        public string PartNumber { get; }
        public string Family { get; }
        public string Package { get; }
        public PartEvidenceSource Source { get; }
        public string SourceLocator { get; }
        public string IdentityBasis { get; }
        public string Notes { get; }
        public IReadOnlyList<PartCadPad> Pads { get; }
        public IReadOnlyList<PartCadConnection> Connections { get; }
        public IReadOnlyList<PartCadLine> PackageLines { get; }
        public IReadOnlyList<PartCadCircle> PackageCircles { get; }
        public IReadOnlyList<PartCadGate> Gates { get; }
        public bool CanPlaceInSolver { get { return false; } }
        public bool ManufacturerIdentityVerified { get { return false; } }
        public bool ManufacturerElectricalDataVerified { get { return false; } }
        public bool ManufacturerMechanicalEnvelopeVerified { get { return false; } }
        public double? BodyHeightMm { get { return null; } }
        public string IdentityKey { get { return Manufacturer+"|"+PartNumber; } }
        internal PartNumberReference(string manufacturer,string number,string family,string package,PartEvidenceSource source,string locator,
            string identityBasis,string notes,List<PartCadPad> pads,List<PartCadConnection> connections,
            List<PartCadLine> lines,List<PartCadCircle> circles,List<PartCadGate> gates)
        {
            Manufacturer=manufacturer;
            PartNumber=number;
            Family=family;
            Package=package;
            Source=source;
            SourceLocator=locator;
            IdentityBasis=identityBasis;
            Notes=notes;
            Pads=Array.AsReadOnly(pads.ToArray());
            Connections=Array.AsReadOnly(connections.ToArray());
            PackageLines=Array.AsReadOnly(lines.ToArray());
            PackageCircles=Array.AsReadOnly(circles.ToArray());
            Gates=Array.AsReadOnly(gates.ToArray());
        }
        public PartCadConnection ConnectionAt(string pad)
        {
            foreach(var connection in Connections)
                if(string.Equals(connection.Pad,pad,StringComparison.Ordinal)) return connection;
            return null;
        }
        public PartCadPad Pad(string number)
        {
            foreach(var pad in Pads) if(string.Equals(pad.Number,number,StringComparison.Ordinal)) return pad;
            return null;
        }
        public override string ToString()
        {
            return Manufacturer+" · "+PartNumber+" · "+Package+" [REFERENCE ONLY]";
        }
    }
}
