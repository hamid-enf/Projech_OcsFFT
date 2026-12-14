using System;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PeripheralIcOutputs
    {
        public static bool High(GeneralIcModel model,string pin,int word)
        {
            if(!model.OutputPins.ContainsOrdinal(pin)) throw new ArgumentException("Existing actual peripheral output pin required.");
            switch(model.Function)
            {
                case GeneralIcFunction.ParallelAdc8:
                    if(pin=="BUSY") return (word&256)!=0;
                    return (word&(1<<int.Parse(pin.Substring(1),System.Globalization.CultureInfo.InvariantCulture)))!=0;
                case GeneralIcFunction.SpiSram256:
                    return (word&1)!=0;
                case GeneralIcFunction.ExternalRampPwm:
                    return (word&(pin=="GATE"?1:2))!=0;
                case GeneralIcFunction.HBridgeDriver:
                    return (word&(pin=="OUT1"?1:pin=="OUT2"?2:8))!=0;
                default:
                    throw new ArgumentException("Function has no finite digital peripheral output.");
            }
        }
        public static bool Enabled(GeneralIcModel model,string pin,int word)
        {
            switch(model.Function)
            {
                case GeneralIcFunction.ParallelAdc8:
                    return pin=="BUSY"||(word&512)==0;
                case GeneralIcFunction.SpiSram256:
                    return (word&2)!=0;
                case GeneralIcFunction.ExternalRampPwm:
                    return true;
                case GeneralIcFunction.HBridgeDriver:
                    return pin=="FAULT"||(word&4)==0;
                default:
                    return false;
            }
        }
        public static void DacBranches(GeneralIcModel model,int word,bool enabled,Action<string,string,double,string> add)
        {
            if(model.Function!=GeneralIcFunction.ParallelDac8) return;
            bool active=enabled&&(word&256)!=0;
            for(int bit=0;bit<8;bit++)
            {
                bool high=(word&(1<<bit))!=0;
                double ohms=active?model.V("dacBaseOhms")/(1<<bit):model.V("offOhms");
                add("OUT",high?"VREF":"VSS",ohms,"dac.bit."+bit);
            }
            add("VREF","VSS",model.V("referenceLoadOhms"),"dac.reference-load");
        }
        private static bool ContainsOrdinal(this System.Collections.Generic.IReadOnlyList<string> values,string value)
        {
            foreach(string candidate in values) if(string.Equals(candidate,value,StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
