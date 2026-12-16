using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class OxideCapacitorDrawing : FrameworkElement
    {
        private OxideCapacitorGeometry _geometry;
        public OxideCapacitorGeometry Geometry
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
