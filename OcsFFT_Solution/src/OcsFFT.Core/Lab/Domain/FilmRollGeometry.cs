using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public readonly struct FilmRollSection
    {
        public double Angle { get; }
        public double InnerRadius { get; }
        public double OuterRadius { get; }
        public FilmRollSection(double angle,double inner,double outer)
        {
            Angle=angle; InnerRadius=inner; OuterRadius=outer;
        }
    }
    public sealed class FilmRollGeometry
    {
        public FilmRollModel Model { get; }
        public PartFootprint Footprint { get; }
        public IReadOnlyList<FilmRollSection> FirstFoil { get; }
        public IReadOnlyList<FilmRollSection> SecondFoil { get; }
        public IReadOnlyList<FilmRollSection> FirstDielectric { get; }
        public IReadOnlyList<FilmRollSection> SecondDielectric { get; }
        public IReadOnlyList<WindingPoint> FirstTab { get; }
        public IReadOnlyList<WindingPoint> SecondTab { get; }
        public double Width => Model["activeWidth"].Typ;
        public double FirstTabLengthMetres { get; }
        public double SecondTabLengthMetres { get; }
        private FilmRollGeometry(FilmRollModel model,PartFootprint footprint)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.ValidatePackage(footprint);
            Footprint=footprint;
            double r=model["mandrelRadius"].Typ,t=model["foilThickness"].Typ,d=model["filmThickness"].Typ;
            FirstFoil=Sections(r,t,model.Turns);
            FirstDielectric=Sections(r+t,d,model.Turns);
            SecondFoil=Sections(r+t+d,t,model.Turns);
            SecondDielectric=Sections(r+2*t+d,d,model.Turns-1);
            FirstTab=Tab(-1,FirstFoil[FirstFoil.Count-1]);
            SecondTab=Tab(1,SecondFoil[SecondFoil.Count-1]);
            FirstTabLengthMetres=Length(FirstTab);
            SecondTabLengthMetres=Length(SecondTab);
        }
        public static FilmRollGeometry Create(FilmRollModel model,PartFootprint footprint)
        {
            return new FilmRollGeometry(model,footprint);
        }
        private IReadOnlyList<FilmRollSection> Sections(double startRadius,double thickness,int turns)
        {
            int intervals=turns*48;
            var sections=new List<FilmRollSection>(intervals+1);
            for(int i=0;i<=intervals;i++)
            {
                double fraction=i/(double)intervals;
                double radius=startRadius+Model.Pitch*turns*fraction;
                sections.Add(new FilmRollSection(2*Math.PI*turns*fraction,radius,radius+thickness));
            }
            return sections.AsReadOnly();
        }
        public WindingPoint SurfacePoint(FilmRollSection section,bool outer,double axial)
        {
            double radius=outer?section.OuterRadius:section.InnerRadius;
            return new WindingPoint(axial,radius*Math.Cos(section.Angle),radius*Math.Sin(section.Angle));
        }
        private IReadOnlyList<WindingPoint> Tab(int sign,FilmRollSection end)
        {
            double radial=.5*(end.InnerRadius+end.OuterRadius);
            double half=Footprint.BodyLengthM*.5;
            double outside=Model.OuterRadius+Footprint.LeadDiameterM;
            var result=new List<WindingPoint>();
            // Separate tabs attach at the outer end of each continuous foil,
            // matching the one-end charging assumption of the ESR estimate.
            result.Add(new WindingPoint(sign*Width*.5,radial,0));
            result.Add(new WindingPoint(sign*half,radial,0));
            if(Footprint.AxialLeads)
                result.Add(new WindingPoint(sign*half,0,0));
            else
            {
                result.Add(new WindingPoint(sign*half,outside,0));
                result.Add(new WindingPoint(sign*half,outside,-Footprint.BodyHeightM*.5));
                result.Add(new WindingPoint(sign*Footprint.PinPitchM*.5,0,-Footprint.BodyHeightM*.5));
            }
            return result.AsReadOnly();
        }
        private static double Length(IReadOnlyList<WindingPoint> points)
        {
            double length=0;
            for(int i=1;i<points.Count;i++) length+=points[i].Distance(points[i-1]);
            return length;
        }
        public static bool IsCutawayAngle(double angle)
        {
            double phase=angle%(2*Math.PI);
            return phase>Math.PI*.15&&phase<Math.PI*.48;
        }
        public double FirstFoilVolumeMetres3 => Model.FirstElectrodeLength*Width*Model["foilThickness"].Typ;
        public double SecondFoilVolumeMetres3 => Model.SecondElectrodeLength*Width*Model["foilThickness"].Typ;
        public double ActiveDielectricVolumeMetres3 => Model.ActiveInterfaceLength()*Width*Model["filmThickness"].Typ;
    }
}
