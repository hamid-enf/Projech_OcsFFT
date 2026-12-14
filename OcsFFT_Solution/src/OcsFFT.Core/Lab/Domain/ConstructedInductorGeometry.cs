using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class ConstructedInductorGeometry
    {
        public const double PrintedSectorRadians=.4;
        public ConstructedInductorModel Model { get; }
        public PartFootprint Footprint { get; }
        public IReadOnlyList<WindingPoint> Winding { get; }
        public IReadOnlyList<WindingPoint> FirstTermination { get; }
        public IReadOnlyList<WindingPoint> SecondTermination { get; }
        public double DrawnWindingLength => Length(Winding);
        public double DrawnTerminationLength => Length(FirstTermination)+Length(SecondTermination);
        public double InternalReserveLength => Model["internalLeadLength"].Typ-DrawnTerminationLength;
        public double CentreHeight => Model.IsCarrier?-Footprint.BodyHeightM*.3+Footprint.LeadDiameterM*.3+Model.Height*.5:0;
        public double Bottom => CentreHeight-Model.Height*.5;
        public double Top => CentreHeight+Model.Height*.5;
        private ConstructedInductorGeometry(ConstructedInductorModel model,PartFootprint footprint,bool check)
        {
            Model=model??throw new ArgumentNullException(nameof(model)); Footprint=footprint??throw new ArgumentNullException(nameof(footprint));
            var winding=ConductorPath(model); var shifted=new List<WindingPoint>();
            foreach(var p in winding) shifted.Add(new WindingPoint(p.X,p.Y,p.Z+CentreHeight));
            Winding=shifted.AsReadOnly();
            FirstTermination=Termination(Winding[0],-1).AsReadOnly();
            SecondTermination=Termination(Winding[Winding.Count-1],1).AsReadOnly();
            if(check) model.ValidatePackage(footprint);
        }
        public static ConstructedInductorGeometry Create(ConstructedInductorModel model,PartFootprint footprint)
        {
            return new ConstructedInductorGeometry(model,footprint,true);
        }
        internal static double MinimumLeadLength(ConstructedInductorModel model,PartFootprint footprint)
        {
            return new ConstructedInductorGeometry(model,footprint,false).DrawnTerminationLength;
        }
        public static IReadOnlyList<WindingPoint> ConductorPath(ConstructedInductorModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var path=new List<WindingPoint>();
            double radius=model["windingRadius"].Typ,length=model.AxialConductorSpan;
            if(!model.IsPrinted)
            {
                for(int i=0;i<=model.Turns*64;i++)
                {
                    double t=i/(double)(model.Turns*64),angle=2*Math.PI*model.Turns*t;
                    path.Add(new WindingPoint(radius*Math.Cos(angle),radius*Math.Sin(angle),(t-.5)*length));
                }
            }
            else
            {
                // Each layer has a nearly complete planar arc. A narrow open
                // sector carries the interlayer bridge and vertical interlayer via;
                // unlike a rendered continuous helix, these vias contribute to R.
                double sector=PrintedSectorRadians,pitch=length/model.Turns;
                for(int turn=0;turn<model.Turns;turn++)
                {
                    double z=-length*.5+turn*pitch;
                    for(int i=0;i<=64;i++)
                    {
                        double angle=sector*.5+(2*Math.PI-sector)*i/64;
                        path.Add(new WindingPoint(radius*Math.Cos(angle),radius*Math.Sin(angle),z));
                    }
                    double x=radius*Math.Cos(sector*.5),lowerY=-radius*Math.Sin(sector*.5),upperY=-lowerY;
                    // End and start vias occupy opposite sides of the open
                    // sector. The bridge lies halfway between conductor planes;
                    // putting every bridge on the next plane would short turns.
                    path.Add(new WindingPoint(x,lowerY,z+pitch*.5));
                    path.Add(new WindingPoint(x,upperY,z+pitch*.5));
                    path.Add(new WindingPoint(x,upperY,z+pitch));
                }
            }
            return Deduplicate(path).AsReadOnly();
        }
        public static double PrintedLength(ConstructedInductorModel model)
        {
            double radius=model["windingRadius"].Typ,sector=PrintedSectorRadians,pitch=model.AxialConductorSpan/model.Turns;
            double bridge=2*radius*Math.Sin(sector*.5);
            return model.Turns*((2*Math.PI-sector)*radius+bridge+pitch);
        }
        private List<WindingPoint> Termination(WindingPoint start,int sign)
        {
            double clearance=Math.Max(Model["conductorWidth"].Typ,Footprint.LeadDiameterM*.3);
            double exit=Model.Radius+clearance;
            double z=Model.IsCarrier?-Footprint.BodyHeightM*.3+Model["conductorThickness"].Typ*.5+Model["insulationThickness"].Typ:Bottom-clearance;
            var points=new List<WindingPoint> {start};
            // Exit through the cutaway winding window at the appropriate end
            // before descending outside the core/stack to the package pins.
            double exitZ=start.Z;
            points.Add(new WindingPoint(start.X,start.Y,exitZ));
            points.Add(new WindingPoint(exit,start.Y,exitZ));
            points.Add(new WindingPoint(exit,sign*clearance,z));
            points.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,z));
            points.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,-Footprint.BodyHeightM*.5));
            return Deduplicate(points);
        }
        public IReadOnlyList<WindingPoint> CoreSectionOutline(bool outer)
        {
            if(Model.IsPrinted) return Array.AsReadOnly(new WindingPoint[0]);
            double r=Model[outer?"returnOuterRadius":"returnInnerRadius"].Typ;
            var path=new List<WindingPoint>();
            if(Model.IsFrame)
            {
                path.Add(new WindingPoint(-r,-r,Bottom)); path.Add(new WindingPoint(r,-r,Bottom));
                path.Add(new WindingPoint(r,r,Bottom)); path.Add(new WindingPoint(-r,r,Bottom)); path.Add(path[0]);
            }
            else
                for(int i=0;i<=96;i++)
                {
                    double angle=2*Math.PI*i/96;
                    path.Add(new WindingPoint(r*Math.Cos(angle),r*Math.Sin(angle),Bottom));
                }
            return path.AsReadOnly();
        }
        private static List<WindingPoint> Deduplicate(IEnumerable<WindingPoint> source)
        {
            var points=new List<WindingPoint>();
            foreach(var p in source) if(points.Count==0||p.Distance(points[points.Count-1])>1e-15) points.Add(p);
            return points;
        }
        private static double Length(IReadOnlyList<WindingPoint> path)
        {
            double total=0;
            for(int i=1;i<path.Count;i++) total+=path[i].Distance(path[i-1]);
            return total;
        }
        public string DisplayConvention => "Retained conductor inventory and core cutaway; visible rectangular or cylindrical return is a mean-path approximation. Removed cutaway volume does not remove electrical magnetic material. Insulation display does not generate copper area. Carrier pins are terminals, not extra windings.";
    }
}
