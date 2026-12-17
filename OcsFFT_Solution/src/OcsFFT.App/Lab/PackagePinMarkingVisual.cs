using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>
    /// Cosmetic, package-local pin identification. The displayed sequence and
    /// aliases come only from the package's existing ordered terminal contract;
    /// this renderer never remaps connectivity or infers a vendor pinout.
    /// </summary>
    internal static class PackagePinMarkingVisual
    {
        private readonly struct PinMark
        {
            public readonly string Name;
            public readonly int Number;
            public readonly double X;
            public readonly double Y;
            public PinMark(string name,int number,double x,double y)
            {
                Name=name??string.Empty;
                Number=number;
                X=x;
                Y=y;
            }
        }

        public static void Add(Model3DGroup group,AssemblyAnalogEnvelope package)
        {
            if(package==null) throw new ArgumentNullException(nameof(package));
            Add(group,package.Length,package.Width,package.Height,
                package.Pins.Select((pin,index)=>new PinMark(pin.Id,index+1,pin.Anchor.X,pin.Anchor.Y)));
        }

        public static void Add(Model3DGroup group,InstrumentedPackage package)
        {
            if(package==null) throw new ArgumentNullException(nameof(package));
            Add(group,package.Length,package.Width,package.Height,
                package.Pins.Select(pin=>new PinMark(pin.Id,pin.Number,pin.X,pin.Y)));
        }

        public static void Add(Model3DGroup group,IsolatedFamilyPackage package)
        {
            if(package==null) throw new ArgumentNullException(nameof(package));
            Add(group,package.Length,package.Width,package.Height,
                package.Pins.Select(pin=>new PinMark(pin.Id,pin.Number,pin.BodyAnchor.X,pin.BodyAnchor.Y)));
        }

        internal static string ShortName(string name)
        {
            if(string.IsNullOrWhiteSpace(name)) return string.Empty;
            switch(name)
            {
                case "coil+": return "C+";
                case "coil-": return "C-";
                case "RESETN": return "RST";
                case "THRESH": return "THR";
                case "DISCH": return "DIS";
                case "SCLK": return "SCK";
                case "SEROUT": return "SO";
                case "COLLECTOR": return "COL";
                case "EMITTER": return "EM";
                case "VOUT": return "VO";
                case "VIN": return "VI";
                case "ENABLE": return "EN";
                case "TRIGGER": return "TRIG";
                case "OUTPUT": return "OUT";
                case "INPUT": return "IN";
                case "anode": return "A";
                case "cathode": return "K";
                case "positive": return "+";
                case "negative": return "-";
                case "pos": return "+";
                case "neg": return "-";
                case "base": return "B";
                case "collector": return "C";
                case "emitter": return "E";
                case "gate": return "G";
                case "source": return "S";
                case "drain": return "D";
                default: return name.Length<=4?name:name.Substring(0,3);
            }
        }

        private static void Add(Model3DGroup group,double length,double width,double height,
            IEnumerable<PinMark> source)
        {
            if(group==null) throw new ArgumentNullException(nameof(group));
            var pins=source?.ToArray()??throw new ArgumentNullException(nameof(source));
            if(pins.Length<2) return;

            // Detect which package faces actually carry the leads. DIP pins are
            // on the long ±Y faces, while many sensors/connectors leave through
            // the ±X end faces. Inline parts have one row centred on the face.
            int yEdge=pins.Count(pin=>Math.Abs(pin.Y)>=width*.44);
            int xEdge=pins.Count(pin=>Math.Abs(pin.X)>=length*.44);
            bool rowsY=yEdge>=Math.Max(2,(int)Math.Ceiling(pins.Length*.6));
            bool rowsX=!rowsY&&xEdge>=Math.Max(2,(int)Math.Ceiling(pins.Length*.6));
            double xSpan=pins.Max(pin=>pin.X)-pins.Min(pin=>pin.X);
            double ySpan=pins.Max(pin=>pin.Y)-pins.Min(pin=>pin.Y);
            double minPitch=double.PositiveInfinity;
            for(int i=0;i<pins.Length;i++)
                for(int j=0;j<i;j++)
                {
                    double dx=pins[i].X-pins[j].X,dy=pins[i].Y-pins[j].Y;
                    double distance=Math.Sqrt(dx*dx+dy*dy);
                    if(distance>1e-8) minPitch=Math.Min(minPitch,distance);
                }
            if(!double.IsFinite(minPitch)) minPitch=Math.Min(length,width)*.4;
            double labelWidth=Math.Clamp(minPitch*.78,.00062,.00205);
            double labelHeight=Math.Clamp(Math.Min(labelWidth*.30,Math.Min(width*.085,.00055)),.00022,.00055);
            double top=height*.5+Math.Max(.000035,Math.Min(.00007,height*.012));

            foreach(var pin in pins)
            {
                double x,y;
                if(rowsY)
                {
                    x=pin.X;
                    y=Math.Sign(pin.Y)*width*.36;
                }
                else if(rowsX)
                {
                    x=Math.Sign(pin.X)*length*.34;
                    y=pin.Y;
                }
                else if(xSpan>=ySpan)
                {
                    x=pin.X;
                    // Keep the printed legend opposite the generic educational
                    // line commonly printed along the positive-Y package edge.
                    y=-width*.34;
                }
                else
                {
                    x=-length*.34;
                    y=pin.Y;
                }

                string text=pin.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string alias=ShortName(pin.Name);
                if(!string.IsNullOrWhiteSpace(alias)
                    &&!string.Equals(alias,text,StringComparison.Ordinal))
                    text+=":"+alias;
                BreakoutCarrierVisual.AddLabel(group,text,x,y,top,labelWidth,labelHeight);
            }
        }
    }
}
