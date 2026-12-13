namespace Enf.OcsFFT.Core.Lab.Domain
{
    internal static class DiscreteJunctionDefaults
    {
        internal static JunctionExtension For(string definition)
        {
            switch(definition)
            {
                case "diode.zener.educational":
                    return JunctionExtension.Educational(5.1,.005,.09,0,-15,2,"Editable 5.1 V soft-knee Zener conduction; no commercial ordering code or power rating");
                case "diode.tvs.unidirectional.educational":
                    return JunctionExtension.Educational(12,.001,.25,0,-40,2,"Editable unidirectional TVS conduction; not a pulse-energy, failure or surge-rating model");
                case "diode.tvs.bidirectional.educational":
                    return JunctionExtension.Educational(12,.001,.25,0,-40,40,"Editable symmetric TVS conduction; forward PN Is/n are inactive; not an energy rating",true);
                case "diode.photodiode.educational":
                    return JunctionExtension.Educational(0,0,0,0,-30,2,"Editable dark photodiode conduction; optical DC drive is explicitly set, not inferred from window color");
                default: return null;
            }
        }
    }
}
