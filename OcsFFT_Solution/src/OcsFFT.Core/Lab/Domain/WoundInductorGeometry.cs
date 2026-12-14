using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public readonly struct WindingPoint
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public WindingPoint(double x,double y,double z) { X=x; Y=y; Z=z; }
        public double Distance(WindingPoint other)
        {
            return Math.Sqrt(Math.Pow(X-other.X,2)+Math.Pow(Y-other.Y,2)+Math.Pow(Z-other.Z,2));
        }
    }
    public sealed class WoundInductorGeometry
    {
        public const double WindingSweep=2*Math.PI-.5;
        public WoundInductorModel Model { get; }
        public PartFootprint Footprint { get; }
        public IReadOnlyList<WindingPoint> Winding { get; }
        public IReadOnlyList<WindingPoint> FirstTermination { get; }
        public IReadOnlyList<WindingPoint> SecondTermination { get; }
        public double DrawnWindingLength { get; }
        public double DrawnTerminationLength { get; }
        public double InternalReserveLength => Model["internalLeadLength"].Typ-DrawnTerminationLength;
        private WoundInductorGeometry(WoundInductorModel model,PartFootprint footprint,bool check)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            Footprint=footprint??throw new ArgumentNullException(nameof(footprint));
            model.ValidateEnvelope(footprint);
            var path=new List<WindingPoint>();
            if(!model.IsToroid)
            {
                int segments=model.Turns*48;
                for(int i=0;i<=segments;i++) path.Add(PointAt(model,i/(double)segments));
            }
            else
            {
                // Include every cross-section side/arc transition so no tube
                // chord cuts across a rectangular core corner.
                var positions=new SortedSet<double>();
                for(int i=0;i<=model.Turns*64;i++) positions.Add(i/(double)(model.Turns*64));
                double a=.5*(model["coreOuterRadius"].Typ-model["coreInnerRadius"].Typ);
                double b=.5*model["coreHeight"].Typ;
                double quarter=Math.PI*model["insulatedDiameter"].Typ*.5;
                double[] lengths={2*b,quarter,2*a,quarter,2*b,quarter,2*a,quarter};
                for(int turn=0;turn<model.Turns;turn++)
                {
                    double at=0;
                    foreach(double length in lengths)
                    {
                        for(int j=0;j<=4;j++) positions.Add((turn+(at+length*j/4)/model.CrossSectionPerimeter())/model.Turns);
                        at+=length;
                    }
                }
                foreach(double t in positions)
                {
                    var point=PointAt(model,Math.Clamp(t,0,1));
                    if(path.Count==0||path[path.Count-1].Distance(point)>1e-12) path.Add(point);
                }
            }
            Winding=path.AsReadOnly();
            var first=Termination(model,footprint,path[0],-1);
            var second=Termination(model,footprint,path[path.Count-1],1);
            FirstTermination=first.AsReadOnly();
            SecondTermination=second.AsReadOnly();
            DrawnWindingLength=Length(path);
            DrawnTerminationLength=Length(first)+Length(second);
            if(check&&InternalReserveLength< -1e-12)
                throw new ArgumentException("Internal conductor allowance is shorter than the two explicitly drawn winding-to-package termination paths.");
        }
        public static WoundInductorGeometry Create(WoundInductorModel model,PartFootprint footprint)
        {
            return new WoundInductorGeometry(model,footprint,true);
        }
        internal static double MinimumLeadLength(WoundInductorModel model,PartFootprint footprint)
        {
            return new WoundInductorGeometry(model,footprint,false).DrawnTerminationLength;
        }
        public static WindingPoint CrossSection(WoundInductorModel model,double turnFraction)
        {
            double a=.5*(model["coreOuterRadius"].Typ-model["coreInnerRadius"].Typ);
            double b=.5*model["coreHeight"].Typ;
            double c=model["insulatedDiameter"].Typ;
            double quarter=Math.PI*c*.5;
            double at=(turnFraction-Math.Floor(turnFraction))*model.CrossSectionPerimeter();
            if(at<=2*b) return new WindingPoint(a+c,0,-b+at);
            at-=2*b;
            if(at<=quarter) return Arc(a,b,c,at/c);
            at-=quarter;
            if(at<=2*a) return new WindingPoint(a-at,0,b+c);
            at-=2*a;
            if(at<=quarter) return Arc(-a,b,c,Math.PI*.5+at/c);
            at-=quarter;
            if(at<=2*b) return new WindingPoint(-a-c,0,b-at);
            at-=2*b;
            if(at<=quarter) return Arc(-a,-b,c,Math.PI+at/c);
            at-=quarter;
            if(at<=2*a) return new WindingPoint(-a+at,0,-b-c);
            at-=2*a;
            return Arc(a,-b,c,Math.PI*1.5+Math.Min(at,quarter)/c);
        }
        private static WindingPoint Arc(double x,double z,double radius,double angle)
        {
            return new WindingPoint(x+radius*Math.Cos(angle),0,z+radius*Math.Sin(angle));
        }
        public static WindingPoint PointAt(WoundInductorModel model,double t)
        {
            if(!double.IsFinite(t)||t<0||t>1) throw new ArgumentException("Winding coordinate must lie in 0 .. 1.");
            double radius=model["windingRadius"].Typ;
            if(!model.IsToroid)
            {
                double axial=(t-.5)*model["windingLength"].Typ,angle=2*Math.PI*model.Turns*t;
                return model.IsVertical?new WindingPoint(radius*Math.Cos(angle),radius*Math.Sin(angle),axial):
                    new WindingPoint(axial,radius*Math.Cos(angle),radius*Math.Sin(angle));
            }
            var cross=CrossSection(model,t*model.Turns);
            double phi=Math.PI*.5+.25+WindingSweep*t;
            return new WindingPoint((radius+cross.X)*Math.Cos(phi),(radius+cross.X)*Math.Sin(phi),cross.Z);
        }
        private static List<WindingPoint> Termination(WoundInductorModel model,PartFootprint f,WindingPoint start,int sign)
        {
            var result=new List<WindingPoint> {start};
            if(model.IsVertical)
            {
                double outside=f.BodyLengthM*.5,clearance=model["insulatedDiameter"].Typ;
                double bottom=-f.BodyHeightM*.5-clearance;
                result.Add(new WindingPoint(outside,start.Y,start.Z));
                result.Add(new WindingPoint(outside,sign*clearance,bottom));
                result.Add(new WindingPoint(sign*f.PinPitchM*.5,0,bottom));
                result.Add(new WindingPoint(sign*f.PinPitchM*.5,0,-f.BodyHeightM*.5));
            }
            else if(!model.IsToroid)
            {
                double exit=sign*f.BodyLengthM*.5;
                result.Add(new WindingPoint(exit,start.Y,start.Z));
                result.Add(new WindingPoint(exit,0,0));
            }
            else
            {
                double radial=Math.Sqrt(start.X*start.X+start.Y*start.Y);
                double outside=model["coreOuterRadius"].Typ+3*model["insulatedDiameter"].Typ;
                var outer=new WindingPoint(start.X*outside/radial,start.Y*outside/radial,start.Z);
                result.Add(outer);
                result.Add(new WindingPoint(outer.X,outer.Y,-f.BodyHeightM*.5));
                result.Add(new WindingPoint(sign*f.PinPitchM*.5,0,-f.BodyHeightM*.5));
            }
            return result;
        }
        private static double Length(IReadOnlyList<WindingPoint> path)
        {
            double total=0;
            for(int i=1;i<path.Count;i++) total+=path[i].Distance(path[i-1]);
            return total;
        }
    }
    public sealed partial class WoundInductorModel
    {
        internal void ValidateEnvelope(PartFootprint f)
        {
            if(f==null) throw new ArgumentNullException(nameof(f));
            double wire=this["insulatedDiameter"].Typ;
            if(IsToroid)
            {
                if(f.Style!=FootprintStyle.Toroid||2*(this["coreOuterRadius"].Typ+3.5*wire)>Math.Min(f.BodyLengthM,f.BodyWidthM)
                    ||this["coreHeight"].Typ+3*wire>f.BodyHeightM)
                    throw new ArgumentException("Core, single-layer toroidal winding and termination clearance do not fit the declared toroid envelope.");
            }
            else
            {
                var style=IsVertical?FootprintStyle.RadialDrum:Definition=="inductor.wirewound"?FootprintStyle.Axial:
                    Law==WoundInductorKind.LongAirSolenoid?FootprintStyle.AirSolenoid:FootprintStyle.FerriteRod;
                double axialLimit=IsVertical?f.BodyHeightM:f.BodyLengthM;
                double radialLimit=IsVertical?Math.Min(f.BodyLengthM,f.BodyWidthM):Math.Min(f.BodyWidthM,f.BodyHeightM);
                if(f.Style!=style||this["windingLength"].Typ+wire>axialLimit
                    ||2*this["windingRadius"].Typ+wire>radialLimit)
                    throw new ArgumentException("Axial core/winding does not fit the declared body; geometry is not silently rescaled.");
            }
        }
        public void ValidatePackage(PartFootprint f)
        {
            ValidateEnvelope(f);
            if(this["internalLeadLength"].Typ+1e-12<WoundInductorGeometry.MinimumLeadLength(this,f))
                throw new ArgumentException("Internal conductor length cannot be shorter than the drawn termination paths.");
        }
    }
}
