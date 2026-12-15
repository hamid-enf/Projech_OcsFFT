using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class BreakoutTerminal
    {
        public string Pin { get; }
        public int Number { get; }
        public int Row { get; }
        public int Column { get; }
        public IsolatedPackagePoint PackageEnd { get; }
        public IsolatedPackagePoint HeaderEnd { get; }
        internal BreakoutTerminal(string pin,int number,int row,int column,IsolatedPackagePoint packageEnd,IsolatedPackagePoint headerEnd)
        {
            Pin=pin;
            Number=number;
            Row=row;
            Column=column;
            PackageEnd=packageEnd;
            HeaderEnd=headerEnd;
        }
    }

    /// <summary>A separate ideal-routing mechanical carrier; never a replacement device package.</summary>
    public sealed class DipBreakoutCarrier
    {
        public const double StandardPitch=.00254;
        public const double BoardThickness=.0016;
        public const double HeaderLength=.006;
        public const double HeaderWidth=.0005;
        public const double HeaderRadius=.0003535533905932738;
        public const int MaximumPins=136;
        public double Pitch { get; }
        public double RowSpacing { get; }
        public double Length { get; }
        public double Width { get; }
        public double BodyLift { get; }
        public IReadOnlyList<BreakoutTerminal> Terminals { get; }
        public int Columns { get; }
        public string Scope => "Educational DIP breakout carrier; one-to-one ideal terminal routing. Original package, pin names and device laws are unchanged. No copper impedance, solder, current rating, insulation qualification or manufacturer adapter is inferred.";
        private DipBreakoutCarrier(ProjectPhysicalPart part,double pitch,double rowSpacing)
        {
            if(part==null) throw new ArgumentNullException(nameof(part));
            if(part.Pins.Count<2||part.Pins.Count>MaximumPins)
                throw new ArgumentException("Carrier requires 2..136 explicit device terminals.");
            if(!double.IsFinite(pitch)||pitch<.001||pitch>.01)
                throw new ArgumentException("Carrier pitch must be an explicit supported 1..10 mm hole lattice.");
            if(!double.IsFinite(rowSpacing)||rowSpacing<2*pitch||rowSpacing>.1)
                throw new ArgumentException("Carrier row spacing must span at least two lattice pitches and remain within 100 mm.");
            double steps=rowSpacing/pitch;
            if(Math.Abs(steps-Math.Round(steps))>1e-8)
                throw new ArgumentException("Carrier row spacing must be an integral number of actual board pitches.");
            var c=part.Construction();
            if(c.Instrumented?.Connector!=null)
                throw new ArgumentException("Moving mated connector terminals require independent fixed/moving routing; automatic rigid carrier is not supported.");
            Pitch=pitch;
            RowSpacing=rowSpacing;
            Columns=(part.Pins.Count+1)/2;
            var envelope=ProjectPhysicalEnvelope.Create(part.WithoutCarrier(),new Placement(0,0,0,0));
            var ends=part.Pins.Select(pin=>c.LocalEnd(pin)).ToArray();
            BodyLift=BoardThickness*.5+.001-Math.Min(envelope.MinZ,ends.Min(p=>p.Z));
            Length=Math.Max((Columns+1)*pitch,Math.Max(envelope.MaxX-envelope.MinX,2*ends.Max(p=>Math.Abs(p.X)))+.003);
            Width=Math.Max(rowSpacing+.002,Math.Max(envelope.MaxY-envelope.MinY,2*ends.Max(p=>Math.Abs(p.Y)))+.003);
            if(Length>.5||Width>.5||BodyLift>.5)
                throw new ArgumentException("Carrier assembly exceeds the existing half-metre mechanical budget.");
            var pins=new List<BreakoutTerminal>();
            for(int i=0;i<part.Pins.Count;i++)
            {
                int row=i<Columns?0:1;
                int column=row==0?i:part.Pins.Count-1-i;
                double x=(column-(Columns-1)*.5)*pitch;
                double y=(row==0?-1:1)*rowSpacing*.5;
                var original=ends[i];
                pins.Add(new BreakoutTerminal(part.Pins[i],i+1,row,column,
                    new IsolatedPackagePoint(original.X,original.Y,original.Z+BodyLift),
                    new IsolatedPackagePoint(x,y,-HeaderLength)));
            }
            Terminals=pins.AsReadOnly();
        }
        public static DipBreakoutCarrier Create(ProjectPhysicalPart part,double pitch=StandardPitch,double rowSpacing=4*StandardPitch)
        {
            return new DipBreakoutCarrier(part,pitch,rowSpacing);
        }
        public BreakoutTerminal Terminal(string pin)
        {
            return Terminals.SingleOrDefault(p=>p.Pin==pin)??throw new ArgumentException("Unknown actual carrier terminal: "+pin);
        }
        public string PinMap()
        {
            var text=new StringBuilder(Scope+"\nDIP number,device terminal,row,column,header x (m),header y (m)\n");
            foreach(var pin in Terminals)
                text.Append(pin.Number.ToString(CultureInfo.InvariantCulture)).Append(',').Append(pin.Pin).Append(',')
                    .Append(pin.Row.ToString(CultureInfo.InvariantCulture)).Append(',').Append(pin.Column.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(pin.HeaderEnd.X.ToString("G17",CultureInfo.InvariantCulture)).Append(',')
                    .Append(pin.HeaderEnd.Y.ToString("G17",CultureInfo.InvariantCulture)).AppendLine();
            return text.ToString();
        }
        public void RequireCompatible(ProjectPhysicalPart part)
        {
            if(part==null||!part.Pins.SequenceEqual(Terminals.Select(p=>p.Pin),StringComparer.Ordinal))
                throw new ArgumentException("Carrier must preserve exact ordered device pin identity; no first-two-pin or positional remapping fallback.");
            var expected=Create(part.WithoutCarrier(),Pitch,RowSpacing);
            if(Length!=expected.Length||Width!=expected.Width||BodyLift!=expected.BodyLift||
                Terminals.Where((terminal,index)=>terminal.PackageEnd.X!=expected.Terminals[index].PackageEnd.X||
                    terminal.PackageEnd.Y!=expected.Terminals[index].PackageEnd.Y||
                    terminal.PackageEnd.Z!=expected.Terminals[index].PackageEnd.Z).Any())
                throw new ArgumentException("Carrier belongs to different original package geometry; regenerate it explicitly for this construction.");
        }
    }
}
