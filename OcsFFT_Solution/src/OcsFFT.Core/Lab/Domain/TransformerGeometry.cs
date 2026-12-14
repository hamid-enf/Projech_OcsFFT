using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public readonly struct TransformerPoint
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public TransformerPoint(double x,double y,double z)
        {
            if(!double.IsFinite(x)||!double.IsFinite(y)||!double.IsFinite(z)) throw new ArgumentException("Finite transformer geometry point required.");
            X=x;
            Y=y;
            Z=z;
        }
    }
    public sealed class TransformerCoreBox
    {
        public TransformerPoint Centre { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public bool IsBobbin { get; }
        internal TransformerCoreBox(double x,double y,double z,double length,double width,double height,bool bobbin=false)
        {
            Centre=new TransformerPoint(x,y,z);
            Length=length;
            Width=width;
            Height=height;
            IsBobbin=bobbin;
        }
    }
    public sealed class TransformerWindingPath
    {
        public int Winding { get; }
        public int ActualTurns { get; }
        public int DisplayTurns { get; }
        public int DotPathEnd { get; }
        public double WireRadius { get; }
        public IReadOnlyList<TransformerPoint> Points { get; }
        internal TransformerWindingPath(int winding,int actual,int shown,int dot,double radius,List<TransformerPoint> points)
        {
            Winding=winding;
            ActualTurns=actual;
            DisplayTurns=shown;
            DotPathEnd=dot;
            WireRadius=radius;
            Points=points.AsReadOnly();
        }
    }
    public sealed class TransformerGeometry
    {
        public IReadOnlyList<TransformerCoreBox> CoreBoxes { get; }
        public IReadOnlyList<TransformerWindingPath> Windings { get; }
        public IReadOnlyList<TransformerPoint> CoreRing { get; }
        public double CoreRingTubeRadius { get; }
        public TransformerGeometry(TransformerConstruction construction)
        {
            if(construction==null) throw new ArgumentNullException(nameof(construction));
            double length=construction.Value("bodyLength"),width=construction.Value("bodyWidth"),height=construction.Value("bodyHeight");
            double limb=construction.Value("limbWidth"),radius=construction.Value("windingRadius");
            var core=new List<TransformerCoreBox>();
            var windings=new List<TransformerWindingPath>();
            var ring=new List<TransformerPoint>();
            if(construction.Style==TransformerBodyStyle.Toroid)
            {
                double major=Math.Min(length,width)*.32;
                CoreRingTubeRadius=Math.Min(height*.28,major*.32);
                for(int i=0;i<=96;i++)
                {
                    double angle=2*Math.PI*i/96;
                    ring.Add(new TransformerPoint(major*Math.Cos(angle),major*Math.Sin(angle),0));
                }
            }
            else
            {
                double gap=construction.Value("coreGap");
                double conductor=Enumerable.Range(0,construction.WindingCount).Max(i=>construction.Value(TransformerConstruction.Key(i,"wireDiameter"))*.5);
                if(radius+conductor>=height*.5-limb) throw new ArgumentException("Winding envelope intersects a core yoke; no silent coil rescaling.");
                if(gap>height*.2) throw new ArgumentException("Core gap exceeds the explicit renderable centre-limb gap budget.");
                foreach(int sign in new[] {-1,1})
                {
                    core.Add(new TransformerCoreBox(0,0,sign*(height-limb)*.5,length,width,limb));
                    core.Add(new TransformerCoreBox(sign*(length-limb)*.5,0,0,limb,width,height-2*limb));
                    double centreLength=(length-2*limb-gap)*.5;
                    core.Add(new TransformerCoreBox(sign*(gap*.5+centreLength*.5),0,0,centreLength,width*.35,limb));
                }
                if(construction.Style==TransformerBodyStyle.FerriteBobbin)
                {
                    foreach(int sign in new[] {-1,1})
                        core.Add(new TransformerCoreBox(sign*length*.29,0,0,limb*.3,width*.85,height*.68,true));
                }
            }
            for(int winding=0;winding<construction.WindingCount;winding++)
            {
                int actual=(int)construction.Value(TransformerConstruction.Key(winding,"turns"));
                int shown=Math.Min(24,actual);
                double conductor=construction.Value(TransformerConstruction.Key(winding,"wireDiameter"))*.5;
                var points=new List<TransformerPoint>();
                int samples=shown*24;
                for(int sample=0;sample<=samples;sample++)
                {
                    double fraction=(double)sample/samples;
                    double angle=fraction*shown*2*Math.PI;
                    if(construction.Style==TransformerBodyStyle.Toroid)
                    {
                        double major=Math.Min(length,width)*.32;
                        double sector=2*Math.PI*(winding+(fraction*.8+.1))/construction.WindingCount;
                        double small=CoreRingTubeRadius+conductor*2;
                        points.Add(new TransformerPoint((major+small*Math.Cos(angle))*Math.Cos(sector),(major+small*Math.Cos(angle))*Math.Sin(sector),small*Math.Sin(angle)));
                    }
                    else
                    {
                        double centre=(winding-(construction.WindingCount-1)*.5)*length*.52/construction.WindingCount;
                        double span=length*.43/construction.WindingCount;
                        points.Add(new TransformerPoint(centre+(fraction-.5)*span,radius*Math.Cos(angle),radius*Math.Sin(angle)));
                    }
                }
                int dot=construction.Dot(winding)>0?0:1;
                windings.Add(new TransformerWindingPath(winding,actual,shown,dot,conductor,points));
            }
            CoreBoxes=core.AsReadOnly();
            CoreRing=ring.AsReadOnly();
            Windings=windings.AsReadOnly();
        }
        public static void RequirePackageEnvelope(TransformerConstruction construction,PartFootprint footprint)
        {
            if(construction==null||footprint==null) throw new ArgumentNullException();
            if(construction.Value("bodyLength")>footprint.BodyLengthM+1e-12||construction.Value("bodyWidth")>footprint.BodyWidthM+1e-12||construction.Value("bodyHeight")>footprint.BodyHeightM+1e-12)
                throw new ArgumentException("Transformer construction exceeds the registered placement envelope; resize the package definition rather than drawing outside its collision/lead geometry.");
            new TransformerGeometry(construction);
        }
        public string Describe()
        {
            return string.Join("\n",Windings.Select(w=>"Winding "+(w.Winding+1)+": "+w.ActualTurns+" actual turns; "+w.DisplayTurns+" representative turns rendered. Individual hidden layers and insulation thickness are not reconstructed."));
        }
    }
}
