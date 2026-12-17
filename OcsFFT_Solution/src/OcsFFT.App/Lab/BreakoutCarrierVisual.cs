using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class BreakoutCarrierVisual
    {
        internal static Model3DGroup Wrap(ProjectPhysicalPart part,Model3DGroup original)
        {
            if(part.Carrier==null) return original;
            var carrier=part.Carrier;
            var result=new Model3DGroup();
            var raised=new Model3DGroup();
            raised.Children.Add(original);
            raised.Transform=new TranslateTransform3D(0,0,carrier.BodyLift);
            result.Children.Add(raised);
            var board=PotentiometerVisual.Material(Color.FromRgb(24,86,69));
            var edge=PotentiometerVisual.Material(Color.FromRgb(51,113,91));
            var gold=PotentiometerVisual.Material(Color.FromRgb(195,153,56));
            var solder=PotentiometerVisual.Material(Color.FromRgb(188,193,197));
            var black=PotentiometerVisual.Material(Color.FromRgb(28,30,32));
            var white=PotentiometerVisual.Material(Color.FromRgb(224,229,217));
            Box(result,0,0,0,carrier.Length,carrier.Width,DipBreakoutCarrier.BoardThickness,board);
            Box(result,0,-carrier.Width*.49,.00081,carrier.Length,.0003,.00008,edge);
            Box(result,0,carrier.Width*.49,.00081,carrier.Length,.0003,.00008,edge);
            foreach(var terminal in carrier.Terminals)
            {
                double x=terminal.HeaderEnd.X,y=terminal.HeaderEnd.Y;
                Box(result,x,y,-.00125,.00125,.00125,.001,black);
                Box(result,x,y,-DipBreakoutCarrier.HeaderLength*.5,DipBreakoutCarrier.HeaderWidth,
                    DipBreakoutCarrier.HeaderWidth,DipBreakoutCarrier.HeaderLength,solder);
                PotentiometerVisual.Add(result,PotentiometerVisual.Cylinder(x,y,.00082,.0007,.0001,20),gold);
                PotentiometerVisual.Add(result,PotentiometerVisual.Cylinder(x,y,.00089,.00034,.00012,16),solder);
                var start=new Point3D(terminal.PackageEnd.X,terminal.PackageEnd.Y,terminal.PackageEnd.Z);
                var middle=new Point3D(start.X,start.Y,.00108);
                var fanout=new Point3D(x,y,.00108);
                Rod(result,start,middle,.00012,solder);
                Rod(result,middle,fanout,.0001,gold);
                Rod(result,fanout,new Point3D(x,y,.0009),.0001,gold);
                double sign=terminal.Row==0?-1:1;
                AddLabel(result,terminal.Number.ToString(CultureInfo.InvariantCulture),x,y+sign*.0011,.00088,.0015,.0008);
                if(terminal.Number==1)
                    Box(result,x,y,.00095,.00145,.00145,.00004,white);
            }
            AddLabel(result,"DIP BREAKOUT",0,carrier.Width*.28,.00086,
                Math.Min(carrier.Length*.7,.018),.0012);
            return result;
        }
        internal static void AddLabel(Model3DGroup group,string text,double x,double y,double z,double width,double height,Brush ink=null)
        {
            if(string.IsNullOrEmpty(text)) return;
            ink=ink??Brushes.White;
            var drawing=new DrawingGroup();
            var typeface=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
            var format=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                typeface,32,ink,1);
            drawing.Children.Add(new GeometryDrawing(ink,null,format.BuildGeometry(new Point(0,0))));
            drawing.Freeze();
            var brush=new DrawingBrush(drawing) {Stretch=Stretch.Fill};
            brush.Freeze();
            var material=new DiffuseMaterial(brush);
            material.Freeze();
            var mesh=new MeshGeometry3D();
            mesh.Positions=new Point3DCollection {
                new Point3D(x-width*.5,y-height*.5,z),
                new Point3D(x+width*.5,y-height*.5,z),
                new Point3D(x+width*.5,y+height*.5,z),
                new Point3D(x-width*.5,y+height*.5,z)};
            mesh.TextureCoordinates=new PointCollection {new Point(0,1),new Point(1,1),new Point(1,0),new Point(0,0)};
            mesh.TriangleIndices=new Int32Collection {0,1,2,0,2,3};
            mesh.Freeze();
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
        internal static void AddLabelXZ(Model3DGroup group,string text,double x,double y,double z,
            double width,double height,Brush ink=null)
        {
            if(string.IsNullOrEmpty(text)) return;
            ink=ink??Brushes.White;
            var drawing=new DrawingGroup();
            var typeface=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
            var format=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                typeface,32,ink,1);
            drawing.Children.Add(new GeometryDrawing(ink,null,format.BuildGeometry(new Point(0,0))));
            drawing.Freeze();
            var brush=new DrawingBrush(drawing) {Stretch=Stretch.Fill};
            brush.Freeze();
            var material=new DiffuseMaterial(brush);
            material.Freeze();
            var mesh=new MeshGeometry3D();
            // Front face is the package's X-Z plane at a fixed Y coordinate.
            mesh.Positions=new Point3DCollection {
                new Point3D(x-width*.5,y,z-height*.5),
                new Point3D(x+width*.5,y,z-height*.5),
                new Point3D(x+width*.5,y,z+height*.5),
                new Point3D(x-width*.5,y,z+height*.5)};
            mesh.TextureCoordinates=new PointCollection {new Point(0,1),new Point(1,1),new Point(1,0),new Point(0,0)};
            mesh.TriangleIndices=new Int32Collection {0,1,2,0,2,3};
            mesh.Freeze();
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }

        internal static void AddLabelOnUprightCylinder(Model3DGroup group,string text,
            double radiusX,double radiusY,double centreZ,double width,double height,Brush ink=null)
        {
            if(string.IsNullOrEmpty(text)) return;
            ink=ink??Brushes.White;
            var drawing=new DrawingGroup();
            var typeface=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
            var format=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                typeface,32,ink,1);
            drawing.Children.Add(new GeometryDrawing(ink,null,format.BuildGeometry(new Point(0,0))));
            drawing.Freeze();
            var brush=new DrawingBrush(drawing) {Stretch=Stretch.Fill};
            brush.Freeze();
            var material=new DiffuseMaterial(brush);
            material.Freeze();
            double maxWidth=radiusX*1.86;
            width=Math.Min(width,maxWidth);
            int segments=Math.Clamp((int)Math.Ceiling(width/.00018),12,48);
            double epsilon=Math.Min(radiusY*.012,.000035);
            var mesh=new MeshGeometry3D();
            for(int i=0;i<=segments;i++)
            {
                double x=(i/(double)segments-.5)*width;
                double ratio=x/radiusX;
                double y=-radiusY*Math.Sqrt(Math.Max(0,1-ratio*ratio))-epsilon;
                mesh.Positions.Add(new Point3D(x,y,centreZ-height*.5));
                mesh.Positions.Add(new Point3D(x,y,centreZ+height*.5));
                mesh.TextureCoordinates.Add(new Point(i/(double)segments,1));
                mesh.TextureCoordinates.Add(new Point(i/(double)segments,0));
            }
            for(int i=0;i<segments;i++)
            {
                int a=i*2,b=a+1,c=(i+1)*2+1,d=(i+1)*2;
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(d); mesh.TriangleIndices.Add(c);
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(c); mesh.TriangleIndices.Add(b);
            }
            mesh.Freeze();
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }

        internal static void AddLabelOnAxialCylinder(Model3DGroup group,string text,
            double radiusY,double radiusZ,double centreX,double width,double height,Brush ink=null)
        {
            if(string.IsNullOrEmpty(text)) return;
            ink=ink??Brushes.White;
            var drawing=new DrawingGroup();
            var typeface=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
            var format=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                typeface,32,ink,1);
            drawing.Children.Add(new GeometryDrawing(ink,null,format.BuildGeometry(new Point(0,0))));
            drawing.Freeze();
            var brush=new DrawingBrush(drawing) {Stretch=Stretch.Fill};
            brush.Freeze();
            var material=new DiffuseMaterial(brush);
            material.Freeze();
            double maxWidth=width;
            double maxHeight=radiusY*1.5;
            height=Math.Min(height,maxHeight);
            int segments=Math.Clamp((int)Math.Ceiling(maxWidth/.00018),12,48);
            double epsilon=Math.Min(radiusZ*.012,.000035);
            var mesh=new MeshGeometry3D();
            for(int i=0;i<=segments;i++)
            {
                double x=centreX+(i/(double)segments-.5)*maxWidth;
                foreach(double sign in new[]{-1.0,1.0})
                {
                    double y=sign*height*.5;
                    double z=radiusZ*Math.Sqrt(Math.Max(0,1-y*y/(radiusY*radiusY)))+epsilon;
                    mesh.Positions.Add(new Point3D(x,y,z));
                    mesh.TextureCoordinates.Add(new Point(i/(double)segments,sign<0?1:0));
                }
            }
            for(int i=0;i<segments;i++)
            {
                int a=i*2,b=a+1,c=(i+1)*2+1,d=(i+1)*2;
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(d); mesh.TriangleIndices.Add(c);
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(c); mesh.TriangleIndices.Add(b);
            }
            mesh.Freeze();
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }

        internal static void Box(Model3DGroup group,double x,double y,double z,double length,double width,double height,Material material)
        {
            PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,length,width,height),material);
        }
        internal static void Rod(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            Vector3D vector=end-start;
            double length=vector.Length;
            if(length<1e-10) return;
            vector.Normalize();
            var rod=new Model3DGroup();
            PotentiometerVisual.Add(rod,PotentiometerVisual.Cylinder(0,0,0,radius,length,12),material);
            var transform=new Transform3DGroup();
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),vector);
            if(axis.Length>1e-10)
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,Math.Acos(Math.Clamp(vector.Z,-1,1))*180/Math.PI)));
            else if(vector.Z<0)
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+end.X)*.5,(start.Y+end.Y)*.5,(start.Z+end.Z)*.5));
            rod.Transform=transform;
            group.Children.Add(rod);
        }
    }
}
