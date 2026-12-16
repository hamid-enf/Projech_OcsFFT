using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class RetainedJunctionConstructionVisual
    {
        private static Material Paint(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        public static Model3DGroup Create(AssemblyComponent component,PartFootprint footprint,PhysicalAssemblySnapshot accepted,bool cutaway,string definition=null)
        {
            if(component?.Infrastructure==null||footprint==null||!component.Infrastructure.Branches.Any(b=>b.JunctionLaw!=null))
                throw new ArgumentException("Independent actual retained junction and declared package required.");
            var group=new Model3DGroup();
            var metal=Paint(170,182,193);
            var dark=Paint(43,48,57);
            var band=Paint(208,207,189);
            double length=footprint.BodyLengthM,width=footprint.BodyWidthM,height=footprint.BodyHeightM;
            bool radial=footprint.Style==FootprintStyle.LedRadial||footprint.Style==FootprintStyle.RgbLedRadial||footprint.Style==FootprintStyle.PhotodiodeWindow;
            if(radial)
            {
                bool optical=component.Infrastructure.Branches.Any(b=>b.JunctionLaw.Optics!=null);
                var lens=optical?Paint(37,46,61):Paint(117,43,43);
                if(footprint.Style==FootprintStyle.RgbLedRadial) lens=Paint(170,182,189);
                if(cutaway)
                {
                    Cylinder(group,0,0,-height*.45,length*.5,width*.5,height*.1,lens);
                    Cylinder(group,0,0,-height*.1,length*.5,width*.5,height*.6,Transparent(85,105,126,65),true);
                }
                else Cylinder(group,0,0,0,length*.5,width*.5,height,lens);
                Cylinder(group,0,0,-height*.48,length*.55,width*.55,height*.05,dark);
                if(optical)
                {
                    var law=component.Infrastructure.Branches.First(b=>b.JunctionLaw.Optics!=null).JunctionLaw;
                    double radius=law.Optics.Model.ApertureRadiusMetres;
                    Cylinder(group,0,0,height*.503,radius,radius,height*.005,Paint(56,83,111));
                    if(cutaway) OpticalRays(group,law.Optics.Model,height,radius);
                }
            }
            else if(footprint.Style==FootprintStyle.Axial||footprint.Style==FootprintStyle.AxialCan)
            {
                // Shared body-only CAD with the ordinary library renderer;
                // accepted electrical state does not change the package shape.
                string asset=definition!=null&&DiscreteLibraryProfiles.Find(definition)?.BodyFinish=="glass"?"axial-glass-diode":"axial-diode";
                group.Children.Add(PackageAssetLibrary.Create(asset,length,width,height));
            }
            else
            {
                Box(group,new Point3D(),length,width,cutaway?height*.3:height,dark);
                Box(group,new Point3D(length*.32,0,height*.505),length*.12,width,height*.01,band);
            }
            int index=0;
            foreach(var lead in component.Infrastructure.PhysicalLeads)
            {
                var end=component.LocalEnd(lead.Pin);
                Point3D anchor;
                if(radial) anchor=new Point3D(Math.Clamp(end.X,-length*.4,length*.4),Math.Clamp(end.Y,-width*.4,width*.4),-height*.4);
                else anchor=new Point3D(end.X<0?-length*.5:length*.5,Math.Clamp(end.Y,-width*.35,width*.35),0);
                var endpoint=new Point3D(end.X,end.Y,end.Z);
                if((endpoint-anchor).Length>1e-9) Rod(group,anchor,endpoint,lead.Radius,metal);
                if(cutaway)
                {
                    double x=(index-(component.PinIds.Count-1)*.5)*length*.12;
                    var internalAnchor=new Point3D(x,0,-height*.12);
                    Rod(group,anchor,internalAnchor,Math.Min(lead.Radius*.35,height*.03),metal);
                }
                index++;
            }
            if(cutaway&&accepted?.HasIntervalReceipt==true)
            {
                // These bars are deliberately exterior state indicators, not
                // invented die dimensions, depletion widths or carrier density.
                int branchIndex=0;
                foreach(var branch in component.Infrastructure.Branches.Where(b=>b.JunctionLaw!=null))
                {
                    double current=Read(accepted,component,branch,"current",0);
                    double amplitude=Math.Abs(current);
                    double level=Math.Clamp(Math.Log10(1+amplitude/1e-6)/6,0,1);
                    Color color=branch.Id=="green"?Color.FromRgb(65,196,99):branch.Id=="blue"?Color.FromRgb(68,118,237):Color.FromRgb(220,86,68);
                    var material=PotentiometerVisual.Material(color);
                    double y=width*.7+branchIndex*width*.2;
                    double bar=length*(.1+.8*level);
                    Box(group,new Point3D((bar-length)*.5,y,0),bar,width*.1,height*.06,material);
                    if(current<0) Box(group,new Point3D(-length*.55,y,0),length*.06,width*.16,height*.08,Paint(78,160,229));
                    if(branch.JunctionLaw.PinLaw!=null)
                    {
                        double charge=Read(accepted,component,branch,"carrier-charge",0);
                        double fraction=Math.Clamp(charge/branch.JunctionLaw.Dynamics.Pin.MaximumCharge.Typ,0,1);
                        double fill=length*fraction;
                        if(fill>1e-12) Box(group,new Point3D((fill-length)*.5,y+width*.1,height*.12),fill,width*.08,height*.05,Paint(211,170,66));
                    }
                    branchIndex++;
                }
            }
            return group;
        }
        private static double Read(PhysicalAssemblySnapshot accepted,AssemblyComponent component,InfrastructureBranch branch,string key,double initial)
        {
            if(accepted==null||!accepted.HasIntervalReceipt) return initial;
            return accepted.Observations.TryGetValue(component.Id+"."+branch.Id+"."+key,out var value)?value.Value:throw new ArgumentException("Accepted junction display state is incomplete.");
        }
        private static void OpticalRays(Model3DGroup group,PhotodiodeIlluminationModel optical,double height,double radius)
        {
            double theta=optical.IncidenceAngle.Typ,phi=optical.AzimuthAngle.Typ;
            var direction=new Vector3D(Math.Sin(theta)*Math.Cos(phi),Math.Sin(theta)*Math.Sin(phi),Math.Cos(theta));
            var light=Paint(221,192,86);
            if(optical.FrontProjection<=0) return;
            for(int index=0;index<5;index++)
            {
                double angle=index*2*Math.PI/5;
                var target=new Point3D(radius*.55*Math.Cos(angle),radius*.55*Math.Sin(angle),height*.51);
                var source=target+direction*height*.8;
                Rod(group,source,target,Math.Min(radius*.02,.00008),light);
            }
        }
        private static Material Transparent(byte r,byte g,byte b,byte a)
        {
            return new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(a,r,g,b)));
        }
        private static void Box(Model3DGroup group,Point3D centre,double x,double y,double z,Material material)
        {
            PotentiometerVisual.Add(group,PotentiometerVisual.Box(centre.X,centre.Y,centre.Z,x,y,z),material);
        }
        private static void Rod(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            var axis=end-start;
            if(axis.Length<1e-12) return;
            axis.Normalize();
            var reference=Math.Abs(axis.Z)<.9?new Vector3D(0,0,1):new Vector3D(0,1,0);
            var u=Vector3D.CrossProduct(axis,reference);
            u.Normalize();
            var v=Vector3D.CrossProduct(axis,u);
            var mesh=new MeshGeometry3D();
            const int count=10;
            for(int index=0;index<count;index++)
            {
                double a=index*2*Math.PI/count,b=(index+1)*2*Math.PI/count;
                var offsetA=radius*(u*Math.Cos(a)+v*Math.Sin(a));
                var offsetB=radius*(u*Math.Cos(b)+v*Math.Sin(b));
                Quad(mesh,start+offsetA,start+offsetB,end+offsetB,end+offsetA);
                Triangle(mesh,start,start+offsetB,start+offsetA);
                Triangle(mesh,end,end+offsetA,end+offsetB);
            }
            PotentiometerVisual.Add(group,mesh,material);
        }
        private static void Cylinder(Model3DGroup group,double x,double y,double z,double radiusX,double radiusY,double height,Material material,bool half=false)
        {
            var mesh=new MeshGeometry3D();
            int count=half?20:40;
            double sweep=half?Math.PI:2*Math.PI;
            Point3D At(double angle,double level) => new Point3D(x+radiusX*Math.Cos(angle),y+radiusY*Math.Sin(angle),level);
            double bottom=z-height*.5,top=z+height*.5;
            for(int index=0;index<count;index++)
            {
                double a=index*sweep/count,b=(index+1)*sweep/count;
                Quad(mesh,At(a,bottom),At(b,bottom),At(b,top),At(a,top));
                Triangle(mesh,new Point3D(x,y,top),At(a,top),At(b,top));
                Triangle(mesh,new Point3D(x,y,bottom),At(b,bottom),At(a,bottom));
            }
            if(half) Quad(mesh,At(0,bottom),At(0,top),At(Math.PI,top),At(Math.PI,bottom));
            PotentiometerVisual.Add(group,mesh,material);
        }
        private static void Quad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            Triangle(mesh,a,b,c);
            Triangle(mesh,a,c,d);
        }
        private static void Triangle(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c)
        {
            int offset=mesh.Positions.Count;
            mesh.Positions.Add(a);
            mesh.Positions.Add(b);
            mesh.Positions.Add(c);
            mesh.TriangleIndices.Add(offset);
            mesh.TriangleIndices.Add(offset+1);
            mesh.TriangleIndices.Add(offset+2);
        }
    }
}
