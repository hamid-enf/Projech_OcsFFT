using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string _selectedBenchInstrument;
        private string _movingInstrument;
        private Point _instrumentDown;
        private Point3D _instrumentAnchor;
        private BenchInstrumentLayout _instrumentBefore;
        private bool _instrumentMoved;
        private bool BeginInstrumentMove(string id,Point pointer)
        {
            if(id!="$supply"&&id!="$generator"&&id!="$scope") return false;
            Point3D anchor;
            if(!_scene.TryProjectToWorkbenchPlane(pointer,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),.035,out anchor)) return false;
            _selectedBenchInstrument=id; _movingInstrument=id; _instrumentDown=pointer; _instrumentAnchor=anchor;
            _instrumentBefore=_scene.InstrumentLayout.Clone(); _instrumentMoved=false;
            LabViewport.Focus(); LabViewport.CaptureMouse();
            SelectionLine.Text="Drag body to move; click to edit; Space rotates. Esc cancels. Connected probe tips stay on their board.";
            return true;
        }
        private void MoveInstrument(Point pointer)
        {
            if((pointer-_instrumentDown).Length<4&&!_instrumentMoved) return;
            _instrumentMoved=true; Point3D now;
            if(!_scene.TryProjectToWorkbenchPlane(pointer,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),.035,out now)) return;
            double x=_instrumentBefore.X(_movingInstrument)+now.X-_instrumentAnchor.X;
            double y=_instrumentBefore.Y(_movingInstrument)+now.Y-_instrumentAnchor.Y;
            if(_scene.InstrumentLayout.TryPlace(_movingInstrument,x,y))
            {
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                SelectionLine.Text="Instrument moved — electrical contacts and captured samples unchanged.";
            }
            else SelectionLine.Text="Position refused: keep instrument bodies apart and within the desk. Esc cancels.";
        }
        private bool RotateBenchInstrument(double delta)
        {
            string id=_movingInstrument??_selectedBenchInstrument; if(id==null) return false;
            bool accepted=_scene.InstrumentLayout.TryRotate(id,delta);
            if(accepted) _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            SelectionLine.Text=accepted?"Instrument rotated; socket ends rerouted, attached probes unchanged.":"Rotation refused: make room between bodies and desk edges first.";
            return true;
        }
        private void FinishInstrumentMove(bool cancel)
        {
            string id=_movingInstrument; if(id==null) return;
            bool click=!_instrumentMoved; _movingInstrument=null;
            if(cancel)
            {
                _scene.InstrumentLayout=_instrumentBefore;
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            }
            _instrumentBefore=null;
            if(LabViewport.IsMouseCaptured) LabViewport.ReleaseMouseCapture();
            if(!cancel&&click)
            {
                if(id=="$scope") SelectScopeHit(id);
                else if(id=="$generator") SelectGeneratorHit(id);
                else SelectSupplyHit(id);
            }
        }
    }
}
