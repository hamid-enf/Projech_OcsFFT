using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private readonly Model3DGroup _electricalVisualLayer=new Model3DGroup();
        private readonly Dictionary<string,Point3D[]> _electricalJumperPaths=new Dictionary<string,Point3D[]>(StringComparer.Ordinal);
        private readonly Dictionary<string,string> _electricalGeometryRefusals=new Dictionary<string,string>(StringComparer.Ordinal);
        private readonly Dictionary<string,ElectricalGlyph> _electricalGlyphs=new Dictionary<string,ElectricalGlyph>(StringComparer.Ordinal);
        private IDictionary<ComponentInstanceId,Placement> _electricalPlacements;
        private BenchElectricalVisualFrame _electricalFrame;
        private bool _electricalEnabled;
        private bool _electricalCurrent=true;
        private bool _electricalVoltage=true;
        private bool _electricalMotionAllowed=true;
        public int ElectricalRenderedItemCount { get { return _electricalGlyphs.Count; } }
        public int ElectricalUnrenderableItemCount { get; private set; }
        public int ElectricalVisibleMarkerCount
        {
            get
            {
                int count=0;
                foreach(var glyph in _electricalGlyphs.Values) count+=glyph.MarkerCount;
                return count;
            }
        }
        private static readonly MeshGeometry3D ElectricalArrowMesh=CreateElectricalArrowMesh();
        private static readonly Material ElectricalCurrentMaterial=ElectricalMaterial(Color.FromRgb(255,226,104));
        private static readonly Material ElectricalPositiveMaterial=ElectricalMaterial(Color.FromRgb(255,119,85));
        private static readonly Material ElectricalNegativeMaterial=ElectricalMaterial(Color.FromRgb(74,206,248));

        public void ConfigureElectricalVisuals(bool enabled,bool current,bool voltage,bool motionAllowed)
        {
            bool rebuild=enabled!=_electricalEnabled||current!=_electricalCurrent||voltage!=_electricalVoltage;
            _electricalEnabled=enabled;
            _electricalCurrent=current;
            _electricalVoltage=voltage;
            _electricalMotionAllowed=motionAllowed;
            if(!_electricalEnabled)
            {
                _electricalVisualLayer.Children.Clear();
                _electricalGlyphs.Clear();
                _electricalGeometryRefusals.Clear();
                _electricalFrame=null;
                ElectricalUnrenderableItemCount=0;
                return;
            }
            if(rebuild) RebuildElectricalGlyphs();
            else RefreshElectricalGlyphs();
        }
        public void SetElectricalVisualFrame(BenchElectricalVisualFrame frame)
        {
            if(!_electricalEnabled) return;
            bool rebuild=_electricalFrame==null||frame==null||!SameElectricalInventory(_electricalFrame,frame);
            _electricalFrame=frame;
            if(rebuild) RebuildElectricalGlyphs();
            else RefreshElectricalGlyphs();
        }
        public void ResetElectricalVisuals()
        {
            _electricalFrame=null;
            ElectricalUnrenderableItemCount=0;
            _electricalGlyphs.Clear();
            _electricalGeometryRefusals.Clear();
            _electricalVisualLayer.Children.Clear();
        }
        private void BeginElectricalGeometry(IDictionary<ComponentInstanceId,Placement> placements)
        {
            _electricalPlacements=placements;
            _electricalJumperPaths.Clear();
            _electricalGlyphs.Clear();
            _electricalGeometryRefusals.Clear();
            _electricalVisualLayer.Children.Clear();
        }
        private void EndElectricalGeometry()
        {
            // This group is not registered in the hit identity map. It cannot
            // steal wire/component picks or create an electrical connection.
            _scene.Children.Add(_electricalVisualLayer);
            RebuildElectricalGlyphs();
        }
        private static bool SameElectricalInventory(BenchElectricalVisualFrame a,BenchElectricalVisualFrame b)
        {
            if(a.Items.Count!=b.Items.Count) return false;
            for(int i=0;i<a.Items.Count;i++)
                if(a.Items[i].Id!=b.Items[i].Id||a.Items[i].TargetKind!=b.Items[i].TargetKind) return false;
            return true;
        }
        private static string ElectricalKey(BenchElectricalVisualItem item)
        {
            return item.TargetKind+":"+item.Id;
        }
        private void RebuildElectricalGlyphs()
        {
            _electricalVisualLayer.Children.Clear();
            _electricalGlyphs.Clear();
            _electricalGeometryRefusals.Clear();
            ElectricalUnrenderableItemCount=0;
            if(!_electricalEnabled||_electricalFrame==null||_electricalPlacements==null) return;
            foreach(var item in _electricalFrame.Items)
            {
                Point3D[] path;
                if(item.TargetKind!=BenchVisualTargetKind.Component)
                {
                    if(!_electricalJumperPaths.TryGetValue(item.Id,out path))
                    {
                        RefuseElectricalGeometry(item,"No cached rendered cable route matches this accepted target identity.");
                        continue;
                    }
                }
                else
                {
                    var owner=new ComponentInstanceId(item.Id);
                    var part=_activeGraph?.Component(owner);
                    var template=part==null?null:PartLibrary.Resolve(part,PartValues);
                    Placement pose;
                    if(template?.Footprint==null)
                    {
                        RefuseElectricalGeometry(item,"The placed component definition has no supported physical footprint.");
                        continue;
                    }
                    if(!_electricalPlacements.TryGetValue(owner,out pose))
                    {
                        RefuseElectricalGeometry(item,"No current scene placement matches this accepted component identity.");
                        continue;
                    }
                    double half=template.Footprint.PinPitchM/2;
                    double z=pose.Z+template.Footprint.BodyHeightM/2+.0015;
                    path=new[]{new Point3D(pose.X-half*Math.Cos(pose.RotationRadians),pose.Y-half*Math.Sin(pose.RotationRadians),z),
                        new Point3D(pose.X+half*Math.Cos(pose.RotationRadians),pose.Y+half*Math.Sin(pose.RotationRadians),z)};
                }
                ElectricalGlyph glyph;
                try { glyph=new ElectricalGlyph(path); }
                catch(ArgumentException ex)
                {
                    RefuseElectricalGeometry(item,"Cached route rejected: "+ex.Message);
                    continue;
                }
                _electricalGlyphs.Add(ElectricalKey(item),glyph);
                _electricalVisualLayer.Children.Add(glyph.Root);
            }
            RefreshElectricalGlyphs();
        }
        private void RefreshElectricalGlyphs()
        {
            if(!_electricalEnabled||_electricalFrame==null) return;
            foreach(var item in _electricalFrame.Items)
            {
                if(!_electricalGlyphs.TryGetValue(ElectricalKey(item),out var glyph)) continue;
                glyph.Apply(item,_electricalFrame.Phase,_electricalCurrent,_electricalVoltage,_electricalMotionAllowed&&!_electricalFrame.IsStaticOperatingPoint);
            }
            _viewport.InvalidateVisual();
        }
        public string ElectricalGeometryCsv(BenchElectricalVisualFrame pinned)
        {
            if(pinned==null||!ReferenceEquals(pinned,_electricalFrame))
                throw new ArgumentException("The renderer does not retain this pinned electrical frame (hidden, disabled, reset or replaced).");
            var text=new StringBuilder("target_key,accepted_s,geometry,index,x_m,y_m,z_m,direction_x,direction_y,direction_z,phase,V_A_minus_B_V,I_A_to_B_A\n");
            foreach(var item in pinned.Items)
            {
                string key=ElectricalKey(item);
                if(_electricalGlyphs.TryGetValue(key,out var glyph)) glyph.AppendGeometry(text,key,pinned,item);
            }
            return text.ToString();
        }
        private static Material ElectricalMaterial(Color color)
        {
            var group=new MaterialGroup();
            group.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
            group.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(160,color.R,color.G,color.B))));
            group.Freeze();
            return group;
        }
        private static MeshGeometry3D CreateElectricalArrowMesh()
        {
            var mesh=new MeshGeometry3D();
            mesh.Positions.Add(new Point3D(.0012,0,0));
            mesh.Positions.Add(new Point3D(-.0008,.00065,0));
            mesh.Positions.Add(new Point3D(-.00035,0,0));
            mesh.Positions.Add(new Point3D(-.0008,-.00065,0));
            foreach(int index in new[]{0,1,2,0,2,3}) mesh.TriangleIndices.Add(index);
            mesh.Freeze();
            return mesh;
        }
        private sealed class ElectricalGlyph
        {
            internal Model3DGroup Root { get; }=new Model3DGroup();
            internal int MarkerCount { get { return (Root.Children.Contains(_arrows)?_arrowModels.Length:0)+(Root.Children.Contains(_voltage)?1:0); } }
            private readonly Model3DGroup _arrows=new Model3DGroup();
            private readonly Model3DGroup _voltage=new Model3DGroup();
            private readonly GeometryModel3D[] _arrowModels=new GeometryModel3D[BenchElectricalMotionCadence.ArrowsPerTarget];
            private readonly GeometryModel3D _voltageModel;
            private readonly BenchVisualPath _path;
            internal ElectricalGlyph(Point3D[] path)
            {
                var points=new List<WireRoutePoint>();
                foreach(var point in path) points.Add(new WireRoutePoint(point.X,point.Y,point.Z));
                _path=new BenchVisualPath(points);
                for(int i=0;i<_arrowModels.Length;i++)
                {
                    _arrowModels[i]=new GeometryModel3D(ElectricalArrowMesh,ElectricalCurrentMaterial)
                        {BackMaterial=ElectricalCurrentMaterial,Transform=new MatrixTransform3D()};
                    _arrows.Children.Add(_arrowModels[i]);
                }
                _voltageModel=new GeometryModel3D(Box(new Point3D(0,0,.5),1,1,1),ElectricalPositiveMaterial)
                    {BackMaterial=ElectricalPositiveMaterial,Transform=new Transform3DGroup()};
                _voltage.Children.Add(_voltageModel);
            }
            internal void Apply(BenchElectricalVisualItem item,double phase,bool current,bool voltage,bool motion)
            {
                Root.Children.Clear();
                if(current&&item.CurrentAmps.HasValue&&item.CurrentDirection!=0&&_path.LengthMetres>0)
                {
                    double signedPhase=motion?phase*item.CurrentDirection:0;
                    double scale=.55+.7*item.CurrentLevel;
                    for(int i=0;i<_arrowModels.Length;i++)
                    {
                        double fraction=(signedPhase+i/(double)_arrowModels.Length)%1;
                        if(fraction<0) fraction+=1;
                        Point3D point;
                        Vector3D tangent;
                        Sample(fraction,out point,out tangent);
                        if(item.CurrentDirection<0) tangent=-tangent;
                        tangent.Normalize();
                        var side=Vector3D.CrossProduct(new Vector3D(0,0,1),tangent);
                        if(side.LengthSquared<1e-12) side=Vector3D.CrossProduct(new Vector3D(0,1,0),tangent);
                        side.Normalize();
                        var normal=Vector3D.CrossProduct(tangent,side);
                        var matrix=new Matrix3D(tangent.X*scale,tangent.Y*scale,tangent.Z*scale,0,
                            side.X*scale,side.Y*scale,side.Z*scale,0,normal.X*scale,normal.Y*scale,normal.Z*scale,0,
                            point.X,point.Y,point.Z+.001,1);
                        ((MatrixTransform3D)_arrowModels[i].Transform).Matrix=matrix;
                    }
                    Root.Children.Add(_arrows);
                }
                if(voltage&&item.VoltageVolts.HasValue&&item.VoltagePolarity!=0)
                {
                    Point3D point;
                    Vector3D tangent;
                    Sample(.5,out point,out tangent);
                    double height=.0003+.004*item.VoltageLevel;
                    var material=item.VoltagePolarity>0?ElectricalPositiveMaterial:ElectricalNegativeMaterial;
                    _voltageModel.Material=material;
                    _voltageModel.BackMaterial=material;
                    var transforms=(Transform3DGroup)_voltageModel.Transform;
                    transforms.Children.Clear();
                    transforms.Children.Add(new ScaleTransform3D(.00065,.00065,height*item.VoltagePolarity));
                    transforms.Children.Add(new TranslateTransform3D(point.X,point.Y,point.Z+.006));
                    Root.Children.Add(_voltage);
                }
            }
            internal void AppendGeometry(StringBuilder text,string key,BenchElectricalVisualFrame frame,BenchElectricalVisualItem item)
            {
                var start=_path.Start;
                var end=_path.End;
                GeometryRow(text,key,frame,item,"route_start",0,new Point3D(start.X,start.Y,start.Z),new Vector3D());
                GeometryRow(text,key,frame,item,"route_end",1,new Point3D(end.X,end.Y,end.Z),new Vector3D());
                if(Root.Children.Contains(_arrows))
                {
                    for(int index=0;index<_arrowModels.Length;index++)
                    {
                        var transform=_arrowModels[index].Transform;
                        var anchor=transform.Transform(new Point3D(0,0,0));
                        var head=transform.Transform(new Point3D(.0012,0,0));
                        var direction=head-anchor;
                        if(direction.Length>0) direction.Normalize();
                        GeometryRow(text,key,frame,item,"current_arrow_anchor",index,anchor,direction);
                    }
                }
                if(Root.Children.Contains(_voltage))
                {
                    var origin=_voltageModel.Transform.Transform(new Point3D(0,0,0));
                    var tip=_voltageModel.Transform.Transform(new Point3D(0,0,1));
                    var direction=tip-origin;
                    if(direction.Length>0) direction.Normalize();
                    GeometryRow(text,key,frame,item,"voltage_bar_origin",0,origin,direction);
                    GeometryRow(text,key,frame,item,"voltage_bar_tip",1,tip,direction);
                }
            }
            internal double RouteLengthMetres { get { return _path.LengthMetres; } }
            internal bool HasCurrentMarkers { get { return Root.Children.Contains(_arrows); } }
            internal bool HasVoltageMarker { get { return Root.Children.Contains(_voltage); } }
            private static void GeometryRow(StringBuilder text,string key,BenchElectricalVisualFrame frame,
                BenchElectricalVisualItem item,string geometry,int index,Point3D point,Vector3D direction)
            {
                text.Append('"').Append(key.Replace("\"","\"\"")).Append('"').Append(',');
                text.Append(frame.AcceptedPhysicalSeconds?.ToString("G17",CultureInfo.InvariantCulture)??"").Append(',');
                text.Append(geometry).Append(',').Append(index.ToString(CultureInfo.InvariantCulture));
                foreach(double value in new[]{point.X,point.Y,point.Z,direction.X,direction.Y,direction.Z})
                    text.Append(',').Append(value.ToString("G17",CultureInfo.InvariantCulture));
                text.Append(',').Append(frame.IsStaticOperatingPoint?"":frame.Phase.ToString("G17",CultureInfo.InvariantCulture));
                text.Append(',').Append(item.VoltageVolts?.ToString("G17",CultureInfo.InvariantCulture)??"");
                text.Append(',').Append(item.CurrentAmps?.ToString("G17",CultureInfo.InvariantCulture)??"");
                text.Append('\n');
            }
            private void Sample(double fraction,out Point3D point,out Vector3D tangent)
            {
                var sample=_path.Sample(fraction);
                point=new Point3D(sample.Position.X,sample.Position.Y,sample.Position.Z);
                tangent=new Vector3D(sample.UnitTangent.X,sample.UnitTangent.Y,sample.UnitTangent.Z);
            }
        }
    }
}
