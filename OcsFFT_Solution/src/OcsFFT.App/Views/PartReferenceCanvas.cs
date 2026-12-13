using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ellipse=System.Windows.Shapes.Ellipse;
using Line=System.Windows.Shapes.Line;
using Rectangle=System.Windows.Shapes.Rectangle;
using Shape=System.Windows.Shapes.Shape;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal static class PartReferenceCanvas
    {
        internal static void Draw(Canvas canvas,PartReferenceGraphic graphic,string selectedPad,Action<string> selectPad,string measurementFirstPad=null)
        {
            canvas.Children.Clear();
            double width=canvas.Width,height=canvas.Height;
            double scale=Math.Min((width-150)/Math.Max(.1,graphic.MaximumX-graphic.MinimumX),
                (height-90)/Math.Max(.1,graphic.MaximumY-graphic.MinimumY));
            double centerX=(graphic.MinimumX+graphic.MaximumX)/2,centerY=(graphic.MinimumY+graphic.MaximumY)/2;
            Label(canvas,8,5,graphic.Caption,Brushes.LightSteelBlue,11,null,null);
            foreach(var primitive in graphic.Primitives)
            {
                double x=width/2+(primitive.X-centerX)*scale;
                double y=height/2-(primitive.Y-centerY)*scale;
                bool selected=primitive.Pad!=null&&primitive.Pad==selectedPad;
                Brush color=selected?Brushes.Yellow:primitive.Pad!=null&&primitive.Pad==measurementFirstPad?Brushes.Cyan:primitive.Layer==1?Brushes.BurlyWood:primitive.Layer==51?Brushes.SlateGray:Brushes.LightSteelBlue;
                if(primitive.Shape==PartGraphicShape.Label)
                {
                    string text=graphic.IsSchematic?primitive.Pad:primitive.Text;
                    Label(canvas,x+4,y-14,text,color,selected?14:11,primitive.Text,primitive.Pad==null?null:()=>selectPad(primitive.Pad));
                    continue;
                }
                Shape shape;
                if(primitive.Shape==PartGraphicShape.Line)
                {
                    shape=new Line {X1=x,Y1=y,X2=width/2+(primitive.X2-centerX)*scale,Y2=height/2-(primitive.Y2-centerY)*scale,
                        Stroke=color,StrokeThickness=Math.Max(1,primitive.Width*scale),IsHitTestVisible=false};
                }
                else if(primitive.Shape==PartGraphicShape.Circle)
                {
                    shape=new Ellipse {Width=primitive.Width*scale,Height=primitive.Width*scale,Stroke=color,
                        StrokeThickness=Math.Max(1,(graphic.IsSchematic ? .05 : primitive.Height)*scale),
                        Fill=!graphic.IsSchematic&&primitive.Height==0?color:Brushes.Transparent};
                    Canvas.SetLeft(shape,x-shape.Width/2); Canvas.SetTop(shape,y-shape.Height/2);
                }
                else
                {
                    shape=new Rectangle {Width=primitive.Width*scale,Height=primitive.Height*scale,Stroke=color,Fill=color};
                    Canvas.SetLeft(shape,x-shape.Width/2); Canvas.SetTop(shape,y-shape.Height/2);
                }
                shape.ToolTip=primitive.Text;
                if(primitive.Pad!=null)
                {
                    string pad=primitive.Pad;
                    shape.MouseLeftButtonDown+=(s,e)=> { selectPad(pad); e.Handled=true; };
                }
                canvas.Children.Add(shape);
            }
            Label(canvas,8,height-25,"CAD coordinates only; text/stroke minimums aid readability. No physical 3D height or electrical result is implied.",Brushes.Orange,11,null,null);
        }
        private static void Label(Canvas canvas,double x,double y,string text,Brush color,double size,string tooltip,Action select)
        {
            var label=new TextBlock {Text=text,Foreground=color,FontSize=size,ToolTip=tooltip};
            Canvas.SetLeft(label,x); Canvas.SetTop(label,y);
            if(select!=null) label.MouseLeftButtonDown+=(s,e)=> { select(); e.Handled=true; };
            else label.IsHitTestVisible=false;
            canvas.Children.Add(label);
        }
    }
}
