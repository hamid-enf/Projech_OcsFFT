using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcFrequencySweep
    {
        public string Component { get; }
        public string ReceivingPin { get; }
        public string DrivingPin { get; }
        public bool Electrothermal { get; }
        public IReadOnlyList<GeneralIcFrozenResponse> Responses { get; }
        public double FirstHz { get; }
        public double LastHz { get; }
        public GeneralIcFrequencySweep(PhysicalAssemblyRun run,string component,int index,string receiving,string driving,bool electrothermal,double firstHz,double lastHz,int count,IEnumerable<GeneralIcLocalTermination> terminations,Complex ambient)
        {
            if(!double.IsFinite(firstHz)||!double.IsFinite(lastHz)||firstHz<=0||lastHz<=firstHz||lastHz>1e9||count<2||count>101) throw new ArgumentException("Explicit positive ordered LOCAL log-frequency range through 1 GHz and 2–101 samples required.");
            var terms=terminations?.ToArray()??throw new ArgumentNullException(nameof(terminations));
            var responses=new List<GeneralIcFrozenResponse>();
            for(int sample=0;sample<count;sample++)
            {
                double fraction=(double)sample/(count-1);
                double hertz=sample==0?firstHz:sample==count-1?lastHz:Math.Exp(Math.Log(firstHz)+fraction*(Math.Log(lastHz)-Math.Log(firstHz)));
                var response=new GeneralIcFrozenResponse(run,component,index,hertz,terms,ambient);
                response.Admittance(receiving,driving,electrothermal);
                responses.Add(response);
            }
            Component=component;
            ReceivingPin=receiving;
            DrivingPin=driving;
            Electrothermal=electrothermal;
            Responses=responses.AsReadOnly();
            FirstHz=firstHz;
            LastHz=lastHz;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate LOCAL frozen-digital general IC frequency samples / "+Component+"\n");
            text.AppendLine("Receiving / driving actual pin = "+ReceivingPin+" / "+DrivingPin+"; electrothermal = "+Electrothermal);
            text.AppendLine("Sampled interval = "+N(FirstHz)+" .. "+N(LastHz)+" Hz; log samples = "+Responses.Count);
            text.AppendLine("Hz | selected Y real S | selected Y imaginary S | magnitude S | phase deg | max KCL A | heat residual W");
            foreach(var response in Responses)
            {
                Complex value=response.Admittance(ReceivingPin,DrivingPin,Electrothermal);
                text.AppendLine(N(response.Hertz)+" | "+N(value.Real)+" | "+N(value.Imaginary)+" | "+N(value.Magnitude)+" | "+N(value.Phase*180/Math.PI)+" | "+N(response.MaximumElectricalResidual)+" | "+N(response.ThermalResidual));
            }
            text.AppendLine("Each sample retains the same actual endpoint and explicit terminations. Y is the LOCAL frozen-logic port derivative, not a whole-project transfer, manufacturer bandwidth/PSRR, timer oscillation response or digital propagation spectrum. No -3 dB point, error order or calibrated response is inferred between samples.");
            text.AppendLine("Bias thermal feedback can exchange small-signal power with the DC operating point. A local admittance sweep does not establish global thermal/hybrid stability, valid finite amplitudes or safe logic-threshold crossing. MAIN remains unchanged.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,actual_seconds,local_hz,receiving_pin,driving_pin,electrothermal,Y_real_S,Y_imaginary_S,Y_magnitude_S,Y_phase_deg,max_KCL_A,heat_residual_W,scope\n");
            foreach(var response in Responses)
            {
                Complex value=response.Admittance(ReceivingPin,DrivingPin,Electrothermal);
                text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),N(response.ActualSeconds),N(response.Hertz),ReceivingPin,DrivingPin,Electrothermal.ToString(),N(value.Real),N(value.Imaginary),N(value.Magnitude),N(value.Phase*180/Math.PI),N(response.MaximumElectricalResidual),N(response.ThermalResidual),"LOCAL_FROZEN_DIGITAL_NOT_MAIN_REWIRING"}));
            }
            return text.ToString();
        }
    }
}
