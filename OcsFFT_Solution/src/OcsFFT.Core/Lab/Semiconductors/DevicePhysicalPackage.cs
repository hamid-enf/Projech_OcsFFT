using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public enum DeviceBodyStyle { RoundedThroughHole, PowerTab, SurfaceMount }
    public enum DeviceBodyMaterial { MoldedPolymer, Ceramic }
    public readonly struct DevicePhysicalPoint
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public DevicePhysicalPoint(double x,double y,double z)
        {
            DeviceRules.Range(x,"physical x",-.5,.5);
            DeviceRules.Range(y,"physical y",-.5,.5);
            DeviceRules.Range(z,"physical z",-.5,.5);
            X=x;
            Y=y;
            Z=z;
        }
        public double Distance(DevicePhysicalPoint other)
        {
            double x=X-other.X,y=Y-other.Y,z=Z-other.Z;
            return Math.Sqrt(x*x+y*y+z*z);
        }
    }
    public sealed class DevicePhysicalPin
    {
        public string Label { get; }
        public int TerminalIndex { get; }
        public DevicePhysicalPoint Anchor { get; }
        public DevicePhysicalPoint End { get; }
        public double WidthMetres { get; }
        public double ThicknessMetres { get; }
        public DevicePhysicalPin(string label,int terminalIndex,DevicePhysicalPoint anchor,DevicePhysicalPoint end,double widthMetres,double thicknessMetres)
        {
            DeviceRules.Id(label);
            if(terminalIndex<0||terminalIndex>2) throw new ArgumentException("Pin needs an explicit model terminal index.");
            DeviceRules.Range(widthMetres,"pin width",.00001,.02);
            DeviceRules.Range(thicknessMetres,"pin thickness",.00001,.01);
            if(anchor.Distance(end)<widthMetres*.5) throw new ArgumentException("Exposed pin geometry is degenerate.");
            Label=label;
            TerminalIndex=terminalIndex;
            Anchor=anchor;
            End=end;
            WidthMetres=widthMetres;
            ThicknessMetres=thicknessMetres;
        }
    }
    public sealed class DevicePhysicalPackage
    {
        public string Id { get; }
        public DeviceBodyStyle Style { get; }
        public DeviceBodyMaterial Material { get; }
        public double WidthMetres { get; }
        public double DepthMetres { get; }
        public double HeightMetres { get; }
        public double TabWidthMetres { get; }
        public double TabHeightMetres { get; }
        public double TabThicknessMetres { get; }
        public int? TabTerminalIndex { get; }
        public IReadOnlyList<DevicePhysicalPin> Pins { get; }
        public Provenance Provenance { get; }
        public DevicePhysicalPackage(string id,DeviceBodyStyle style,DeviceBodyMaterial material,double widthMetres,double depthMetres,double heightMetres,
            double tabWidthMetres,double tabHeightMetres,double tabThicknessMetres,int? tabTerminalIndex,IEnumerable<DevicePhysicalPin> pins,Provenance provenance)
        {
            DeviceRules.Id(id);
            DeviceRules.Named(style);
            DeviceRules.Named(material);
            DeviceRules.Range(widthMetres,"body width",.001,.2);
            DeviceRules.Range(depthMetres,"body depth",.0005,.1);
            DeviceRules.Range(heightMetres,"body height",.0005,.2);
            DeviceRules.Range(tabWidthMetres,"tab width",0,.2);
            DeviceRules.Range(tabHeightMetres,"tab height",0,.2);
            DeviceRules.Range(tabThicknessMetres,"tab thickness",0,.02);
            if(tabTerminalIndex.HasValue&&(tabTerminalIndex<0||tabTerminalIndex>2)) throw new ArgumentException("Tab binding must be explicitly isolated or an existing terminal.");
            if(style==DeviceBodyStyle.PowerTab)
            {
                if(tabWidthMetres<=0||tabHeightMetres<=0||tabThicknessMetres<=0) throw new ArgumentException("Power package needs explicit tab geometry.");
            }
            else if(tabWidthMetres!=0||tabHeightMetres!=0||tabThicknessMetres!=0||tabTerminalIndex.HasValue)
                throw new ArgumentException("Non-tab package cannot silently carry a hidden electrical/heatsink tab.");
            var list=pins?.ToList()??throw new ArgumentNullException(nameof(pins));
            if(list.Count!=3||list.Any(p=>p==null)||list.Select(p=>p.TerminalIndex).Distinct().Count()!=3||list.Select(p=>p.Label).Distinct().Count()!=3)
                throw new ArgumentException("Exactly three separately identified physical pins with a complete terminal permutation required.");
            foreach(var pin in list)
            {
                if(Math.Abs(pin.Anchor.X)>widthMetres*.5+pin.WidthMetres||Math.Abs(pin.Anchor.Y)>depthMetres*.5+pin.ThicknessMetres||Math.Abs(pin.Anchor.Z)>heightMetres*.5+pin.WidthMetres)
                    throw new ArgumentException("Pin anchor does not fit the independently supplied body.");
            }
            for(int i=0;i<list.Count;i++)
                for(int j=0;j<i;j++)
                    if(list[i].End.Distance(list[j].End)<(list[i].WidthMetres+list[j].WidthMetres)*.5)
                        throw new ArgumentException("Physical terminal endpoints collide.");
            Id=id;
            Style=style;
            Material=material;
            WidthMetres=widthMetres;
            DepthMetres=depthMetres;
            HeightMetres=heightMetres;
            TabWidthMetres=tabWidthMetres;
            TabHeightMetres=tabHeightMetres;
            TabThicknessMetres=tabThicknessMetres;
            TabTerminalIndex=tabTerminalIndex;
            Pins=list.AsReadOnly();
            Provenance=provenance??throw new ArgumentNullException(nameof(provenance));
        }
        public string Describe(DeviceDefinition model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var text=new StringBuilder("INDEPENDENT EDUCATIONAL PHYSICAL PACKAGE\n");
            text.Append(Id).Append("; ").Append(Style).Append("; ").AppendLine(Material.ToString());
            text.AppendLine(Provenance.ToString());
            foreach(var pin in Pins)
                text.Append(pin.Label).Append(" -> ").Append(model.TerminalNames[pin.TerminalIndex]).AppendLine("; explicit front-view coordinate binding");
            text.Append("Tab: ").AppendLine(TabTerminalIndex.HasValue?model.TerminalNames[TabTerminalIndex.Value]:"electrically isolated / absent as declared by package style");
            text.AppendLine("No manufacturer outline or ordering-code association. Body material is a rendering category, not density, thermal impedance or dielectric strength. Tab geometry does not create a heatsink model. No semiconductor die/junction animation is claimed.");
            return text.ToString();
        }
        public static DevicePhysicalPackage Educational(DeviceBodyStyle style)
        {
            DeviceRules.Named(style);
            double width=style==DeviceBodyStyle.PowerTab?.012:style==DeviceBodyStyle.SurfaceMount?.006:.005;
            double depth=style==DeviceBodyStyle.PowerTab?.004:style==DeviceBodyStyle.SurfaceMount?.003:.004;
            double height=style==DeviceBodyStyle.PowerTab?.009:style==DeviceBodyStyle.SurfaceMount?.0015:.005;
            // Grid-aligned leads: the educational through-hole pin pitch is
            // the breadboard's own 2.54 mm lattice, so a 3-pin package spans
            // exactly two hole pitches and seats directly in axis-aligned
            // holes. (The reported "MOSFET arrives at 45 degrees / gets a
            // DIP carrier" defect: the old width*.3 pitch — 3.6 mm for a
            // power tab — matched only a diagonal hole pair, which the
            // lattice filter then refused, forcing the breakout fallback.)
            double pitch=.00254;
            var pins=new List<DevicePhysicalPin>();
            for(int i=0;i<3;i++)
            {
                double x=(i-1)*pitch;
                var anchor=new DevicePhysicalPoint(x,0,-height*.5);
                var end=style==DeviceBodyStyle.SurfaceMount?new DevicePhysicalPoint(x,-depth,-height*.5):new DevicePhysicalPoint(x,0,-height*.5-.009);
                pins.Add(new DevicePhysicalPin("pin-"+(i+1),i,anchor,end,.0005,.00025));
            }
            bool tab=style==DeviceBodyStyle.PowerTab;
            return new DevicePhysicalPackage("educational.body."+style.ToString().ToLowerInvariant(),style,DeviceBodyMaterial.MoldedPolymer,
                width,depth,height,tab?width*.85:0,tab?height*.7:0,tab?.001:0,tab?(int?)0:null,pins,
                new Provenance(SourceKind.UserDefined,"Explicit unsourced educational external geometry; no standardized package/part-number pinout claim"));
        }
    }
}
