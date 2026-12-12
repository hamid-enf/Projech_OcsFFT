using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private readonly List<GeometryModel3D> _candidateWitnessMarkers=new List<GeometryModel3D>();
        public int VisibleCandidateWitnesses { get; private set; }
        public int HiddenCandidateWitnesses { get; private set; }
        private void ClearCandidateWitnessMarkers()
        {
            foreach(var marker in _candidateWitnessMarkers)
                _scene.Children.Remove(marker);
            _candidateWitnessMarkers.Clear();
            VisibleCandidateWitnesses=0;
            HiddenCandidateWitnesses=0;
        }
        public bool ShowCandidateWitnesses(CableCandidateCheck check,int version)
        {
            if(check==null)
                throw new ArgumentNullException(nameof(check));
            return DrawCandidateWitnesses(check.Findings, check.RadiusMetres, version);
        }
        public bool ShowJumperClearanceWitnesses(JumperClearanceReport check, int version)
        {
            if (check == null)
                throw new ArgumentNullException(nameof(check));
            check.Validate();
            return DrawCandidateWitnesses(check.Findings, check.Options.InsulationRadiusMetres, version);
        }
        private bool DrawCandidateWitnesses(IReadOnlyList<CableClearanceFinding> findings, double radius, int version)
        {
            if(version!=CableGeometryVersion)
                return false;
            ClearCandidateWitnessMarkers();
            var material=MakeMaterial(Color.FromRgb(255,75,75),Color.FromRgb(255,225,225),24);
            int count=Math.Min(64,findings.Count);
            double halfSize=Math.Max(.002,Math.Min(.006,radius*3));
            for(int i=0;i<count;i++)
            {
                var p=findings[i].Location;
                CableGeometry.ValidatePoint(p);
                var center=new Point3D(p.X,p.Y,p.Z);
                foreach(var axis in new[]{new Vector3D(halfSize,0,0),new Vector3D(0,halfSize,0),new Vector3D(0,0,halfSize)})
                {
                    var path=new List<Point3D> {center-axis,center+axis};
                    var marker=new GeometryModel3D(CreateTubePath(path,.00015,6),material) {BackMaterial=material};
                    FreezeGeometryAndMaterial(marker);
                    _candidateWitnessMarkers.Add(marker);
                    _scene.Children.Add(marker);
                }
                VisibleCandidateWitnesses++;
            }
            HiddenCandidateWitnesses=findings.Count-count;
            // Markers intentionally have no component/pin identity. Existing picking
            // ignores unmapped meshes; witness overlays never create electrical objects.
            return true;
        }
    }
}
