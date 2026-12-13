using System;
using System.Collections.Generic;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string _materialAcNote="";
        private List<LabElement> AcElementsWithMaterialBias()
        {
            _materialAcNote=""; var elements=ElementsWithProbe();
            var circuit=BiasedAcCircuit.Create(_solverGraph??_graph,elements,_diodes,_storageBindings);
            var linear=new List<LabElement>(circuit.Elements);
            var note=new StringBuilder("LOCAL SMALL-SIGNAL AC · DC BIAS SOLVED BEFORE TANGENTS\n");
            foreach(var binding in _storageBindings) foreach(var element in linear) if(element.Owner==binding.Primitive)
                note.Append(binding.Owner).Append(" differential ").Append(G(element.Primary.Typ)).Append(' ').AppendLine(element.Primary.Unit);
            foreach(var diode in circuit.Diodes)
                note.Append(diode.Component).Append(" bias ").Append(G(diode.Voltage)).Append(" V · ").Append(G(diode.Current))
                    .Append(" A · terminal gd ").Append(G(diode.Conductance)).AppendLine(" S");
            note.AppendLine("DC uses configured source values. AC is an independent peak phasor: blank excitation ID = legacy 1 V on EVERY voltage source; explicit ID drives only that source, all other independent sources have zero AC.");
            if(AcSourceIdBox.Text.Trim().Length>0) note.Append("Selected excitation ").Append(AcSourceIdBox.Text.Trim()).Append(" · peak ").Append(AcMagnitudeBox.Text).Append(" V/A · phase ").Append(AcPhaseBox.Text).AppendLine(" deg");
            note.AppendLine("Infinitesimal tangent only: no finite-amplitude harmonics, diode junction/diffusion capacitance, reverse recovery, avalanche or hysteresis. Diode series resistance is included in terminal gd. Analysis excitation fields are session-only, not project settings.");
            _materialAcNote=note.ToString(); return linear;
        }
        private IReadOnlyDictionary<ComponentInstanceId,AcExcitation> AcExcitations()
        {
            string id=AcSourceIdBox.Text.Trim();
            if(id.Length==0) return null;
            var excitation=AcExcitation.Polar(RuntimeNumber(AcMagnitudeBox.Text),RuntimeNumber(AcPhaseBox.Text));
            return new Dictionary<ComponentInstanceId,AcExcitation>{{new ComponentInstanceId(id),excitation}};
        }
        private void OnUseSelectedAcSource(object sender,System.Windows.RoutedEventArgs e)
        { LabLogOperation();
            foreach(var element in _unexpandedElements) if(element.Owner==_lastPicked&&(element.Kind==ElementKind.VoltageSource||element.Kind==ElementKind.CurrentSource))
            { AcSourceIdBox.Text=element.Owner.Value; return; }
            ResultBox.Text="Select an independent voltage/current source first, or enter its exact component ID. The AC value is separate from its configured DC value.";
        }
        private static string DescribeMaterialReadback(ComponentInstanceId owner,NonlinearStorageReadback readback)
        {
            bool cap=readback.Kind==ElementKind.Capacitor;
            return owner+" · "+G(readback.State)+(cap?" V · Cdiff ":" A · Ldiff ")+G(readback.DifferentialValue)+(cap?" F · Q ":" H · flux ")
                +G(readback.StoredChargeOrFlux)+(cap?" C":" Wb-turn")+" · stored "+G(readback.StoredEnergyJoules)+" J · reversible illustrative material law";
        }
        private string DescribeMaterialBias(OperatingPointResult op,IList<LabElement> elements)
        {
            var text=new StringBuilder();
            foreach(var binding in _storageBindings) foreach(var e in elements) if(e.Owner==binding.Primitive)
                text.AppendLine(DescribeMaterialReadback(binding.Owner,new NonlinearStorageReadback(binding,NonlinearStorageSolver.State(op.System,op.X,e))));
            return text.ToString();
        }
    }
}
