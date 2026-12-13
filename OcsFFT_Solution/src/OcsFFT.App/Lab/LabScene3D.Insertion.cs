using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private readonly Model3DGroup _insertionFeedback=new Model3DGroup();
        private DispatcherTimer _insertionTimer;
        private SolidColorBrush _insertionBrush;
        private long _insertionStarted;

        private void ClearInsertionFeedback()
        {
            if (_insertionTimer!=null) _insertionTimer.Stop();
            _insertionFeedback.Children.Clear();
            _scene.Children.Remove(_insertionFeedback);
        }

        /// <summary>Short confirmation pulse at the committed contact centres.
        /// Animation changes only an overlay, never placement or solver state.</summary>
        public void ShowInsertionFeedback(ComponentInstanceId owner)
        {
            ClearInsertionFeedback();
            if (_activeBreadboardSeats==null) return;
            _insertionBrush=new SolidColorBrush(Color.FromRgb(38,211,162));
            var material=new DiffuseMaterial(_insertionBrush);
            foreach (BreadboardSeat seat in _activeBreadboardSeats.Seats)
            {
                if (seat.Pin.Owner!=owner) continue;
                AddContactRing(seat.Location,material);
            }
            if (_insertionFeedback.Children.Count==0) return;
            _scene.Children.Add(_insertionFeedback);
            _insertionStarted=System.Diagnostics.Stopwatch.GetTimestamp();
            if (_insertionTimer==null)
            {
                _insertionTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(16)};
                _insertionTimer.Tick+=OnInsertionFeedbackTick;
            }
            _insertionTimer.Start();
        }

        public void ShowInsertionTargets(BreadboardContactLocation first,
            BreadboardContactLocation second,bool acceptable,bool warning)
        {
            ClearInsertionFeedback();
            Color colour=!acceptable ? Color.FromRgb(236,91,92)
                : warning ? Color.FromRgb(238,177,67) : Color.FromRgb(38,211,162);
            var material=new DiffuseMaterial(new SolidColorBrush(colour));
            AddContactRing(first,material); AddContactRing(second,material);
            _scene.Children.Add(_insertionFeedback);
        }

        public void ShowInsertionTargets(System.Collections.Generic.IReadOnlyList<BreadboardContactLocation> contacts,bool acceptable,bool warning)
        {
            ClearInsertionFeedback();
            Color colour=!acceptable?Color.FromRgb(236,91,92):warning?Color.FromRgb(238,177,67):Color.FromRgb(38,211,162);
            var material=new DiffuseMaterial(new SolidColorBrush(colour));
            foreach(var contact in contacts) AddContactRing(contact,material);
            _scene.Children.Add(_insertionFeedback);
        }

        public void ShowInstrumentTarget(BreadboardContactLocation? hole,bool acceptable)
        {
            ClearInsertionFeedback();
            if(!hole.HasValue) return;
            AddContactRing(hole.Value,MakeMaterial(acceptable?Color.FromRgb(48,225,171):Color.FromRgb(244,92,91),null,8));
            _scene.Children.Add(_insertionFeedback);
        }

        private void AddContactRing(BreadboardContactLocation location,Material material)
        {
            Point3D point;
            BreadboardInstance board;
            if (!TryJumperPoint(_activeBreadboards,location,out point)
                || !_activeBreadboards.TryGet(location.BoardId,out board)) return;
            double inner=board.Definition.HoleRadiusM*1.2;
            double outer=Math.Min(board.Definition.HoleRadiusM*1.65,board.Definition.PitchM*0.46);
            var mesh=ContactRingGeometry(point,inner,outer);
            var model=new GeometryModel3D(mesh,material) {BackMaterial=material};
            model.Transform=new ScaleTransform3D(1,1,1,point.X,point.Y,point.Z);
            _insertionFeedback.Children.Add(model);
        }

        private static readonly (double Cosine, double Sine)[] ContactRingAngles = CreateContactRingAngles();
        private static (double Cosine, double Sine)[] CreateContactRingAngles()
        {
            var samples = new (double Cosine, double Sine)[33];
            for (int i = 0; i <= 32; i++)
            {
                double angle = 2*Math.PI*i/32;
                samples[i] = (Math.Cos(angle), Math.Sin(angle));
            }
            return samples;
        }
        private static MeshGeometry3D ContactRingGeometry(Point3D point, double inner, double outer)
        {
            var mesh=new MeshGeometry3D
            {
                Positions=new Point3DCollection(128),
                TriangleIndices=new System.Windows.Media.Int32Collection(192)
            };
            for(int i=0;i<32;i++)
            {
                var a=ContactRingAngles[i]; var b=ContactRingAngles[i+1];
                Face(mesh,
                    new Point3D(point.X+inner*a.Cosine,point.Y+inner*a.Sine,point.Z+0.00012),
                    new Point3D(point.X+outer*a.Cosine,point.Y+outer*a.Sine,point.Z+0.00012),
                    new Point3D(point.X+outer*b.Cosine,point.Y+outer*b.Sine,point.Z+0.00012),
                    new Point3D(point.X+inner*b.Cosine,point.Y+inner*b.Sine,point.Z+0.00012));
            }
            // Keep the computed 2*pi endpoint rather than wrapping to index 0:
            // sin(2*pi) is not bit-identical to zero in the original geometry.
            mesh.Freeze();
            return mesh;
        }

        private void OnInsertionFeedbackTick(object sender,EventArgs e)
        {
            double elapsed=(System.Diagnostics.Stopwatch.GetTimestamp()-_insertionStarted)
                /(double)System.Diagnostics.Stopwatch.Frequency;
            double fraction=Math.Min(1,elapsed/0.32);
            _insertionBrush.Opacity=1-fraction;
            foreach (GeometryModel3D model in _insertionFeedback.Children)
            {
                var scale=(ScaleTransform3D)model.Transform;
                scale.ScaleX=scale.ScaleY=1+fraction*0.65;
            }
            if (fraction>=1) ClearInsertionFeedback();
        }
    }
}
