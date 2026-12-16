using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Continuous linear translation of one rigid planar box past one stationary
    /// box. No stepping, sampling or endpoint-only inference. Rotation is refused.
    /// </summary>
    public sealed class PlanarBodySweep
    {
        public PlanarBodyBox Start { get; }
        public PlanarBodyBox Finish { get; }
        public PlanarBodyBox Obstacle { get; }
        public double Margin { get; }
        public bool Intersects { get; }
        public bool StartsInContact { get; }
        public bool EndsInContact { get; }
        public double? EntryFraction { get; }
        public double? ExitFraction { get; }
        public string MovingRole => Start.Role;
        public string ObstacleRole => Obstacle.Role;
        private PlanarBodySweep(PlanarBodyBox start,PlanarBodyBox finish,PlanarBodyBox obstacle,double margin)
        {
            if(start==null) throw new ArgumentNullException(nameof(start));
            if(finish==null) throw new ArgumentNullException(nameof(finish));
            if(obstacle==null) throw new ArgumentNullException(nameof(obstacle));
            if(!double.IsFinite(margin)||margin<0||margin>.02)
                throw new ArgumentException("Sweep margin must be a finite 0..20 mm.");
            if(start.HalfLength!=finish.HalfLength||start.HalfWidth!=finish.HalfWidth||
                start.HalfHeight!=finish.HalfHeight||start.Role!=finish.Role)
                throw new ArgumentException("A linear body sweep cannot change dimensions or solid identity.");
            if(Math.Abs(PhysicalMountGeometry.AngleDifference(start.Angle,finish.Angle))>1e-12)
                throw new ArgumentException("Linear body sweep does not approximate rotational motion. Review rotation separately.");
            Start=start;
            Finish=finish;
            Obstacle=obstacle;
            Margin=margin;
            StartsInContact=start.Intersects(obstacle,margin);
            EndsInContact=finish.Intersects(obstacle,margin);
            double entry=0,exit=1;
            bool Clip(double startDistance,double travel,double radius)
            {
                if(travel==0) return Math.Abs(startDistance)<=radius;
                double first=(-radius-startDistance)/travel;
                double last=(radius-startDistance)/travel;
                if(first>last) { double swap=first; first=last; last=swap; }
                entry=Math.Max(entry,first);
                exit=Math.Min(exit,last);
                return entry<=exit;
            }
            bool PlanarAxis(double x,double y)
            {
                double distance=(start.X-obstacle.X)*x+(start.Y-obstacle.Y)*y;
                double travel=(finish.X-start.X)*x+(finish.Y-start.Y)*y;
                double radius=start.RadiusOn(x,y)+obstacle.RadiusOn(x,y)+margin+PlanarBodyBox.PlanarContactToleranceM;
                return Clip(distance,travel,radius);
            }
            bool collision=Clip(start.Z-obstacle.Z,finish.Z-start.Z,
                    start.HalfHeight+obstacle.HalfHeight+margin)&&
                PlanarAxis(Math.Cos(start.Angle),Math.Sin(start.Angle))&&
                PlanarAxis(-Math.Sin(start.Angle),Math.Cos(start.Angle))&&
                PlanarAxis(Math.Cos(obstacle.Angle),Math.Sin(obstacle.Angle))&&
                PlanarAxis(-Math.Sin(obstacle.Angle),Math.Cos(obstacle.Angle));
            Intersects=collision;
            if(collision)
            {
                EntryFraction=entry;
                ExitFraction=exit;
            }
        }
        public static PlanarBodySweep Inspect(PlanarBodyBox start,PlanarBodyBox finish,
            PlanarBodyBox obstacle,double margin=0)
        {
            return new PlanarBodySweep(start,finish,obstacle,margin);
        }
        public Placement CentreAt(double fraction)
        {
            if(!double.IsFinite(fraction)||fraction<0||fraction>1)
                throw new ArgumentException("Sweep interpolation fraction must be 0..1.");
            return new Placement(Start.X+(Finish.X-Start.X)*fraction,
                Start.Y+(Finish.Y-Start.Y)*fraction,Start.Z+(Finish.Z-Start.Z)*fraction,Start.Angle);
        }
        public void RequireClear()
        {
            if(Intersects)
                throw new ArgumentException("Linear body path intersects "+ObstacleRole+" while moving "+MovingRole+
                    "; contact fraction "+EntryFraction.Value.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)+
                    ".."+ExitFraction.Value.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)+".");
        }
        public string Describe()
        {
            return "Continuous translation body sweep: "+MovingRole+" / "+ObstacleRole+
                "\nKnown contact: "+Intersects+"; start contact: "+StartsInContact+"; finish contact: "+EndsInContact+
                "\nFixed-orientation linear centre path only. No rotation, flexible leads, insertion force, equipment or safety certification.";
        }
    }
}
