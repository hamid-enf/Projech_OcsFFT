using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class CapacitorLayer
    {
        public int Index { get; }
        public bool IsElectrode { get; }
        public bool FirstTerminal { get; }
        public double Low { get; }
        public double High { get; }
        public double Thickness => High-Low;
        internal CapacitorLayer(int index,bool electrode,bool first,double low,double high)
        {
            Index=index; IsElectrode=electrode; FirstTerminal=first; Low=low; High=high;
        }
    }
    /// <summary>Active coordinates: X length, Y stack direction, Z width.
    /// On a carrier the same stack is laid flat by a rigid axis permutation.
    /// No screen minimum thickness is used in the SI inventory.</summary>
    public sealed class LayeredCapacitorGeometry
    {
        public LayeredCapacitorModel Model { get; }
        public PartFootprint Footprint { get; }
        public IReadOnlyList<CapacitorLayer> Layers { get; }
        public double HalfLength => Model.IsDisc?Model["radius"].Typ:Model["overlapLength"].Typ*.5;
        public double HalfWidth => Model.IsDisc?Model["radius"].Typ:Model["overlapWidth"].Typ*.5;
        public double EdgeReserve => Math.Min(Footprint.BodyLengthM*.03,HalfLength*.15);
        public double DielectricVolume => Model.ActiveArea*Model.Gaps*Model["dielectricThickness"].Typ;
        public double ElectrodeVolume => Model.ActiveArea*(Model.Gaps+1)*Model["electrodeThickness"].Typ;
        public double CarrierStandOff => Footprint.LeadDiameterM*.08;
        public double CarrierHeight => -Footprint.BodyHeightM*.3+CarrierStandOff+Model.StackThickness*.5;
        private LayeredCapacitorGeometry(LayeredCapacitorModel model,PartFootprint footprint)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.ValidatePackage(footprint);
            Footprint=footprint;
            var layers=new List<CapacitorLayer>();
            double at=-model.StackThickness*.5;
            for(int i=0;i<=model.Gaps;i++)
            {
                double end=at+model["electrodeThickness"].Typ;
                layers.Add(new CapacitorLayer(i,true,i%2==0,at,end));
                at=end;
                if(i==model.Gaps) break;
                end=at+model["dielectricThickness"].Typ;
                layers.Add(new CapacitorLayer(i,false,false,at,end));
                at=end;
            }
            Layers=layers.AsReadOnly();
        }
        public static LayeredCapacitorGeometry Create(LayeredCapacitorModel model,PartFootprint footprint)
        {
            return new LayeredCapacitorGeometry(model,footprint);
        }
        public WindingPoint ToPackage(double x,double stack,double width)
        {
            return Model.IsCarrier?new WindingPoint(x,width,CarrierHeight+stack):new WindingPoint(x,stack,width);
        }
        public WindingPoint EdgePoint(double angle,double stack)
        {
            if(!Model.IsDisc) throw new InvalidOperationException("Circular perimeter is only defined for disc construction.");
            return ToPackage(HalfLength*Math.Cos(angle),stack,HalfLength*Math.Sin(angle));
        }
        public IReadOnlyList<WindingPoint> TerminalPath(bool first)
        {
            int sign=first?-1:1;
            double stack=Model.IsDisc?sign*(Model.StackThickness-Model["electrodeThickness"].Typ)*.5:0;
            double x=sign*(HalfLength+EdgeReserve);
            double z=Model.IsDisc?0:-HalfWidth;
            var path=new List<WindingPoint> {ToPackage(x,stack,z)};
            if(Model.IsDisc)
            {
                x=sign*(HalfLength+EdgeReserve+Footprint.LeadDiameterM*.4);
                path.Add(ToPackage(x,stack,z));
            }
            if(Model.IsCarrier)
            {
                path.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,CarrierHeight));
                path.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,-Footprint.BodyHeightM*.5));
            }
            else
            {
                path.Add(new WindingPoint(x,stack,-Footprint.BodyHeightM*.5));
                path.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,-Footprint.BodyHeightM*.5));
            }
            return path.AsReadOnly();
        }
        public double CollectorCurrentFraction(CapacitorLayer layer)
        {
            if(layer==null||!layer.IsElectrode||!Layers.ContainsReference(layer)) throw new ArgumentException("Electrode must belong to this retained layer inventory.");
            return (layer.Index==0||layer.Index==Model.Gaps?1.0:2.0)/Model.Gaps;
        }
    }
    internal static class CapacitorLayerInventory
    {
        internal static bool ContainsReference(this IReadOnlyList<CapacitorLayer> layers,CapacitorLayer target)
        {
            foreach(var layer in layers) if(ReferenceEquals(layer,target)) return true;
            return false;
        }
    }
}
