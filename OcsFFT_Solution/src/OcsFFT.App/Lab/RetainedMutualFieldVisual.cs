using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class RetainedMutualFieldVisual
    {
        public static Model3DGroup Create(AssemblyComponent component,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            if(component?.Infrastructure?.MutualFields.Count!=1) throw new ArgumentException("One actual independently retained shared magnetic construction required.");
            var group=new Model3DGroup();
            var field=component.Infrastructure.MutualFields.Single();
            double length=component.Length,width=component.Width,height=component.Height;
            var core=Paint(54,61,68);
            var insulation=Paint(168,132,79);
            var metal=Paint(172,183,191);
            // The original legacy model retains only its external envelope.
            // The winding layout is an explicitly representative cutaway,
            // never a source for electrical turns, permeability or core area.
            if(!cutaway)
                PotentiometerVisual.Add(group,PotentiometerVisual.Box(0,0,0,length,width,height),Paint(51,67,75));
            else
            {
                double wall=Math.Min(length*.12,width*.18);
                PotentiometerVisual.Add(group,PotentiometerVisual.Box(0,-width*.4,0,length,width*.2,height*.7),core);
                PotentiometerVisual.Add(group,PotentiometerVisual.Box(0,width*.4,0,length,width*.2,height*.7),core);
                PotentiometerVisual.Add(group,PotentiometerVisual.Box(-length*.44,0,0,wall,width,height*.7),core);
                PotentiometerVisual.Add(group,PotentiometerVisual.Box(length*.44,0,0,wall,width,height*.7),core);
                for(int winding=0;winding<field.Windings.Count;winding++)
                {
                    double x=length*((winding+1.0)/(field.Windings.Count+1)-.5);
                    double span=length*.65/field.Windings.Count;
                    PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,0,0,span,width*.52,height*.48),insulation);
                    double current=0;
                    if(sample?.HasIntervalReceipt==true)
                    {
                        if(!sample.Observations.TryGetValue(component.Id+"."+field.Windings[winding]+".current",out var quantity)) throw new ArgumentException("Missing actual accepted winding current for retained field graphics.");
                        current=quantity.Value;
                    }
                    double level=Math.Clamp(Math.Log10(1+Math.Abs(current)/1e-5)/5,0,1);
                    var copper=Paint((byte)(173+55*level),(byte)(107+30*level),55);
                    const int displayTurns=12,segments=displayTurns*12;
                    Point3D At(int index)
                    {
                        double f=index/(double)segments;
                        double angle=field.DotSigns[winding]*2*Math.PI*displayTurns*f;
                        return new Point3D(x-span*.45+span*.9*f,width*.31*Math.Cos(angle),height*.32*Math.Sin(angle));
                    }
                    var before=At(0);
                    for(int index=1;index<=segments;index++)
                    {
                        var after=At(index);
                        Rod(group,before,after,Math.Min(span/displayTurns*.22,height*.015),copper);
                        before=after;
                    }
                    var branch=component.Infrastructure.Branches.Single(candidate=>candidate.Id==field.Windings[winding]);
                    var resistance=component.Infrastructure.Branches.Single(candidate=>candidate.Kind==InfrastructureBranchKind.Resistance&&candidate.Negative==branch.Positive);
                    var plus=component.Infrastructure.Nodes.Single(n=>n.Id==resistance.Positive).Pin;
                    var minus=component.Infrastructure.Nodes.Single(n=>n.Id==branch.Negative).Pin;
                    var plusEnd=component.LocalEnd(plus);
                    var minusEnd=component.LocalEnd(minus);
                    Rod(group,new Point3D(plusEnd.X,plusEnd.Y,plusEnd.Z),At(0),Math.Min(span*.025,.0002),metal);
                    Rod(group,new Point3D(minusEnd.X,minusEnd.Y,minusEnd.Z),At(segments),Math.Min(span*.025,.0002),metal);
                    PotentiometerVisual.Add(group,PotentiometerVisual.Box(x-span*.45,width*.33,0,span*.12,width*.08,height*.08),Paint(223,188,72));
                }
            }
            foreach(var lead in component.Infrastructure.PhysicalLeads)
            {
                var endpoint=component.LocalEnd(lead.Pin);
                var anchor=new Point3D(Math.Clamp(endpoint.X,-length*.4,length*.4),0,-height*.4);
                Rod(group,anchor,new Point3D(endpoint.X,endpoint.Y,endpoint.Z),lead.Radius,metal);
            }
            return group;
        }
        private static Material Paint(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Rod(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            var axis=end-start;
            if(axis.Length<1e-10) return;
            axis.Normalize();
            var reference=Math.Abs(axis.Z)<.9?new Vector3D(0,0,1):new Vector3D(0,1,0);
            var u=Vector3D.CrossProduct(axis,reference);
            u.Normalize();
            var v=Vector3D.CrossProduct(axis,u);
            var mesh=new MeshGeometry3D();
            for(int index=0;index<8;index++)
            {
                double a=index*Math.PI/4,b=(index+1)*Math.PI/4;
                var p=radius*(u*Math.Cos(a)+v*Math.Sin(a));
                var q=radius*(u*Math.Cos(b)+v*Math.Sin(b));
                int offset=mesh.Positions.Count;
                mesh.Positions.Add(start+p);
                mesh.Positions.Add(start+q);
                mesh.Positions.Add(end+q);
                mesh.Positions.Add(end+p);
                foreach(int vertex in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(offset+vertex);
            }
            PotentiometerVisual.Add(group,mesh,material);
        }
    }
}
