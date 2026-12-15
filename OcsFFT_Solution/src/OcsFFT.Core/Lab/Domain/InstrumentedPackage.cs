using System;
using System.Collections.Generic;
using System.Linq;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class InstrumentedPin
    {
        public string Id { get; }
        public int Number { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double EndX { get; }
        public double EndY { get; }
        public double EndZ { get; }
        public InstrumentedPin(string id,int number,double x,double y,double z,double endX,double endY,double endZ)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>40||number<1||number>64) throw new ArgumentException("Explicit named and numbered physical terminal required.");
            foreach(double coordinate in new[] {x,y,z,endX,endY,endZ}) Range(coordinate,-.5,.5,"Pin coordinate in metres");
            double length=Math.Sqrt(Math.Pow(endX-x,2)+Math.Pow(endY-y,2)+Math.Pow(endZ-z,2));
            if(length<1e-5||length>.2) throw new ArgumentException("Nondegenerate physical exposed lead required.");
            Id=id;
            Number=number;
            X=x;
            Y=y;
            Z=z;
            EndX=endX;
            EndY=endY;
            EndZ=endZ;
        }
    }
    public sealed class InstrumentedPackage
    {
        public string Id { get; }
        public InstrumentedFamily Family { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public double LeadDiameter { get; }
        public double WindowDiameter { get; }
        public double MovingClearance { get; }
        public string BodyMaterial { get; }
        public string LeadMaterial { get; }
        public Provenance Evidence { get; }
        public IReadOnlyList<InstrumentedPin> Pins { get; }
        public InstrumentedPackage(string id,InstrumentedFamily family,double length,double width,double height,double leadDiameter,double windowDiameter,double movingClearance,string bodyMaterial,string leadMaterial,IEnumerable<InstrumentedPin> pins,Provenance evidence)
        {
            InstrumentedIdentity.StableId(family);
            if(string.IsNullOrWhiteSpace(id)||id.Length>120||string.IsNullOrWhiteSpace(bodyMaterial)||bodyMaterial.Length>200||string.IsNullOrWhiteSpace(leadMaterial)||leadMaterial.Length>200||string.IsNullOrWhiteSpace(evidence?.Reference)) throw new ArgumentException("Independent attributed body and lead construction required.");
            Range(length,1e-4,.2,"Body length");
            Range(width,1e-4,.2,"Body width");
            Range(height,1e-4,.2,"Body height");
            Range(leadDiameter,1e-5,Math.Min(length,width)*.4,"Lead diameter");
            Range(windowDiameter,0,Math.Min(length,width),"Optical window diameter");
            Range(movingClearance,0,.2,"Moving half clearance");
            if(family!=InstrumentedFamily.MatedConnector&&movingClearance!=0) throw new ArgumentException("Only mated connector has a moving half.");
            if(family==InstrumentedFamily.Photodiode?windowDiameter<=0:windowDiameter!=0) throw new ArgumentException("Optical window belongs exclusively to the photodiode construction.");
            var list=Bounded(pins,32,nameof(pins));
            if(list.Any(p=>p==null)||list.Select(p=>p.Number).Distinct().Count()!=list.Length||!list.Select(p=>p.Id).SequenceEqual(PinContract(family,list.Length))) throw new ArgumentException("Complete ordered independent physical/electrical pin contract required.");
            foreach(var pin in list)
            {
                if(Math.Abs(pin.X)>length*.5+1e-9||Math.Abs(pin.Y)>width*.5+1e-9||Math.Abs(pin.Z)>height*.5+1e-9) throw new ArgumentException("Pin body anchor lies outside independent body dimensions.");
                bool surface=Math.Abs(Math.Abs(pin.X)-length*.5)<1e-9||Math.Abs(Math.Abs(pin.Y)-width*.5)<1e-9||Math.Abs(Math.Abs(pin.Z)-height*.5)<1e-9;
                if(!surface) throw new ArgumentException("Physical lead must start on body surface.");
                bool outward=Math.Abs(Math.Abs(pin.X)-length*.5)<1e-9&&Math.Sign(pin.X)*(pin.EndX-pin.X)>0
                    ||Math.Abs(Math.Abs(pin.Y)-width*.5)<1e-9&&Math.Sign(pin.Y)*(pin.EndY-pin.Y)>0
                    ||Math.Abs(Math.Abs(pin.Z)-height*.5)<1e-9&&Math.Sign(pin.Z)*(pin.EndZ-pin.Z)>0;
                if(!outward) throw new ArgumentException("Straight exposed lead must leave the body through its anchor face, not cross the package interior.");
                if(family==InstrumentedFamily.NtcThermistor)
                {
                    double ellipsoid=4*pin.X*pin.X/(length*length)+4*pin.Y*pin.Y/(width*width)+4*pin.Z*pin.Z/(height*height);
                    if(Math.Abs(ellipsoid-1)>1e-6) throw new ArgumentException("NTC lead anchor must also lie on the independent ellipsoidal bead surface.");
                }
            }
            for(int i=0;i<list.Length;i++)
                for(int j=0;j<i;j++)
                {
                    double separation=Math.Sqrt(Math.Pow(list[i].EndX-list[j].EndX,2)+Math.Pow(list[i].EndY-list[j].EndY,2)+Math.Pow(list[i].EndZ-list[j].EndZ,2));
                    if(separation<leadDiameter) throw new ArgumentException("Distinct exposed physical terminals overlap.");
                }
            Id=id;
            Family=family;
            Length=length;
            Width=width;
            Height=height;
            LeadDiameter=leadDiameter;
            WindowDiameter=windowDiameter;
            MovingClearance=movingClearance;
            BodyMaterial=bodyMaterial;
            LeadMaterial=leadMaterial;
            Pins=Array.AsReadOnly(list);
            Evidence=evidence;
        }
        public double MaximumSpan
        {
            get
            {
                double span=Math.Max(Length+MovingClearance,Math.Max(Width,Height));
                foreach(var pin in Pins)
                    span=Math.Max(span,2*Math.Max(Math.Abs(pin.EndX)+MovingClearance,Math.Max(Math.Abs(pin.EndY),Math.Abs(pin.EndZ))));
                return span+LeadDiameter;
            }
        }
        public void RequireConnectorFit(MatedConnectorConstruction connector)
        {
            if(Family!=InstrumentedFamily.MatedConnector||connector==null||Pins.Count!=connector.Paths.Count*2) throw new ArgumentException("Each independently modeled connector path requires both exposed terminals.");
            if(MovingClearance<connector.Inputs["fullEngagement"]||Length<2*connector.Inputs["fullEngagement"]) throw new ArgumentException("Body and free moving-half clearance must contain full connector travel.");
            for(int i=0;i<connector.Paths.Count;i++)
                if(connector.Paths[i].Id!="P"+(i+1)) throw new ArgumentException("Connector path order must map explicitly to physical Pn.A/Pn.B terminal pairs.");
        }
        public static IReadOnlyList<string> PinContract(InstrumentedFamily family,int requestedCount=0)
        {
            string[] values=family switch {
                InstrumentedFamily.NtcThermistor or InstrumentedFamily.PlatinumRtd=>new[] {"1","2"},
                InstrumentedFamily.Photodiode=>new[] {"A","K"},
                InstrumentedFamily.HallVoltageSensor=>new[] {"VCC","GND","OUT"},
                InstrumentedFamily.LinearRegulator=>new[] {"IN","GND","OUT"},
                InstrumentedFamily.SynchronousBuck=>new[] {"VIN","GND","VOUT","EN"},
                InstrumentedFamily.InstrumentationAmplifier=>new[] {"IN+","IN-","V-","RG1","RG2","REF","OUT","V+"},
                InstrumentedFamily.HighSpeedAmplifier=>new[] {"IN+","IN-","V-","OUT","V+"},
                InstrumentedFamily.MatedConnector when requestedCount>=2&&requestedCount<=32&&requestedCount%2==0=>Enumerable.Range(1,requestedCount/2).SelectMany(i=>new[] {"P"+i+".A","P"+i+".B"}).ToArray(),
                _=>throw new ArgumentException("Unsupported physical terminal inventory.")
            };
            return Array.AsReadOnly(values);
        }
        public static InstrumentedPackage Educational(InstrumentedFamily family,int connectorPaths=3)
        {
            var source=new Provenance(SourceKind.UserDefined,"Educational independent representative package/pinout; not manufacturer CAD or a manufacturer part");
            if(family==InstrumentedFamily.MatedConnector&&(connectorPaths<1||connectorPaths>16))
                throw new ArgumentException("Connector requires 1..16 explicit physical paths.",nameof(connectorPaths));
            var names=PinContract(family,family==InstrumentedFamily.MatedConnector?connectorPaths*2:0);
            bool connector=family==InstrumentedFamily.MatedConnector;
            bool buck=family==InstrumentedFamily.SynchronousBuck;
            double l=connector?.024:buck?.025:family==InstrumentedFamily.LinearRegulator?.01:.008;
            double w=connector?Math.Max(.008,connectorPaths*.003):buck?.016:.006;
            double h=connector?.008:buck?.008:.003;
            var pins=new List<InstrumentedPin>();
            for(int i=0;i<names.Count;i++)
            {
                double x,y;
                if(connector)
                {
                    x=i%2==0?-l*.5:l*.5;
                    y=((i/2+.5)/connectorPaths-.5)*w*.8;
                }
                else
                {
                    int left=(names.Count+1)/2;
                    bool onLeft=i<left;
                    int local=onLeft?i:i-left,count=onLeft?left:names.Count-left;
                    x=onLeft?-l*.5:l*.5;
                    y=((local+.5)/count-.5)*w*.8;
                }
                pins.Add(new InstrumentedPin(names[i],i+1,x,y,0,x+Math.Sign(x)*.004,y,0));
            }
            string material=family==InstrumentedFamily.NtcThermistor?"Assumed epoxy over ceramic bead":family==InstrumentedFamily.PlatinumRtd?"Assumed ceramic over platinum film":connector?"Assumed insulating polymer":buck?"Assumed exposed FR4 module with representative power stage":"Assumed moulded epoxy";
            return new InstrumentedPackage(InstrumentedIdentity.StableId(family)+".package",family,l,w,h,.0004,family==InstrumentedFamily.Photodiode?.003:0,connector?.008:0,material,"Assumed tin-plated copper alloy",pins,source);
        }
    }
}
