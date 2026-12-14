using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum PotentiometerBodyStyle { RotaryCan, LinearSlider, ScrewTrimmer }
    public sealed class PotentiometerPackage
    {
        public string Id { get; }
        public PotentiometerBodyStyle Style { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public double ActuatorHeight { get; }
        public double ActuatorWidth { get; }
        public double Travel { get; }
        public double SweepRadians { get; }
        public Provenance Provenance { get; }
        public PotentiometerPackage(string id,PotentiometerBodyStyle style,double length,double width,double height,double actuatorHeight,double actuatorWidth,double travel,double sweepRadians,Provenance provenance)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||!Enum.IsDefined(typeof(PotentiometerBodyStyle),style)||string.IsNullOrWhiteSpace(provenance?.Reference))
                throw new ArgumentException("Explicit attributed potentiometer package identity and style required.");
            Bound(length,.002,.15);
            Bound(width,.002,.08);
            Bound(height,.001,.06);
            Bound(actuatorHeight,.0001,.05);
            Bound(actuatorWidth,.0002,Math.Min(length,width));
            Bound(travel,0,length*.85);
            Bound(sweepRadians,.1,2*Math.PI);
            if(style==PotentiometerBodyStyle.LinearSlider&&travel<=actuatorWidth) throw new ArgumentException("Slider travel must exceed handle width.");
            Id=id;
            Style=style;
            Length=length;
            Width=width;
            Height=height;
            ActuatorHeight=actuatorHeight;
            ActuatorWidth=actuatorWidth;
            Travel=travel;
            SweepRadians=sweepRadians;
            Provenance=provenance;
        }
        private static void Bound(double value,double minimum,double maximum)
        {
            if(!double.IsFinite(value)||value<minimum||value>maximum) throw new ArgumentException("Finite bounded physical potentiometer dimension required.");
        }
        public double ActuatorX(double position)
        {
            RequirePosition(position);
            return Style==PotentiometerBodyStyle.LinearSlider?(position-.5)*Travel:0;
        }
        public double ActuatorAngle(double position)
        {
            RequirePosition(position);
            return Style==PotentiometerBodyStyle.LinearSlider?0:(position-.5)*SweepRadians;
        }
        private static void RequirePosition(double position)
        {
            if(!double.IsFinite(position)||position<0||position>1) throw new ArgumentException("Physical actuator fraction must lie in [0,1].");
        }
        public void RequireEnvelope(PartFootprint footprint)
        {
            if(footprint==null||Length>footprint.BodyLengthM+1e-12||Width>footprint.BodyWidthM+1e-12||Height+ActuatorHeight>footprint.BodyHeightM+1e-12)
                throw new ArgumentException("Potentiometer fixed body plus separate actuator exceed registered placement envelope.");
        }
        public static PotentiometerPackage ForDefinition(string id)
        {
            if(!PotentiometerModel.Supports(id)) throw new ArgumentException("Unknown physical potentiometer definition.");
            var source=new Provenance(SourceKind.UserDefined,"Explicit representative potentiometer dimensions; not manufacturer CAD or a manufacturer pinout");
            if(id=="potentiometer.slide.educational")
                return new PotentiometerPackage("POT-SLIDER-EDU",PotentiometerBodyStyle.LinearSlider,.04,.009,.006,.006,.003,.03,Math.PI,source);
            if(id=="potentiometer.trimmer.educational")
                return new PotentiometerPackage("POT-TRIMMER-EDU",PotentiometerBodyStyle.ScrewTrimmer,.009,.007,.005,.001,.003,0,1.5*Math.PI,source);
            return new PotentiometerPackage("POT-ROTARY-EDU",PotentiometerBodyStyle.RotaryCan,.016,.016,.008,.009,.005,0,1.5*Math.PI,source);
        }
        public PartFootprint Footprint()
        {
            return new PartFootprint(Id,FootprintStyle.Potentiometer,Length,Width,Height+ActuatorHeight,Length*.7,.0006);
        }
        public string Describe()
        {
            return Id+": "+Style+"; independent fixed body "+Length+" x "+Width+" x "+Height+" m; separate actuator height "+ActuatorHeight+
                " m. Pins are explicit A, W, B in inline index order; package origin is centre of complete body/actuator placement envelope. Electrical track resistance, taper and contact law never derive from these external dimensions. "+Provenance;
        }
    }
    public static class PotentiometerLibrary
    {
        public static PartTemplate[] Extend(PartTemplate[] templates)
        {
            var result=new List<PartTemplate>(templates??throw new ArgumentNullException(nameof(templates)));
            foreach(string id in new[] {"potentiometer.rotary.educational","potentiometer.slide.educational","potentiometer.trimmer.educational"})
            {
                if(result.Any(t=>t.Definition.Value==id)) throw new ArgumentException("Duplicate potentiometer catalog ID.");
                var package=PotentiometerPackage.ForDefinition(id);
                var model=PotentiometerModel.Educational(id);
                var label=package.Style==PotentiometerBodyStyle.LinearSlider?"Slide potentiometer":package.Style==PotentiometerBodyStyle.ScrewTrimmer?"Screw trimmer potentiometer":"Rotary potentiometer";
                result.Add(new PartTemplate(new ComponentDefinitionId(id),label+" · educational independent track/contact","POT","ohm",model.Primary(),false,
                    Solver.ElementKind.Resistor,"RV",new[] {
                        new PinDefinition("A",PinElectricalType.Passive,1),
                        new PinDefinition("W",PinElectricalType.Passive,2),
                        new PinDefinition("B",PinElectricalType.Passive,3)
                    },PartCategory.Passives,package.Footprint(),technologyName:package.Style+" · explicit three-terminal resistive track"));
            }
            return result.ToArray();
        }
    }
}
