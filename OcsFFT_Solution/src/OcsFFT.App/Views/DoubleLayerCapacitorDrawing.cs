using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DoubleLayerCapacitorDrawing : FrameworkElement
    {
        private DoubleLayerCapacitorGeometry _geometry;
        public DoubleLayerCapacitorGeometry Geometry
        {
            get => _geometry;
            set { _geometry = value; InvalidateVisual(); }
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            PackageExteriorDrawing.Draw(this, dc, _geometry?.Footprint);
        }
    }
}
