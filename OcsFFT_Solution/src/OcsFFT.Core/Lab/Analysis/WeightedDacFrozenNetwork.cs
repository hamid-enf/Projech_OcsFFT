using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacFrozenGate
    {
        public int Gate { get; }
        public bool Command { get; }
        public double Actual { get; }
        public double ConditionalEquilibrium { get; }
        public double RailSiemens { get; }
        public double ReturnSiemens { get; }
        public double TotalFarads { get; }
        public double LocalTimeConstant { get; }
        public double RailAmps { get; }
        public double ReturnAmps { get; }
        public double PredictedSlope { get; }
        public double ActualSlope { get; }
        public double SlopeResidual => ActualSlope-PredictedSlope;
        public double RailHeat { get; }
        public double ReturnHeat { get; }
        internal WeightedDacFrozenGate(WeightedDacModel model,int gate,int word,double supply,double actual,double previous,double outputSlope,double referenceSlope,double dt)
        {
            Gate=gate;
            Command=word>=0&&(word&(1<<gate))!=0;
            Actual=actual;
            RailSiemens=1/model.V(Command?"gateOnOhms":"gateOffOhms");
            ReturnSiemens=1/model.V(Command?"gateOffOhms":"gateOnOhms");
            ConditionalEquilibrium=supply*RailSiemens/(RailSiemens+ReturnSiemens);
            TotalFarads=model.V("gateFarads")+2*model.V("feedthroughFarads");
            LocalTimeConstant=TotalFarads/(RailSiemens+ReturnSiemens);
            RailAmps=(supply-actual)*RailSiemens;
            ReturnAmps=actual*ReturnSiemens;
            PredictedSlope=(RailAmps-ReturnAmps+model.V("feedthroughFarads")*(outputSlope+referenceSlope))/TotalFarads;
            ActualSlope=(actual-previous)/dt;
            RailHeat=(supply-actual)*RailAmps;
            ReturnHeat=actual*ReturnAmps;
        }
    }
    public sealed class WeightedDacFrozenNetwork
    {
        public IReadOnlyList<WeightedDacFrozenGate> Gates { get; }
        public double Supply { get; }
        public double Reference { get; }
        public double Output { get; }
        public int UsedWord { get; }
        public double ActualSupplyAmps { get; }
        public double ReconstructedSupplyAmps { get; }
        public double SupplyResidual => ActualSupplyAmps-ReconstructedSupplyAmps;
        public double OutputSlope { get; }
        public double ReferenceSlope { get; }
        public WeightedDacFrozenNetwork(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual noninitial accepted interval required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.WeightedDac??throw new ArgumentException("Independent five-gate weighted DAC required.");
            var current=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double dt=current.Seconds-previous.Seconds;
            if(!double.IsFinite(dt)||dt<=0) throw new ArgumentException("Strictly increasing receipt times required.");
            double V(string pin) => current.NodeVolts[part.Node(pin)]-current.NodeVolts[part.Node("VSS")];
            double P(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            Supply=V("VDD");
            Output=V("OUT");
            Reference=V("VREF");
            OutputSlope=(Output-P("OUT"))/dt;
            ReferenceSlope=(Reference-P("VREF"))/dt;
            UsedWord=WeightedDacHybrid.Word(previous.NextMemory,component);
            var gates=new List<WeightedDacFrozenGate>();
            for(int gate=0;gate<5;gate++)
            {
                string key=WeightedDacModel.Gate(gate);
                gates.Add(new WeightedDacFrozenGate(model,gate,UsedWord,Supply,current.State(run.Layout,part,key),previous.State(run.Layout,part,key),OutputSlope,ReferenceSlope,dt));
            }
            Gates=gates.AsReadOnly();
            ActualSupplyAmps=current.TerminalCurrents[component+":VDD"];
            ReconstructedSupplyAmps=Gates.Sum(g=>g.RailAmps)+Supply/model.V("supplyLeakOhms")+(UsedWord>=0?model.V("biasAmps"):0);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent finite rail-divider / moving-plate gate equations\n");
            text.AppendLine("Used interval word "+UsedWord+"; actual VDD/VREF/OUT "+N(Supply)+" / "+N(Reference)+" / "+N(Output)+" V");
            text.AppendLine("Actual VREF/OUT accepted finite-difference slopes "+N(ReferenceSlope)+" / "+N(OutputSlope)+" V/s");
            foreach(var gate in Gates)
            {
                text.AppendLine("Gate "+gate.Gate+" command "+gate.Command+" | actual / conditional divider equilibrium "+N(gate.Actual)+" / "+N(gate.ConditionalEquilibrium)+" V");
                text.AppendLine("  Conditional frozen-plate local RC "+N(gate.LocalTimeConstant)+" s | actual / independently reconstructed slope "+N(gate.ActualSlope)+" / "+N(gate.PredictedSlope)+" V/s | residual "+N(gate.SlopeResidual)+" V/s");
                text.AppendLine("  Rail/return current "+N(gate.RailAmps)+" / "+N(gate.ReturnAmps)+" A | rail/return heat "+N(gate.RailHeat)+" / "+N(gate.ReturnHeat)+" W");
            }
            text.AppendLine("Actual / reconstructed supply current "+N(ActualSupplyAmps)+" / "+N(ReconstructedSupplyAmps)+" A; residual "+N(SupplyResidual)+" A");
            text.AppendLine("Gate 4 enables the four resistor branches. Gate equilibrium is a conditional divider voltage, NOT VDD, NOT a replacement for actual gates, and NOT an assertion the weight reaches one. RC freezes both plate voltages and supply; moving OUT and reference plates explicitly contribute to reconstructed actual finite-difference slope. No exponential trajectory or settling-time certificate follows from this local coefficient. VDD current excludes VREF ladder current because they are separate physical pins and sources. No gate charge is assigned directly from the command.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("gate,used_word,command,actual_V,conditional_divider_V,local_frozen_RC_s,rail_A,return_A,actual_slope_Vps,reconstructed_slope_Vps,residual_Vps,rail_heat_W,return_heat_W\n");
            foreach(var gate in Gates)
                text.AppendLine(string.Join(",",gate.Gate,UsedWord,gate.Command?1:0,N(gate.Actual),N(gate.ConditionalEquilibrium),N(gate.LocalTimeConstant),N(gate.RailAmps),N(gate.ReturnAmps),N(gate.ActualSlope),N(gate.PredictedSlope),N(gate.SlopeResidual),N(gate.RailHeat),N(gate.ReturnHeat)));
            return text.ToString();
        }
    }
    public sealed class WeightedDacFrozenHistory
    {
        public IReadOnlyList<WeightedDacFrozenNetwork> Intervals { get; }
        public double MaximumSupplyResidual { get; }
        public double MaximumSlopeResidual { get; }
        public double RailCharge { get; }
        public double ReturnCharge { get; }
        public double RailHeatWork { get; }
        public double ReturnHeatWork { get; }
        public WeightedDacFrozenHistory(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual trajectory required.");
            var rows=new List<WeightedDacFrozenNetwork>();
            double supply=0,slope=0,rail=0,ret=0,highHeat=0,lowHeat=0;
            for(int endpoint=1;endpoint<run.Samples.Count;endpoint++)
            {
                var row=new WeightedDacFrozenNetwork(run,component,endpoint);
                rows.Add(row);
                double dt=run.Samples[endpoint].Seconds-run.Samples[endpoint-1].Seconds;
                supply=Math.Max(supply,Math.Abs(row.SupplyResidual));
                foreach(var gate in row.Gates)
                {
                    slope=Math.Max(slope,Math.Abs(gate.SlopeResidual));
                    rail+=dt*gate.RailAmps;
                    ret+=dt*gate.ReturnAmps;
                    highHeat+=dt*gate.RailHeat;
                    lowHeat+=dt*gate.ReturnHeat;
                }
            }
            Intervals=rows.AsReadOnly();
            MaximumSupplyResidual=supply;
            MaximumSlopeResidual=slope;
            RailCharge=rail;
            ReturnCharge=ret;
            RailHeatWork=highHeat;
            ReturnHeatWork=lowHeat;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual gate-driver history\n");
            text.AppendLine("Intervals "+Intervals.Count+" | maximum absolute supply-current residual "+N(MaximumSupplyResidual)+" A | maximum absolute gate-slope residual "+N(MaximumSlopeResidual)+" V/s");
            text.AppendLine("Signed rail-in / return-out charge "+N(RailCharge)+" / "+N(ReturnCharge)+" C");
            text.AppendLine("Rail-driver / return-driver dissipative work "+N(RailHeatWork)+" / "+N(ReturnHeatWork)+" J");
            text.AppendLine("Backward endpoint quadrature uses actual intervals, not requested step times sample count. Negative rail charge can represent feedthrough-driven rail return; source absorption is mathematical and not hardware sink qualification. Driver heat does not include binary resistor ladder heat, logic input leakage, supply bias or external source resistors. This independent reconstruction launches no solve and cannot establish convergence.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("interval,used_word,gate,actual_V,conditional_divider_V,frozen_RC_s,rail_A,return_A,slope_residual_Vps,supply_residual_A\n");
            for(int i=0;i<Intervals.Count;i++)
            {
                var row=Intervals[i];
                foreach(var gate in row.Gates)
                    text.AppendLine(string.Join(",",i+1,row.UsedWord,gate.Gate,N(gate.Actual),N(gate.ConditionalEquilibrium),N(gate.LocalTimeConstant),N(gate.RailAmps),N(gate.ReturnAmps),N(gate.SlopeResidual),N(row.SupplyResidual)));
            }
            return text.ToString();
        }
    }
}
