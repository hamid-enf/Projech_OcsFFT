using System;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class MixedElectrothermalReport
    {
        public string ConductionToText()
        {
            var text = new StringBuilder("\nEXPLICIT INTER-PART THERMAL CONDUCTION\n");
            text.Append("Explicit undirected links: ").Append(ThermalLinks.Count).AppendLine();
            text.AppendLine("Orientation below defines a signed reporting convention; negative heat means flow from To toward From.");
            for (int i = 0; i < ThermalLinks.Count; i++)
            {
                var link = ThermalLinks[i];
                text.Append(i + 1).Append(": ").Append(link.From).Append(" -> ").Append(link.To)
                    .Append("; G ").Append(Number(link.WattsPerKelvin)).Append(" W/K; basis ").AppendLine(link.Basis);
            }
            var network = new ThermalConductanceNetwork(Nodes, ThermalLinks);
            var groups = network.ConnectedGroups(Nodes);
            text.Append("Direct-conduction connected groups including isolated lumps: ").Append(groups.Count).AppendLine();
            foreach (var group in groups)
            {
                text.Append("  ");
                foreach (var owner in group)
                    text.Append(owner).Append(' ');
                text.AppendLine();
            }
            text.AppendLine("\nFINAL LINK FLOWS");
            foreach (var flow in LinkHistory)
                if (flow.Iteration == ElectricalSolves - 1)
                    text.Append(flow.LinkIndex + 1).Append(": ").Append(flow.From).Append(" -> ").Append(flow.To)
                        .Append("; T ").Append(Number(flow.FromKelvin)).Append(" / ").Append(Number(flow.ToKelvin))
                        .Append(" K; signed heat ").Append(Number(flow.FromToWatts)).AppendLine(" W");
            text.AppendLine("\nGLOBAL CONDUCTION / AMBIENT HEAT AUDIT");
            foreach (var audit in AuditConduction())
            {
                text.Append(audit.Iteration).Append(": power ").Append(Number(audit.TotalDissipatedWatts))
                    .Append(" W; ambient heat ").Append(Number(audit.TotalAmbientHeatWatts))
                    .Append(" W; imbalance ").Append(Number(audit.GlobalHeatImbalanceWatts))
                    .Append(" W; net internal exchange ").Append(Number(audit.NetInternalExchangeWatts)).AppendLine(" W");
                text.Append("  Maximum absolute link flow ").Append(Number(audit.MaximumLinkWatts))
                    .Append(" W; passive-link entropy production ").Append(Number(audit.EntropyProductionWattsPerKelvin)).AppendLine(" W/K");
            }
            text.AppendLine("Qij=Gij*(Ti-Tj); each link contributes +Qij outward at i and -Qij at j. Internal heat exchange cancels globally.");
            text.AppendLine("Node equation: Ttarget=Tambient+theta*(Pgenerated-Qoutward-Qsurface). Ideal zero-theta sinks absorb Pgenerated-Qoutward.");
            text.AppendLine("Iteration uses diagonal numerical scaling 1+theta*(sum(G)+dQsurface/dT) before relaxation/step limiting; acceptance still uses the UNscaled actual thermal residual.");
            text.AppendLine("Link entropy production Qij*(Ti-Tj)/(Ti*Tj) is nonnegative for positive G; this is a model consistency identity, not thermodynamic calibration.");
            text.AppendLine("Conductances are explicit user assumptions/evidence only. No geometric distance, copper contact, mounting pressure or package shape infers a link.");
            text.AppendLine("Empty link list preserves independent thermal sinks. Links do not change electrical topology or create direct thermal links to unmodeled objects.");
            text.AppendLine("Fixed constant G only: no temperature-dependent contact, spatial heat equation, heat capacity or transient transport; explicit surfaces are separate.");
            text.AppendLine("Connected groups describe specified direct thermal links only; electrically coupled groups and shared fixed ambient still influence bias.");
            text.AppendLine("Energy/entropy audit is internal algebraic consistency, NOT physical accuracy or dynamic stability certification.");
            return text.ToString();
        }
        public string ConductionToCsv()
        {
            var csv = new StringBuilder("# Explicit pairwise inter-part thermal conduction; constant G, user-attributed, no geometric inference\n");
            csv.AppendLine("link_1based,from_component,to_component,G_W_per_K,basis");
            for (int i = 0; i < ThermalLinks.Count; i++)
            {
                var link = ThermalLinks[i];
                csv.Append(i + 1).Append(',').Append(Cell(link.From.Value)).Append(',').Append(Cell(link.To.Value))
                    .Append(',').Append(Number(link.WattsPerKelvin)).Append(',').Append(Cell(link.Basis)).AppendLine();
            }
            csv.AppendLine("iteration,link_1based,from_component,to_component,from_K,to_K,from_to_W");
            foreach (var flow in LinkHistory)
                csv.Append(flow.Iteration).Append(',').Append(flow.LinkIndex + 1).Append(',').Append(Cell(flow.From.Value)).Append(',')
                    .Append(Cell(flow.To.Value)).Append(',').Append(Number(flow.FromKelvin)).Append(',')
                    .Append(Number(flow.ToKelvin)).Append(',').Append(Number(flow.FromToWatts)).AppendLine();
            csv.AppendLine("iteration,total_generated_W,total_ambient_heat_W,global_heat_imbalance_W,net_internal_exchange_W,max_abs_link_W,link_entropy_production_W_per_K");
            foreach (var audit in AuditConduction())
                csv.Append(audit.Iteration).Append(',').Append(Number(audit.TotalDissipatedWatts)).Append(',')
                    .Append(Number(audit.TotalAmbientHeatWatts)).Append(',').Append(Number(audit.GlobalHeatImbalanceWatts)).Append(',')
                    .Append(Number(audit.NetInternalExchangeWatts)).Append(',').Append(Number(audit.MaximumLinkWatts)).Append(',')
                    .Append(Number(audit.EntropyProductionWattsPerKelvin)).AppendLine();
            csv.AppendLine("group_1based,component");
            var groups = new ThermalConductanceNetwork(Nodes, ThermalLinks).ConnectedGroups(Nodes);
            for (int i = 0; i < groups.Count; i++)
                foreach (var owner in groups[i])
                    csv.Append(i + 1).Append(',').Append(Cell(owner.Value)).AppendLine();
            csv.AppendLine("# Symmetric conduction-only Laplacian; Qout=L*T. Ambient sink conductances are NOT included here.");
            csv.AppendLine("row_component,column_component,conduction_L_W_per_K");
            var laplacian = new ThermalConductanceNetwork(Nodes, ThermalLinks).ConductanceLaplacian();
            for (int row = 0; row < Nodes.Count; row++)
                for (int col = 0; col < Nodes.Count; col++)
                    csv.Append(Cell(Nodes[row].Component.Value)).Append(',').Append(Cell(Nodes[col].Component.Value))
                        .Append(',').Append(Number(laplacian[row, col])).AppendLine();
            csv.AppendLine("# No continuous geometry/material inference; heat/entropy closure are model identities, not calibration or stability proof");
            return csv.ToString();
        }
    }
}
