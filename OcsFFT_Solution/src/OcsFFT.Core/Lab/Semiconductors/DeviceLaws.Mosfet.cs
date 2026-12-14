using System;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public static partial class DeviceLaws
    {
        private static DeviceEvaluation Mosfet(DeviceDefinition model,DeviceDual[] v)
        {
            double sign=model.Sign;
            var vds=sign*(v[0]-v[2]);
            bool reverse=vds.Value<0;
            var source=reverse?v[0]:v[2];
            var drain=reverse?v[2]:v[0];
            var normalizedDrain=sign*(drain-source);
            var overdrive=sign*(v[1]-source)-model.Value("thresholdVolts");
            var channel=Channel(overdrive,normalizedDrain,model.Value("channelBeta"));
            channel=channel*(1+normalizedDrain*model.Value("channelLambda"));
            var bodyVoltage=sign*(v[2]-v[0]);
            var diode=Junction(model,bodyVoltage);
            var currents=Zeros(3);
            Pair(currents,0,2,channel*(reverse?-sign:sign));
            Pair(currents,2,0,sign*diode);
            Pair(currents,0,2,(v[0]-v[2])*model.Value("reverseLeakageS"));
            Pair(currents,1,2,(v[1]-v[2])*model.Value("gateLeakageS"));
            var charges=Zeros(3);
            Pair(charges,1,2,(v[1]-v[2])*model.Value("gateSourceCapacitanceF"));
            Pair(charges,1,0,(v[1]-v[0])*model.Value("gateDrainCapacitanceF"));
            Pair(charges,0,2,(v[0]-v[2])*model.Value("junctionCapacitanceF"));
            string region=overdrive.Value<=0?"channel cutoff":normalizedDrain.Value<overdrive.Value?"ohmic channel":"pinch-off square-law saturation";
            if(reverse) region="reversed channel; "+region;
            if(bodyVoltage.Value>.3) region+="; body diode forward biased";
            return new DeviceEvaluation(v,currents,charges,Array.Empty<DeviceDual>(),region,Continued(model,bodyVoltage));
        }
    }
}
