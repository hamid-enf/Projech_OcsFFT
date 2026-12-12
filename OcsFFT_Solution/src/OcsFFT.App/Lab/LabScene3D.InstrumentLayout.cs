using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public BenchInstrumentLayout InstrumentLayout { get; set; }=new BenchInstrumentLayout();
        private Vector3D _instrumentDrawingOffset;
        private Vector3D InstrumentOffset(string id)
        {
            double originalX=id=="$supply"?.125:-.145;
            double originalY=id=="$generator"?.260:.132;
            return new Vector3D(InstrumentLayout.X(id)-originalX,InstrumentLayout.Y(id)-originalY,0);
        }
    }
}
