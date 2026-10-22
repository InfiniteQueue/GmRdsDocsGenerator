using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GmRdsDocsGenerator.Models.DocumentPlan;

namespace GmRdsDocsGenerator.Services.DocumentGeneration
{
    /// <summary>
    /// Shapes shared by the RDS slides, following the example documents: a centred blue title under the header,
    /// screenshots fitted into fixed regions, and a comments / change history box along the bottom.
    /// Positions are in inches on a 10 x 7.5 inch slide
    /// </summary>
    internal static class RdsSlideLayout
    {
        public const float SlideWidth = 10f;
        public const float SlideHeight = 7.5f;

        const string TitleColor = "0000FF";
        const string Black = "000000";
        const string PlaceholderGrey = "808080";
        const string Arial = "Arial";

        /// <summary> The comments and change history box at the bottom of the EOAT and toolchanger slides </summary>
        public static readonly RectangleF CommentsBox = new RectangleF(0.08f, 5.91f, 9.84f, 1.53f);

        public static RectangleF Region(float left, float top, float right, float bottom) => RectangleF.FromLTRB(left, top, right, bottom);

        public static void AddTitle(PptxSlide slide, string title)
        {
            var paragraph = new PptxParagraph(new PptxRun(title) { Bold = true, Color = TitleColor }) { Alignment = PptxAlignment.Centre };
            slide.AddTextBox(new RectangleF(0, 0.69f, SlideWidth, 0.4f), new[] { paragraph }, name: "Title");
        }

        /// <summary> Scales a screenshot to fit the region, centred, keeping its aspect ratio </summary>
        public static RectangleF Fit(ScreenshotPlan screenshot, RectangleF region)
        {
            var scale = Math.Min(region.Width / screenshot.PixelWidth, region.Height / screenshot.PixelHeight);
            float width = screenshot.PixelWidth * scale, height = screenshot.PixelHeight * scale;
            return new RectangleF(region.X + (region.Width - width) / 2, region.Y + (region.Height - height) / 2, width, height);
        }

        /// <summary> Places the screenshot fitted into the region, or a placeholder when it hasn't been captured </summary>
        /// <returns> Where the picture was placed, or null if it was missing </returns>
        public static RectangleF? PlaceScreenshot(PptxSlide slide, ScreenshotPlan screenshot, RectangleF region)
        {
            if (screenshot?.Png == null)
            {
                AddPlaceholder(slide, region, $"Screenshot missing: {screenshot?.Name}");
                return null;
            }

            var bounds = Fit(screenshot, region);
            slide.AddPicture(screenshot.Png, bounds, screenshot.Name);
            return bounds;
        }

        /// <summary> Dashed box marking where the user should paste something, e.g. a spreadsheet screenshot </summary>
        public static void AddPlaceholder(PptxSlide slide, RectangleF region, string text)
        {
            var paragraph = new PptxParagraph(new PptxRun(text) { Size = 12, Italic = true, Color = PlaceholderGrey, Font = Arial }) { Alignment = PptxAlignment.Centre };
            slide.AddRectangle(region, PlaceholderGrey, lineWidth: 1, dashed: true, paragraphs: new[] { paragraph }, name: "Placeholder");
        }

        public static void AddCommentsBox(PptxSlide slide, IEnumerable<string> comments)
        {
            var box = CommentsBox;
            var divider = SlideWidth / 2;
            slide.AddRectangle(box, Black, lineWidth: 0.25, name: "Comments Box");
            slide.AddLine(new PointF(divider, box.Top), new PointF(divider, box.Bottom), Black, 0.25);

            slide.AddTextBox(new RectangleF(box.X - 0.04f, box.Y, divider - box.X, 0.25f), new[] { SmallParagraph("Comments:") }, name: "Comments Heading");
            slide.AddTextBox(new RectangleF(divider - 0.03f, box.Y + 0.01f, box.Right - divider, 0.25f), new[] { SmallParagraph("Change History:") }, name: "Change History Heading");
            slide.AddTextBox(new RectangleF(box.X + 0.1f, box.Y + 0.17f, divider - box.X - 0.15f, box.Height - 0.2f),
                comments.Select(SmallParagraph), name: "Comments");
        }

        static PptxParagraph SmallParagraph(string text) => new PptxParagraph(new PptxRun(text) { Size = 9, Font = Arial, Color = Black });

        #region Zone labels

        const float LabelHeight = 0.47f;
        const float LabelGap = 0.08f;

        /// <summary> Band above the SafeZones screenshot for labels pointing at zones in its top half </summary>
        public static readonly RectangleF TopLabelBand = new RectangleF(0.05f, 1.08f, SlideWidth - 0.1f, LabelHeight);
        /// <summary> Band below the screenshot for labels pointing at zones in its bottom half </summary>
        public static readonly RectangleF BottomLabelBand = new RectangleF(0.05f, SlideHeight - LabelHeight - 0.03f, SlideWidth - 0.1f, LabelHeight);

        /// <summary>
        /// Two line labels (e.g. "Zone 8" / "Robot controlled") in the bands above and below the picture, each with an arrow to its zone.
        /// Labels sit above or below their zone where there's room and are spread out so they don't overlap
        /// </summary>
        public static void AddZoneLabels(PptxSlide slide, RectangleF? picture, IEnumerable<ZoneLabel> labels)
        {
            var placed = labels.Where(x => x.Include).Select(label =>
            {
                PointF? target = null;
                if (picture is RectangleF bounds && label.Anchor is PointF anchor)
                {
                    target = new PointF(bounds.X + anchor.X * bounds.Width, bounds.Y + anchor.Y * bounds.Height);
                }
                var onTop = label.Side == ZoneLabelSide.Top
                    || (label.Side == ZoneLabelSide.Auto && (target == null || picture == null || target.Value.Y < picture.Value.Y + picture.Value.Height / 2));
                return new PlacedLabel { Label = label, Target = target, OnTop = onTop, Width = LabelWidth(label) };
            }).ToList();

            foreach (var band in new[] { true, false })
            {
                var row = placed.Where(x => x.OnTop == band).OrderBy(x => x.Target?.X ?? float.MaxValue).ToList();
                SpreadAlongBand(row);
                var bandRect = band ? TopLabelBand : BottomLabelBand;
                foreach (var item in row)
                {
                    var bounds = new RectangleF(item.Left, bandRect.Y, item.Width, LabelHeight);
                    slide.AddTextBox(bounds, new[] { LabelParagraph(item.Label.Title), LabelParagraph(item.Label.ControlText) }, wrap: false, name: "Zone Label");
                    if (item.Target is PointF target)
                    {
                        var start = new PointF(bounds.X + bounds.Width / 2, band ? bounds.Bottom : bounds.Top);
                        slide.AddLine(start, target, Black, 4.5, arrowAtEnd: true, name: "Zone Arrow");
                    }
                }
            }
        }

        class PlacedLabel
        {
            public ZoneLabel Label;
            public PointF? Target;
            public bool OnTop;
            public float Width;
            public float Left;
        }

        static PptxParagraph LabelParagraph(string text) => new PptxParagraph(new PptxRun(text ?? string.Empty) { Size = 12, Bold = true, Font = Arial });

        /// <summary> Rough width of 12pt bold Arial, enough to size the box until PowerPoint refits it </summary>
        static float LabelWidth(ZoneLabel label)
        {
            var characters = Math.Max((label.Title ?? string.Empty).Length, (label.ControlText ?? string.Empty).Length);
            return Math.Max(0.8f, characters * 0.1f + 0.2f);
        }

        /// <summary>
        /// Centres each label over its target. Labels that would overlap are merged into a group, kept in order and centred on the average
        /// of their targets, so each label moves as little as possible from its zone. Groups are then kept inside the slide
        /// </summary>
        static void SpreadAlongBand(List<PlacedLabel> row)
        {
            float minLeft = TopLabelBand.Left, maxRight = TopLabelBand.Right;

            //Labels without a target are lined up from the left
            float fallbackCentre = minLeft;
            var groups = row.Select(item =>
            {
                var centre = item.Target?.X ?? (fallbackCentre += item.Width + LabelGap) - item.Width / 2;
                return new List<(PlacedLabel Item, float Centre)> { (item, centre) };
            }).OrderBy(x => x[0].Centre).ToList();

            float GroupWidth(List<(PlacedLabel Item, float Centre)> group) => group.Sum(x => x.Item.Width) + LabelGap * (group.Count - 1);
            float GroupLeft(List<(PlacedLabel Item, float Centre)> group)
            {
                //Centre the group on the average target, clamped to the slide
                var left = group.Average(x => x.Centre) - GroupWidth(group) / 2;
                return Math.Max(minLeft, Math.Min(left, maxRight - GroupWidth(group)));
            }

            for (bool merged = true; merged;)
            {
                merged = false;
                for (int i = 0; i < groups.Count - 1; i++)
                {
                    if (GroupLeft(groups[i]) + GroupWidth(groups[i]) + LabelGap > GroupLeft(groups[i + 1]))
                    {
                        groups[i].AddRange(groups[i + 1]);
                        groups.RemoveAt(i + 1);
                        merged = true;
                        break;
                    }
                }
            }

            foreach (var group in groups)
            {
                var left = Math.Max(minLeft, GroupLeft(group)); //Too many labels to fit: overlap at the right rather than leave the slide
                foreach (var entry in group)
                {
                    entry.Item.Left = left;
                    left += entry.Item.Width + LabelGap;
                }
            }
        }

        #endregion

        #region Sync pose

        public static void AddSynchronizePosition(PptxSlide slide, string position)
        {
            var paragraph = new PptxParagraph(
                new PptxRun("Synchronize Position: ") { Size = 12, Bold = true, Font = Arial, Color = "1A1A1A" },
                new PptxRun(position ?? string.Empty) { Size = 12, Bold = true, Font = Arial, Color = TitleColor });
            slide.AddTextBox(new RectangleF(0, 0.70f, 3.2f, 0.3f), new[] { paragraph }, wrap: false, name: "Synchronize Position");
        }

        const float UFrameArrowLength = 0.45f;
        const float UFrameMinArrowLength = 0.25f;
        const float UFrameCaptionHeight = 0.61f;
        /// <summary> Gap between the arrows' lowest point and the caption </summary>
        const float UFrameCaptionGap = 0.05f;
        static readonly SizeF UFrameLabelSize = new SizeF(0.28f, 0.26f);

        /// <summary>
        /// X and Y arrows showing the UFrame's orientation on the screenshot, captioned with the UFrame number.
        /// The caption goes at the bottom of the area, and the arrows and their labels are fitted above it, so they never overlap whichever way the axes point
        /// </summary>
        /// <param name="area"> Space for the whole graphic, clear of the screenshot </param>
        public static void AddUFrameOrientation(PptxSlide slide, RectangleF area, double? xAxisAngle, double? yAxisAngle, int uframeNumber)
        {
            var captionBounds = new RectangleF(area.Left, area.Bottom - UFrameCaptionHeight, area.Width, UFrameCaptionHeight);
            var caption = new PptxParagraph(new PptxRun($"DCS Uframe Orientation UF={uframeNumber}") { Size = 10, Bold = true });
            slide.AddTextBox(captionBounds, new[] { caption }, name: "UFrame Caption");

            var axes = new[] { Tuple.Create("X", xAxisAngle), Tuple.Create("Y", yAxisAngle) }
                .Where(x => x.Item2.HasValue)
                .Select(x => Tuple.Create(x.Item1, new PointF((float)Math.Cos(x.Item2.Value * Math.PI / 180), (float)Math.Sin(x.Item2.Value * Math.PI / 180))))
                .ToList();
            if (axes.Count == 0) return;

            //Shorten the arrows if the graphic wouldn't fit beside the screenshot, e.g. when the axes point left and right
            var arrowsArea = RectangleF.FromLTRB(area.Left, area.Top, area.Right, captionBounds.Top - UFrameCaptionGap);
            var arrowLength = UFrameArrowLength;
            var extent = UFrameExtent(axes.Select(x => x.Item2), arrowLength);
            if (extent.Width > arrowsArea.Width || extent.Height > arrowsArea.Height)
            {
                var scale = Math.Min(arrowsArea.Width / extent.Width, arrowsArea.Height / extent.Height);
                arrowLength = Math.Max(UFrameMinArrowLength, arrowLength * scale);
                extent = UFrameExtent(axes.Select(x => x.Item2), arrowLength);
            }

            //Centred across the area, with its lowest point just above the caption
            var origin = new PointF(arrowsArea.Left + (arrowsArea.Width - extent.Width) / 2 - extent.Left, arrowsArea.Bottom - extent.Bottom);
            foreach (var axis in axes)
            {
                var direction = axis.Item2;
                var tip = new PointF(origin.X + direction.X * arrowLength, origin.Y + direction.Y * arrowLength);
                slide.AddLine(origin, tip, Black, 2.25, arrowAtEnd: true, name: $"UFrame {axis.Item1} Axis");

                var label = UFrameLabelBounds(direction, arrowLength);
                label.Offset(origin);
                var labelParagraph = new PptxParagraph(new PptxRun(axis.Item1) { Size = 10, Bold = true }) { Alignment = PptxAlignment.Centre };
                slide.AddTextBox(label, new[] { labelParagraph }, name: $"UFrame {axis.Item1} Label");
            }
        }

        /// <summary> Bounds of the arrows and their labels relative to the origin </summary>
        static RectangleF UFrameExtent(IEnumerable<PointF> directions, float arrowLength)
        {
            var extent = new RectangleF(0, 0, 0, 0);
            foreach (var direction in directions)
            {
                extent = RectangleF.Union(extent, RectangleF.FromLTRB(Math.Min(0, direction.X * arrowLength), Math.Min(0, direction.Y * arrowLength),
                    Math.Max(0, direction.X * arrowLength), Math.Max(0, direction.Y * arrowLength)));
                extent = RectangleF.Union(extent, UFrameLabelBounds(direction, arrowLength));
            }
            return extent;
        }

        /// <summary> The axis letter just past the arrow's tip, relative to the origin </summary>
        static RectangleF UFrameLabelBounds(PointF direction, float arrowLength)
        {
            var distance = arrowLength + 0.14f;
            return new RectangleF(direction.X * distance - UFrameLabelSize.Width / 2, direction.Y * distance - UFrameLabelSize.Height / 2,
                UFrameLabelSize.Width, UFrameLabelSize.Height);
        }

        #endregion
    }
}
