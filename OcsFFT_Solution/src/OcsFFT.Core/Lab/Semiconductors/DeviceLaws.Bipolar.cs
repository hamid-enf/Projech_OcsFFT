using System;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public static partial class DeviceLaws
    {
        private static DeviceEvaluation Bipolar(DeviceDefinition model,DeviceDual[] v)
        {
            double sign=model.Sign;
            var vbe=sign*(v[1]-v[2]);
            var vbc=sign*(v[1]-v[0]);
            double af=model.Value("forwardAlpha"),ar=model.Value("reverseAlpha");
            var forward=Junction(model,vbe)/af;
            var reverse=Junction(model,vbc)/ar;
            var currents=Zeros(3);
            currents[0]=sign*(af*forward-reverse);
            currents[2]=sign*(-forward+ar*reverse);
            currents[1]=-currents[0]-currents[2];
            Pair(currents,1,2,(v[1]-v[2])*model.Value("reverseLeakageS"));
            Pair(currents,1,0,(v[1]-v[0])*model.Value("reverseLeakageS"));
            var charges=Zeros(3);
            var qbe=sign*(vbe*model.Value("junctionCapacitanceF")+DeviceDual.Positive(forward)*model.Value("forwardTransitSeconds"));
            var qbc=sign*(vbc*model.Value("baseCollectorCapacitanceF")+DeviceDual.Positive(reverse)*model.Value("reverseTransitSeconds"));
            Pair(charges,1,2,qbe);
            Pair(charges,1,0,qbc);
            string region;
            if(vbe.Value<=0&&vbc.Value<=0) region="cutoff / leakage";
            else if(vbe.Value>0&&vbc.Value>0) region="both junctions forward / saturation";
            else if(vbe.Value>0) region="forward active";
            else region="reverse active";
            return new DeviceEvaluation(v,currents,charges,Array.Empty<DeviceDual>(),region,Continued(model,vbe,vbc));
        }
    }
}
