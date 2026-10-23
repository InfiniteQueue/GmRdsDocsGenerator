using System;
using System.Windows;
using System.Windows.Controls;
using GmRdsDocsGenerator.Services.DocumentGeneration;

namespace GmRdsDocsGenerator.Controls.DisplayControls
{
    /// <summary>
    /// Lays out its children like a slide: each one at its Region, in inches on the slide, scaled so the whole slide fits the space available.
    /// Only positions are scaled, so text stays readable however small the slide is shown
    /// </summary>
    public class SlideLayoutPanel : Panel
    {
        public static readonly DependencyProperty RegionProperty = DependencyProperty.RegisterAttached("Region", typeof(Rect), typeof(SlideLayoutPanel),
            new FrameworkPropertyMetadata(Rect.Empty, FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));

        public static Rect GetRegion(UIElement element) => (Rect)element.GetValue(RegionProperty);
        public static void SetRegion(UIElement element, Rect value) => element.SetValue(RegionProperty, value);

        /// <summary> Device independent pixels per inch on the slide when there's no limit on the space, e.g. in a scroll viewer </summary>
        const double UnconstrainedScale = 96;

        static double Scale(Size available)
        {
            var scale = Math.Min(available.Width / RdsSlideLayout.SlideWidth, available.Height / RdsSlideLayout.SlideHeight);
            return double.IsInfinity(scale) ? UnconstrainedScale : scale;
        }

        static Rect Scaled(Rect region, double scale) => region.IsEmpty ? new Rect() : new Rect(region.X * scale, region.Y * scale, region.Width * scale, region.Height * scale);

        protected override Size MeasureOverride(Size availableSize)
        {
            var scale = Scale(availableSize);
            foreach (UIElement child in InternalChildren) child.Measure(Scaled(GetRegion(child), scale).Size);
            return new Size(RdsSlideLayout.SlideWidth * scale, RdsSlideLayout.SlideHeight * scale);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var scale = Scale(finalSize);
            foreach (UIElement child in InternalChildren) child.Arrange(Scaled(GetRegion(child), scale));
            return finalSize;
        }
    }
}
