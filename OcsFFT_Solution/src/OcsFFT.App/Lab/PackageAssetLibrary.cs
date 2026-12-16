using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>
    /// Offline, embedded, body-only CAD. The importer is intentionally limited
    /// to our audited OBJ subset. Assets never supply pins or physical bounds.
    /// Every instance is fitted to the document's independent envelope.
    /// </summary>
    internal static class PackageAssetLibrary
    {
        private static readonly System.Windows.DependencyProperty FinishProperty=
            System.Windows.DependencyProperty.RegisterAttached("Finish",typeof(string),typeof(PackageAssetLibrary));
        private static readonly object Gate=new object();
        private static readonly Dictionary<string,Model3DGroup> Cache=new Dictionary<string,Model3DGroup>(StringComparer.Ordinal);
        internal static readonly string[] AssetIds={"dip-body","radial-can","coated-disc","film-box","axial-can","tantalum-bead","axial-resistor","axial-diode","axial-glass-diode","to92-body","to220-body"};
        internal static Model3DGroup Create(string id,double length,double width,double height,
            double centreZ=0,Color? bodyTint=null,bool preservePolarityMarkings=true)
        {
            RequireDimension(length); RequireDimension(width); RequireDimension(height);
            if(!double.IsFinite(centreZ)) throw new ArgumentException("Finite exterior centre required.");
            Model3DGroup source;
            lock(Gate)
            {
                if(!Cache.TryGetValue(id,out source))
                {
                    if(Array.IndexOf(AssetIds,id)<0) throw new ArgumentException("Unknown embedded package asset.");
                    string name="Enf.OcsFFT.App.PackageAssets."+id+".obj";
                    using(var stream=typeof(PackageAssetLibrary).Assembly.GetManifestResourceStream(name)
                        ??throw new InvalidOperationException("Missing embedded package CAD: "+name))
                    using(var reader=new StreamReader(stream)) source=Read(reader);
                    source.Freeze(); Cache.Add(id,source);
                }
            }
            // Source meshes and materials are immutable and shared. Only the
            // instance transform and optional plastic tint are unique.
            var result=new Model3DGroup();
            foreach(GeometryModel3D geometry in source.Children)
            {
                Material material=geometry.Material;
                string finish=(string)geometry.GetValue(FinishProperty);
                if(bodyTint.HasValue&&(finish.StartsWith("PLASTIC-",StringComparison.Ordinal)||finish=="RED-BODY"
                    ||finish=="IC-LABEL-01"&&!preservePolarityMarkings))
                    material=Finish(bodyTint.Value,false);
                result.Children.Add(new GeometryModel3D(geometry.Geometry,material) {BackMaterial=material});
            }
            var transform=new Transform3DGroup();
            transform.Children.Add(new ScaleTransform3D(length,width,height));
            transform.Children.Add(new TranslateTransform3D(0,0,centreZ));
            result.Transform=transform;
            result.Freeze();
            return result;
        }
        private static void RequireDimension(double value)
        {
            if(!double.IsFinite(value)||value<=0) throw new ArgumentException("CAD exterior dimensions must be positive and finite.");
        }
        private static Material Finish(Color color,bool metal)
        {
            var result=new MaterialGroup();
            result.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
            result.Children.Add(new SpecularMaterial(new SolidColorBrush(metal?Color.FromRgb(180,188,194):Color.FromRgb(58,60,64)),metal?65:24));
            result.Freeze(); return result;
        }
        internal static Model3DGroup Read(TextReader reader)
        {
            if(reader==null) throw new ArgumentNullException(nameof(reader));
            var vertices=new List<Point3D>();
            var result=new Model3DGroup();
            MeshGeometry3D mesh=null;
            Color color=Colors.Gray;
            string finish=null;
            int lines=0;
            string line;
            void Flush()
            {
                if(mesh==null||mesh.Positions.Count==0) return;
                var material=Finish(color,finish=="PIN-01");
                mesh.Freeze();
                var geometry=new GeometryModel3D(mesh,material) {BackMaterial=material};
                geometry.SetValue(FinishProperty,finish);
                result.Children.Add(geometry);
                mesh=null;
            }
            while((line=reader.ReadLine())!=null)
            {
                if(++lines>100000||line.Length>4096) throw new ArgumentException("Package OBJ budget exceeded.");
                var fields=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(fields.Length==0) continue;
                if(fields[0]=="#")
                {
                    if(fields.Length==5&&fields[1]=="colour")
                    {
                        Flush();
                        color=Color.FromRgb(Channel(fields[2]),Channel(fields[3]),Channel(fields[4]));
                    }
                    continue;
                }
                if(fields[0]=="usemtl"&&fields.Length==2)
                {
                    Flush(); finish=fields[1]; mesh=new MeshGeometry3D(); continue;
                }
                if(fields[0]=="v"&&fields.Length==4)
                {
                    double x=Number(fields[1]),y=Number(fields[2]),z=Number(fields[3]);
                    if(Math.Abs(x)>.50000001||Math.Abs(y)>.50000001||Math.Abs(z)>.50000001)
                        throw new ArgumentException("CAD source escapes its normalized physical envelope.");
                    if(vertices.Count>=50000) throw new ArgumentException("Package vertex budget exceeded.");
                    vertices.Add(new Point3D(x,y,z)); continue;
                }
                if(fields[0]=="f"&&fields.Length==4&&mesh!=null)
                {
                    var a=Vertex(fields[1]); var b=Vertex(fields[2]); var c=Vertex(fields[3]);
                    var normal=Vector3D.CrossProduct(b-a,c-a);
                    if(normal.LengthSquared<1e-24) continue;
                    normal.Normalize();
                    int index=mesh.Positions.Count;
                    mesh.Positions.Add(a); mesh.Positions.Add(b); mesh.Positions.Add(c);
                    mesh.Normals.Add(normal); mesh.Normals.Add(normal); mesh.Normals.Add(normal);
                    mesh.TriangleIndices.Add(index); mesh.TriangleIndices.Add(index+1); mesh.TriangleIndices.Add(index+2);
                    continue;
                }
                throw new ArgumentException("Unsupported embedded package OBJ instruction on line "+lines+".");
            }
            Flush();
            if(result.Children.Count==0) throw new ArgumentException("Package asset has no exterior faces.");
            result.Freeze(); return result;
            Point3D Vertex(string text)
            {
                if(!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out int index)||index<1||index>vertices.Count)
                    throw new ArgumentException("Package face index outside vertex list.");
                return vertices[index-1];
            }
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite invariant CAD number required.");
            return value;
        }
        private static byte Channel(string text)
        {
            double value=Number(text);
            if(value<0||value>1) throw new ArgumentException("CAD colour must be in 0..1.");
            return (byte)Math.Round(value*255);
        }
    }
}
