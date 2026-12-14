using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class DoubleLayerCapacitorGeometry
    {
        public DoubleLayerCapacitorModel Model { get; }
        public PartFootprint Footprint { get; }
        public IReadOnlyList<WindingPoint> PositiveSpiral { get; }
        public IReadOnlyList<WindingPoint> NegativeSpiral { get; }
        public double CarbonVolume => 2*(Model.PositiveLength+Model.NegativeLength)*Model["activeWidth"].Typ*Model["carbonThickness"].Typ;
        public double CollectorVolume => (Model.PositiveLength+Model.NegativeLength)*Model["activeWidth"].Typ*Model["collectorThickness"].Typ;
        public double SeparatorVolume => (Model.PositiveLength+Model.NegativeLength)*Model["activeWidth"].Typ*Model["separatorThickness"].Typ;
        private DoubleLayerCapacitorGeometry(DoubleLayerCapacitorModel model,PartFootprint footprint)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.ValidatePackage(footprint); Footprint=footprint;
            var positive=new List<WindingPoint>(); var negative=new List<WindingPoint>();
            for(int i=0;i<=model.Turns*64;i++)
            {
                double turns=i/64.0,angle=turns*2*Math.PI;
                double r=model["mandrelRadius"].Typ+model.Pitch*turns;
                positive.Add(new WindingPoint(r*Math.Cos(angle),r*Math.Sin(angle),0));
                r+=model.ElectrodePitch;
                negative.Add(new WindingPoint(r*Math.Cos(angle),r*Math.Sin(angle),0));
            }
            PositiveSpiral=positive.AsReadOnly(); NegativeSpiral=negative.AsReadOnly();
        }
        public static DoubleLayerCapacitorGeometry Create(DoubleLayerCapacitorModel model,PartFootprint footprint)
        {
            return new DoubleLayerCapacitorGeometry(model,footprint);
        }
        public double CellOffset(int cell)
        {
            if(cell<0||cell>=Model.CellCount) throw new ArgumentException("Cell index outside retained matched-cell inventory.");
            return Model.CellCount==1?0:(cell==0?-1:1)*Footprint.BodyLengthM*.24;
        }
        public WindingPoint ToPackage(int cell,double x,double y,double axial)
        {
            return new WindingPoint(CellOffset(cell)+x,y,axial);
        }
        public IReadOnlyList<WindingPoint> CellContact(int cell,bool positive)
        {
            double centre=CellOffset(cell),half=Model["activeWidth"].Typ*.5;
            int sign=positive?-1:1;
            double clearance=Footprint.LeadDiameterM*.5;
            var source=positive?PositiveSpiral[PositiveSpiral.Count-1]:NegativeSpiral[NegativeSpiral.Count-1];
            double radius=Math.Sqrt(source.X*source.X+source.Y*source.Y);
            var path=new List<WindingPoint> {
                new WindingPoint(centre+radius,0,sign*half),
                new WindingPoint(centre+radius,0,sign*(half+clearance)),
                new WindingPoint(centre+sign*(Model.OutsideRadius+clearance),0,sign*(half+clearance)),
                new WindingPoint(centre+sign*(Model.OutsideRadius+clearance),0,-half-clearance)
            };
            return Distinct(path);
        }
        public IReadOnlyList<WindingPoint> ModuleSeriesLink()
        {
            if(Model.CellCount!=2) return Array.AsReadOnly(new WindingPoint[0]);
            var first=CellContact(0,false); var second=CellContact(1,true);
            double z=-Model["activeWidth"].Typ*.5-Footprint.LeadDiameterM;
            return Distinct(new[] {first[first.Count-1],new WindingPoint(first[first.Count-1].X,0,z),
                new WindingPoint(second[second.Count-1].X,0,z),second[second.Count-1]});
        }
        public IReadOnlyList<WindingPoint> ExternalTerminal(bool positive)
        {
            var cell=CellContact(positive?0:Model.CellCount-1,positive);
            var start=cell[cell.Count-1]; int sign=positive?-1:1;
            double z=Math.Min(start.Z,-Footprint.BodyHeightM*.5);
            return Distinct(new[] {start,new WindingPoint(start.X,0,z),
                new WindingPoint(sign*Footprint.PinPitchM*.5,0,z),new WindingPoint(sign*Footprint.PinPitchM*.5,0,-Footprint.BodyHeightM*.5)});
        }
        private static IReadOnlyList<WindingPoint> Distinct(IEnumerable<WindingPoint> points)
        {
            var result=new List<WindingPoint>();
            foreach(var p in points) if(result.Count==0||p.Distance(result[result.Count-1])>1e-15) result.Add(p);
            return result.AsReadOnly();
        }
        public string DisplayConvention => "Cutaway carbon-coated collectors and separators. Accessible area enhancement is retained material input, not extracted from display texture. Module link is internal and has no exposed midpoint pin; the electrical model is a matched-cell aggregate, not an independent cell-balancing solve.";
    }
}
