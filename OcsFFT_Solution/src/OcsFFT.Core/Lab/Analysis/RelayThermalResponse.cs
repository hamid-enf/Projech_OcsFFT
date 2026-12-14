using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class RelayThermalResponse
    {
        public static IReadOnlyList<string> Nodes { get; }=Array.AsReadOnly(new[] {"coil-frame","NO-contact","NC-contact"});
        private readonly Complex[,] _heatResponses=new Complex[3,3];
        private readonly Complex[,] _thermalMatrix=new Complex[3,3];
        public string Component { get; }
        public double ActualSeconds { get; }
        public double Hertz { get; }
        public IReadOnlyList<Complex> AmbientTemperatureResponse { get; }
        public IReadOnlyList<Complex> CoilVoltageTemperatureResponse { get; }
        public Complex CoilElectricalAdmittance { get; }
        public Complex NoCurrentPerCoilVolt { get; }
        public Complex NcCurrentPerCoilVolt { get; }
        public double ActualInductance { get; }
        public double ActualCoilOhms { get; }
        public double MaximumLinearResidual { get; }
        public RelayThermalResponse(PhysicalAssemblyRun run,string componentId,int index,double hertz)
        {
            if(run==null||index<1||index>=run.Samples.Count||!run.Samples[index].HasIntervalReceipt) throw new ArgumentException("Actual accepted compliant-relay endpoint required for frozen local response.");
            InstrumentedInputs.Range(hertz,0,1e9,"Explicit local relay thermal response frequency");
            var part=run.Document.Components.Single(c=>c.Id==componentId);
            var model=part.Coupled?.RelayContacts??throw new ArgumentException("Actual retained compliant relay construction required.");
            var relay=part.Coupled.Relay;
            var sample=run.Samples[index];
            double State(string key) => sample.State(run.Layout,part,key);
            double Voltage(string a,string b) => sample.NodeVolts[part.Node(a)]-sample.NodeVolts[part.Node(b)];
            double tc=State(RelayContactPhysics.CoilTemperature),tn=State(RelayContactPhysics.NoTemperature),tk=State(RelayContactPhysics.NcTemperature);
            double position=State("position"),velocity=State("velocity");
            var no=model.Contact(relay,true,position,velocity,tn);
            var nc=model.Contact(relay,false,position,velocity,tk);
            double current=relay.Current(State("linkage"),position);
            double resistance=model.CoilOhms(relay,tc),inductance=relay.Inductance(position);
            double derivative=relay.Value("coilResistance")*relay.Value("copperAlpha");
            double gn=model.Value("coilNoConductance"),gk=model.Value("coilNcConductance"),gnt=model.Value("noNcConductance");
            double hc=model.Value("coilAmbientConductance"),hn=model.Value("noAmbientConductance"),hk=model.Value("ncAmbientConductance");
            double noFactor=1+model.Value("contactAlpha")*(tn-model.Value("referenceKelvin"));
            double ncFactor=1+model.Value("contactAlpha")*(tk-model.Value("referenceKelvin"));
            double noGprime= -no.Conductance*model.Value("contactAlpha")/noFactor;
            double ncGprime= -nc.Conductance*model.Value("contactAlpha")/ncFactor;
            double vn=Voltage("COM","NO"),vk=Voltage("COM","NC");
            Complex s=new Complex(0,2*Math.PI*hertz),coilZ=resistance+s*inductance;
            _thermalMatrix[0,0]=s*model.Value("coilThermalCapacity")+hc+gn+gk+current*current*derivative*(2*resistance/coilZ-1);
            _thermalMatrix[1,1]=s*model.Value("noThermalCapacity")+hn+gn+gnt-vn*vn*noGprime;
            _thermalMatrix[2,2]=s*model.Value("ncThermalCapacity")+hk+gk+gnt-vk*vk*ncGprime;
            _thermalMatrix[0,1]=_thermalMatrix[1,0]= -gn;
            _thermalMatrix[0,2]=_thermalMatrix[2,0]= -gk;
            _thermalMatrix[1,2]=_thermalMatrix[2,1]= -gnt;
            double maximumResidual=0;
            Complex[] Solve(Complex[] rhs)
            {
                var response=InstrumentationComplexSystem.Solve(_thermalMatrix,rhs);
                for(int row=0;row<3;row++)
                {
                    Complex residual=-rhs[row];
                    for(int column=0;column<3;column++) residual+=_thermalMatrix[row,column]*response[column];
                    maximumResidual=Math.Max(maximumResidual,residual.Magnitude);
                }
                return response;
            }
            for(int input=0;input<3;input++)
            {
                var rhs=new Complex[3];
                rhs[input]=Complex.One;
                var response=Solve(rhs);
                for(int output=0;output<3;output++) _heatResponses[output,input]=response[output];
            }
            var ambient=Solve(new Complex[] {hc,hn,hk});
            var coil=Solve(new[] {2*resistance*current/coilZ,Complex.Zero,Complex.Zero});
            AmbientTemperatureResponse=Array.AsReadOnly(ambient);
            CoilVoltageTemperatureResponse=Array.AsReadOnly(coil);
            CoilElectricalAdmittance=(1-current*derivative*coil[0])/coilZ;
            NoCurrentPerCoilVolt=vn*noGprime*coil[1];
            NcCurrentPerCoilVolt=vk*ncGprime*coil[2];
            Component=componentId;
            ActualSeconds=sample.Seconds;
            Hertz=hertz;
            ActualInductance=inductance;
            ActualCoilOhms=resistance;
            MaximumLinearResidual=maximumResidual;
        }
        public Complex ThermalImpedance(int receivingNode,int heatInputNode)
        {
            if(receivingNode<0||receivingNode>=3||heatInputNode<0||heatInputNode>=3) throw new ArgumentOutOfRangeException("Existing local thermal node index required.");
            return _heatResponses[receivingNode,heatInputNode];
        }
        public string Describe()
        {
            var text=new StringBuilder("Separate LOCAL frozen-mechanism relay electrothermal response / "+Component+"\n");
            text.AppendLine("Actual accepted source endpoint "+InstrumentationComplexSystem.Number(ActualSeconds)+" s; local "+InstrumentationComplexSystem.Number(Hertz)+" Hz");
            text.AppendLine("Actual frozen-position L = "+InstrumentationComplexSystem.Number(ActualInductance)+" H; actual coil R(T) = "+InstrumentationComplexSystem.Number(ActualCoilOhms)+" ohm");
            foreach(int output in Enumerable.Range(0,3))
            {
                text.AppendLine("Receiving node "+Nodes[output]+":");
                foreach(int input in Enumerable.Range(0,3)) text.AppendLine("  per unit heat into "+Nodes[input]+" = "+InstrumentationComplexSystem.Format(_heatResponses[output,input])+" K/W");
                text.AppendLine("  per ambient temperature = "+InstrumentationComplexSystem.Format(AmbientTemperatureResponse[output])+" K/K");
                text.AppendLine("  per actual coil terminal voltage = "+InstrumentationComplexSystem.Format(CoilVoltageTemperatureResponse[output])+" K/V");
            }
            text.AppendLine("Local coil electrical admittance including coil-resistance/thermal feedback = "+InstrumentationComplexSystem.Format(CoilElectricalAdmittance)+" S");
            text.AppendLine("Local NO / NC current per coil voltage through temperature only = "+InstrumentationComplexSystem.Format(NoCurrentPerCoilVolt)+" / "+InstrumentationComplexSystem.Format(NcCurrentPerCoilVolt)+" A/V");
            text.AppendLine("Maximum local heat-equation residual = "+InstrumentationComplexSystem.Number(MaximumLinearResidual)+" W per unit excitation");
            text.AppendLine("Boundary contract: armature displacement, contact compression and velocity are frozen. Coil linkage/current perturbation follows its actual R(T)+j omega L circuit at prescribed coil terminal voltage. Actual COM-to-NO and COM-to-NC voltages are AC-clamped. Original mechanical/damping heat is held at its endpoint value; only electrical Joule derivatives and retained reciprocal thermal links vary.");
            text.AppendLine("This is not the full motional relay transfer, a coil source/load rewiring, contact bounce spectrum, calibrated thermal impedance, stability proof or manufacturer operate-time rating. Peak infinitesimal phasors do not authorize finite-amplitude temperature/voltage operation. MAIN accepted history remains unchanged.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,actual_seconds,local_hz,receiving_node,excitation,unit,real,imaginary,scope\n");
            void Row(string receiver,string excitation,string unit,Complex value)
                => text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),InstrumentationComplexSystem.Number(ActualSeconds),InstrumentationComplexSystem.Number(Hertz),InstrumentationComplexSystem.Quote(receiver),InstrumentationComplexSystem.Quote(excitation),unit,InstrumentationComplexSystem.Number(value.Real),InstrumentationComplexSystem.Number(value.Imaginary),"LOCAL_FROZEN_MECHANISM_NOT_MAIN_REWIRING"}));
            for(int output=0;output<3;output++)
            {
                for(int input=0;input<3;input++) Row(Nodes[output],"heat-"+Nodes[input],"K/W",_heatResponses[output,input]);
                Row(Nodes[output],"ambient-temperature","K/K",AmbientTemperatureResponse[output]);
                Row(Nodes[output],"coil-voltage","K/V",CoilVoltageTemperatureResponse[output]);
            }
            Row("coil-current","coil-voltage","A/V",CoilElectricalAdmittance);
            Row("NO-current","coil-voltage","A/V",NoCurrentPerCoilVolt);
            Row("NC-current","coil-voltage","A/V",NcCurrentPerCoilVolt);
            return text.ToString();
        }
    }
}
