using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public BoardId SelectedBoard { get; set; }
        private const int BoardModelCacheCapacity = 32;
        private readonly Dictionary<BreadboardDefinition, Model3DGroup> _boardModels =
            new Dictionary<BreadboardDefinition, Model3DGroup>();
        private readonly LinkedList<BreadboardDefinition> _boardModelLru =
            new LinkedList<BreadboardDefinition>();
        private readonly Dictionary<BreadboardDefinition, LinkedListNode<BreadboardDefinition>> _boardModelLruNodes =
            new Dictionary<BreadboardDefinition, LinkedListNode<BreadboardDefinition>>();

        private void AddBreadboardInstances(BreadboardWorkspace workspace)
        {
            if (workspace == null) return;
            Material splitMask = null, splitMark = null;
            foreach (BreadboardInstance board in workspace.Boards)
            {
                Model3DGroup prototype;
                if (_boardModels.TryGetValue(board.Definition, out prototype))
                {
                    // True LRU: repeatedly used definitions stay resident;
                    // a new definition evicts only one oldest prototype rather
                    // than flushing every cached 830-contact board mesh.
                    if (_boardModelLruNodes.TryGetValue(board.Definition, out var node))
                    {
                        _boardModelLru.Remove(node);
                        _boardModelLru.AddLast(node);
                    }
                }
                else
                {
                    // Geometry is cached, instance identities must NOT be shared:
                    // WPF hit testing returns ModelHit rather than the wrapper.
                    prototype = CreateBoardModel(board.Definition);
                    if (_boardModels.Count >= BoardModelCacheCapacity)
                    {
                        var oldest = _boardModelLru.First;
                        if (oldest != null)
                        {
                            _boardModels.Remove(oldest.Value);
                            _boardModelLruNodes.Remove(oldest.Value);
                            _boardModelLru.RemoveFirst();
                        }
                    }
                    _boardModels.Add(board.Definition, prototype);
                    var added = _boardModelLru.AddLast(board.Definition);
                    _boardModelLruNodes.Add(board.Definition, added);
                }
                var instance = new Model3DGroup();
                foreach (Model3D child in prototype.Children)
                    CloneBoardVisual(child, instance, board.Id);
                if (board.Id == SelectedBoard)
                {
                    Material accent = MakeMaterial(Color.FromRgb(38, 183, 209),
                        Color.FromRgb(153, 242, 255), 32);
                    double w = board.Definition.WidthM + 0.0024;
                    double d = board.Definition.DepthM + 0.0024;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        AddBoardModelBox(instance, new Point3D(0, side * d / 2, -0.0003),
                            w, 0.00055, 0.00055, accent);
                        AddBoardModelBox(instance, new Point3D(side * w / 2, 0, -0.0003),
                            0.00055, d, 0.00055, accent);
                    }
                }
                int split = board.ElectricalProfile.RailSecondSegmentStartsAtColumn;
                if (split > 0)
                    foreach (BreadboardContactStripDefinition strip in board.Definition.Strips)
                    {
                        if (strip.Kind != BreadboardContactKind.PowerRail || split >= strip.Count) continue;
                        double x0,y0,x1,y1;
                        strip.GetHolePosition(split-1,out x0,out y0);
                        strip.GetHolePosition(split,out x1,out y1);
                        double x = (x0+x1)/2, y = (y0+y1)/2;
                        if (splitMask == null)
                        {
                            splitMask = MakeMaterial(Color.FromRgb(235,234,223),null,8);
                            splitMark = MakeMaterial(Color.FromRgb(98,111,111),null,8);
                        }
                        AddBoardModelBox(instance,new Point3D(x,y,0.00006),
                            0.00065,board.Definition.PitchM*1.1,0.00005,
                            splitMask);
                        for (int side=-1;side<=1;side+=2)
                            AddBoardModelBox(instance,new Point3D(x+side*0.00016,y,0.00010),
                                0.00008,0.0012,0.00004,
                                splitMark);
                    }
                var transform = new Transform3DGroup();
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(
                    new Vector3D(0, 0, 1), board.Placement.RotationRadians * 180 / Math.PI)));
                transform.Children.Add(new TranslateTransform3D(board.Placement.X,
                    board.Placement.Y, board.Placement.Z));
                instance.Transform = transform;
                _scene.Children.Add(instance);
            }
        }

        private void CloneBoardVisual(Model3D source, Model3DGroup target, BoardId boardId)
        {
            if (source is GeometryModel3D geometry)
            {
                var clone = new GeometryModel3D(geometry.Geometry, geometry.Material)
                {
                    BackMaterial = geometry.BackMaterial,
                    Transform = geometry.Transform
                };
                target.Children.Add(clone);
                RegisterBoardPickModel(clone, boardId);
                return;
            }

            if (source is Model3DGroup nested)
            {
                var clone = new Model3DGroup { Transform = nested.Transform };
                target.Children.Add(clone);
                foreach (Model3D child in nested.Children)
                    CloneBoardVisual(child, clone, boardId);
                return;
            }

            // Lights or future unsupported visuals must not invalidate every
            // board instance in the scene.
            AddSceneWarning("Breadboard '" + boardId
                + "' contains an unsupported visual node (" + source.GetType().Name
                + "); that node was omitted.");
        }

        internal static Model3DGroup CreateBoardModel(BreadboardDefinition d)
        {
            var group = new Model3DGroup();
            Material plastic = MakeMaterial(Color.FromRgb(235, 234, 223),
                Color.FromRgb(255, 255, 249), 42);
            Material edge = MakeMaterial(Color.FromRgb(199, 202, 193),
                Color.FromRgb(242, 242, 236), 30);
            Material bevelMaterial = MakeMaterial(Color.FromRgb(166, 170, 162),
                Color.FromRgb(223, 225, 213), 24);
            Material dark = MakeMaterial(Color.FromRgb(26, 33, 35), null, 4);
            Material copper = MakeMaterial(Color.FromRgb(153, 134, 87),
                Color.FromRgb(231, 213, 159), 48);
            // Actual apertures in the top sheet, recessed bevels and contact
            // wells; no dark circles floating above a solid plastic top.
            double recess = Math.Min(0.00085, d.HeightM * 0.3);
            AddBoardModelBox(group, new Point3D(0, 0, -(d.HeightM + recess) / 2),
                d.WidthM, d.DepthM, d.HeightM - recess, edge);
            AddBoardModelBox(group, new Point3D(0, 0, -recess * 0.8),
                d.WidthM - 0.002, d.TrenchWidthM, recess * 0.15, bevelMaterial);
            var top = new MeshGeometry3D();
            var bevel = new MeshGeometry3D();
            var wells = new MeshGeometry3D();
            var contacts = new MeshGeometry3D();
            var rows = new SortedDictionary<double, List<double>>();
            foreach (WireRoutePoint hole in d.EnumerateHolePoints(0))
            {
                List<double> xs;
                if (!rows.TryGetValue(hole.Y, out xs))
                { xs = new List<double>(); rows.Add(hole.Y, xs); }
                xs.Add(hole.X);
            }
            var ys = new List<double>(rows.Keys);
            for (int row = 0; row < ys.Count; row++)
            {
                double y = ys[row];
                double lo = row == 0 ? -d.DepthM / 2 : (ys[row - 1] + y) / 2;
                double hi = row == ys.Count - 1 ? d.DepthM / 2 : (ys[row + 1] + y) / 2;
                if (y > 0) lo = Math.Max(lo, d.TrenchWidthM / 2);
                else hi = Math.Min(hi, -d.TrenchWidthM / 2);
                List<double> xs = rows[y]; xs.Sort();
                for (int col = 0; col < xs.Count; col++)
                {
                    double x = xs[col];
                    double left = col == 0 ? -d.WidthM / 2 : (xs[col - 1] + x) / 2;
                    double right = col == xs.Count - 1 ? d.WidthM / 2 : (xs[col + 1] + x) / 2;
                    double r = d.HoleRadiusM;
                    double inner = r * 0.68;
                    Quad(top, left, lo, right, y - r, 0);
                    Quad(top, left, y + r, right, hi, 0);
                    Quad(top, left, y - r, x - r, y + r, 0);
                    Quad(top, x + r, y - r, right, y + r, 0);
                    AddHoleBevel(bevel, x, y, r, inner, -recess * 0.5);
                    Quad(wells, x - inner, y - inner, x + inner, y + inner, -recess * 0.8);
                    Quad(contacts, x - inner * 0.8, y - inner * 0.5,
                        x - inner * 0.4, y + inner * 0.5, -recess * 0.65);
                }
            }
            AddBoardModelMesh(group, top, plastic);
            AddBoardModelMesh(group, bevel, bevelMaterial);
            AddBoardModelMesh(group, wells, dark);
            AddBoardModelMesh(group, contacts, copper);
            // Thin sidewall cap closes the top sheet's outer perimeter.
            for (int side = -1; side <= 1; side += 2)
            {
                AddBoardModelBox(group, new Point3D(side * (d.WidthM / 2 - 0.00012), 0, -recess / 2),
                    0.00024, d.DepthM, recess, plastic);
                AddBoardModelBox(group, new Point3D(0, side * (d.DepthM / 2 - 0.00012), -recess / 2),
                    d.WidthM, 0.00024, recess, plastic);
            }
            // Thin mould seam and inset anti-slip base; never cover apertures.
            var gasket=MakeMaterial(Color.FromRgb(59,67,73),Color.FromRgb(113,127,139),18);
            AddBoardModelBox(group,new Point3D(0,0,-d.HeightM-.00025),d.WidthM*.985,d.DepthM*.985,.0005,gasket);
            for(int sign=-1;sign<=1;sign+=2)
                AddBoardModelBox(group,new Point3D(0,sign*(d.DepthM/2+.00002),-d.HeightM*.7),d.WidthM*.97,.00008,.00015,bevelMaterial);
            AddBoardLegends(group, d);
            group.Freeze();
            return group;
        }

        private static void AddHoleBevel(MeshGeometry3D mesh, double x, double y, double radius,
            double inner, double z)
        {
            // Value-type corners replace two short-lived arrays per aperture.
            // Explicit faces retain the exact corner arithmetic and winding.
            var a = new Point3D(x-radius,y-radius,0);
            var b = new Point3D(x+radius,y-radius,0);
            var c = new Point3D(x+radius,y+radius,0);
            var d = new Point3D(x-radius,y+radius,0);
            var e = new Point3D(x-inner,y-inner,z);
            var f = new Point3D(x+inner,y-inner,z);
            var g = new Point3D(x+inner,y+inner,z);
            var h = new Point3D(x-inner,y+inner,z);
            Face(mesh, a, b, f, e);
            Face(mesh, b, c, g, f);
            Face(mesh, c, d, h, g);
            Face(mesh, d, a, e, h);
        }

        private static void Quad(MeshGeometry3D mesh, double x0, double y0,
            double x1, double y1, double z)
        {
            if (x1 <= x0 || y1 <= y0) return;
            Face(mesh, new Point3D(x0,y0,z), new Point3D(x1,y0,z),
                new Point3D(x1,y1,z), new Point3D(x0,y1,z));
        }

        private static void Face(MeshGeometry3D mesh, Point3D a, Point3D b, Point3D c, Point3D d)
        {
            int start = mesh.Positions.Count;
            mesh.Positions.Add(a); mesh.Positions.Add(b); mesh.Positions.Add(c); mesh.Positions.Add(d);
            mesh.TriangleIndices.Add(start); mesh.TriangleIndices.Add(start+1); mesh.TriangleIndices.Add(start+2);
            mesh.TriangleIndices.Add(start); mesh.TriangleIndices.Add(start+2); mesh.TriangleIndices.Add(start+3);
        }

        private static void AddBoardLegends(Model3DGroup group, BreadboardDefinition d)
        {
            const double scale = 12000; // vector drawing units per metre
            double width = d.WidthM * scale, height = d.DepthM * scale;
            var drawing = new DrawingGroup();
            using (DrawingContext dc = drawing.Open())
            {
                // Fix brush bounds: transparent background, not a white panel.
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0,0,width,height));
                var ink = new SolidColorBrush(Color.FromRgb(101, 113, 110));
                var typeface = new Typeface("Segoe UI");
                void Text(string text, double x, double y, Brush brush, double size)
                {
                    var formatted = new FormattedText(text, CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, typeface, size, brush, 1.0);
                    dc.DrawText(formatted, new Point(width/2 + x*scale - formatted.Width/2,
                        height/2 - y*scale - formatted.Height/2));
                }
                Text("CIRCUIT LABORATORY",0,0,new SolidColorBrush(Color.FromRgb(129,143,148)),Math.Min(15,d.TrenchWidthM*scale*.24));
                double firstX = -(d.TerminalColumns - 1) * d.PitchM / 2;
                for (int col = 0; col < d.TerminalColumns; col++)
                    if (col == 0 || (col+1) % 5 == 0 || col == d.TerminalColumns-1)
                        for (int sign = -1; sign <= 1; sign += 2)
                            Text((col+1).ToString(CultureInfo.InvariantCulture), firstX + col*d.PitchM,
                                sign * (d.TerminalFirstRowYM - d.PitchM*0.65), ink, 12);
                foreach (BreadboardContactStripDefinition strip in d.Strips)
                {
                    if (strip.Kind != BreadboardContactKind.PowerRail) continue;
                    bool positive = strip.SemanticRole == "power-positive";
                    // The definition's role is authoritative; polarity colour
                    // is a convention, never a command to ground a solver net.
                    Brush colour = new SolidColorBrush(positive ? Color.FromRgb(191,62,58)
                        : Color.FromRgb(53,112,167));
                    double lineY = height/2 - (strip.StartY + Math.Sign(strip.StartY)*d.PitchM*0.37)*scale;
                    double startX = width/2 + strip.StartX*scale;
                    double endX = startX + (strip.Count-1)*strip.StepX*scale;
                    dc.DrawLine(new Pen(colour, 3), new Point(startX,lineY), new Point(endX,lineY));
                    Text(positive ? "+" : "−", strip.StartX-d.PitchM*0.7, strip.StartY, colour, 20);
                }
                for (int row = 0; row < d.RowsPerField; row++)
                {
                    double y = d.TerminalFirstRowYM + row*d.PitchM;
                    Text(((char)('A'+d.RowsPerField-1-row)).ToString(), firstX-d.PitchM*0.8, y, ink, 13);
                    Text(((char)('A'+d.RowsPerField+row)).ToString(), firstX-d.PitchM*0.8, -y, ink, 13);
                }
            }
            drawing.Freeze();
            var brush = new DrawingBrush(drawing) { Stretch = Stretch.Fill };
            brush.Freeze();
            var mesh = new MeshGeometry3D();
            Quad(mesh, -d.WidthM/2, -d.DepthM/2, d.WidthM/2, d.DepthM/2, 0.000035);
            mesh.TextureCoordinates = new PointCollection { new Point(0,1), new Point(1,1),
                new Point(1,0), new Point(0,0) };
            AddBoardModelMesh(group, mesh, new DiffuseMaterial(brush));
        }
    }
}
