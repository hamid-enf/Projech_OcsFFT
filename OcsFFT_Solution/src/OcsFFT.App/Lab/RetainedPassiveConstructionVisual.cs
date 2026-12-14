using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class RetainedPassiveConstructionVisual
    {
        private static readonly Material Copper=Paint(185,112,59);
        private static readonly Material Silver=Paint(178,190,201);
        private static readonly Material Ceramic=Paint(202,180,127);
        private static readonly Material Core=Paint(53,61,70);
        private static readonly Material Dielectric=Paint(219,201,146);
        private static readonly Material Carbon=Paint(47,53,59);
        private static readonly Material Collector=Paint(144,160,177);
        public static Model3DGroup Create(PartValue value,PartFootprint footprint,bool cutaway,double? kelvin=null)
        {
            if(value?.Passive==null||footprint==null) throw new ArgumentException("Actual retained passive and independent physical footprint required.");
            var model=value.Passive;
            var group=new Model3DGroup();
            if(!cutaway)
            {
                Envelope(group,footprint,kelvin);
                ExternalLeads(group,footprint);
                return group;
            }
            if(model.FilmRoll!=null) Film(group,FilmRollGeometry.Create(model.FilmRoll,footprint));
            else if(model.Layered!=null) Layers(group,LayeredCapacitorGeometry.Create(model.Layered,footprint));
            else if(model.Oxide!=null) Oxide(group,OxideCapacitorGeometry.Create(model.Oxide,footprint));
            else if(model.DoubleLayer!=null) DoubleLayer(group,DoubleLayerCapacitorGeometry.Create(model.DoubleLayer,footprint));
            else if(model.Winding!=null) Winding(group,WoundInductorGeometry.Create(model.Winding,footprint));
            else if(model.Construction!=null) Constructed(group,ConstructedInductorGeometry.Create(model.Construction,footprint));
            else
            {
                Envelope(group,footprint,kelvin);
                ExternalLeads(group,footprint);
                return group;
            }
            // This support is the retained package envelope, never an active
            // electrode or extra conductor in the electrical network.
            Box(group,new Point3D(0,0,-footprint.BodyHeightM*.48),footprint.BodyLengthM,footprint.BodyWidthM,footprint.BodyHeightM*.04,Paint(92,109,126));
            return group;
        }
        private static void Envelope(Model3DGroup group,PartFootprint f,double? kelvin)
        {
            var color=Color.FromRgb(79,115,137);
            if(kelvin.HasValue)
            {
                double fraction=Math.Clamp((kelvin.Value-298.15)/200,0,1);
                color=Color.FromRgb((byte)(79+fraction*150),(byte)(115-fraction*55),(byte)(137-fraction*95));
            }
            var material=PotentiometerVisual.Material(color);
            switch(f.Style)
            {
                case FootprintStyle.Axial:
                case FootprintStyle.AxialCan:
                case FootprintStyle.FerriteRod:
                case FootprintStyle.AirSolenoid:
                    var axial=new Model3DGroup();
                    EllipticCylinder(axial,f.BodyHeightM*.5,f.BodyWidthM*.5,-f.BodyLengthM*.5,f.BodyLengthM*.5,material,false);
                    axial.Transform=new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,1,0),90));
                    group.Children.Add(axial);
                    break;
                case FootprintStyle.RadialDisc:
                    var disc=new Model3DGroup();
                    EllipticCylinder(disc,f.BodyLengthM*.5,f.BodyHeightM*.5,-f.BodyWidthM*.5,f.BodyWidthM*.5,material,false);
                    disc.Transform=new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),90));
                    group.Children.Add(disc);
                    break;
                case FootprintStyle.RadialCan:
                case FootprintStyle.RadialDrum:
                case FootprintStyle.RadialFilmCylinder:
                case FootprintStyle.CoinCan:
                    EllipticCylinder(group,f.BodyLengthM*.5,f.BodyWidthM*.5,-f.BodyHeightM*.5,f.BodyHeightM*.5,material,false);
                    break;
                case FootprintStyle.SmdChipCarrier:
                case FootprintStyle.SmdCanCarrier:
                case FootprintStyle.SmdMoldedCarrier:
                case FootprintStyle.SmdShieldedCarrier:
                    double carrier=f.BodyHeightM*.12;
                    Box(group,new Point3D(0,0,-f.BodyHeightM*.5+carrier*.5),f.BodyLengthM,f.BodyWidthM,carrier,Paint(44,103,85));
                    double bodyHeight=f.BodyHeightM-carrier;
                    Box(group,new Point3D(0,0,carrier*.5),f.BodyLengthM*.82,f.BodyWidthM*.82,bodyHeight,material);
                    foreach(int sign in new[] {-1,1})
                        Box(group,new Point3D(sign*f.BodyLengthM*.42,0,-f.BodyHeightM*.5+carrier),f.BodyLengthM*.12,f.BodyWidthM*.75,Math.Min(carrier*.4,f.LeadDiameterM),Silver);
                    break;
                default:
                    // A representative declared envelope is preferable to
                    // inventing unretained internal structures for a package.
                    Box(group,new Point3D(),f.BodyLengthM,f.BodyWidthM,f.BodyHeightM,material);
                    break;
            }
        }
        private static void ExternalLeads(Model3DGroup group,PartFootprint f)
        {
            foreach(int sign in new[] {-1,1})
            {
                var anchor=new Point3D(sign*Math.Min(f.BodyLengthM*.35,f.PinPitchM*.5),0,-f.BodyHeightM*.5);
                var end=new Point3D(sign*f.PinPitchM*.5,0,0);
                PhysicalAssemblyVisual.AddRod(group,anchor,end,f.LeadDiameterM*.5,Silver);
            }
        }
        private static void Film(Model3DGroup group,FilmRollGeometry g)
        {
            Ribbon(g.FirstFoil,Silver);
            Ribbon(g.SecondFoil,Copper);
            Ribbon(g.FirstDielectric,Dielectric);
            Ribbon(g.SecondDielectric,Dielectric);
            Path(group,g.FirstTab,g.Footprint.LeadDiameterM*.2,Silver);
            Path(group,g.SecondTab,g.Footprint.LeadDiameterM*.2,Copper);
            void Ribbon(IReadOnlyList<FilmRollSection> sections,Material material)
            {
                var mesh=new MeshGeometry3D();
                for(int index=1;index<sections.Count;index++)
                {
                    var a=sections[index-1];
                    var b=sections[index];
                    if(FilmRollGeometry.IsCutawayAngle((a.Angle+b.Angle)*.5)) continue;
                    Point3D P(FilmRollSection s,bool outer,double axial) => Point(g.SurfacePoint(s,outer,axial));
                    double half=g.Width*.5;
                    Quad(mesh,P(a,false,-half),P(b,false,-half),P(b,false,half),P(a,false,half));
                    Quad(mesh,P(a,true,-half),P(a,true,half),P(b,true,half),P(b,true,-half));
                    Quad(mesh,P(a,false,-half),P(a,true,-half),P(b,true,-half),P(b,false,-half));
                    Quad(mesh,P(a,false,half),P(b,false,half),P(b,true,half),P(a,true,half));
                }
                Add(group,mesh,material);
            }
        }
        private static void Layers(Model3DGroup group,LayeredCapacitorGeometry g)
        {
            foreach(var layer in g.Layers)
            {
                var material=layer.IsElectrode?(layer.FirstTerminal?Silver:Copper):Ceramic;
                var mesh=new MeshGeometry3D();
                if(g.Model.IsDisc)
                {
                    for(int segment=0;segment<64;segment++)
                    {
                        double a=2*Math.PI*segment/64,b=2*Math.PI*(segment+1)/64;
                        if(FilmRollGeometry.IsCutawayAngle((a+b)*.5)) continue;
                        var al=Point(g.EdgePoint(a,layer.Low));
                        var bl=Point(g.EdgePoint(b,layer.Low));
                        var ah=Point(g.EdgePoint(a,layer.High));
                        var bh=Point(g.EdgePoint(b,layer.High));
                        Quad(mesh,al,bl,bh,ah);
                        Quad(mesh,Point(g.ToPackage(0,layer.Low,0)),bl,al,Point(g.ToPackage(0,layer.Low,0)));
                        Quad(mesh,Point(g.ToPackage(0,layer.High,0)),ah,bh,Point(g.ToPackage(0,layer.High,0)));
                    }
                }
                else
                {
                    Point3D P(double x,double stack,double width) => Point(g.ToPackage(x,stack,width));
                    double l=g.HalfLength,w=g.HalfWidth;
                    var a=P(-l,layer.Low,-w);
                    var b=P(l,layer.Low,-w);
                    var c=P(l,layer.High,-w);
                    var d=P(-l,layer.High,-w);
                    var e=P(-l,layer.Low,w);
                    var f=P(l,layer.Low,w);
                    var h=P(-l,layer.High,w);
                    var k=P(l,layer.High,w);
                    Solid(mesh,a,b,c,d,e,f,k,h);
                }
                Add(group,mesh,material);
            }
            Path(group,g.TerminalPath(true),g.Footprint.LeadDiameterM*.3,Silver);
            Path(group,g.TerminalPath(false),g.Footprint.LeadDiameterM*.3,Copper);
        }
        private static void Oxide(Model3DGroup group,OxideCapacitorGeometry g)
        {
            if(g.Model.IsPellet)
            {
                Box(group,new Point3D(0,0,g.CentreHeight),g.Model["pelletLength"].Typ,g.Model["pelletWidth"].Typ,g.Model["pelletHeight"].Typ,Paint(97,106,119));
                double thickness=g.Model["oxideThickness"].Typ;
                Box(group,new Point3D(0,0,g.CentreHeight+g.Height*.5+thickness*.5),g.Model["pelletLength"].Typ,g.Model["pelletWidth"].Typ,thickness,Dielectric);
            }
            else
            {
                Foil(g.AnodeSpiral,Silver);
                Foil(g.ReturnSpiral,Copper);
            }
            Path(group,g.TerminalPath(true),g.Footprint.LeadDiameterM*.3,Silver);
            Path(group,g.TerminalPath(false),g.Footprint.LeadDiameterM*.3,Copper);
            void Foil(IReadOnlyList<WindingPoint> points,Material material)
            {
                var mesh=new MeshGeometry3D();
                double half=g.Model["activeWidth"].Typ*.5;
                for(int i=1;i<points.Count;i++)
                {
                    var a=points[i-1];
                    var b=points[i];
                    double angle=Math.Atan2(a.Y,a.X);
                    if(FilmRollGeometry.IsCutawayAngle(angle)) continue;
                    Quad(mesh,Point(g.ToPackage(a.X,a.Y,-half)),Point(g.ToPackage(b.X,b.Y,-half)),Point(g.ToPackage(b.X,b.Y,half)),Point(g.ToPackage(a.X,a.Y,half)));
                }
                Add(group,mesh,material);
            }
        }
        private static void DoubleLayer(Model3DGroup group,DoubleLayerCapacitorGeometry g)
        {
            for(int cell=0;cell<g.Model.CellCount;cell++)
            {
                Sheet(g.PositiveSpiral,cell,Silver);
                Sheet(g.NegativeSpiral,cell,Copper);
                Path(group,g.CellContact(cell,true),g.Footprint.LeadDiameterM*.25,Silver);
                Path(group,g.CellContact(cell,false),g.Footprint.LeadDiameterM*.25,Copper);
            }
            Path(group,g.ModuleSeriesLink(),g.Footprint.LeadDiameterM*.3,Collector);
            Path(group,g.ExternalTerminal(true),g.Footprint.LeadDiameterM*.4,Silver);
            Path(group,g.ExternalTerminal(false),g.Footprint.LeadDiameterM*.4,Copper);
            void Sheet(IReadOnlyList<WindingPoint> points,int cell,Material metal)
            {
                var collector=new MeshGeometry3D();
                var carbon=new MeshGeometry3D();
                double half=g.Model["activeWidth"].Typ*.5;
                double coating=g.Model["carbonThickness"].Typ;
                for(int i=1;i<points.Count;i++)
                {
                    var a=points[i-1];
                    var b=points[i];
                    if(FilmRollGeometry.IsCutawayAngle(Math.Atan2(a.Y,a.X))) continue;
                    var al=Point(g.ToPackage(cell,a.X,a.Y,-half));
                    var bl=Point(g.ToPackage(cell,b.X,b.Y,-half));
                    var ah=Point(g.ToPackage(cell,a.X,a.Y,half));
                    var bh=Point(g.ToPackage(cell,b.X,b.Y,half));
                    Quad(collector,al,bl,bh,ah);
                    double ra=Math.Sqrt(a.X*a.X+a.Y*a.Y),rb=Math.Sqrt(b.X*b.X+b.Y*b.Y);
                    double sa=1+coating/ra,sb=1+coating/rb;
                    Quad(carbon,Point(g.ToPackage(cell,a.X*sa,a.Y*sa,-half)),Point(g.ToPackage(cell,b.X*sb,b.Y*sb,-half)),Point(g.ToPackage(cell,b.X*sb,b.Y*sb,half)),Point(g.ToPackage(cell,a.X*sa,a.Y*sa,half)));
                }
                Add(group,collector,metal);
                Add(group,carbon,Carbon);
            }
        }
        private static void Winding(Model3DGroup group,WoundInductorGeometry g)
        {
            Path(group,g.Winding,g.Model["conductorDiameter"].Typ*.5,Copper);
            Path(group,g.FirstTermination,g.Footprint.LeadDiameterM*.5,Silver);
            Path(group,g.SecondTermination,g.Footprint.LeadDiameterM*.5,Silver);
            if(g.Model.Law!=WoundInductorKind.LongAirSolenoid)
            {
                var model=g.Model;
                double inner=model.IsToroid?model["coreInnerRadius"].Typ:0;
                double outer=model["coreOuterRadius"].Typ;
                double half=model["coreHeight"].Typ*.5;
                var mesh=new MeshGeometry3D();
                Point3D P(double radius,double angle,double axial)
                {
                    double x=radius*Math.Cos(angle),y=radius*Math.Sin(angle);
                    return model.IsToroid||model.IsVertical?new Point3D(x,y,axial):new Point3D(axial,x,y);
                }
                for(int i=0;i<64;i++)
                {
                    double a=2*Math.PI*i/64,b=2*Math.PI*(i+1)/64;
                    if(FilmRollGeometry.IsCutawayAngle((a+b)*.5)) continue;
                    Quad(mesh,P(outer,a,-half),P(outer,b,-half),P(outer,b,half),P(outer,a,half));
                    Quad(mesh,P(inner,b,-half),P(inner,a,-half),P(inner,a,half),P(inner,b,half));
                    Quad(mesh,P(inner,a,half),P(outer,a,half),P(outer,b,half),P(inner,b,half));
                    Quad(mesh,P(inner,b,-half),P(outer,b,-half),P(outer,a,-half),P(inner,a,-half));
                }
                Add(group,mesh,Core);
            }
        }
        private static void Constructed(Model3DGroup group,ConstructedInductorGeometry g)
        {
            Path(group,g.Winding,g.Model["conductorThickness"].Typ*.5,Copper);
            Path(group,g.FirstTermination,g.Footprint.LeadDiameterM*.5,Silver);
            Path(group,g.SecondTermination,g.Footprint.LeadDiameterM*.5,Silver);
            if(!g.Model.IsPrinted)
            {
                var outer=g.CoreSectionOutline(true);
                var inner=g.CoreSectionOutline(false);
                var mesh=new MeshGeometry3D();
                int count=Math.Min(outer.Count,inner.Count);
                for(int i=1;i<count;i++)
                {
                    var a=outer[i-1];
                    var b=outer[i];
                    var c=inner[i];
                    var d=inner[i-1];
                    var ah=new Point3D(a.X,a.Y,g.Top);
                    var bh=new Point3D(b.X,b.Y,g.Top);
                    var ch=new Point3D(c.X,c.Y,g.Top);
                    var dh=new Point3D(d.X,d.Y,g.Top);
                    Quad(mesh,Point(a),Point(b),bh,ah);
                    Quad(mesh,Point(d),dh,ch,Point(c));
                    Quad(mesh,ah,bh,ch,dh);
                    Quad(mesh,Point(a),Point(d),Point(c),Point(b));
                }
                Add(group,mesh,Core);
            }
        }
        private static void EllipticCylinder(Model3DGroup group,double rx,double ry,double low,double high,Material material,bool cutaway)
        {
            var mesh=new MeshGeometry3D();
            for(int i=0;i<48;i++)
            {
                double a=2*Math.PI*i/48,b=2*Math.PI*(i+1)/48;
                if(cutaway&&FilmRollGeometry.IsCutawayAngle((a+b)*.5)) continue;
                var al=new Point3D(rx*Math.Cos(a),ry*Math.Sin(a),low);
                var bl=new Point3D(rx*Math.Cos(b),ry*Math.Sin(b),low);
                var ah=new Point3D(al.X,al.Y,high);
                var bh=new Point3D(bl.X,bl.Y,high);
                Quad(mesh,al,bl,bh,ah);
                Quad(mesh,new Point3D(0,0,low),bl,al,new Point3D(0,0,low));
                Quad(mesh,new Point3D(0,0,high),ah,bh,new Point3D(0,0,high));
            }
            Add(group,mesh,material);
        }
        private static void Path(Model3DGroup group,IReadOnlyList<WindingPoint> points,double radius,Material material)
        {
            if(points==null) throw new ArgumentNullException(nameof(points));
            for(int index=1;index<points.Count;index++)
                if(points[index].Distance(points[index-1])>1e-15)
                    PhysicalAssemblyVisual.AddRod(group,Point(points[index-1]),Point(points[index]),radius,material);
        }
        private static Point3D Point(WindingPoint point) => new Point3D(point.X,point.Y,point.Z);
        private static Material Paint(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Box(Model3DGroup group,Point3D centre,double length,double width,double height,Material material)
        {
            PotentiometerVisual.Add(group,PotentiometerVisual.Box(centre.X,centre.Y,centre.Z,length,width,height),material);
        }
        private static void Add(Model3DGroup group,MeshGeometry3D mesh,Material material)
        {
            if(mesh.Positions.Count>0) PotentiometerVisual.Add(group,mesh,material);
        }
        private static void Quad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            int start=mesh.Positions.Count;
            mesh.Positions.Add(a);
            mesh.Positions.Add(b);
            mesh.Positions.Add(c);
            mesh.Positions.Add(d);
            foreach(int index in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(start+index);
        }
        private static void Solid(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d,Point3D e,Point3D f,Point3D g,Point3D h)
        {
            Quad(mesh,a,b,c,d);
            Quad(mesh,e,h,g,f);
            Quad(mesh,a,e,f,b);
            Quad(mesh,d,c,g,h);
            Quad(mesh,a,d,h,e);
            Quad(mesh,b,f,g,c);
        }
    }
}
