using System;
using System.Windows;
using System.Windows.Media;

namespace GmRdsDocsGenerator.Controls.DisplayControls
{
    /// <summary> An arrow between opposite corners of its bounds, which can be zero wide or high for a straight arrow </summary>
    public class SlideArrow : FrameworkElement
    {
        public static readonly DependencyProperty StartsAtLeftProperty = DependencyProperty.Register(nameof(StartsAtLeft), typeof(bool), typeof(SlideArrow),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty StartsAtTopProperty = DependencyProperty.Register(nameof(StartsAtTop), typeof(bool), typeof(SlideArrow),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool StartsAtLeft { get => (bool)GetValue(StartsAtLeftProperty); set => SetValue(StartsAtLeftProperty, value); }
        public bool StartsAtTop { get => (bool)GetValue(StartsAtTopProperty); set => SetValue(StartsAtTopProperty, value); }

        const double Thickness = 2;
        const double HeadLength = 9;
        const double HeadHalfWidth = 4.5;

        protected override void OnRender(DrawingContext drawingContext)
        {
            var start = new Point(StartsAtLeft ? 0 : ActualWidth, StartsAtTop ? 0 : ActualHeight);
            var end = new Point(StartsAtLeft ? ActualWidth : 0, StartsAtTop ? ActualHeight : 0);
            var direction = end - start;
            if (direction.Length < 1) return;
            direction.Normalize();

            //The line stops at the base of the head so its end doesn't poke through the point
            var headBase = end - direction * Math.Min(HeadLength, (end - start).Length);
            drawingContext.DrawLine(new Pen(Brushes.Black, Thickness), start, headBase);

            var across = new Vector(-direction.Y, direction.X) * HeadHalfWidth;
            var head = new StreamGeometry();
            using (var context = head.Open())
            {
                context.BeginFigure(end, true, true);
                context.LineTo(headBase + across, false, false);
                context.LineTo(headBase - across, false, false);
            }
            head.Freeze();
            drawingContext.DrawGeometry(Brushes.Black, null, head);
        }
    }
}
