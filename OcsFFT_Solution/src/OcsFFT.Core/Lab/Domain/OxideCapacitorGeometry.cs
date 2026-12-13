using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class OxideCapacitorGeometry
    {
        public OxideCapacitorModel Model { get; }
        public PartFootprint Footprint { get; }
        public IReadOnlyList<WindingPoint> AnodeSpiral { get; }
        public IReadOnlyList<WindingPoint> ReturnSpiral { get; }
        public double CarrierTop => -Footprint.BodyHeightM*.3;
        public double CentreHeight => Model.IsCarrier?CarrierTop+Footprint.LeadDiameterM*.12+Height*.5:0;
        public double Height => Model.IsPellet?Model["pelletHeight"].Typ:Model.IsAxial?2*Model.OutsideRadius:Model["activeWidth"].Typ;
        public double HalfLength => Model.IsPellet?Model["pelletLength"].Typ*.5:Model.IsAxial?Model["activeWidth"].Typ*.5:Model.OutsideRadius;
        private OxideCapacitorGeometry(OxideCapacitorModel model,PartFootprint footprint)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.ValidatePackage(footprint);
            Footprint=footprint;
            var first=new List<WindingPoint>(); var second=new List<WindingPoint>();
            if(!model.IsPellet)
                for(int i=0;i<=model.Turns*64;i++)
                {
                    double turns=i/64.0,angle=2*Math.PI*turns;
                    double radius=model["mandrelRadius"].Typ+model.Pitch*turns;
                    first.Add(new WindingPoint(radius*Math.Cos(angle),radius*Math.Sin(angle),0));
                    radius+=model.Pitch*.5;
                    second.Add(new WindingPoint(radius*Math.Cos(angle),radius*Math.Sin(angle),0));
                }
            AnodeSpiral=first.AsReadOnly(); ReturnSpiral=second.AsReadOnly();
        }
        public static OxideCapacitorGeometry Create(OxideCapacitorModel model,PartFootprint footprint)
        {
            return new OxideCapacitorGeometry(model,footprint);
        }
        public WindingPoint ToPackage(double radialX,double radialY,double axial)
        {
            return Model.IsAxial?new WindingPoint(axial,radialX,radialY):new WindingPoint(radialX,radialY,axial+CentreHeight);
        }
        public IReadOnlyList<WindingPoint> TerminalPath(bool positive)
        {
            int sign=positive?-1:1;
            var path=new List<WindingPoint>();
            double clearance=Footprint.LeadDiameterM*.4;
            if(Model.IsPellet)
            {
                double x=sign*HalfLength;
                double y=positive?0:-Model["pelletWidth"].Typ*.51;
                path.Add(new WindingPoint(x,y,CentreHeight));
                path.Add(new WindingPoint(x+sign*clearance,y,CentreHeight));
                path.Add(new WindingPoint(x+sign*clearance,y,CentreHeight-Height*.5-clearance));
                path.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,CentreHeight-Height*.5-clearance));
                path.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,-Footprint.BodyHeightM*.5));
            }
            else
            {
                var source=positive?AnodeSpiral[AnodeSpiral.Count-1]:ReturnSpiral[ReturnSpiral.Count-1];
                double radius=Math.Sqrt(source.X*source.X+source.Y*source.Y)+Model["foilThickness"].Typ*.5;
                double axial=sign*Model["activeWidth"].Typ*.5;
                path.Add(ToPackage(radius,0,axial));
                // A thin foil continuation clears the axial face before a
                // thick external contact is drawn, avoiding adjacent foils.
                path.Add(ToPackage(radius,0,axial+sign*clearance));
                if(Model.IsAxial)
                {
                    path.Add(new WindingPoint(sign*(Model["activeWidth"].Typ*.5+clearance),0,0));
                    path.Add(new WindingPoint(sign*Footprint.BodyLengthM*.5,0,0));
                }
                else
                {
                    double outside=Model.OutsideRadius+clearance;
                    double z=CentreHeight+axial+sign*clearance;
                    path.Add(new WindingPoint(sign*outside,0,z));
                    path.Add(new WindingPoint(sign*outside,0,CentreHeight-Height*.5-clearance));
                    path.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,CentreHeight-Height*.5-clearance));
                    path.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,-Footprint.BodyHeightM*.5));
                }
            }
            var distinct=new List<WindingPoint>();
            foreach(var point in path)
                if(distinct.Count==0||point.Distance(distinct[distinct.Count-1])>1e-15) distinct.Add(point);
            return distinct.AsReadOnly();
        }
        public double ApproximateOxideVolume => Model.ActiveArea*Model["oxideThickness"].Typ;
        public double EffectiveConductingVolume => Model.EnvelopeVolume*Model["conductingFraction"].Typ;
        public string DisplayConvention => Model.IsPellet?
            "Cutaway effective pellet with illustrative pore markers. Surface density is retained input, not counted display pores.":
            "Two distinct foil spirals with anode oxide/transport cutaway. Only anode effective area owns oxide storage; return foil is not a second equal series capacitor.";
    }
}
