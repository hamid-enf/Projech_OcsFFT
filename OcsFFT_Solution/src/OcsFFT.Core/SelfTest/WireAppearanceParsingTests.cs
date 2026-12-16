using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WireAppearanceParsingTests
    {
        public static void Run()
        {
            RgbAndArgb();
            Units();
            InvalidColors();
            InvalidRadii();
            InvalidModes();
            CultureIndependent();
            DraftPreservation();
        }
        private static void RgbAndArgb()
        {
            var rgb=WireAppearanceInput.Parse("#aBcD12","0.4",WireRoutingMode.Polyline);
            Check(rgb.ColorArgb==0xFFABCD12u,"six RGB digits receive opaque alpha");
            Check(rgb.ColorText=="FFABCD12","colour formatter uses canonical uppercase eight digits");
            var argb=WireAppearanceInput.Parse(" 7Fabcd12 ","0.4",WireRoutingMode.SmoothCurve);
            Check(argb.ColorArgb==0x7FABCD12u,"explicit nonzero alpha is retained");
            Check(argb.Mode==WireRoutingMode.SmoothCurve,"appearance parser retains requested routing policy");
            var dark=WireAppearanceInput.Parse("000000","0.4",WireRoutingMode.Orthogonal);
            Check(dark.ColorArgb==0xFF000000u,"black RGB is not confused with transparent ARGB");
        }
        private static void Units()
        {
            var minimum=WireAppearanceInput.Parse("FFFFFF","0.10",WireRoutingMode.Polyline);
            var maximum=WireAppearanceInput.Parse("FFFFFF","2.50",WireRoutingMode.Polyline);
            Near(minimum.RadiusMetres,WireRoute.MinimumRadiusMetres,"minimum millimetre radius converted once to metres");
            Near(maximum.RadiusMetres,WireRoute.MaximumRadiusMetres,"maximum millimetre radius converted once to metres");
            var exponent=WireAppearanceInput.Parse("FFFFFF","4e-1",WireRoutingMode.Pcb45);
            Near(exponent.RadiusMetres,.0004,"finite scientific notation has explicit millimetre semantics");
            Check(exponent.RadiusMillimetresText=="0.4","radius formatter reports millimetres, not metres");
            var reopened=WireAppearanceInput.Parse(exponent.ColorText,exponent.RadiusMillimetresText,exponent.Mode);
            Near(reopened.RadiusMetres,exponent.RadiusMetres,"formatted appearance values roundtrip in UI units");
        }
        private static void InvalidColors()
        {
            foreach(string color in new[] {null,"","#","FFF","FFFFFFFFF","##FFFFFF","0xFFFFFF","GGFFFFFF","00FFFFFF","FF FF FF","+FFFFFFF"})
                Bad(()=>WireAppearanceInput.Parse(color,".4",WireRoutingMode.Polyline),"invalid colour refused without guessing: "+color);
        }
        private static void InvalidRadii()
        {
            foreach(string radius in new[] {null,"","NaN","Infinity","-Infinity","0","-.4",".0999","2.5001","0,4","1,000","0.4 mm","1e999"})
                Bad(()=>WireAppearanceInput.Parse("FFFFFF",radius,WireRoutingMode.Polyline),"invalid or ambiguous UI radius refused: "+radius);
        }
        private static void InvalidModes()
        {
            Bad(()=>WireAppearanceInput.Parse("FFFFFF",".4",(WireRoutingMode)(-1)),"negative routing enum refused");
            Bad(()=>WireAppearanceInput.Parse("FFFFFF",".4",(WireRoutingMode)4),"unknown positive routing enum refused");
            foreach(WireRoutingMode mode in Enum.GetValues(typeof(WireRoutingMode)))
                Check(WireAppearanceInput.Parse("FFFFFF",".4",mode).Mode==mode,"every declared mode remains available");
        }
        private static void CultureIndependent()
        {
            var previous=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                var parsed=WireAppearanceInput.Parse("ab12cd","0.4",WireRoutingMode.Polyline);
                Near(parsed.RadiusMetres,.0004,"Swedish process culture does not reinterpret invariant UI units");
                Check(parsed.RadiusMillimetresText=="0.4","formatter remains invariant under comma culture");
                Bad(()=>WireAppearanceInput.Parse("ab12cd","0,4",WireRoutingMode.Polyline),"comma separator not silently interpreted under local culture");
            }
            finally { CultureInfo.CurrentCulture=previous; }
        }
        private static void DraftPreservation()
        {
            var source=Source();
            var parsed=WireAppearanceInput.Parse("AA123456",".7",WireRoutingMode.Orthogonal);
            var draft=parsed.Prepare(source,Id);
            var next=draft.Candidate();
            Check(Route(next).ColorArgb==0xAA123456u,"parsed colour reaches candidate exactly");
            Near(Route(next).RadiusMetres,.0007,"parsed radius reaches candidate in metres");
            Check(Route(next).Mode==WireRoutingMode.Orthogonal,"parsed mode reaches candidate without control baking");
            Check(Route(next).ControlPoints.Count==2,"appearance/mode batch preserves authored control count");
            Point(Route(next).ControlPoints[0],Route(source).ControlPoints[0],"appearance/mode batch preserves first authored point");
            Identity(Route(source),Route(next));
            Sections(source,next);
        }
    }
}
