using System;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public static partial class DeviceLaws
    {
        private static DeviceEvaluation Igbt(DeviceDefinition model,DeviceDual[] v,DeviceDual[] state,double[] prior,double step,bool dc)
        {
            var vce=v[0]-v[2];
            var vge=v[1]-v[2];
            var overdrive=DeviceDual.Positive(vge-model.Value("thresholdVolts"));
            var injection=.5*model.Value("channelBeta")*overdrive*overdrive;
            double scale=model.Value("carrierCurrentScaleA");
            double lifetime=model.Value("carrierLifetimeSeconds");
            var normalizedTarget=injection/scale;
            var residual=state[0]-normalizedTarget;
            if(!dc) residual=residual+(state[0]-prior[0])*(lifetime/step);
            var forwardVoltage=DeviceDual.Positive(vce-model.Value("kneeVolts"));
            var outputFactor=DeviceDual.Tanh(forwardVoltage/model.Value("outputScaleVolts"));
            var collector=DeviceDual.Positive(state[0])*scale*outputFactor;
            var currents=Zeros(4);
            Pair(currents,0,2,collector);
            Pair(currents,0,2,vce*model.Value("reverseLeakageS"));
            Pair(currents,1,2,vge*model.Value("gateLeakageS"));
            bool coPack=model.Value("antiparallelDiodeEnabled")==1;
            var reverse=-vce;
            if(coPack) Pair(currents,2,0,Junction(model,reverse));
            var charges=Zeros(4);
            Pair(charges,1,2,vge*model.Value("gateSourceCapacitanceF"));
            Pair(charges,1,0,(v[1]-v[0])*model.Value("gateDrainCapacitanceF"));
            Pair(charges,0,2,vce*model.Value("junctionCapacitanceF"));
            string region=overdrive.Value>0?"gate-driven carrier injection":"gate off";
            if(overdrive.Value<=0&&state[0].Value>1e-9) region+="; retained-carrier tail";
            if(vce.Value<0) region+=coPack?"; explicit co-pack diode":"; reverse leakage only, no intrinsic body diode";
            if(vce.Value<=model.Value("kneeVolts")) region+="; forward output below knee";
            return new DeviceEvaluation(v,currents,charges,new[] {residual},region,coPack&&Continued(model,reverse));
        }
    }
}
