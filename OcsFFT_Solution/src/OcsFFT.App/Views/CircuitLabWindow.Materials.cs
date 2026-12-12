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
            if(_storageBindings.Count==0) return elements;
            if(_diodes.Count>0) throw new ArgumentException("Nonlinear storage AC with diode bias linearization is not implemented; use the shared large-signal transient run.");
            var linear=NonlinearStorageSolver.Linearize(_solverGraph??_graph,elements,_storageBindings);
            var note=new StringBuilder("MATERIAL SMALL-SIGNAL TANGENTS AT CONFIGURED-SOURCE DC BIAS\n");
            foreach(var binding in _storageBindings) foreach(var e in linear) if(e.Owner==binding.Primitive)
                note.Append(binding.Owner).Append(" differential ").Append(G(e.Primary.Typ)).Append(' ').AppendLine(e.Primary.Unit);
            note.AppendLine("Same source fields specify DC bias and phasor amplitude in this laboratory; there are no independent DC/AC source controls. Displayed phasor voltages are scaled infinitesimal tangents, not finite-amplitude predictions when excursions change C/L. Tangents do not model large-signal harmonics or hysteresis.");
            _materialAcNote=note.ToString(); return linear;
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
