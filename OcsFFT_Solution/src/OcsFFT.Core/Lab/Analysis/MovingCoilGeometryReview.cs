using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilGeometryReview
    {
        public double EnvelopeVolume { get; }
        public double NominalDisplayRadius { get; }
        public double DeclaredPistonArea { get; }
        public double DeclaredBackVolume { get; }
        public double DisplayDiscArea { get; }
        public double Position { get; }
        public double ConeInnerZ { get; }
        public double ConeOuterZ { get; }
        public double CoilBottomZ { get; }
        public double CoilTopZ { get; }
        public double AllowedDisplacement { get; }
        public double SweptVolumeMagnitude { get; }
        public double CavityVolumeFraction { get; }
        public MovingCoilGeometryReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained moving geometry required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving coil required.");
            var p=part.Analog.Package;
            Position=run.Samples[endpoint].State(run.Layout,part,IntegratedCircuits.MovingCoilModel.Position);
            EnvelopeVolume=p.Length*p.Width*p.Height;
            NominalDisplayRadius=Math.Min(p.Length,p.Width)*.46;
            DisplayDiscArea=Math.PI*NominalDisplayRadius*NominalDisplayRadius;
            DeclaredPistonArea=m.V("pistonArea");
            DeclaredBackVolume=m.V("backVolume");
            AllowedDisplacement=m.V("maximumPosition");
            ConeInnerZ=p.Height*.02+Position;
            ConeOuterZ=p.Height*.36+Position;
            CoilBottomZ=-p.Height*.14+Position;
            CoilTopZ=p.Height*.019+Position;
            SweptVolumeMagnitude=Math.Abs(Position)*DeclaredPistonArea;
            CavityVolumeFraction=SweptVolumeMagnitude/DeclaredBackVolume;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual fixed basket and displaced explanatory cone geometry\n");
            text.AppendLine("Retained displacement "+N(Position)+" m; declared travel magnitude "+N(AllowedDisplacement)+" m");
            text.AppendLine("Display cone inner/outer local Z "+N(ConeInnerZ)+" / "+N(ConeOuterZ)+" m; display coil lower/upper center Z "+N(CoilBottomZ)+" / "+N(CoilTopZ)+" m");
            text.AppendLine("Fixed envelope volume "+N(EnvelopeVolume)+" m³; independent declared back-cavity volume "+N(DeclaredBackVolume)+" m³");
            text.AppendLine("Display nominal disc area "+N(DisplayDiscArea)+" m²; independent effective piston area "+N(DeclaredPistonArea)+" m²");
            text.AppendLine("Geometric Sd*abs(x) swept volume "+N(SweptVolumeMagnitude)+" m³; fraction of declared cavity "+N(CavityVolumeFraction));
            text.AppendLine("Piston area, cavity volume, moving mass, Bl and suspension are independent attributed assumptions, not reverse-engineered from rendering. The basket envelope need not contain the external enclosure volume. Graphic coil turns do not set L or wire length. Local Z values are before retained pose transformation. This diagnostic does not perform cone/basket collision, mechanical clearance, nonlinear gas, rubber strain or damage analysis; no hard-stop force is added from graphic overlap. A large swept-volume fraction exposes a limitation of the declared linear acoustic compliance rather than silently changing its law.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("quantity,unit,value\n");
            void Row(string name,string unit,double value) => text.AppendLine(name+","+unit+","+N(value));
            Row("fixed_envelope_volume","m3",EnvelopeVolume);
            Row("display_disc_area","m2",DisplayDiscArea);
            Row("declared_piston_area","m2",DeclaredPistonArea);
            Row("declared_back_volume","m3",DeclaredBackVolume);
            Row("actual_displacement","m",Position);
            Row("display_cone_inner_Z","m",ConeInnerZ);
            Row("display_cone_outer_Z","m",ConeOuterZ);
            Row("display_coil_lower_center_Z","m",CoilBottomZ);
            Row("display_coil_upper_center_Z","m",CoilTopZ);
            Row("Sd_abs_x","m3",SweptVolumeMagnitude);
            Row("swept_volume_fraction","1",CavityVolumeFraction);
            return text.ToString();
        }
    }
}
