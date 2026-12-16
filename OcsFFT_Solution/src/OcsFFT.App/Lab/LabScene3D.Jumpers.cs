using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public BreadboardContactLocation? JumperStart { get; set; }

        private static bool TryJumperPoint(BreadboardWorkspace workspace,
            BreadboardContactLocation location, out Point3D point)
        {
            point = new Point3D();
            BreadboardInstance board;
            double x, y;
            if (!workspace.TryGet(location.BoardId, out board)
                || !board.Definition.TryGetHolePosition(location, out x, out y)) return false;
            double wx, wy, wz;
            board.LocalToWorld(x, y, 0, out wx, out wy, out wz);
            point = new Point3D(wx, wy, wz);
            return true;
        }

        private void AddBreadboardJumpers(BreadboardWorkspace workspace)
        {
            foreach (BreadboardJumper wire in workspace.Jumpers)
            {
                try
                {
                    Point3D start, end;
                    if (!TryJumperPoint(workspace, wire.Start, out start)
                        || !TryJumperPoint(workspace, wire.End, out end))
                    {
                        AddSceneWarning("Jumper '" + wire.Id + "' references a board or hole that no longer exists; it was omitted.");
                        continue;
                    }

                    Color colour;
                    try { colour = (Color)ColorConverter.ConvertFromString(wire.ColorHex); }
                    catch (FormatException)
                    {
                        AddSceneWarning("Jumper '" + wire.Id + "' has an invalid colour value and was omitted.");
                        continue;
                    }
                    Material insulation = MakeMaterial(colour, Color.FromRgb(180,185,183), 38);
                    var routed = new List<Point3D>();
                    if (!wire.HasAuthoredPath)
                        routed = RouteCable(start, end, .00055, jumperId: wire.Id);
                    else
                        foreach (var p in JumperAuthoredPath.Rounded(workspace, wire))
                            routed.Add(new Point3D(p.X, p.Y, p.Z));

                    if (routed.Count < 2)
                    {
                        AddSceneWarning("Jumper '" + wire.Id + "' could not be routed and was omitted.");
                        continue;
                    }

                    _electricalJumperPaths[wire.Id]=routed.ToArray();
                    if(wire.HasAuthoredPath) ReserveCable(routed,.00055,jumperId:wire.Id);
                    var model = new GeometryModel3D(CreateTubePath(routed, 0.00055, 10), insulation)
                        { BackMaterial = insulation };
                    FreezeGeometryAndMaterial(model);
                    _scene.Children.Add(model);
                    _pickables.Add(new MeshHit(model, wire.Id));
                    Material boot = MakeMaterial(colour, Color.FromRgb(211,214,211), 25);
                    foreach (Point3D point in new[] { start, end })
                    {
                        var sleeve = new GeometryModel3D(Box(new Point3D(point.X,point.Y,point.Z+0.0016),
                            0.0013,0.0013,0.0024),boot) { BackMaterial = boot };
                        FreezeGeometryAndMaterial(sleeve);
                        _scene.Children.Add(sleeve);
                        _pickables.Add(new MeshHit(sleeve,wire.Id));
                    }
                }
                catch (Exception ex) when (ex is ArgumentException
                    || ex is InvalidOperationException
                    || ex is FormatException)
                {
                    AddSceneWarning("Jumper '" + wire.Id + "' was omitted: " + ex.Message);
                }
            }
            if (JumperStart.HasValue)
            {
                Point3D point;
                if (TryJumperPoint(workspace,JumperStart.Value,out point))
                    AddDynamicMesh(Sphere(0.0009,12,new Point3D(point.X,point.Y,point.Z+0.001)),
                        MakeMaterial(Color.FromRgb(48,214,169),null,8));
            }
        }
    }
}
