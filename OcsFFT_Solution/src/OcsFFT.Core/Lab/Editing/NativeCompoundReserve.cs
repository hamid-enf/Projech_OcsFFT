using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Dedicated broad-phase reserves for configured native constructions.
    /// Uses the same validated construction geometry as the renderer, plus the
    /// declared closed enclosure. Does not replace leads by invented contacts,
    /// rescale an oversized construction, or certify conductor clearance.
    /// </summary>
    internal static class NativeCompoundReserve
    {
        private sealed class Envelope
        {
            private double _x0,_x1,_y0,_y1,_z0,_z1;
            internal Envelope(PartFootprint footprint)
            {
                _x1=footprint.BodyLengthM*.5; _x0=-_x1;
                _y1=footprint.BodyWidthM*.5; _y0=-_y1;
                _z1=footprint.BodyHeightM*.5; _z0=-_z1;
            }
            internal void Point(double x,double y,double z,double radius=0)
            {
                if(!double.IsFinite(x)||!double.IsFinite(y)||!double.IsFinite(z)
                    ||!double.IsFinite(radius)||radius<0)
                    throw new ArgumentException("Finite configured construction reserve coordinates required.");
                _x0=Math.Min(_x0,x-radius); _x1=Math.Max(_x1,x+radius);
                _y0=Math.Min(_y0,y-radius); _y1=Math.Max(_y1,y+radius);
                _z0=Math.Min(_z0,z-radius); _z1=Math.Max(_z1,z+radius);
            }
            internal void Box(double x,double y,double z,double halfX,double halfY,double halfZ)
            {
                if(halfX<0||halfY<0||halfZ<0)
                    throw new ArgumentException("Ordered configured construction reserve dimensions required.");
                Point(x-halfX,y-halfY,z-halfZ);
                Point(x+halfX,y+halfY,z+halfZ);
            }
            internal void Path(IEnumerable<WindingPoint> points,double radius)
            {
                foreach(var p in points) Point(p.X,p.Y,p.Z,radius);
            }
            internal void MechanicalPath(IEnumerable<MechanicalLocalPoint> points,double radius)
            {
                foreach(var p in points) Point(p.X,p.Y,p.Z,radius);
            }
            internal PhysicalBodySet Build(Placement pose,string role)
            {
                double finish=.0003+.05*Math.Max(_x1-_x0,Math.Max(_y1-_y0,_z1-_z0));
                var local=new ProjectPhysicalEnvelope(_x0-finish,_x1+finish,
                    _y0-finish,_y1+finish,_z0-finish,_z1+finish);
                return new PhysicalBodySet(new[]{PlanarBodyBox.FromLocal(local,pose,role)});
            }
        }

        internal static bool TryCreate(ComponentInstance component,PartValue value,
            PartFootprint footprint,Placement pose,out PhysicalBodySet bodies,out string reason)
        {
            bodies=null; reason=null;
            var envelope=new Envelope(footprint);
            var passive=value.Passive;
            string role;
            if(passive?.FilmRoll!=null)
            {
                var g=FilmRollGeometry.Create(passive.FilmRoll,footprint);
                envelope.Box(0,0,0,g.Width*.5,g.Model.OuterRadius,g.Model.OuterRadius);
                envelope.Path(g.FirstTab,footprint.LeadDiameterM*.5);
                envelope.Path(g.SecondTab,footprint.LeadDiameterM*.5);
                role="native-film-roll-shell-and-validated-tabs";
            }
            else if(passive?.Oxide!=null)
            {
                var g=OxideCapacitorGeometry.Create(passive.Oxide,footprint);
                double halfY=g.Model.IsPellet?g.Model["pelletWidth"].Typ*.5:g.Model.OutsideRadius;
                envelope.Box(0,0,g.CentreHeight,g.HalfLength,halfY,g.Height*.5);
                envelope.Path(g.TerminalPath(true),footprint.LeadDiameterM*.5);
                envelope.Path(g.TerminalPath(false),footprint.LeadDiameterM*.5);
                role="native-oxide-package-and-validated-collector-paths";
            }
            else if(passive?.DoubleLayer!=null)
            {
                var g=DoubleLayerCapacitorGeometry.Create(passive.DoubleLayer,footprint);
                for(int cell=0;cell<g.Model.CellCount;cell++)
                {
                    envelope.Box(g.CellOffset(cell),0,0,g.Model.OutsideRadius,g.Model.OutsideRadius,
                        g.Model["activeWidth"].Typ*.5);
                    envelope.Path(g.CellContact(cell,true),footprint.LeadDiameterM*.5);
                    envelope.Path(g.CellContact(cell,false),footprint.LeadDiameterM*.5);
                }
                envelope.Path(g.ModuleSeriesLink(),footprint.LeadDiameterM*.5);
                envelope.Path(g.ExternalTerminal(true),footprint.LeadDiameterM*.5);
                envelope.Path(g.ExternalTerminal(false),footprint.LeadDiameterM*.5);
                role="native-double-layer-cell-inventory-and-shell";
            }
            else if(passive?.Winding!=null)
            {
                var g=WoundInductorGeometry.Create(passive.Winding,footprint);
                double radius=g.Model["insulatedDiameter"].Typ*.5;
                envelope.Path(g.Winding,radius);
                envelope.Path(g.FirstTermination,radius);
                envelope.Path(g.SecondTermination,radius);
                if(g.Model.IsToroid)
                    envelope.Box(0,0,0,g.Model["coreOuterRadius"].Typ,g.Model["coreOuterRadius"].Typ,
                        g.Model["coreHeight"].Typ*.5);
                else if(g.Model.IsVertical)
                {
                    double wire=g.Model["insulatedDiameter"].Typ;
                    double flange=Math.Min(footprint.BodyWidthM*.45,g.Model["windingRadius"].Typ+2*wire);
                    envelope.Box(0,0,0,Math.Max(flange,g.Model["coreOuterRadius"].Typ),
                        Math.Max(flange,g.Model["coreOuterRadius"].Typ),g.Model["windingLength"].Typ*.5+2*wire);
                }
                else
                    envelope.Box(0,0,0,footprint.BodyLengthM*.5,g.Model["coreOuterRadius"].Typ,
                        g.Model["coreOuterRadius"].Typ);
                role="native-validated-winding-core-and-termination-inventory";
            }
            else if(passive?.Construction!=null)
            {
                var g=ConstructedInductorGeometry.Create(passive.Construction,footprint);
                // The validated model owns both the core/printed stack and the
                // winding. Termination paths may extend beyond the closed case.
                envelope.Box(0,0,g.CentreHeight,g.Model.Radius,g.Model.Radius,g.Model.Height*.5);
                double radius=Math.Max(g.Model["conductorWidth"].Typ,g.Model["conductorThickness"].Typ)*.5
                    +g.Model["insulationThickness"].Typ;
                envelope.Path(g.Winding,radius);
                envelope.Path(g.FirstTermination,radius);
                envelope.Path(g.SecondTermination,radius);
                role="native-constructed-core-stack-and-actual-termination-paths";
            }
            else if(passive?.Tuning!=null)
            {
                var g=MechanicalTuningGeometry.Create(passive.Tuning,footprint);
                envelope.MechanicalPath(g.WindingCentreline,g.WireRadiusMetres);
                envelope.MechanicalPath(g.StartTermination,g.WireRadiusMetres);
                envelope.MechanicalPath(g.EndTermination,g.WireRadiusMetres);
                foreach(var plate in g.Plates)
                {
                    // A full swept disc reserves every actuator position,
                    // rather than only the current sampled semicircular plate.
                    double radial=plate.OuterRadiusMetres;
                    double axial=plate.AxialCentreMetres;
                    if(g.HorizontalShaft)
                        envelope.Box(0,axial,0,radial,plate.ThicknessMetres*.5,radial);
                    else
                        envelope.Box(0,0,footprint.BodyHeightM*.32+axial,
                            radial,radial,plate.ThicknessMetres*.5);
                }
                if(g.Plates.Count>0)
                {
                    double hub=g.Model["hubRadius"].Typ;
                    if(g.HorizontalShaft)
                        envelope.Box(0,-footprint.BodyWidthM*.46,0,hub*1.62,hub*.12,hub*1.62);
                    else
                        envelope.Box(0,0,footprint.BodyHeightM*.45,hub*.73,hub*.73,hub*.13);
                }
                else
                {
                    // The inserted-core geometry constructor checks its full
                    // declared stroke. Reserve the entire actuator interval.
                    double stroke=g.Model["stroke"].Typ;
                    double shaft=footprint.BodyHeightM*.1;
                    envelope.Box(0,0,shaft*.5,g.CoreRadiusMetres,g.CoreRadiusMetres,stroke+shaft*.5);
                    envelope.Box(0,0,stroke+shaft,g.CoreRadiusMetres*.4,
                        footprint.BodyWidthM*.0125,footprint.BodyHeightM*.005);
                }
                role="native-mechanical-full-stroke-and-plate-sweep";
            }
            else if(value.Magnetic!=null)
            {
                var construction=value.Magnetic.Transformer;
                if(construction!=null)
                {
                    TransformerGeometry.RequirePackageEnvelope(construction,footprint);
                    var g=new TransformerGeometry(construction);
                    foreach(var box in g.CoreBoxes)
                        envelope.Box(box.Centre.X,box.Centre.Y,box.Centre.Z,
                            box.Length*.5,box.Width*.5,box.Height*.5);
                    foreach(var path in g.Windings)
                        foreach(var p in path.Points) envelope.Point(p.X,p.Y,p.Z,path.WireRadius);
                    foreach(var p in g.CoreRing) envelope.Point(p.X,p.Y,p.Z,g.CoreRingTubeRadius);
                    double lead=construction.Value("leadDiameter")*.5;
                    for(int index=0;index<construction.WindingCount*2;index++)
                    {
                        double x=((double)index/(construction.WindingCount*2-1)-.5)*footprint.PinPitchM;
                        envelope.Point(x,0,-footprint.BodyHeightM*.5,lead);
                        envelope.Point(x,construction.Value("windingRadius")*1.1,
                            -construction.Value("bodyHeight")*.35,lead);
                        if(index%2==0)
                            envelope.Box(x,-construction.Value("bodyWidth")*.45,
                                construction.Value("bodyHeight")*.45,.0004,.0004,.0001);
                    }
                }
                else
                {
                    // The legacy shared-core renderer declares two/three
                    // winding pairs distributed over this specific footprint.
                    // Include its exit roots and polarity-dot finish explicitly.
                    if(footprint.Style!=FootprintStyle.MagneticAssembly
                        ||component.Pins.Count!=value.Magnetic.WindingCount*2)
                        throw new ArgumentException("Magnetic package requires complete winding pairs and its shared-core footprint.");
                    envelope.Box(0,0,0,Math.Max(footprint.BodyLengthM*.5,footprint.PinPitchM*.5),
                        footprint.BodyWidthM*.5,footprint.BodyHeightM*.5);
                    envelope.Box(0,-footprint.BodyWidthM*.4,footprint.BodyHeightM*.4,
                        footprint.PinPitchM*.5+footprint.LeadDiameterM*.8,
                        footprint.LeadDiameterM*.8,.0001);
                }
                envelope.Box(0,0,0,footprint.PinPitchM*.5+footprint.LeadDiameterM,
                    footprint.BodyWidthM*.5,footprint.BodyHeightM*.5);
                role="native-shared-magnetic-core-and-winding-inventory";
            }
            else return false;
            bodies=envelope.Build(pose,role);
            reason="Dedicated validated construction reserve: "+role
                +". Includes declared enclosure, configured construction and finish allowance; not full-scene CAD, conductor-clearance or electrical-clearance certification.";
            return true;
        }
    }
}
