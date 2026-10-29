using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows;

namespace GmRdsDocsGenerator.Models.DocumentPlan
{
    /// <summary> Roughly how a slide will look in the PowerPoint, shown by DocumentGeneratorControl when the slide's heading is clicked </summary>
    internal class SlidePreview
    {
        public SlidePreview(SlidePlan slide, IEnumerable<SlidePreviewElement> elements)
        {
            Slide = slide;
            Elements = elements.ToList();
        }

        public SlidePlan Slide { get; }
        /// <summary> In drawing order, so later elements are on top </summary>
        public List<SlidePreviewElement> Elements { get; }
    }

    /// <summary> Something on the slide preview. Positions are in inches on the slide, as in RdsSlideLayout </summary>
    internal abstract class SlidePreviewElement
    {
        protected SlidePreviewElement(RectangleF region, IDocumentPlanTab tab)
        {
            Region = region;
            Tab = tab;
        }

        public RectangleF Region { get; }
        /// <summary> The region for SlideLayoutPanel </summary>
        public Rect Bounds => new Rect(Region.X, Region.Y, Region.Width, Region.Height);

        /// <summary> The tab opened by clicking the element, or null when it isn't clickable </summary>
        public IDocumentPlanTab Tab { get; }
        public string ToolTip => Tab == null ? null : $"Open {Tab.TabHeader}";
    }

    internal class TitlePreview : SlidePreviewElement
    {
        public TitlePreview(RectangleF region, string text) : base(region, null) { Text = text; }
        public string Text { get; }
        /// <summary> Most titles are centred across the slide </summary>
        public bool LeftAligned { get; set; }
    }

    /// <summary> A bold heading with lines of text below it, e.g. the comments box or a zone label </summary>
    internal class TextPreview : SlidePreviewElement
    {
        public TextPreview(RectangleF region, IDocumentPlanTab tab, string heading, IEnumerable<string> lines, bool boxed)
            : base(region, tab)
        {
            Heading = heading;
            Lines = lines.ToList();
            Boxed = boxed;
        }

        public string Heading { get; }
        public List<string> Lines { get; }
        /// <summary> Whether it's outlined on the slide </summary>
        public bool Boxed { get; }
    }

    /// <summary> Dashed box marking where the user pastes something after exporting </summary>
    internal class PlaceholderPreview : SlidePreviewElement
    {
        public PlaceholderPreview(RectangleF region, string text) : base(region, null) { Text = text; }
        public string Text { get; }
    }

    /// <summary> Where the screenshot is placed when it's been captured, otherwise the region it would be fitted into </summary>
    internal class ScreenshotPreview : SlidePreviewElement
    {
        public ScreenshotPreview(RectangleF region, ScreenshotPlan screenshot) : base(region, screenshot) { Screenshot = screenshot; }
        public ScreenshotPlan Screenshot { get; }
    }

    /// <summary> An ellipse circling something on a screenshot, e.g. a user frame. Not clickable, so it doesn't cover the screenshot </summary>
    internal class EllipsePreview : SlidePreviewElement
    {
        public EllipsePreview(RectangleF region) : base(region, null) { }
    }

    /// <summary> An arrow, e.g. from a zone label to its zone, or a plain line. Not clickable, so it doesn't cover the screenshot it points into </summary>
    internal class ArrowPreview : SlidePreviewElement
    {
        /// <param name="head"> False for a plain line, e.g. a hard stop line </param>
        /// <param name="stroke"> A WPF colour name </param>
        public ArrowPreview(PointF start, PointF end, bool head = true, string stroke = "Black")
            : base(RectangleF.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y)), null)
        {
            StartsAtLeft = start.X <= end.X;
            StartsAtTop = start.Y <= end.Y;
            HasHead = head;
            Stroke = stroke;
        }

        /// <summary> Which corners of the region the arrow runs between </summary>
        public bool StartsAtLeft { get; }
        public bool StartsAtTop { get; }
        public bool HasHead { get; }
        public string Stroke { get; }
    }
}
