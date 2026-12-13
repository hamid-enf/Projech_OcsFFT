using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private LayeredCapacitorGeometry ConfiguredLayeredCapacitor(ComponentInstance component,PartFootprint footprint)
        {
            if(PartValues==null||!PartValues.TryGet(component.Id,out var value)||value.Passive?.Layered==null) return null;
            var model=value.Passive.Layered;
            model.ValidateDefinition(component.Definition.Value);
            model.ValidatePrimary(value.Primary);
            return LayeredCapacitorGeometry.Create(model,footprint);
        }
        private static Point3D LayerWorld(Placement pose,LayeredCapacitorGeometry geometry,double x,double stack,double width)
        {
            var p=geometry.ToPackage(x,stack,width);
            return TuningWorld(pose,p.X,p.Y,p.Z);
        }
        private static MeshGeometry3D LayeredPackageBody(Placement pose,LayeredCapacitorGeometry geometry)
        {
            if(geometry.Model.IsCarrier)
            {
                var board=SmdCarrierBase(pose,geometry.Footprint);
                double standOff=geometry.CarrierStandOff;
                AppendMesh(board,LocalPackageBox(pose,0,0,-geometry.Footprint.BodyHeightM*.3+standOff*.5,
                    2*(geometry.HalfLength+geometry.EdgeReserve),2*geometry.HalfWidth,standOff));
                return board;
            }
            // Open envelope support is intentionally not another active plate.
            var f=geometry.Footprint;
            return LocalPackageBox(pose,0,0,-f.BodyHeightM*.46,f.BodyLengthM*.9,f.BodyWidthM*.9,f.BodyHeightM*.08);
        }
        private static MeshGeometry3D LayerBox(Placement pose,LayeredCapacitorGeometry geometry,double x,double stack,double width,double dx,double ds,double dw)
        {
            var mesh=new MeshGeometry3D();
            var a=LayerWorld(pose,geometry,x-dx*.5,stack-ds*.5,width-dw*.5);
            var b=LayerWorld(pose,geometry,x+dx*.5,stack-ds*.5,width-dw*.5);
            var c=LayerWorld(pose,geometry,x+dx*.5,stack+ds*.5,width-dw*.5);
            var d=LayerWorld(pose,geometry,x-dx*.5,stack+ds*.5,width-dw*.5);
            var e=LayerWorld(pose,geometry,x-dx*.5,stack-ds*.5,width+dw*.5);
            var f=LayerWorld(pose,geometry,x+dx*.5,stack-ds*.5,width+dw*.5);
            var g=LayerWorld(pose,geometry,x+dx*.5,stack+ds*.5,width+dw*.5);
            var h=LayerWorld(pose,geometry,x-dx*.5,stack+ds*.5,width+dw*.5);
            TuningQuad(mesh,a,b,c,d); TuningQuad(mesh,e,h,g,f);
            TuningQuad(mesh,a,e,f,b); TuningQuad(mesh,d,c,g,h);
            TuningQuad(mesh,a,d,h,e); TuningQuad(mesh,b,f,g,c);
            return mesh;
        }
        private static MeshGeometry3D LayerDisc(Placement pose,LayeredCapacitorGeometry geometry,CapacitorLayer layer)
        {
            var mesh=new MeshGeometry3D();
            double radius=geometry.HalfLength;
            const int segments=80;
            for(int i=0;i<segments;i++)
            {
                double a=2*Math.PI*i/segments,b=2*Math.PI*(i+1)/segments;
                if(FilmRollGeometry.IsCutawayAngle((a+b)*.5)) continue;
                var al=LayerWorld(pose,geometry,radius*Math.Cos(a),layer.Low,radius*Math.Sin(a));
                var bl=LayerWorld(pose,geometry,radius*Math.Cos(b),layer.Low,radius*Math.Sin(b));
                var ah=LayerWorld(pose,geometry,radius*Math.Cos(a),layer.High,radius*Math.Sin(a));
                var bh=LayerWorld(pose,geometry,radius*Math.Cos(b),layer.High,radius*Math.Sin(b));
                var cl=LayerWorld(pose,geometry,0,layer.Low,0);
                var ch=LayerWorld(pose,geometry,0,layer.High,0);
                TuningQuad(mesh,cl,bl,al,cl);
                TuningQuad(mesh,ch,ah,bh,ch);
                TuningQuad(mesh,al,bl,bh,ah);
                if(i==0||FilmRollGeometry.IsCutawayAngle(a-.001)||FilmRollGeometry.IsCutawayAngle(b+.001))
                {
                    TuningQuad(mesh,cl,al,ah,ch);
                    TuningQuad(mesh,bl,cl,ch,bh);
                }
            }
            return mesh;
        }
        private static MeshGeometry3D LayerRectangle(Placement pose,LayeredCapacitorGeometry geometry,CapacitorLayer layer)
        {
            double length=2*geometry.HalfLength,width=2*geometry.HalfWidth;
            // Remove the same display corner from every layer. The inventory
            // and active area remain complete in geometry and the solver.
            var mesh=LayerBox(pose,geometry,-length*.15,(layer.Low+layer.High)*.5,0,length*.7,layer.Thickness,width);
            AppendMesh(mesh,LayerBox(pose,geometry,length*.35,(layer.Low+layer.High)*.5,-width*.2,length*.3,layer.Thickness,width*.6));
            return mesh;
        }
        private bool AddLayeredCapacitorFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var geometry=ConfiguredLayeredCapacitor(component,template.Footprint);
            if(geometry==null) return false;
            var model=geometry.Model;
            var first=new MeshGeometry3D();
            var second=new MeshGeometry3D();
            var dielectric=new MeshGeometry3D();
            foreach(var layer in geometry.Layers)
            {
                var mesh=model.IsDisc?LayerDisc(pose,geometry,layer):LayerRectangle(pose,geometry,layer);
                var target=layer.IsElectrode?(layer.FirstTerminal?first:second):dielectric;
                AppendMesh(target,mesh);
                if(!layer.IsElectrode) continue;
                if(model.IsDisc)
                    AppendMesh(target,TuningRing(pose,geometry.HalfLength,geometry.HalfLength+geometry.EdgeReserve,(layer.Low+layer.High)*.5,layer.Thickness,true));
                else
                {
                    int sign=layer.FirstTerminal?-1:1;
                    AppendMesh(target,LayerBox(pose,geometry,sign*(geometry.HalfLength+geometry.EdgeReserve*.5),(layer.Low+layer.High)*.5,0,
                        geometry.EdgeReserve,layer.Thickness,geometry.HalfWidth*2));
                }
            }
            if(!model.IsDisc)
                foreach(int sign in new[] {-1,1})
                    AppendMesh(sign<0?first:second,LayerBox(pose,geometry,sign*(geometry.HalfLength+geometry.EdgeReserve),0,0,
                        geometry.EdgeReserve*.1,model.StackThickness,geometry.HalfWidth*2));
            AddTuningMesh(component,first,MakeMaterial(Color.FromRgb(186,196,209),Color.FromRgb(244,248,253),60));
            AddTuningMesh(component,second,MakeMaterial(Color.FromRgb(193,122,77),Color.FromRgb(247,203,157),55));
            AddTuningMesh(component,dielectric,MakeMaterial(model.IsClassTwo?Color.FromRgb(180,126,59):Color.FromRgb(213,190,127),null,20));
            foreach(bool a in new[] {true,false})
            {
                var points=new List<Point3D>();
                var path=geometry.TerminalPath(a);
                if(model.IsDisc)
                {
                    var start=path[0]; var end=path[1];
                    var bridge=LayerBox(pose,geometry,(start.X+end.X)*.5,start.Y,0,Math.Abs(end.X-start.X),model["electrodeThickness"].Typ,geometry.EdgeReserve*.1);
                    AddTuningMesh(component,bridge,MakeMaterial(a?Color.FromRgb(186,196,209):Color.FromRgb(193,122,77),null,40));
                }
                for(int i=model.IsDisc?1:0;i<path.Count;i++)
                {
                    var p=path[i];
                    points.Add(TuningWorld(pose,p.X,p.Y,p.Z));
                }
                AddTuningMesh(component,CreateTubePath(points,template.Footprint.LeadDiameterM*.12,8),
                    MakeMaterial(a?Color.FromRgb(186,196,209):Color.FromRgb(193,122,77),null,40));
            }
            return true;
        }
    }
}
