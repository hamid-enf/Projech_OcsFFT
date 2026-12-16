using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>UI-independent strict units and colour parsing, never electrical gauge.</summary>
    public sealed class WireAppearanceInput
    {
        public uint ColorArgb { get; }
        public double RadiusMetres { get; }
        public WireRoutingMode Mode { get; }
        private WireAppearanceInput(uint color,double radius,WireRoutingMode mode)
        {
            WireRoute.RequireAppearance(mode,color,radius);
            ColorArgb=color;
            RadiusMetres=radius;
            Mode=mode;
        }
        public static WireAppearanceInput Parse(string colorText,string radiusMillimetres,WireRoutingMode mode)
        {
            string color=(colorText??"").Trim();
            if(color.StartsWith("#",StringComparison.Ordinal)) color=color.Substring(1);
            if(color.Length==6) color="FF"+color;
            if(color.Length!=8) throw new ArgumentException("Use six RGB or eight ARGB hexadecimal digits.");
            for(int i=0;i<color.Length;i++)
                if(!Uri.IsHexDigit(color[i])) throw new ArgumentException("Wire colour contains a non-hexadecimal digit.");
            if(!uint.TryParse(color,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var argb))
                throw new ArgumentException("Invalid wire colour.");
            if(!double.TryParse(radiusMillimetres,NumberStyles.Float,CultureInfo.InvariantCulture,out var mm)
                ||!double.IsFinite(mm)||mm<.10||mm>2.50)
                throw new ArgumentException("Insulation radius must be 0.10 to 2.50 millimetres, using an invariant decimal point.");
            return new WireAppearanceInput(argb,mm*.001,mode);
        }
        public WirePathDraft Prepare(LabProject source,WireRouteId route)
        {
            return WirePathDraft.Batch(source,route,new[] {WirePathEdit.Appearance(ColorArgb,RadiusMetres),WirePathEdit.Mode(Mode)});
        }
        public string ColorText=>ColorArgb.ToString("X8",CultureInfo.InvariantCulture);
        public string RadiusMillimetresText=>(RadiusMetres*1000).ToString("G9",CultureInfo.InvariantCulture);
    }
}
