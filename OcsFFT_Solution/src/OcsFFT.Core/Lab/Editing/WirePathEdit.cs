using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum WirePathEditKind
    {
        Append, Insert, Replace, Remove, Clear, Translate, ReverseControls, Appearance, Mode
    }

    /// <summary>
    /// A bounded presentation-only instruction. Pin identities never appear as
    /// writable operands: editing a path must not reconnect the circuit.
    /// </summary>
    public sealed class WirePathEdit
    {
        public WirePathEditKind Kind { get; }
        public int Index { get; }
        public WireRoutePoint Point { get; }
        public uint ColorArgb { get; }
        public double RadiusMetres { get; }
        public WireRoutingMode RoutingMode { get; }
        private WirePathEdit(WirePathEditKind kind,int index=0,WireRoutePoint point=default,
            uint color=0,double radius=0,WireRoutingMode mode=WireRoutingMode.Polyline)
        {
            Kind=kind;
            Index=index;
            Point=point;
            ColorArgb=color;
            RadiusMetres=radius;
            RoutingMode=mode;
        }
        public static WirePathEdit Append(WireRoutePoint point)=>new WirePathEdit(WirePathEditKind.Append,point:point);
        public static WirePathEdit Insert(int index,WireRoutePoint point)=>new WirePathEdit(WirePathEditKind.Insert,index,point);
        public static WirePathEdit Replace(int index,WireRoutePoint point)=>new WirePathEdit(WirePathEditKind.Replace,index,point);
        public static WirePathEdit Remove(int index)=>new WirePathEdit(WirePathEditKind.Remove,index);
        public static WirePathEdit Clear()=>new WirePathEdit(WirePathEditKind.Clear);
        public static WirePathEdit Translate(double x,double y,double z)=>new WirePathEdit(WirePathEditKind.Translate,point:new WireRoutePoint(x,y,z));
        public static WirePathEdit ReverseControls()=>new WirePathEdit(WirePathEditKind.ReverseControls);
        public static WirePathEdit Appearance(uint color,double radius)=>new WirePathEdit(WirePathEditKind.Appearance,color:color,radius:radius);
        public static WirePathEdit Mode(WireRoutingMode mode)=>new WirePathEdit(WirePathEditKind.Mode,mode:mode);
        private void RequireIndex(int count,bool allowEnd)
        {
            if(Index<0||Index>count||(Index==count&&!allowEnd))
                throw new ArgumentOutOfRangeException(nameof(Index),"Control index is outside this route; endpoints are not editable controls.");
        }
        internal static void RequireWorkspace(WireRoutePoint point)
        {
            double limit=PhysicalMountGeometry.WorkspaceHalfSize;
            if(!double.IsFinite(point.X)||!double.IsFinite(point.Y)||!double.IsFinite(point.Z)
                ||Math.Abs(point.X)>limit||Math.Abs(point.Y)>limit||Math.Abs(point.Z)>limit)
                throw new ArgumentException("Authored control must stay inside the supported workspace in metres.");
        }
        public WireRoute Apply(WireRoute source)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            var points=new List<WireRoutePoint>(source.ControlPoints);
            switch(Kind)
            {
                case WirePathEditKind.Append:
                    RequireWorkspace(Point);
                    points.Add(Point);
                    break;
                case WirePathEditKind.Insert:
                    RequireIndex(points.Count,true);
                    RequireWorkspace(Point);
                    points.Insert(Index,Point);
                    break;
                case WirePathEditKind.Replace:
                    RequireIndex(points.Count,false);
                    RequireWorkspace(Point);
                    points[Index]=Point;
                    break;
                case WirePathEditKind.Remove:
                    RequireIndex(points.Count,false);
                    points.RemoveAt(Index);
                    break;
                case WirePathEditKind.Clear:
                    points.Clear();
                    break;
                case WirePathEditKind.Translate:
                    for(int i=0;i<points.Count;i++)
                    {
                        var p=points[i];
                        var moved=new WireRoutePoint(p.X+Point.X,p.Y+Point.Y,p.Z+Point.Z);
                        RequireWorkspace(moved);
                        points[i]=moved;
                    }
                    break;
                case WirePathEditKind.ReverseControls:
                    points.Reverse();
                    break;
                case WirePathEditKind.Appearance:
                    return source.WithAppearance(ColorArgb,RadiusMetres);
                case WirePathEditKind.Mode:
                    return source.WithMode(RoutingMode);
                default:
                    throw new ArgumentException("Unknown authored route instruction.");
            }
            return source.WithControlPoints(points);
        }
        public string Describe()
        {
            switch(Kind)
            {
                case WirePathEditKind.Append:return "Append authored wire control";
                case WirePathEditKind.Insert:return "Insert authored wire control";
                case WirePathEditKind.Replace:return "Move authored wire control";
                case WirePathEditKind.Remove:return "Remove authored wire control";
                case WirePathEditKind.Clear:return "Clear authored wire controls";
                case WirePathEditKind.Translate:return "Translate authored wire controls";
                case WirePathEditKind.ReverseControls:return "Reverse authored controls without swapping pins";
                case WirePathEditKind.Appearance:return "Change authored wire appearance";
                case WirePathEditKind.Mode:return "Change authored wire routing mode";
                default:throw new InvalidOperationException("Unknown route instruction.");
            }
        }
    }
}
