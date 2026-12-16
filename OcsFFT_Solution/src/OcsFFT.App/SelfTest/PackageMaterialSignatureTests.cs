using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App
{
    internal static class PackageMaterialSignatureTests
    {
        internal static void Run()
        {
            NullIsDistinct();
            EquivalentFinishes();
            ColourAndOpacity();
            MutableFinish();
            SpecularPower();
            LayerOrder();
            LabelDrawing();
            GradientStops();
            FrozenCache();
            SimpleFinishScalars();
        }
        private static Material Diffuse(Color colour,double opacity=1)
            =>new DiffuseMaterial(new SolidColorBrush(colour) {Opacity=opacity});
        private static string Signature(Material material)=>PackageMaterialSignature.Of(material);
        private static void NullIsDistinct()
        {
            Check(Signature(null)=="NO_MATERIAL","absent back finish has explicit identity");
            Check(Signature(null)!=Signature(Diffuse(Colors.Transparent)),"transparent finish is not absent finish");
        }
        private static void EquivalentFinishes()
        {
            Check(Signature(Diffuse(Colors.Silver))==Signature(Diffuse(Colors.Silver)),
                "independently built equivalent actual finishes compare equal");
            Check(Signature(new EmissiveMaterial(Brushes.Red))!=Signature(new DiffuseMaterial(Brushes.Red)),
                "emissive LED and painted red body are different finishes");
        }
        private static void ColourAndOpacity()
        {
            Check(Signature(Diffuse(Colors.Red))!=Signature(Diffuse(Colors.Green)),"LED polarity/status colour change is observable");
            Check(Signature(Diffuse(Colors.Silver,.5))!=Signature(Diffuse(Colors.Silver,1)),"package opacity change is observable");
        }
        private static void MutableFinish()
        {
            var brush=new SolidColorBrush(Colors.Red);
            var material=new DiffuseMaterial(brush);
            string before=Signature(material);
            brush.Color=Colors.Blue;
            Check(Signature(material)!=before,"mutable brush identity does not mask changed visible colour");
            brush.Color=Colors.Red;
            Check(Signature(material)==before,"restored mutable finish returns to original signature");
        }
        private static void SpecularPower()
        {
            Check(Signature(new SpecularMaterial(Brushes.Silver,8))!=Signature(new SpecularMaterial(Brushes.Silver,64)),
                "polished versus matte exterior detail is retained");
        }
        private static void LayerOrder()
        {
            var a=new MaterialGroup();
            a.Children.Add(Diffuse(Colors.Silver));
            a.Children.Add(new EmissiveMaterial(Brushes.Red));
            var b=new MaterialGroup();
            b.Children.Add(new EmissiveMaterial(Brushes.Red));
            b.Children.Add(Diffuse(Colors.Silver));
            Check(Signature(a)!=Signature(b),"material layer order is part of actual finish identity");
        }
        private static Material Drawing(double x)
        {
            var drawing=new DrawingGroup();
            using(var context=drawing.Open())
            {
                context.DrawRectangle(Brushes.Black,null,new Rect(0,0,100,50));
                context.DrawRectangle(Brushes.White,null,new Rect(x,5,8,40));
            }
            return new EmissiveMaterial(new DrawingBrush(drawing));
        }
        private static void LabelDrawing()
        {
            Check(Signature(Drawing(10))==Signature(Drawing(10)),"independent same screen artwork is stable");
            Check(Signature(Drawing(10))!=Signature(Drawing(80)),"moved polarity artwork cannot hide behind non-null brush");
        }
        private static void GradientStops()
        {
            var a=new LinearGradientBrush(Colors.Black,Colors.White,90);
            var b=new LinearGradientBrush(Colors.Black,Colors.White,90);
            b.GradientStops[1].Offset=.8;
            Check(Signature(new DiffuseMaterial(a))!=Signature(new DiffuseMaterial(b)),"gradient changes survive evidence signature");
        }
        private static void SimpleFinishScalars()
        {
            var brush=new SolidColorBrush(Colors.Silver);
            var finish=new DiffuseMaterial(brush);
            string first=Signature(finish);
            finish.AmbientColor=Colors.Red;
            Check(Signature(finish)!=first,"simple fast path retains actual ambient finish colour");
            finish.AmbientColor=Colors.White;
            string before=Signature(finish);
            brush.Transform=new TranslateTransform(.2,.3);
            Check(Signature(finish)!=before,"simple fast path retains brush coordinate transform");
            before=Signature(finish);
            brush.RelativeTransform=new ScaleTransform(.5,.5);
            Check(Signature(finish)!=before,"simple fast path retains relative brush transform");
        }
        private static void FrozenCache()
        {
            var material=Diffuse(Colors.Silver);
            string mutable=Signature(material);
            material.Freeze();
            Check(Signature(material)==mutable,"freezing does not alter visible finish identity");
            Check(Signature(material)==Signature(material),"frozen material repeat signature is stable");
        }
        private static void Check(bool condition,string detail)
            =>SelfTestHost.Check(condition,"actual exterior finish signature: "+detail);
    }
}
