using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayContactSurface
    {
        public string Throw { get; }
        public IsolatedPackagePoint FixedFace { get; }
        public IsolatedPackagePoint MovingFace { get; }
        public IsolatedPackagePoint LeafAnchor { get; }
        public IsolatedPackagePoint LeafBend { get; }
        public RelayPressureContact Physics { get; }
        internal RelayContactSurface(RelayConstruction relay,RelayContactPhysics model,bool no,double position,double velocity,double kelvin,double bodyHeight)
        {
            var g=model.Geometry;
            Throw=no?"NO":"NC";
            double y=no?g.NoY:g.NcY;
            double fixedX=g.RestX+model.Value(no?"noTouchFraction":"ncTouchFraction")*relay.Value("travel");
            double nominal=g.RestX+position;
            double movingX=no?Math.Min(nominal,fixedX):Math.Max(nominal,fixedX);
            FixedFace=new IsolatedPackagePoint(fixedX,y,g.Z);
            MovingFace=new IsolatedPackagePoint(movingX,y,g.Z);
            LeafAnchor=new IsolatedPackagePoint(g.LeafAnchorX+position,y,g.Z-bodyHeight*.08);
            LeafBend=new IsolatedPackagePoint((LeafAnchor.X+movingX)*.5,y,g.Z+bodyHeight*.04);
            Physics=model.Contact(relay,no,position,velocity,kelvin);
        }
    }
    public sealed class RelayContactGeometrySnapshot
    {
        public string Component { get; }
        public double Seconds { get; }
        public bool HasAcceptedInterval { get; }
        public double Position { get; }
        public double Velocity { get; }
        public double CoilKelvin { get; }
        public IReadOnlyList<RelayContactSurface> Surfaces { get; }
        private readonly AssemblyPose _pose;
        public RelayContactGeometrySnapshot(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample)
        {
            var model=part?.Coupled?.RelayContacts??throw new ArgumentException("Independent retained compliant relay geometry required.");
            if(sample!=null&&run==null) throw new ArgumentException("An actual sample requires its retained layout; no missing-state geometry is fabricated.");
            Component=part.Id;
            Seconds=sample?.Seconds??0;
            HasAcceptedInterval=sample?.HasIntervalReceipt==true;
            Position=sample==null?model.InitialPosition(part.Coupled.Relay):sample.State(run.Layout,part,"position");
            Velocity=sample==null?model.Value("initialVelocity"):sample.State(run.Layout,part,"velocity");
            CoilKelvin=sample==null?model.Value("initialCoilKelvin"):sample.State(run.Layout,part,RelayContactPhysics.CoilTemperature);
            double no=sample==null?model.Value("initialNoKelvin"):sample.State(run.Layout,part,RelayContactPhysics.NoTemperature);
            double nc=sample==null?model.Value("initialNcKelvin"):sample.State(run.Layout,part,RelayContactPhysics.NcTemperature);
            _pose=part.Pose;
            Surfaces=Array.AsReadOnly(new[] {new RelayContactSurface(part.Coupled.Relay,model,true,Position,Velocity,no,part.Coupled.Package.Height),new RelayContactSurface(part.Coupled.Relay,model,false,Position,Velocity,nc,part.Coupled.Package.Height)});
        }
        public (double X,double Y,double Z) World(IsolatedPackagePoint point)
        {
            double angle=_pose.Degrees*Math.PI/180,cos=Math.Cos(angle),sin=Math.Sin(angle);
            return (_pose.X+point.X*cos-point.Y*sin,_pose.Y+point.X*sin+point.Y*cos,_pose.Z+point.Z);
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,seconds,has_accepted_interval,throw,point,local_x_m,local_y_m,local_z_m,world_x_m,world_y_m,world_z_m,compression_m,normal_force_N,pressure_siemens,kelvin\n");
            foreach(var surface in Surfaces)
                foreach(var point in new[] {("fixed-face",surface.FixedFace),("moving-face",surface.MovingFace),("leaf-anchor",surface.LeafAnchor),("leaf-bend",surface.LeafBend)})
                {
                    var world=World(point.Item2);
                    text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),N(Seconds),HasAcceptedInterval?"true":"false",surface.Throw,point.Item1,N(point.Item2.X),N(point.Item2.Y),N(point.Item2.Z),N(world.X),N(world.Y),N(world.Z),N(surface.Physics.Compression),N(surface.Physics.NormalForce),N(surface.Physics.Conductance),N(surface.Physics.Temperature)}));
                }
            return text.ToString();
        }
    }
}
