using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using GmRdsDocsGenerator.Services.DocumentGeneration;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Models.DocumentPlan
{
    #region Comments

    /// <summary> Lines printed in a slide's comments box, e.g. "EOAT – MAB59569S" </summary>
    internal class CommentsInfo : ObservableObject, IDocumentPlanTab
    {

        public CommentsInfo(SlidePlan slide, IEnumerable<CommentLine> lines)
        {
            Slide = slide;
            Lines = new ObservableCollection<CommentLine>(lines);
        }

        public SlidePlan Slide { get; }
        public string Name => "Comments";
        public string TabHeader => $"{Slide.TabName}: {Name}";

        public ObservableCollection<CommentLine> Lines { get; }

        private string _additionalComments = string.Empty;
        /// <summary> Free text, one comment per line, printed after the lines above </summary>
        public string AdditionalComments { get => _additionalComments; set => SetProperty(ref _additionalComments, value); }

        public IEnumerable<string> GetText()
        {
            return Lines.Where(x => x.Include).Select(x => $"{x.Label} – {x.Value}")
                .Concat((AdditionalComments ?? string.Empty).Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary> Keeps the additional comments, and the user's edits to each line the categories still give </summary>
        public void KeepStateFrom(IDocumentPlanTab previous)
        {
            if (!(previous is CommentsInfo comments)) return;
            AdditionalComments = comments.AdditionalComments;
            for (int i = 0; i < Lines.Count; i++)
            {
                if (comments.Lines.FirstOrDefault(x => x.Generated == Lines[i].Generated) is CommentLine kept) Lines[i] = kept;
            }
        }
    }

    internal class CommentLine : ObservableObject
    {
        public CommentLine(string label, string value)
        {
            _label = label;
            _value = value;
            Generated = (label, value);
        }

        /// <summary> The label and value the line was planned with, before any edits </summary>
        public (string Label, string Value) Generated { get; }

        private string _label;
        public string Label { get => _label; set => SetProperty(ref _label, value); }

        private string _value;
        public string Value { get => _value; set => SetProperty(ref _value, value); }

        private bool _include = true;
        public bool Include { get => _include; set => SetProperty(ref _include, value); }
    }

    #endregion

    #region Zone labels

    internal enum ZoneLabelSide { Auto, Top, Bottom }

    /// <summary> Labels and arrows pointing at each CPC zone on the DCS SafeZones slide </summary>
    internal class ZoneLabelsInfo : ObservableObject, IDocumentPlanTab
    {

        public ZoneLabelsInfo(SlidePlan slide, IEnumerable<ZoneLabel> labels)
        {
            Slide = slide;
            Labels = new ObservableCollection<ZoneLabel>(labels);
        }

        public SlidePlan Slide { get; }
        public string Name => "Zone labels";
        public string TabHeader => $"{Slide.TabName}: {Name}";

        public ObservableCollection<ZoneLabel> Labels { get; }

        /// <summary> Projects each zone's centre onto the screenshot just taken, so arrows point at where the zone appears </summary>
        public void UpdateAnchors(ViewerCapture capture)
        {
            foreach (var label in Labels)
            {
                try
                {
                    var box = new TxBoundingBoxCalculator(new TxObjectList { label.Zone }).CalculateBoundingBox();
                    var centre = new TxVector((box.Lower.X + box.Higher.X) / 2, (box.Lower.Y + box.Higher.Y) / 2, (box.Lower.Z + box.Higher.Z) / 2);
                    var anchor = capture.ProjectToImageFraction(centre);
                    var onImage = anchor.X >= 0 && anchor.X <= 1 && anchor.Y >= 0 && anchor.Y <= 1;
                    label.Anchor = onImage ? anchor : (PointF?)null;
                    label.Location = onImage ? $"{anchor.X:P0} across, {anchor.Y:P0} down" : "Outside the screenshot, no arrow";
                }
                catch (Exception ex)
                {
                    label.Anchor = null;
                    label.Location = $"Not located: {ex.Message}";
                }
            }
        }

        /// <summary> Keeps the user's edits to, and the position of, each zone's label while the categories still give the same label </summary>
        public void KeepStateFrom(IDocumentPlanTab previous)
        {
            if (!(previous is ZoneLabelsInfo zoneLabels)) return;
            for (int i = 0; i < Labels.Count; i++)
            {
                if (zoneLabels.Labels.FirstOrDefault(x => Equals(x.Zone, Labels[i].Zone) && x.Generated == Labels[i].Generated) is ZoneLabel kept) Labels[i] = kept;
            }
        }
    }

    internal class ZoneLabel : ObservableObject
    {
        public ZoneLabel(ITxObject zone, string title, string controlText)
        {
            Zone = zone;
            ZoneName = zone.Name;
            _title = title;
            _controlText = controlText;
            Generated = (title, controlText);
        }

        public ITxObject Zone { get; }
        public string ZoneName { get; }

        /// <summary> The lines the label was planned with, before any edits. The second depends on the zone's category </summary>
        public (string Title, string ControlText) Generated { get; }

        /// <summary> Static so the zone labels grid's combo box column can list them </summary>
        public static ZoneLabelSide[] SideOptions => (ZoneLabelSide[])Enum.GetValues(typeof(ZoneLabelSide));

        private bool _include = true;
        public bool Include { get => _include; set => SetProperty(ref _include, value); }

        private string _title;
        /// <summary> First line, e.g. "Zone 8" </summary>
        public string Title { get => _title; set => SetProperty(ref _title, value); }

        private string _controlText;
        /// <summary> Second line, "PLC controlled" or "Robot controlled" </summary>
        public string ControlText { get => _controlText; set => SetProperty(ref _controlText, value); }

        private ZoneLabelSide _side;
        public ZoneLabelSide Side { get => _side; set => SetProperty(ref _side, value); }

        private PointF? _anchor;
        /// <summary> The zone's position on the screenshot as a fraction of its width and height, or null when it couldn't be located </summary>
        public PointF? Anchor { get => _anchor; set => SetProperty(ref _anchor, value); }

        private string _location = "Located when the screenshot is taken";
        public string Location { get => _location; set => SetProperty(ref _location, value); }
    }

    #endregion

    #region Sync pose

    /// <summary> Synchronize position text and the DCS UFrame orientation graphic on the DCS SafeZones (Sync Pose) slide </summary>
    internal class SyncPoseInfo : ObservableObject, IDocumentPlanTab
    {
        readonly ITxLocatableObject frame;

        /// <param name="frame"> The UFrame whose axes are drawn </param>
        public SyncPoseInfo(SlidePlan slide, ITxLocatableObject frame, int uframeNumber, string frameDescription)
        {
            Slide = slide;
            this.frame = frame;
            _uframeNumber = uframeNumber;
            FrameDescription = frameDescription;
        }

        public SlidePlan Slide { get; }
        public string Name => "Sync position and UFrame";
        public string TabHeader => $"{Slide.TabName}: {Name}";

        public string[] SynchronizePositionOptions => new[] { "Standard", "2 Pose (+90)", "2 Pose (-90)" };

        private string _synchronizePosition = "Standard";
        public string SynchronizePosition { get => _synchronizePosition; set => SetProperty(ref _synchronizePosition, value); }

        private bool _showUFrame = true;
        public bool ShowUFrame { get => _showUFrame; set => SetProperty(ref _showUFrame, value); }

        private int _uframeNumber;
        public int UFrameNumber { get => _uframeNumber; set => SetProperty(ref _uframeNumber, value); }

        /// <summary> Which frame the axes were taken from </summary>
        public string FrameDescription { get; }

        private double? _xAxisAngle;
        /// <summary> Direction of the frame's X axis on the screenshot, in degrees clockwise from pointing right </summary>
        public double? XAxisAngle { get => _xAxisAngle; set { if (SetProperty(ref _xAxisAngle, value)) OnPropertyChanged(nameof(AxesText)); } }

        private double? _yAxisAngle;
        public double? YAxisAngle { get => _yAxisAngle; set { if (SetProperty(ref _yAxisAngle, value)) OnPropertyChanged(nameof(AxesText)); } }

        public string AxesText => XAxisAngle.HasValue && YAxisAngle.HasValue
            ? $"X axis {XAxisAngle:0}°, Y axis {YAxisAngle:0}° (clockwise from pointing right)"
            : "Calculated when the screenshot is taken";

        public void KeepStateFrom(IDocumentPlanTab previous)
        {
            if (!(previous is SyncPoseInfo syncPose) || !Equals(syncPose.frame, frame)) return;
            SynchronizePosition = syncPose.SynchronizePosition;
            ShowUFrame = syncPose.ShowUFrame;
            UFrameNumber = syncPose.UFrameNumber;
            XAxisAngle = syncPose.XAxisAngle;
            YAxisAngle = syncPose.YAxisAngle;
        }

        /// <summary> Projects the frame's axes onto the screenshot just taken </summary>
        public void UpdateAxes(ViewerCapture capture)
        {
            if (frame == null) return;

            var location = frame.AbsoluteLocation;
            var origin = location.Translation;
            const double axisLength = 500;
            XAxisAngle = ScreenAngle(capture, origin, origin + location.RotateAndScale(new TxVector(axisLength, 0, 0)));
            YAxisAngle = ScreenAngle(capture, origin, origin + location.RotateAndScale(new TxVector(0, axisLength, 0)));
        }

        /// <summary> Null when the axis points almost straight at the camera, so it has no meaningful direction on screen </summary>
        static double? ScreenAngle(ViewerCapture capture, TxVector from, TxVector to)
        {
            var a = capture.ProjectToImageFraction(from);
            var b = capture.ProjectToImageFraction(to);
            double dx = (b.X - a.X) * capture.Image.Width, dy = (b.Y - a.Y) * capture.Image.Height;
            if (Math.Sqrt(dx * dx + dy * dy) < 2) return null;
            return Math.Atan2(dy, dx) * 180 / Math.PI;
        }
    }

    #endregion

    #region Document-wide tabs

    /// <summary> Lists every slide so they can be included or left out of the document </summary>
    internal class SlidesOverview : IDocumentPlanTab
    {
        public SlidesOverview(IEnumerable<SlidePlan> slides) { Slides = slides.ToList(); }
        public SlidePlan Slide => null;
        public string Name => "Slides";
        public string TabHeader => Name;
        public List<SlidePlan> Slides { get; }
        /// <summary> Each slide keeps its own state </summary>
        public void KeepStateFrom(IDocumentPlanTab previous) { }
    }

    /// <summary> The values printed in every slide's header </summary>
    internal class HeaderInfo : IDocumentPlanTab
    {
        public HeaderInfo(RdsDocumentPlan plan) { Plan = plan; }
        public SlidePlan Slide => null;
        public string Name => "Header";
        public string TabHeader => Name;
        public RdsDocumentPlan Plan { get; }
        public MainDataModel MainData => Plan.MainData;
        /// <summary> The values belong to the job and the plan, so there's nothing to keep </summary>
        public void KeepStateFrom(IDocumentPlanTab previous) { }
    }

    #endregion
}
