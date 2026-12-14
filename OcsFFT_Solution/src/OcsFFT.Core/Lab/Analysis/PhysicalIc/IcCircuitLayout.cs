using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitGlyph
    {
        public IcCircuitElement Element { get; }
        public IsolatedPackagePoint Start { get; }
        public IsolatedPackagePoint Finish { get; }
        public IsolatedPackagePoint Center { get; }
        public double Length { get; }
        internal IcCircuitGlyph(IcCircuitElement element,IsolatedPackagePoint start,IsolatedPackagePoint finish,IsolatedPackagePoint center)
        {
            Element=element;
            Start=start;
            Finish=finish;
            Center=center;
            double dx=finish.X-start.X,dy=finish.Y-start.Y,dz=finish.Z-start.Z;
            Length=Math.Sqrt(dx*dx+dy*dy+dz*dz);
        }
    }
    public sealed class IcCircuitLayout
    {
        public IReadOnlyList<IcCircuitGlyph> Glyphs { get; }
        public IReadOnlyDictionary<string,IsolatedPackagePoint> PinLocations { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public IcCircuitLayout(IcCircuitGraph circuit,AssemblyAnalogEnvelope package)
        {
            if(circuit==null||package==null) throw new ArgumentNullException();
            package.RequirePins(circuit.Pins);
            Length=package.Length;
            Width=package.Width;
            Height=package.Height;
            var locations=package.Pins.ToDictionary(p=>p.Id,p=>new IsolatedPackagePoint(p.Anchor.X*.76,p.Anchor.Y*.76,Height*.03),StringComparer.Ordinal);
            var elements=circuit.Elements.OrderBy(p=>p.Kind).ThenBy(p=>p.Id,StringComparer.Ordinal).ToArray();
            int columns=(int)Math.Ceiling(Math.Sqrt(elements.Length*Length/Width));
            columns=Math.Max(1,columns);
            int rows=(int)Math.Ceiling(elements.Length/(double)columns);
            var glyphs=new List<IcCircuitGlyph>();
            for(int index=0;index<elements.Length;index++)
            {
                int column=index%columns,row=index/columns;
                double x=Length*.58*((column+.5)/columns-.5);
                double y=Width*.54*((row+.5)/rows-.5);
                double z=Height*(.1+.015*(index%3));
                glyphs.Add(new IcCircuitGlyph(elements[index],locations[elements[index].From],locations[elements[index].To],new IsolatedPackagePoint(x,y,z)));
            }
            Glyphs=glyphs.AsReadOnly();
            PinLocations=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IsolatedPackagePoint>(locations);
        }
    }
}
