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

        static readonly RectangleF TitleBounds = new RectangleF(0, 0.69f, SlideWidth, 0.4f);
        /// <summary> Roughly where the template prints the header, for the slide preview </summary>
        public static readonly RectangleF HeaderBand = new RectangleF(0.05f, 0.05f, SlideWidth - 0.1f, 0.58f);
        /// <summary> Bottom of the template's header, including the "uncontrolled when printed" note under its rule. Nothing else of the template is below it </summary>
        public const float HeaderBottom = 0.75f;
        /// <summary> Below the title, out to the slide's edges, for the picture of a slide with only one. It isn't kept off the edges, so it can be as large as possible </summary>
        public static readonly RectangleF BelowTitle = Region(0, TitleBounds.Bottom, SlideWidth, SlideHeight);

        public static RectangleF Region(float left, float top, float right, float bottom) => RectangleF.FromLTRB(left, top, right, bottom);

        public static void AddTitle(PptxSlide slide, string title)
        {
            var paragraph = new PptxParagraph(new PptxRun(title) { Bold = true, Color = TitleColor }) { Alignment = PptxAlignment.Centre };
            slide.AddTextBox(TitleBounds, new[] { paragraph }, name: "Title");
        }

        /// <summary> Scales a screenshot to fit the region, centred, keeping its aspect ratio </summary>
        /// <param name="alignTop"> Puts the screenshot at the top of the region rather than centring it vertically, e.g. to keep it near a label above it </param>
        public static RectangleF Fit(ScreenshotPlan screenshot, RectangleF region, bool alignTop = false)
        {
            var scale = Math.Min(region.Width / screenshot.PixelWidth, region.Height / screenshot.PixelHeight);
            float width = screenshot.PixelWidth * scale, height = screenshot.PixelHeight * scale;
            return new RectangleF(region.X + (region.Width - width) / 2, alignTop ? region.Y : region.Y + (region.Height - height) / 2, width, height);
        }

        /// <summary> Places the screenshot fitted into the region, or a placeholder when it hasn't been captured </summary>
        /// <returns> Where the picture was placed, or null if it was missing </returns>
        public static RectangleF? PlaceScreenshot(PptxSlide slide, ScreenshotPlan screenshot, RectangleF region, bool alignTop = false)
        {
            if (!(PictureBounds(screenshot, region, alignTop) is RectangleF bounds))
            {
                AddPlaceholder(slide, region, $"Screenshot missing: {screenshot?.Name}");
                return null;
            }

            slide.AddPicture(screenshot.Png, bounds, screenshot.Name);
            return bounds;
        }

        /// <summary> Where PlaceScreenshot puts the picture, or null when it hasn't been captured </summary>
        public static RectangleF? PictureBounds(ScreenshotPlan screenshot, RectangleF region, bool alignTop = false) =>
            screenshot?.Png == null ? (RectangleF?)null : Fit(screenshot, region, alignTop);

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

        /// <summary> Height of a two line label. Each further line adds ZoneLabelLineHeight </summary>
        const float TwoLineLabelHeight = 0.47f;
        const float ZoneLabelLineHeight = 0.2f;
        const float LabelGap = 0.08f;
        const float LabelBandLeft = 0.05f, LabelBandRight = SlideWidth - 0.05f;

        /// <summary> Height of the label bands: tall enough for the included label with the most lines, so every label in them is the same height </summary>
        public static float ZoneLabelHeight(IEnumerable<ZoneLabel> labels)
        {
            var lines = labels.Where(x => x.Include).Select(x => x.Lines.Count()).DefaultIfEmpty(2).Max();
            return TwoLineLabelHeight + Math.Max(0, lines - 2) * ZoneLabelLineHeight;
        }

        /// <summary> Band above the SafeZones screenshot for labels pointing at zones in its top half </summary>
        public static RectangleF TopLabelBand(float labelHeight) => new RectangleF(LabelBandLeft, 1.08f, LabelBandRight - LabelBandLeft, labelHeight);
        /// <summary> Band below the screenshot for labels pointing at zones in its bottom half </summary>
        public static RectangleF BottomLabelBand(float labelHeight) => new RectangleF(LabelBandLeft, SlideHeight - labelHeight - 0.03f, LabelBandRight - LabelBandLeft, labelHeight);

        /// <summary> Between the label bands for the labels, but reaching the sides of the slide </summary>
        public static RectangleF ZoneLabelsScreenshotRegion(IEnumerable<ZoneLabel> labels)
        {
            var height = ZoneLabelHeight(labels);
            return Region(0, TopLabelBand(height).Bottom + 0.05f, SlideWidth, BottomLabelBand(height).Top - 0.05f);
        }

        /// <summary>
        /// Labels of two or three lines (e.g. "Zone 8" / "Robot controlled" / "Disabling Input") in the bands above and below the picture, each with an arrow to its zone.
        /// Labels sit above or below their zone where there's room and are spread out so they don't overlap
        /// </summary>
        public static void AddZoneLabels(PptxSlide slide, RectangleF? picture, IEnumerable<ZoneLabel> labels)
        {
            foreach (var item in PlaceZoneLabels(picture, labels))
            {
                slide.AddTextBox(item.Bounds, item.Label.Lines.Select(LabelParagraph).ToList(), wrap: false, name: "Zone Label");
                if (item.Target is PointF target) slide.AddLine(item.ArrowStart, target, Black, 4.5, arrowAtEnd: true, name: "Zone Arrow");
            }
        }

        /// <summary> Where AddZoneLabels puts each included label and its arrow, the top band's labels first </summary>
        public static List<PlacedZoneLabel> PlaceZoneLabels(RectangleF? picture, IEnumerable<ZoneLabel> labels)
        {
            var height = ZoneLabelHeight(labels);
            var placed = labels.Where(x => x.Include).Select(label =>
            {
                PointF? target = null;
                if (picture is RectangleF bounds && label.Anchor is PointF anchor)
                {
                    target = new PointF(bounds.X + anchor.X * bounds.Width, bounds.Y + anchor.Y * bounds.Height);
                }
                var onTop = label.Side == ZoneLabelSide.Top
                    || (label.Side == ZoneLabelSide.Auto && (target == null || picture == null || target.Value.Y < picture.Value.Y + picture.Value.Height / 2));
                return new PlacedZoneLabel { Label = label, Target = target, OnTop = onTop, Width = LabelWidth(label), Height = height };
            }).ToList();

            var rows = new List<PlacedZoneLabel>();
            foreach (var band in new[] { true, false })
            {
                var row = placed.Where(x => x.OnTop == band).OrderBy(x => x.Target?.X ?? float.MaxValue).ToList();
                SpreadAlongBand(row);
                rows.AddRange(row);
            }
            return rows;
        }

        internal class PlacedZoneLabel
        {
            public ZoneLabel Label;
            /// <summary> Where the arrow points, or null for no arrow </summary>
            public PointF? Target;
            public bool OnTop;
            public float Width;
            /// <summary> The bands' height, the same for every label </summary>
            public float Height;
            public float Left;

            public RectangleF Bounds => new RectangleF(Left, (OnTop ? TopLabelBand(Height) : BottomLabelBand(Height)).Y, Width, Height);
            /// <summary> The middle of the label's edge facing the picture </summary>
            public PointF ArrowStart => new PointF(Bounds.X + Bounds.Width / 2, OnTop ? Bounds.Bottom : Bounds.Top);
        }

        static PptxParagraph LabelParagraph(string text) => new PptxParagraph(new PptxRun(text ?? string.Empty) { Size = 12, Bold = true, Font = Arial });

        /// <summary> Rough width of 12pt bold Arial, enough to size the box until PowerPoint refits it </summary>
        static float LabelWidth(ZoneLabel label)
        {
            var characters = label.Lines.Max(x => x.Length);
            return Math.Max(0.8f, characters * 0.1f + 0.2f);
        }

        /// <summary>
        /// Centres each label over its target. Labels that would overlap are merged into a group, kept in order and centred on the average
        /// of their targets, so each label moves as little as possible from its zone. Groups are then kept inside the slide
        /// </summary>
        static void SpreadAlongBand(List<PlacedZoneLabel> row)
        {
            float minLeft = LabelBandLeft, maxRight = LabelBandRight;

            //Labels without a target are lined up from the left
            float fallbackCentre = minLeft;
            var groups = row.Select(item =>
            {
                var centre = item.Target?.X ?? (fallbackCentre += item.Width + LabelGap) - item.Width / 2;
                return new List<(PlacedZoneLabel Item, float Centre)> { (item, centre) };
            }).OrderBy(x => x[0].Centre).ToList();

            float GroupWidth(List<(PlacedZoneLabel Item, float Centre)> group) => group.Sum(x => x.Item.Width) + LabelGap * (group.Count - 1);
            float GroupLeft(List<(PlacedZoneLabel Item, float Centre)> group)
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

        public static readonly RectangleF SynchronizePositionBounds = new RectangleF(0, 0.70f, 3.2f, 0.3f);

        public static void AddSynchronizePosition(PptxSlide slide, string position)
        {
            var paragraph = new PptxParagraph(
                new PptxRun("Synchronize Position: ") { Size = 12, Bold = true, Font = Arial, Color = "1A1A1A" },
                new PptxRun(position ?? string.Empty) { Size = 12, Bold = true, Font = Arial, Color = TitleColor });
            slide.AddTextBox(SynchronizePositionBounds, new[] { paragraph }, wrap: false, name: "Synchronize Position");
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
            var graphic = LayOutUFrameOrientation(area, xAxisAngle, yAxisAngle);
            var caption = new PptxParagraph(new PptxRun(UFrameCaption(uframeNumber)) { Size = 10, Bold = true });
            slide.AddTextBox(graphic.Caption, new[] { caption }, name: "UFrame Caption");

            foreach (var axis in graphic.Axes)
            {
                slide.AddLine(axis.Origin, axis.Tip, Black, 2.25, arrowAtEnd: true, name: $"UFrame {axis.Name} Axis");
                var labelParagraph = new PptxParagraph(new PptxRun(axis.Name) { Size = 10, Bold = true }) { Alignment = PptxAlignment.Centre };
                slide.AddTextBox(axis.Label, new[] { labelParagraph }, name: $"UFrame {axis.Name} Label");
            }
        }

        public static string UFrameCaption(int uframeNumber) => $"DCS Uframe Orientation UF={uframeNumber}";

        /// <summary> Height of each UFrame graphic's area when there's room, as in the example documents </summary>
        const float UFrameSlotHeight = 1.45f;

        /// <summary>
        /// Areas for UFrame graphics stacked up the column from its bottom, the first at the bottom as in the example documents.
        /// They're made shorter when there are too many to fit, which shortens the arrows
        /// </summary>
        public static List<RectangleF> UFrameSlots(RectangleF column, int count)
        {
            var height = count == 0 ? 0 : Math.Min(UFrameSlotHeight, column.Height / count);
            return Enumerable.Range(0, count).Select(i => new RectangleF(column.Left, column.Bottom - (i + 1) * height, column.Width, height)).ToList();
        }

        internal class UFrameGraphic
        {
            public RectangleF Caption;
            public List<UFrameAxis> Axes = new List<UFrameAxis>();
        }

        internal class UFrameAxis
        {
            public string Name;
            public PointF Origin;
            public PointF Tip;
            /// <summary> The axis letter, just past the tip </summary>
            public RectangleF Label;
        }

        /// <summary> Where AddUFrameOrientation puts the caption, and the arrow and letter for each axis with a direction on screen </summary>
        public static UFrameGraphic LayOutUFrameOrientation(RectangleF area, double? xAxisAngle, double? yAxisAngle)
        {
            var graphic = new UFrameGraphic { Caption = new RectangleF(area.Left, area.Bottom - UFrameCaptionHeight, area.Width, UFrameCaptionHeight) };

            var axes = new[] { Tuple.Create("X", xAxisAngle), Tuple.Create("Y", yAxisAngle) }
                .Where(x => x.Item2.HasValue)
                .Select(x => Tuple.Create(x.Item1, new PointF((float)Math.Cos(x.Item2.Value * Math.PI / 180), (float)Math.Sin(x.Item2.Value * Math.PI / 180))))
                .ToList();
            if (axes.Count == 0) return graphic;

            //Shorten the arrows if the graphic wouldn't fit beside the screenshot, e.g. when the axes point left and right
            var arrowsArea = RectangleF.FromLTRB(area.Left, area.Top, area.Right, graphic.Caption.Top - UFrameCaptionGap);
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
                var label = UFrameLabelBounds(direction, arrowLength);
                label.Offset(origin);
                graphic.Axes.Add(new UFrameAxis
                {
                    Name = axis.Item1,
                    Origin = origin,
                    Tip = new PointF(origin.X + direction.X * arrowLength, origin.Y + direction.Y * arrowLength),
                    Label = label,
                });
            }
            return graphic;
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

        #region User frames

        const string CircleRed = "FF0000";
        const string ArrowYellow = "FFFF00";

        /// <summary> Station ID and tool number, top left under the header as in the example documents </summary>
        public static readonly RectangleF UserFrameStationBounds = new RectangleF(0.08f, 0.92f, 3.6f, 0.5f);
        /// <summary> The tooling the frame is on, with the frame circled </summary>
        public static readonly RectangleF UserFrameOverviewRegion = Region(0.05f, 1.50f, 4.90f, 7.40f);
        /// <summary> The close-up, below a band for its label </summary>
        public static readonly RectangleF UserFrameCloseUpRegion = Region(5.05f, 2.00f, 9.95f, 7.40f);
        static readonly RectangleF UserFrameLabelBand = Region(5.05f, 1.45f, 9.95f, 1.80f);
        static readonly SizeF UserFrameCircleSize = new SizeF(0.6f, 0.5f);
        /// <summary> How far the label sits to the side of the frame, so the arrow comes in at an angle as in the example documents </summary>
        const float UserFrameLabelOffset = 0.9f;
        /// <summary> Gap left between the arrow's tip and the frame, so the tip doesn't cover it </summary>
        const float UserFrameArrowGap = 0.06f;

        public static string UserFrameStationLine(string stationId) => $"Station ID : {stationId}";
        public static string UserFrameToolLine(string toolNumber) => $"Tool number : {toolNumber}";

        public static void AddUserFrameStation(PptxSlide slide, string stationId, string toolNumber)
        {
            slide.AddTextBox(UserFrameStationBounds, new[]
            {
                new PptxParagraph(new PptxRun(UserFrameStationLine(stationId)) { Size = 12 }),
                new PptxParagraph(new PptxRun(UserFrameToolLine(toolNumber)) { Size = 12 }),
            }, wrap: false, name: "Station");
        }

        /// <summary> Where an anchor (a fraction of the picture's width and height) is on the slide </summary>
        public static PointF OnPicture(RectangleF picture, PointF anchor) => new PointF(picture.X + anchor.X * picture.Width, picture.Y + anchor.Y * picture.Height);

        public static RectangleF UserFrameCircle(PointF centre) =>
            new RectangleF(centre.X - UserFrameCircleSize.Width / 2, centre.Y - UserFrameCircleSize.Height / 2, UserFrameCircleSize.Width, UserFrameCircleSize.Height);

        public static void AddUserFrameCircle(PptxSlide slide, PointF centre) => slide.AddEllipse(UserFrameCircle(centre), CircleRed, 1.5, "UFrame Circle");

        internal class UserFrameLabelLayout
        {
            public RectangleF Label;
            /// <summary> Null when the frame isn't on the picture, so there's no arrow </summary>
            public PointF? ArrowStart, ArrowEnd;
        }

        /// <summary> The label in the band above the close-up, to one side of the frame, with an arrow from it to the frame </summary>
        public static UserFrameLabelLayout LayOutUserFrameLabel(string text, RectangleF? picture, PointF? anchor)
        {
            var width = Math.Max(0.8f, (text ?? string.Empty).Length * 0.1f + 0.3f);
            var band = UserFrameLabelBand;
            PointF? target = picture is RectangleF bounds && anchor is PointF fraction ? OnPicture(bounds, fraction) : (PointF?)null;

            //Towards the middle of the band from the frame, so the label stays on the slide
            var centre = target is PointF t ? t.X + (t.X > band.Left + band.Width / 2 ? -UserFrameLabelOffset : UserFrameLabelOffset) : band.Left + band.Width / 2;
            var left = Math.Max(band.Left, Math.Min(centre - width / 2, band.Right - width));
            var layout = new UserFrameLabelLayout { Label = new RectangleF(left, band.Top, width, band.Height) };
            if (target is PointF end)
            {
                var start = new PointF(left + width / 2, band.Bottom);
                float dx = end.X - start.X, dy = end.Y - start.Y;
                var length = (float)Math.Sqrt(dx * dx + dy * dy);
                layout.ArrowStart = start;
                layout.ArrowEnd = length > UserFrameArrowGap * 2 ? new PointF(end.X - dx / length * UserFrameArrowGap, end.Y - dy / length * UserFrameArrowGap) : end;
            }
            return layout;
        }

        const string FrameOrange = "FF8000";
        static readonly SizeF UserFrameAxisLetterSize = new SizeF(0.22f, 0.22f);

        internal class UserFrameAxisLayout
        {
            public string Name;
            public PointF Origin, Tip;
            /// <summary> The axis letter, just past the tip </summary>
            public RectangleF Letter;
        }

        /// <summary> The frame's axes on the picture, drawn as Process Simulate draws frames, or none when the frame isn't on it </summary>
        public static List<UserFrameAxisLayout> LayOutUserFrameAxes(RectangleF? picture, PointF? anchor, IEnumerable<(string Name, PointF Tip)> tips)
        {
            var axes = new List<UserFrameAxisLayout>();
            if (!(picture is RectangleF bounds) || !(anchor is PointF fraction)) return axes;
            var origin = OnPicture(bounds, fraction);
            foreach (var (name, tipFraction) in tips)
            {
                var tip = OnPicture(bounds, tipFraction);
                float dx = tip.X - origin.X, dy = tip.Y - origin.Y;
                var length = (float)Math.Sqrt(dx * dx + dy * dy);
                if (length < 0.02f) continue; //Pointing at the camera
                var letterCentre = new PointF(tip.X + dx / length * 0.1f, tip.Y + dy / length * 0.1f);
                axes.Add(new UserFrameAxisLayout
                {
                    Name = name,
                    Origin = origin,
                    Tip = tip,
                    Letter = new RectangleF(letterCentre.X - UserFrameAxisLetterSize.Width / 2, letterCentre.Y - UserFrameAxisLetterSize.Height / 2,
                        UserFrameAxisLetterSize.Width, UserFrameAxisLetterSize.Height),
                });
            }
            return axes;
        }

        public static void AddUserFrameAxes(PptxSlide slide, RectangleF? picture, PointF? anchor, IEnumerable<(string Name, PointF Tip)> tips)
        {
            foreach (var axis in LayOutUserFrameAxes(picture, anchor, tips))
            {
                slide.AddLine(axis.Origin, axis.Tip, FrameOrange, 1.5, name: $"UFrame {axis.Name} Axis");
                var letter = new PptxParagraph(new PptxRun(axis.Name) { Size = 9, Bold = true, Font = Arial, Color = FrameOrange }) { Alignment = PptxAlignment.Centre };
                slide.AddTextBox(axis.Letter, new[] { letter }, name: $"UFrame {axis.Name} Letter");
            }
        }

        public static void AddUserFrameLabel(PptxSlide slide, string text, RectangleF? picture, PointF? anchor)
        {
            var layout = LayOutUserFrameLabel(text, picture, anchor);
            var paragraph = new PptxParagraph(new PptxRun(text ?? string.Empty) { Size = 12, Bold = true, Font = Arial, Color = Black }) { Alignment = PptxAlignment.Centre };
            slide.AddTextBox(layout.Label, new[] { paragraph }, wrap: false, name: "UFrame Label");
            if (layout.ArrowStart is PointF start && layout.ArrowEnd is PointF end) slide.AddLine(start, end, ArrowYellow, 3, arrowAtEnd: true, name: "UFrame Arrow");
        }

        #endregion

        #region UFrame reference

        const string LeaderMagenta = "FF00FF";
        const double LeaderWidth = 1;
        /// <summary> How far each label's centre is from the point it labels, as in the example documents </summary>
        const float UFrameReferenceLeaderLength = 1.3f;
        const float UFrameReferenceLabelHeight = 0.26f;

        /// <summary> The two line title at the top left, as in the example documents, rather than centred like the other slides' titles </summary>
        public static readonly RectangleF UFrameReferenceTitleBounds = new RectangleF(0.05f, 0.70f, 4.0f, 0.75f);
        /// <summary> Right of the title, down to the bottom of the slide, as there's no comments box </summary>
        static readonly RectangleF UFrameReferenceBesideTitle = Region(2.00f, HeaderBottom, SlideWidth, SlideHeight);
        /// <summary> Below the title, across the whole slide </summary>
        static readonly RectangleF UFrameReferenceBelowTitle = Region(0, UFrameReferenceTitleBounds.Bottom, SlideWidth, SlideHeight);
        /// <summary> Where the labels have to stay, below the header </summary>
        static readonly RectangleF UFrameReferenceArea = Region(0.05f, 0.75f, SlideWidth - 0.05f, SlideHeight - 0.05f);

        /// <summary>
        /// Where the screenshot goes: whichever of beside or below the title fits it larger, so below for the usual wide view and beside for a tall one.
        /// Below, across the whole slide, when it hasn't been captured
        /// </summary>
        public static RectangleF UFrameReferenceRegion(ScreenshotPlan screenshot) => screenshot?.Png == null ? UFrameReferenceBelowTitle
            : new[] { UFrameReferenceBelowTitle, UFrameReferenceBesideTitle }.OrderByDescending(x => Fit(screenshot, x).Width).First();

        public static void AddUFrameReferenceTitle(PptxSlide slide, IEnumerable<string> lines)
        {
            slide.AddTextBox(UFrameReferenceTitleBounds, lines.Select(x => new PptxParagraph(new PptxRun(x) { Bold = true, Color = TitleColor })), wrap: false, name: "Title");
        }

        internal class UFrameReferenceLayout
        {
            public string Text;
            public RectangleF Label;
            /// <summary> The point labelled, where the line ends </summary>
            public PointF Target;
            /// <summary> The middle of the label's side facing the point, where the line starts </summary>
            public PointF LineStart;
            /// <summary> That side's connection site, which the line is glued to: 0 top, 1 left, 2 bottom, 3 right </summary>
            public int Site;
        }

        /// <summary>
        /// A label for each point on the picture, out from the middle of the points (or the picture, for a single point) so the lines spread apart
        /// as in the example documents. Points that aren't on the picture aren't labelled
        /// </summary>
        public static List<UFrameReferenceLayout> LayOutUFrameReferences(RectangleF? picture, IEnumerable<(string Label, PointF? Anchor)> points)
        {
            var layouts = new List<UFrameReferenceLayout>();
            if (!(picture is RectangleF bounds)) return layouts;
            var targets = points.Where(x => x.Anchor.HasValue).Select(x => (Text: x.Label, Point: OnPicture(bounds, x.Anchor.Value))).ToList();
            var middle = targets.Count > 1
                ? new PointF(targets.Average(x => x.Point.X), targets.Average(x => x.Point.Y))
                : new PointF(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);

            foreach (var (text, point) in targets)
            {
                float dx = point.X - middle.X, dy = point.Y - middle.Y;
                var length = (float)Math.Sqrt(dx * dx + dy * dy);
                //A point at the middle is labelled up and to the right
                if (length < 0.05f) { dx = 1; dy = -1; length = (float)Math.Sqrt(2); }
                var width = (text ?? string.Empty).Length * 0.08f + 0.3f;
                var centre = new PointF(point.X + dx / length * UFrameReferenceLeaderLength, point.Y + dy / length * UFrameReferenceLeaderLength);
                var area = UFrameReferenceArea;
                var label = new RectangleF(Math.Max(area.Left, Math.Min(centre.X - width / 2, area.Right - width)),
                    Math.Max(area.Top, Math.Min(centre.Y - UFrameReferenceLabelHeight / 2, area.Bottom - UFrameReferenceLabelHeight)), width, UFrameReferenceLabelHeight);
                //Below the title rather than over it, as the picture can be right under it
                if (label.IntersectsWith(UFrameReferenceTitleBounds)) label.Y = UFrameReferenceTitleBounds.Bottom;

                //The side facing the point, from where the label ended up
                float fromX = point.X - (label.X + label.Width / 2), fromY = point.Y - (label.Y + label.Height / 2);
                var layout = new UFrameReferenceLayout { Text = text, Label = label, Target = point };
                if (Math.Abs(fromX) / label.Width >= Math.Abs(fromY) / label.Height)
                {
                    layout.Site = fromX < 0 ? 1 : 3;
                    layout.LineStart = new PointF(fromX < 0 ? label.Left : label.Right, label.Y + label.Height / 2);
                }
                else
                {
                    layout.Site = fromY < 0 ? 0 : 2;
                    layout.LineStart = new PointF(label.X + label.Width / 2, fromY < 0 ? label.Top : label.Bottom);
                }
                layouts.Add(layout);
            }
            return layouts;
        }

        /// <summary> In inches. The dot is as wide as the line, so it only shows as the line's end </summary>
        const float UFrameReferenceDotRadius = (float)(LeaderWidth / 72 / 2);

        /// <summary>
        /// Each label as a group with a dot on its point and a line glued between them. Either can be dragged and the line follows,
        /// where a line glued only to the label would be dragged along whole
        /// </summary>
        public static void AddUFrameReferences(PptxSlide slide, RectangleF? picture, IEnumerable<(string Label, PointF? Anchor)> points)
        {
            foreach (var layout in LayOutUFrameReferences(picture, points))
            {
                using (slide.BeginGroup(layout.Text))
                {
                    var paragraph = new PptxParagraph(new PptxRun(layout.Text ?? string.Empty) { Size = 10, Bold = true, Font = Arial, Color = Black }) { Alignment = PptxAlignment.Centre };
                    var label = slide.AddRectangle(layout.Label, lineColor: null, fillColor: "FFFFFF", paragraphs: new[] { paragraph }, name: "Reference Label");
                    var target = layout.Target;
                    var r = UFrameReferenceDotRadius;
                    //No outline, which would make it wider than the line
                    var dot = slide.AddEllipse(new RectangleF(target.X - r, target.Y - r, 2 * r, 2 * r), lineColor: null, lineWidth: 0, "Reference Point", fillColor: LeaderMagenta);
                    //The dot's site facing the label, of the eight every 45° round it
                    var steps = (int)Math.Round(Math.Atan2(layout.LineStart.Y - target.Y, layout.LineStart.X - target.X) * 180 / Math.PI / 45);
                    var site = ((6 - steps) % 8 + 8) % 8;
                    var end = new PointF(target.X + r * (float)Math.Cos(steps * Math.PI / 4), target.Y + r * (float)Math.Sin(steps * Math.PI / 4));
                    slide.AddLine(layout.LineStart, end, LeaderMagenta, LeaderWidth, name: "Reference Line", startConnection: (label, layout.Site), endConnection: (dot, site));
                }
            }
        }

        #endregion

        #region Hard stops

        const string HardStopRed = "FF0000";
        /// <summary> Length of each hard stop line on the slide, as in the example documents. The picture is moved rather than the lines shortened to fit them on the slide </summary>
        const float HardStopLineLength = 1.8f;
        /// <summary> Where the lines and their labels have to stay, below the title </summary>
        static readonly RectangleF HardStopArea = Region(0.05f, 1.12f, SlideWidth - 0.05f, SlideHeight - 0.05f);
        const float HardStopLabelHeight = 0.4f;
        const float HardStopLabelGap = 0.03f;

        internal class HardStopLineLayout
        {
            public PointF Start, End;
            /// <summary> The angle, just past the line's end </summary>
            public RectangleF Label;
            public string Text;
        }

        /// <summary> A line out from the J1 axis on the picture at each hard stop angle, or none when the axis isn't on it </summary>
        public static List<HardStopLineLayout> LayOutHardStopLines(RectangleF? picture, HardStopsInfo info)
        {
            var lines = new List<HardStopLineLayout>();
            if (!(picture is RectangleF bounds) || !(info.AxisAnchor is PointF anchor)) return lines;
            var start = OnPicture(bounds, anchor);
            //The base axes' directions on the slide, which the angle mixes like a rotation about J1
            float xX = (info.XTip.X - anchor.X) * bounds.Width, xY = (info.XTip.Y - anchor.Y) * bounds.Height;
            float yX = (info.YTip.X - anchor.X) * bounds.Width, yY = (info.YTip.Y - anchor.Y) * bounds.Height;
            foreach (var (angle, text) in info.Lines)
            {
                float cos = (float)Math.Cos(angle * Math.PI / 180), sin = (float)Math.Sin(angle * Math.PI / 180);
                float dx = cos * xX + sin * yX, dy = cos * xY + sin * yY;
                var length = (float)Math.Sqrt(dx * dx + dy * dy);
                if (length < 1e-4f) continue; //The camera is looking along the base's XY plane
                dx /= length;
                dy /= length;

                var size = new SizeF(Math.Max(0.5f, text.Length * 0.13f + 0.2f), HardStopLabelHeight);
                //Far enough past the end, along the line, for the label's box to clear it
                var labelDistance = Math.Abs(dx) * size.Width / 2 + Math.Abs(dy) * size.Height / 2 + HardStopLabelGap;
                var end = new PointF(start.X + dx * HardStopLineLength, start.Y + dy * HardStopLineLength);
                var centre = new PointF(end.X + dx * labelDistance, end.Y + dy * labelDistance);
                lines.Add(new HardStopLineLayout
                {
                    Start = start,
                    End = end,
                    Label = new RectangleF(centre.X - size.Width / 2, centre.Y - size.Height / 2, size.Width, size.Height),
                    Text = text,
                });
            }
            return lines;
        }

        /// <summary>
        /// The picture moved, sideways or if need be up or down, just far enough for every hard stop line and its label to fit on the slide below the title.
        /// Unchanged when they already fit or there are no lines
        /// </summary>
        public static RectangleF FitHardStopLines(RectangleF picture, HardStopsInfo info)
        {
            var lines = LayOutHardStopLines(picture, info);
            if (lines.Count == 0) return picture;
            var extent = lines.Select(x => RectangleF.Union(x.Label, RectangleF.FromLTRB(Math.Min(x.Start.X, x.End.X), Math.Min(x.Start.Y, x.End.Y),
                Math.Max(x.Start.X, x.End.X), Math.Max(x.Start.Y, x.End.Y)))).Aggregate(RectangleF.Union);
            float Shift(float low, float high, float areaLow, float areaHigh) => low < areaLow ? areaLow - low : high > areaHigh ? areaHigh - high : 0;
            picture.Offset(Shift(extent.Left, extent.Right, HardStopArea.Left, HardStopArea.Right), Shift(extent.Top, extent.Bottom, HardStopArea.Top, HardStopArea.Bottom));
            return picture;
        }

        public static void AddHardStopLines(PptxSlide slide, RectangleF? picture, HardStopsInfo info)
        {
            foreach (var line in LayOutHardStopLines(picture, info))
            {
                slide.AddLine(line.Start, line.End, HardStopRed, 2.5, name: "Hard Stop Line");
                var paragraph = new PptxParagraph(new PptxRun(line.Text) { Size = 18, Bold = true, Color = HardStopRed }) { Alignment = PptxAlignment.Centre };
                slide.AddTextBox(line.Label, new[] { paragraph }, wrap: false, name: "Hard Stop Angle");
            }
        }

        #endregion

        #region Cap changer setup

        //Templates for the user to line up with the screenshots and fill in, as the slide doesn't measure the cap changer's setup.
        //Placed where the example documents measure it, as fractions of the picture, so they start near the cap changer when it's framed similarly

        const double CapChangerLineWidth = 2.25;
        public const string CapChangerAngleText = "XX Degrees";
        public const string CapChangerDistanceText = "XX mm";
        const float CapChangerLabelHeight = 0.29f;
        const float CapChangerLabelGap = 0.04f;

        /// <summary> A reference line, a second line glued to its start so it pivots there, and an arc with arrows between them </summary>
        internal class AngleTemplate
        {
            public PointF Vertex;
            /// <summary> Degrees clockwise from the slide's right, as PowerPoint measures them </summary>
            public float FirstAngle;
            /// <summary> From the first line to the second, clockwise when positive </summary>
            public float Sweep;
            public float FirstLength, SecondLength, ArcRadius;
            public RectangleF Label;

            public PointF FirstEnd => Along(Vertex, FirstAngle, FirstLength);
            public PointF SecondEnd => Along(Vertex, FirstAngle + Sweep, SecondLength);
            /// <summary> Arcs are drawn clockwise, so from whichever line is anticlockwise of the other </summary>
            public float ArcStart => Sweep >= 0 ? FirstAngle : FirstAngle + Sweep;
            public float ArcEnd => ArcStart + Math.Abs(Sweep);
        }

        /// <summary> Two extension lines, each from the feature measured to an end, with a double-headed arrow glued between their ends </summary>
        internal class DimensionTemplate
        {
            public PointF FirstFeature, FirstEnd, SecondFeature, SecondEnd;
            public RectangleF Label;
        }

        internal enum LabelSide { Above, Below, Right }

        /// <summary> The templates drawn over one copy of a cap changer screenshot </summary>
        internal class CapChangerTemplates
        {
            public List<AngleTemplate> Angles = new List<AngleTemplate>();
            public List<DimensionTemplate> Dimensions = new List<DimensionTemplate>();
        }

        /// <summary> The cap changer's angles on the first copy of the plan view </summary>
        public static CapChangerTemplates CapChangerPlanAngles(RectangleF picture) => new CapChangerTemplates
        {
            Angles =
            {
                Angle(OnPicture(picture, new PointF(0.609f, 0.251f)), firstAngle: 270, sweep: 90, firstLength: 0.57f, secondLength: 0.45f, arcRadius: 0.25f,
                    labelCentre: new PointF(0.55f, -0.42f)),
                Angle(OnPicture(picture, new PointF(0.716f, 0.311f)), firstAngle: 180, sweep: -112, firstLength: 0.40f, secondLength: 1.30f, arcRadius: 0.5f,
                    labelCentre: new PointF(-0.35f, 0.75f)),
            },
        };

        /// <summary> Distances across and along the robot to the cap changer on the second copy of the plan view </summary>
        public static CapChangerTemplates CapChangerPlanDimensions(RectangleF picture) => new CapChangerTemplates
        {
            Dimensions =
            {
                Dimension(picture, new PointF(0.610f, 0.395f), new PointF(0.610f, 0.132f), new PointF(0.807f, 0.488f), new PointF(0.807f, 0.132f), LabelSide.Above),
                //The bottom line reaches left from the arrow, so the arrow is glued to its right end
                Dimension(picture, new PointF(0.902f, 0.474f), new PointF(0.729f, 0.474f), new PointF(0.568f, 0.740f), new PointF(0.729f, 0.740f), LabelSide.Right),
            },
        };

        /// <summary> The cap changer's height on the first copy of the front view </summary>
        public static CapChangerTemplates CapChangerFrontHeight(RectangleF picture) => new CapChangerTemplates
        {
            Dimensions = { Dimension(picture, new PointF(0.801f, 0.082f), new PointF(1.021f, 0.082f), new PointF(0.415f, 0.980f), new PointF(1.021f, 0.980f), LabelSide.Right) },
        };

        /// <summary> The cap changer's distance from the riser on the second copy of the front view </summary>
        public static CapChangerTemplates CapChangerFrontDistance(RectangleF picture) => new CapChangerTemplates
        {
            Dimensions = { Dimension(picture, new PointF(0.528f, 0.725f), new PointF(0.528f, 0.922f), new PointF(0.872f, 0.732f), new PointF(0.872f, 0.922f), LabelSide.Below) },
        };

        /// <param name="labelCentre"> Where the label's centre is from the vertex, in inches </param>
        static AngleTemplate Angle(PointF vertex, float firstAngle, float sweep, float firstLength, float secondLength, float arcRadius, PointF labelCentre)
        {
            return new AngleTemplate
            {
                Vertex = vertex,
                FirstAngle = firstAngle,
                Sweep = sweep,
                FirstLength = firstLength,
                SecondLength = secondLength,
                ArcRadius = arcRadius,
                Label = CapChangerLabel(new PointF(vertex.X + labelCentre.X, vertex.Y + labelCentre.Y), CapChangerAngleText),
            };
        }

        /// <param name="firstFeature"> Where the first extension line starts, as a fraction of the picture's width and height, like the other points </param>
        static DimensionTemplate Dimension(RectangleF picture, PointF firstFeature, PointF firstEnd, PointF secondFeature, PointF secondEnd, LabelSide side)
        {
            var dimension = new DimensionTemplate
            {
                FirstFeature = OnPicture(picture, firstFeature),
                FirstEnd = OnPicture(picture, firstEnd),
                SecondFeature = OnPicture(picture, secondFeature),
                SecondEnd = OnPicture(picture, secondEnd),
            };
            var middle = new PointF((dimension.FirstEnd.X + dimension.SecondEnd.X) / 2, (dimension.FirstEnd.Y + dimension.SecondEnd.Y) / 2);
            var width = CapChangerLabelWidth(CapChangerDistanceText);
            var offset = side == LabelSide.Right ? new PointF(CapChangerLabelGap + width / 2, 0)
                : new PointF(0, (CapChangerLabelGap + CapChangerLabelHeight / 2) * (side == LabelSide.Above ? -1 : 1));
            dimension.Label = CapChangerLabel(new PointF(middle.X + offset.X, middle.Y + offset.Y), CapChangerDistanceText);
            return dimension;
        }

        static RectangleF CapChangerLabel(PointF centre, string text)
        {
            var width = CapChangerLabelWidth(text);
            return new RectangleF(centre.X - width / 2, centre.Y - CapChangerLabelHeight / 2, width, CapChangerLabelHeight);
        }

        /// <summary> Rough width of 11pt bold text, enough to size the box until PowerPoint refits it </summary>
        static float CapChangerLabelWidth(string text) => text.Length * 0.09f + 0.2f;

        /// <summary> The point a distance from start in a direction, in degrees clockwise from the slide's right </summary>
        static PointF Along(PointF start, float degrees, float distance) =>
            new PointF(start.X + distance * (float)Math.Cos(degrees * Math.PI / 180), start.Y + distance * (float)Math.Sin(degrees * Math.PI / 180));

        /// <summary> Each template as its own group, so it can be moved as one. An angle's arc is also grouped with just the two lines it spans </summary>
        public static void AddCapChangerTemplates(PptxSlide slide, CapChangerTemplates templates)
        {
            foreach (var angle in templates.Angles)
            {
                using (slide.BeginGroup("Angle"))
                {
                    using (slide.BeginGroup("Angle Lines"))
                    {
                        var first = slide.AddLineShape(angle.Vertex, angle.FirstEnd, Black, CapChangerLineWidth, name: "Angle Line");
                        var second = slide.AddLine(angle.Vertex, angle.SecondEnd, Black, CapChangerLineWidth, name: "Angle Line", startConnection: (first, 0));
                        //Dragging the vertex then takes the first line's end, which the second line follows, rather than pulling the second line off it
                        slide.MoveBehind(second, first);
                        slide.AddArc(angle.Vertex, angle.ArcRadius, angle.ArcStart, angle.ArcEnd, Black, CapChangerLineWidth, arrows: true, name: "Angle Arc");
                    }
                    slide.AddTextBox(angle.Label, new[] { CapChangerParagraph(CapChangerAngleText) }, wrap: false, name: "Angle Label");
                }
            }
            foreach (var dimension in templates.Dimensions)
            {
                using (slide.BeginGroup("Dimension"))
                {
                    var first = slide.AddLineShape(dimension.FirstFeature, dimension.FirstEnd, Black, CapChangerLineWidth, name: "Extension Line");
                    var second = slide.AddLineShape(dimension.SecondFeature, dimension.SecondEnd, Black, CapChangerLineWidth, name: "Extension Line");
                    var arrow = slide.AddLine(dimension.FirstEnd, dimension.SecondEnd, Black, CapChangerLineWidth, arrowAtEnd: true, name: "Dimension Arrow",
                        arrowAtStart: true, startConnection: (first, 1), endConnection: (second, 1));
                    //Dragging where they meet then resizes an extension line, which the arrow follows, rather than pulling the arrow off it
                    slide.MoveBehind(arrow, first);
                    slide.AddTextBox(dimension.Label, new[] { CapChangerParagraph(CapChangerDistanceText) }, wrap: false, name: "Dimension Label");
                }
            }
        }

        static PptxParagraph CapChangerParagraph(string text) => new PptxParagraph(new PptxRun(text) { Size = 11, Bold = true, Color = Black }) { Alignment = PptxAlignment.Centre };

        #endregion

        #region Preview

        //Roughly what the Add methods above put on the slide, for the slide preview. Clicking an element opens its tab

        public static TitlePreview PreviewTitle(string title) => new TitlePreview(TitleBounds, title);

        public static ScreenshotPreview PreviewScreenshot(ScreenshotPlan screenshot, RectangleF region, bool alignTop = false) =>
            new ScreenshotPreview(PictureBounds(screenshot, region, alignTop) ?? region, screenshot);

        public static IEnumerable<SlidePreviewElement> PreviewCommentsBox(CommentsInfo comments)
        {
            var box = CommentsBox;
            var divider = SlideWidth / 2;
            yield return new TextPreview(Region(box.Left, box.Top, divider, box.Bottom), comments, "Comments:", comments.GetText(), boxed: true);
            yield return new PlaceholderPreview(Region(divider, box.Top, box.Right, box.Bottom), "Change History");
        }

        public static IEnumerable<SlidePreviewElement> PreviewZoneLabels(RectangleF? picture, ZoneLabelsInfo zoneLabels)
        {
            foreach (var item in PlaceZoneLabels(picture, zoneLabels.Labels))
            {
                if (item.Target is PointF target) yield return new ArrowPreview(item.ArrowStart, target);
                yield return new TextPreview(item.Bounds, zoneLabels, item.Label.Title, item.Label.Lines.Skip(1).ToList(), boxed: false);
            }
        }

        public static TextPreview PreviewSynchronizePosition(SyncPoseInfo syncPose)
        {
            return new TextPreview(SynchronizePositionBounds, syncPose, $"Synchronize Position: {syncPose.SynchronizePosition}", Enumerable.Empty<string>(), boxed: false);
        }

        public static TextPreview PreviewUserFrameStation(UserFrameInfo info)
        {
            return new TextPreview(UserFrameStationBounds, info, UserFrameStationLine(info.StationId), new[] { UserFrameToolLine(info.ToolNumber) }, boxed: false);
        }

        public static IEnumerable<SlidePreviewElement> PreviewUserFrameAxes(UserFrameInfo info, RectangleF? picture)
        {
            foreach (var axis in LayOutUserFrameAxes(picture, info.CloseUpAnchor, info.CloseUpAxes))
            {
                yield return new ArrowPreview(axis.Origin, axis.Tip);
                yield return new TextPreview(axis.Letter, info, axis.Name, Enumerable.Empty<string>(), boxed: false);
            }
        }

        public static IEnumerable<SlidePreviewElement> PreviewUserFrameLabel(UserFrameInfo info, RectangleF? picture)
        {
            var layout = LayOutUserFrameLabel(info.LabelText, picture, info.CloseUpAnchor);
            if (layout.ArrowStart is PointF start && layout.ArrowEnd is PointF end) yield return new ArrowPreview(start, end);
            yield return new TextPreview(layout.Label, info, info.LabelText, Enumerable.Empty<string>(), boxed: false);
        }

        /// <summary> One line of the title each, left aligned as on the slide </summary>
        public static IEnumerable<SlidePreviewElement> PreviewUFrameReferenceTitle(IEnumerable<string> lines)
        {
            var bounds = UFrameReferenceTitleBounds;
            var list = lines.ToList();
            var lineHeight = bounds.Height / Math.Max(1, list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                yield return new TitlePreview(new RectangleF(bounds.X, bounds.Y + i * lineHeight, bounds.Width, lineHeight), list[i]) { LeftAligned = true };
            }
        }

        /// <param name="info"> The tab opened by clicking a label </param>
        public static IEnumerable<SlidePreviewElement> PreviewUFrameReferences(RectangleF? picture, IEnumerable<(string Label, PointF? Anchor)> points, IDocumentPlanTab info)
        {
            foreach (var layout in LayOutUFrameReferences(picture, points))
            {
                yield return new ArrowPreview(layout.LineStart, layout.Target, head: false, stroke: "Magenta");
                yield return new TextPreview(layout.Label, info, layout.Text, Enumerable.Empty<string>(), boxed: false);
            }
        }

        public static IEnumerable<SlidePreviewElement> PreviewHardStopLines(RectangleF? picture, HardStopsInfo info)
        {
            foreach (var line in LayOutHardStopLines(picture, info))
            {
                yield return new ArrowPreview(line.Start, line.End, head: false, stroke: "Red");
                yield return new TextPreview(line.Label, info, line.Text, Enumerable.Empty<string>(), boxed: false);
            }
        }

        public static IEnumerable<SlidePreviewElement> PreviewCapChangerTemplates(CapChangerTemplates templates)
        {
            const int arcPieces = 8;
            foreach (var angle in templates.Angles)
            {
                yield return new ArrowPreview(angle.Vertex, angle.FirstEnd, head: false);
                yield return new ArrowPreview(angle.Vertex, angle.SecondEnd, head: false);
                //The arc as short straight pieces
                var step = (angle.ArcEnd - angle.ArcStart) / arcPieces;
                for (int i = 0; i < arcPieces; i++)
                {
                    yield return new ArrowPreview(Along(angle.Vertex, angle.ArcStart + step * i, angle.ArcRadius), Along(angle.Vertex, angle.ArcStart + step * (i + 1), angle.ArcRadius), head: false);
                }
                yield return new TextPreview(angle.Label, null, CapChangerAngleText, Enumerable.Empty<string>(), boxed: false);
            }
            foreach (var dimension in templates.Dimensions)
            {
                yield return new ArrowPreview(dimension.FirstFeature, dimension.FirstEnd, head: false);
                yield return new ArrowPreview(dimension.SecondFeature, dimension.SecondEnd, head: false);
                yield return new ArrowPreview(dimension.FirstEnd, dimension.SecondEnd, head: false);
                yield return new TextPreview(dimension.Label, null, CapChangerDistanceText, Enumerable.Empty<string>(), boxed: false);
            }
        }

        /// <param name="syncPose"> The tab opened by clicking the graphic </param>
        public static IEnumerable<SlidePreviewElement> PreviewUFrameOrientation(RectangleF area, DcsUframeInfo uframe, SyncPoseInfo syncPose)
        {
            var graphic = LayOutUFrameOrientation(area, uframe.XAxisAngle, uframe.YAxisAngle);
            foreach (var axis in graphic.Axes)
            {
                yield return new ArrowPreview(axis.Origin, axis.Tip);
                yield return new TextPreview(axis.Label, syncPose, axis.Name, Enumerable.Empty<string>(), boxed: false);
            }
            yield return new TextPreview(graphic.Caption, syncPose, UFrameCaption(uframe.Number), Enumerable.Empty<string>(), boxed: false);
        }

        #endregion
    }
}
