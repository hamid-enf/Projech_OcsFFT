using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private CableGeometryWorkspace _cableGeometryWorkspace;
        private Model3D _cableGeometryOverlay;
        public int CableGeometryVersion { get; private set; }
        public CableGeometryWorkspace CableGeometrySnapshot => _cableGeometryWorkspace;
        private void ResetCableGeometryCapture()
        {
            ClearCableGeometryPreview();
            CableGeometryVersion++;
            _cableGeometryWorkspace=null;
        }
        public void ClearCableGeometryPreview()
        {
            ClearCandidateWitnessMarkers();
            ClearJumperEditHandles();
            if(_cableGeometryOverlay==null)
                return;
            _scene.Children.Remove(_cableGeometryOverlay);
            _cableGeometryOverlay=null;
        }
        public bool ShowCableGeometryPreview(CableShapePreview preview,int oneBasedIndex,int version)
        {
            if(preview==null)
                throw new ArgumentNullException(nameof(preview));
            if(version!=CableGeometryVersion||_cableGeometryWorkspace==null)
                return false;
            var entry=_cableGeometryWorkspace.Entry(oneBasedIndex);
            if(entry.Id!=preview.OriginalId)
                throw new ArgumentException("Cable preview does not match the captured route identity.");
            var points=new List<Point3D>(preview.Plan.Points.Count);
            foreach(var p in preview.Plan.Points)
                points.Add(new Point3D(p.X,p.Y,p.Z));
            if(CableGeometry.PolylineLength(preview.Plan.Points)<1e-12)
                throw new ArgumentException("Zero-length geometry cannot produce a tube preview.");
            Color colour=preview.CandidatePassesSuppliedChecks?Color.FromRgb(30,210,145):Color.FromRgb(245,165,35);
            var material=MakeMaterial(colour,Color.FromRgb(220,230,220),42);
            var overlay=new GeometryModel3D(CreateTubePath(points,entry.InsulationRadius*1.15,10),material);
            overlay.BackMaterial=material;
            FreezeGeometryAndMaterial(overlay);
            ClearCableGeometryPreview();
            _cableGeometryOverlay=overlay;
            _scene.Children.Add(overlay);
            return true;
        }
        public string CableGeometrySummary(double requestedRadius)
        {
            if(_cableGeometryWorkspace==null)
                return "No rendered cable geometry capture is available.";
            return _cableGeometryWorkspace.Summary(requestedRadius);
        }
    }
}
