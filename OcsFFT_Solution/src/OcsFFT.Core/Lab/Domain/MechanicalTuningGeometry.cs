using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class MechanicalSectorPlate
    {
        public int Index { get; }
        public bool Rotor { get; }
        public double AngleRadians { get; }
        public double AxialCentreMetres { get; }
        public double ThicknessMetres { get; }
        public double OuterRadiusMetres { get; }
        public double HubRadiusMetres { get; }
        internal MechanicalSectorPlate(int index,bool rotor,double angle,double axial,double thickness,double radius,double hub)
        { Index=index; Rotor=rotor; AngleRadians=angle; AxialCentreMetres=axial; ThicknessMetres=thickness; OuterRadiusMetres=radius; HubRadiusMetres=hub; }
    }
    public readonly struct MechanicalLocalPoint
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public MechanicalLocalPoint(double x,double y,double z) { X=x; Y=y; Z=z; }
    }
    /// <summary>SI mechanical geometry shared by the renderer and source
    /// fixtures. Package pose rotates/translates it; it never moves pin seats.</summary>
    public sealed class MechanicalTuningGeometry
    {
        public MechanicalTuningModel Model { get; }
        public PartFootprint Footprint { get; }
        public bool HorizontalShaft { get; }
        public double StackLengthMetres { get; }
        public IReadOnlyList<MechanicalSectorPlate> Plates { get; }
        public IReadOnlyList<MechanicalLocalPoint> WindingCentreline { get; }
        public IReadOnlyList<MechanicalLocalPoint> StartTermination { get; }
        public IReadOnlyList<MechanicalLocalPoint> EndTermination { get; }
        public double CoreRadiusMetres { get; }
        public double CoreBottomMetres { get; }
        public double CoreTopMetres { get; }
        public double ShaftTopMetres { get; }
        public int PhysicalTurns { get; }
        public double WireRadiusMetres { get; }
        private MechanicalTuningGeometry(MechanicalTuningModel model,PartFootprint footprint)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            model.ValidatePackage(footprint); Model=model; Footprint=footprint;
            HorizontalShaft=footprint.Style==FootprintStyle.AirVariable;
            var plates=new List<MechanicalSectorPlate>();
            var winding=new List<MechanicalLocalPoint>();
            if(model.Law==MechanicalTuningKind.AnnularSectorCapacitor)
            {
                int gaps=(int)model["activeGaps"].Typ;
                double thickness=model["plateThickness"].Typ,step=thickness+model["plateGap"].Typ;
                StackLengthMetres=gaps*step+thickness;
                for(int i=0;i<=gaps;i++)
                {
                    bool rotor=(i&1)==1;
                    double axial=(i-gaps*.5)*step;
                    plates.Add(new MechanicalSectorPlate(i,rotor,rotor?model.RotorAngleRadians:0,axial,thickness,model["outerRadius"].Typ,model["hubRadius"].Typ));
                }
                // The exact active gap count is adjacent electrode pairs,
                // not the number of decorative lines in the renderer.
                if(plates.Count-1!=gaps) throw new InvalidOperationException("Sector physical gap inventory differs from its electrical geometry.");
            }
            else
            {
                PhysicalTurns=(int)model["turns"].Typ;
                WireRadiusMetres=model["wireDiameter"].Typ*.5;
                CoreRadiusMetres=Math.Sqrt(model["coreArea"].Typ/Math.PI);
                CoreBottomMetres=-model.InsertionMetres;
                CoreTopMetres=CoreBottomMetres+model["stroke"].Typ;
                ShaftTopMetres=CoreTopMetres+footprint.BodyHeightM*.1;
                if(CoreBottomMetres< -footprint.BodyHeightM*.35||ShaftTopMetres>footprint.BodyHeightM*.5)
                    throw new ArgumentException("Core/shaft exceeds declared static body envelope; no invisible overtravel clearance is assumed.");
                int steps=PhysicalTurns*24;
                double radius=model["windingRadius"].Typ;
                for(int i=0;i<=steps;i++)
                {
                    double fraction=i/(double)steps,angle=2*Math.PI*PhysicalTurns*fraction;
                    winding.Add(new MechanicalLocalPoint(radius*Math.Cos(angle),radius*Math.Sin(angle),-model["windingLength"].Typ*(1-fraction)));
                }
                if(radius-WireRadiusMetres<=CoreRadiusMetres)
                    throw new ArgumentException("The declared winding intersects the inserted core; no wire/core geometry is silently reduced.");
            }
            if(model.Law==MechanicalTuningKind.InsertedCoreInductor)
            {
                double outer=model["windingRadius"].Typ+model["wireDiameter"].Typ*2;
                StartTermination=Array.AsReadOnly(new[] {winding[0],new MechanicalLocalPoint(-footprint.PinPitchM*.5,0,-footprint.BodyHeightM*.5)});
                EndTermination=Array.AsReadOnly(new[] {winding[winding.Count-1],new MechanicalLocalPoint(outer,0,0),
                    new MechanicalLocalPoint(outer,0,-footprint.BodyHeightM*.48),new MechanicalLocalPoint(footprint.PinPitchM*.5,0,-footprint.BodyHeightM*.5)});
            }
            else { StartTermination=Array.Empty<MechanicalLocalPoint>(); EndTermination=Array.Empty<MechanicalLocalPoint>(); }
            Plates=new ReadOnlyCollection<MechanicalSectorPlate>(plates);
            WindingCentreline=new ReadOnlyCollection<MechanicalLocalPoint>(winding);
        }
        public static MechanicalTuningGeometry Create(MechanicalTuningModel model,PartFootprint footprint)
        { return new MechanicalTuningGeometry(model,footprint); }
        public IReadOnlyList<MechanicalLocalPoint> PlateBoundary(MechanicalSectorPlate plate,int arcSegments)
        {
            if(plate==null||(plate.Index<0||plate.Index>=Plates.Count||!ReferenceEquals(Plates[plate.Index],plate))||arcSegments<8||arcSegments>128)
                throw new ArgumentException("Select a plate from this mechanical geometry and a bounded semicircle segmentation.");
            var points=new List<MechanicalLocalPoint>();
            for(int i=0;i<=arcSegments;i++)
            {
                double angle=plate.AngleRadians+i*Math.PI/arcSegments;
                points.Add(PlatePoint(plate.OuterRadiusMetres,angle,plate.AxialCentreMetres));
            }
            for(int i=arcSegments;i>=0;i--)
            {
                double angle=plate.AngleRadians+i*Math.PI/arcSegments;
                points.Add(PlatePoint(plate.HubRadiusMetres,angle,plate.AxialCentreMetres));
            }
            return points.AsReadOnly();
        }
        public MechanicalLocalPoint PlatePoint(double radius,double angle,double axial)
        {
            if(!double.IsFinite(radius)||radius<0||!double.IsFinite(angle)||!double.IsFinite(axial)) throw new ArgumentException("Finite local plate coordinates required.");
            if(HorizontalShaft) return new MechanicalLocalPoint(radius*Math.Cos(angle),axial,radius*Math.Sin(angle));
            return new MechanicalLocalPoint(radius*Math.Cos(angle),radius*Math.Sin(angle),Footprint.BodyHeightM*.32+axial);
        }
        public double AdjacentPlateSurfaceGap(int index)
        {
            if(index<0||index>=Plates.Count-1) throw new ArgumentOutOfRangeException(nameof(index));
            var a=Plates[index]; var b=Plates[index+1];
            return b.AxialCentreMetres-a.AxialCentreMetres-(a.ThicknessMetres+b.ThicknessMetres)*.5;
        }
    }
}
