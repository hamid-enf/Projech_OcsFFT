using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum NativeBodyCoverage
    {
        DeclaredFootprint,
        NonPhysicalMarker,
        Unresolved
    }
    /// <summary>Explicit native-body coverage; unsupported construction is never a generic substitute.</summary>
    public sealed class NativeBodyBounds
    {
        public ComponentInstanceId Owner { get; }
        public NativeBodyCoverage Coverage { get; }
        public PhysicalBodySet Bodies { get; }
        public string Reason { get; }
        public string PackageId { get; }
        private NativeBodyBounds(LabProject project,ComponentInstanceId owner,Placement? proposed)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            var component=project.Graph.Component(owner)??throw new ArgumentException("Native body owner does not exist.");
            if(project.PhysicalParts.TryGet(owner,out _))
                throw new ArgumentException("A retained construction must use its original package, not a native footprint substitute.");
            Owner=owner;
            if(component.Definition.Value=="reference.voltage")
            {
                Coverage=NativeBodyCoverage.NonPhysicalMarker;
                Reason="Electrical datum marker has no package solid; its screen glyph is not an insertion obstacle.";
                return;
            }
            var template=PartLibrary.Resolve(component,project.Values);
            if(template?.Footprint==null)
            {
                Coverage=NativeBodyCoverage.Unresolved;
                Reason="No explicit resolvable native package footprint. No fallback cube is accepted as mechanical evidence.";
                return;
            }
            var f=template.Footprint;
            PackageId=f.PackageId;
            if(!project.Placements.TryGet(owner,out var pose))
                throw new ArgumentException("Native package lacks its authoritative placement: "+owner);
            if(proposed.HasValue) pose=proposed.Value;
            PhysicalMountGeometry.RequirePose(pose);
            if(!project.Values.TryGet(owner,out var value))
            {
                Coverage=NativeBodyCoverage.Unresolved;
                Reason="Missing configured native value; package-bound custom construction cannot be reviewed.";
                return;
            }
            if(NativeConstructionReserve.TryCreate(component,value,f,pose,out var constructionBodies,out var constructionReason))
            {
                Bodies=constructionBodies;
                Coverage=NativeBodyCoverage.DeclaredFootprint;
                Reason=constructionReason;
                return;
            }
            var passive=value.Passive;
            if(value.Magnetic!=null||value.Potentiometer!=null||passive?.Tuning!=null||
                passive?.Winding!=null||passive?.Construction!=null||passive?.FilmRoll!=null||
                passive?.Layered!=null||passive?.Oxide!=null||passive?.DoubleLayer!=null)
            {
                Coverage=NativeBodyCoverage.Unresolved;
                Reason="Configured native construction owns additional geometry. Footprint-only body substitution is refused; inspect its dedicated geometry before claiming mixed-scene clearance.";
                return;
            }
            if(f.Style==FootprintStyle.Potentiometer||f.Style==FootprintStyle.MagneticAssembly||
                f.Style==FootprintStyle.AirVariable||f.Style==FootprintStyle.CeramicTrimmer)
            {
                Coverage=NativeBodyCoverage.Unresolved;
                Reason="Moving/compound native package requires its dedicated actuator or magnetic geometry envelope.";
                return;
            }
            double length=f.BodyLengthM;
            double width=f.BodyWidthM;
            double height=f.BodyHeightM;
            switch(f.Style)
            {
                case FootprintStyle.Axial:
                case FootprintStyle.AxialCan:
                case FootprintStyle.AirSolenoid:
                case FootprintStyle.FerriteRod:
                    height=Math.Max(height,width);
                    break;
                case FootprintStyle.RadialDisc:
                    height=Math.Max(height,length);
                    break;
                case FootprintStyle.RadialCan:
                case FootprintStyle.LedRadial:
                case FootprintStyle.RgbLedRadial:
                case FootprintStyle.RadialDrum:
                case FootprintStyle.Toroid:
                case FootprintStyle.CoinCan:
                    length=Math.Max(length,width);
                    width=length;
                    break;
                case FootprintStyle.RadialBead:
                case FootprintStyle.RadialFilmCylinder:
                case FootprintStyle.Bobbin:
                case FootprintStyle.LaminatedChoke:
                case FootprintStyle.PhotodiodeWindow:
                case FootprintStyle.SupercapModule:
                case FootprintStyle.AxialBox:
                case FootprintStyle.RadialBox:
                case FootprintStyle.Module:
                    break;
                case FootprintStyle.SmdChipCarrier:
                case FootprintStyle.SmdCanCarrier:
                case FootprintStyle.SmdMoldedCarrier:
                case FootprintStyle.SmdShieldedCarrier:
                    length=Math.Max(length,f.PinPitchM+.0014);
                    break;
                default:
                    Coverage=NativeBodyCoverage.Unresolved;
                    Reason="Unknown native package style; no generic dimension inference performed.";
                    return;
            }
            double allowance=.0003+.05*Math.Max(length,Math.Max(width,height));
            Bodies=new PhysicalBodySet(new[] {
                new PlanarBodyBox(pose.X,pose.Y,pose.Z,length*.5+allowance,
                    width*.5+allowance,height*.5+allowance,pose.RotationRadians,"declared-native-package-reserve")
            });
            Coverage=NativeBodyCoverage.DeclaredFootprint;
            Reason="Conservative declared native package reserve with explicit finish allowance. Not manufacturer CAD, conductor clearance or proof that every rendered overlay is enclosed.";
        }
        public static NativeBodyBounds Inspect(LabProject project,ComponentInstanceId owner)
        {
            return new NativeBodyBounds(project,owner,null);
        }
        public static NativeBodyBounds Inspect(LabProject project,ComponentInstanceId owner,Placement proposed)
        {
            return new NativeBodyBounds(project,owner,proposed);
        }
        public string Describe()
        {
            var text=new StringBuilder("Native package body coverage\n");
            text.Append("Owner: ").AppendLine(Owner.Value);
            text.Append("Coverage: ").AppendLine(Coverage.ToString());
            text.Append("Package: ").AppendLine(PackageId??"none");
            text.AppendLine(Reason);
            if(Bodies!=null)
            {
                var box=Bodies.Envelope;
                text.Append("World reserve min/max X (m): ")
                    .Append(box.MinX.ToString("G17",CultureInfo.InvariantCulture)).Append(" / ")
                    .AppendLine(box.MaxX.ToString("G17",CultureInfo.InvariantCulture));
                text.AppendLine("A declared footprint reserve is a conservative interaction guard, not full-scene mechanical acceptance.");
            }
            return text.ToString();
        }
    }
}
