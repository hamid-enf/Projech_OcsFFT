using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitLoadSweepPoint
    {
        public double Ohms { get; }
        public Complex ReceivingVolts { get; }
        public double KclResidual { get; }
        public double PowerResidual { get; }
        internal IcCircuitLoadSweepPoint(double ohms,Complex volts,double kcl,double power)
        {
            Ohms=ohms;
            ReceivingVolts=volts;
            KclResidual=kcl;
            PowerResidual=power;
        }
    }
    public sealed class IcCircuitLoadSweep
    {
        public IReadOnlyList<IcCircuitLoadSweepPoint> Points { get; }
        public string Driving { get; }
        public string Receiving { get; }
        public double Hertz { get; }
        public IcCircuitLoadSweep(IcCircuitGraph graph,string driving,string receiving,string reference,double hertz,double fixedTerminationOhms,double minimumOhms,double maximumOhms,int count)
        {
            if(graph==null||driving==receiving||driving==reference||receiving==reference||!graph.Pins.Contains(driving)||!graph.Pins.Contains(receiving)||!graph.Pins.Contains(reference)) throw new ArgumentException("Three exact distinct circuit terminals required for separate load sweep.");
            foreach(double r in new[] {fixedTerminationOhms,minimumOhms,maximumOhms})
                if(!double.IsFinite(r)||r<.001||r>1e15) throw new ArgumentException("Explicit bounded finite source/termination resistances required.");
            if(minimumOhms>=maximumOhms||count<2||count>256) throw new ArgumentException("Ordered explicit load range and 2..256 grid points required.");
            var points=new List<IcCircuitLoadSweepPoint>();
            for(int index=0;index<count;index++)
            {
                double ohms=index==0?minimumOhms:index==count-1?maximumOhms:Math.Exp(Math.Log(minimumOhms)+(Math.Log(maximumOhms)-Math.Log(minimumOhms))*index/(count-1));
                var terms=graph.Pins.Where(p=>p!=reference).Select(p=>new GeneralIcLocalTermination(p,p==receiving?ohms:fixedTerminationOhms,p==driving?Complex.One:Complex.Zero)).ToArray();
                var response=new IcCircuitLoadedResponse(graph,reference,hertz,terms);
                points.Add(new IcCircuitLoadSweepPoint(ohms,response.Volts[receiving],response.MaximumKcl,response.PowerClosure));
            }
            Points=points.AsReadOnly();
            Driving=driving;
            Receiving=receiving;
            Hertz=hertz;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate frozen-coefficient finite-load sensitivity grid\n");
            text.AppendLine("Unit peak Thevenin EMF at "+Driving+"; response "+Receiving+"; frequency "+N(Hertz)+" Hz");
            foreach(var p in Points) text.AppendLine(N(p.Ohms)+" ohm receiving load | peak voltage "+N(p.ReceivingVolts.Magnitude)+" V | phase "+N(p.ReceivingVolts.Phase*180/Math.PI)+" deg | KCL "+N(p.KclResidual)+" A | power closure "+N(p.PowerResidual)+" W");
            text.AppendLine("Only the receiving noiseless load changes. Every other nonreference pin has the caller-explicit fixed finite termination, with one unit peak source. This is not the actual project loading, a new transient solve, nonlinear operating-point sweep or manufacturer drive-current rating. Equivalent coefficients, command and temperature remain fixed. A large response is not automatically a permissible hardware signal excursion. No maximum-power-transfer optimum is interpolated or asserted between points.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("receiving_load_ohm,receiving_V_real,receiving_V_imag,magnitude_V,phase_deg,KCL_A,power_closure_W\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Ohms),N(p.ReceivingVolts.Real),N(p.ReceivingVolts.Imaginary),N(p.ReceivingVolts.Magnitude),N(p.ReceivingVolts.Phase*180/Math.PI),N(p.KclResidual),N(p.PowerResidual)));
            return text.ToString();
        }
    }
}
