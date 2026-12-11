using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using GmRdsDocsGenerator.Services;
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
            ItemWatching.Watch(Lines, LineChanged);
        }

        public SlidePlan Slide { get; }
        public string Name => "Comments";
        public string TabHeader => $"{Slide.TabName}: {Name}";

        /// <summary> A line that's printed has no label or value, e.g. a part with no file name </summary>
        public bool NeedsInput => Lines.Any(x => x.Include && (string.IsNullOrWhiteSpace(x.Label) || string.IsNullOrWhiteSpace(x.Value)));
        void LineChanged(object sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(NeedsInput));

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
        /// <param name="part"> The object the line describes </param>
        public CommentLine(string label, ITxObject part, string value)
        {
            _label = label;
            _value = value;
            Generated = (label, value);
            SharedKey = $"{label} {part?.Id}";
        }

        /// <summary> The label and value the line was planned with, before any edits </summary>
        public (string Label, string Value) Generated { get; }

        /// <summary> Lines with the same key, i.e. the same label for the same object, are one line shared by every slide printing it, so edits apply to all of them </summary>
        public string SharedKey { get; }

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
            ItemWatching.Watch(Labels, LabelChanged);
        }

        public SlidePlan Slide { get; }
        public string Name => "Zone labels";
        public string TabHeader => $"{Slide.TabName}: {Name}";

        /// <summary> A label that's printed has an empty line </summary>
        public bool NeedsInput => Labels.Any(x => x.Include && (string.IsNullOrWhiteSpace(x.Title) || string.IsNullOrWhiteSpace(x.ControlText)));
        void LabelChanged(object sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(NeedsInput));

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
        /// <param name="thirdLine"> Printed below the others when not empty, e.g. "Disabling Input" for a zone with a disabling input </param>
        public ZoneLabel(ITxObject zone, string title, string controlText, string thirdLine = "")
        {
            Zone = zone;
            ZoneName = zone.Name;
            _title = title;
            _controlText = controlText;
            _thirdLine = thirdLine ?? string.Empty;
            Generated = (title, controlText, _thirdLine);
        }

        public ITxObject Zone { get; }
        public string ZoneName { get; }

        /// <summary> The lines the label was planned with, before any edits. The second depends on the zone's category, and the third on its disabling input </summary>
        public (string Title, string ControlText, string ThirdLine) Generated { get; }

        /// <summary> The lines printed: the first two always, and the third when it isn't empty </summary>
        public IEnumerable<string> Lines
        {
            get
            {
                yield return Title ?? string.Empty;
                yield return ControlText ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(ThirdLine)) yield return ThirdLine;
            }
        }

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

        private string _thirdLine;
        /// <summary> Optional third line, "Disabling Input" for a zone with a disabling input. Left out when empty </summary>
        public string ThirdLine { get => _thirdLine; set => SetProperty(ref _thirdLine, value); }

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

    /// <summary> Synchronize position text and an orientation graphic for each of the robot's DCS UFrames on the DCS SafeZones (Sync Pose) slide </summary>
    internal class SyncPoseInfo : ObservableObject, IDocumentPlanTab
    {
        readonly ITxRobot robot;

        /// <param name="robot"> The robot whose DCS UFrames are read </param>
        public SyncPoseInfo(SlidePlan slide, ITxRobot robot)
        {
            Slide = slide;
            this.robot = robot;
            _uframes = DcsUframeInfo.ReadFrom(robot);
        }

        public SlidePlan Slide { get; }
        public string Name => "Sync position and UFrames";
        public string TabHeader => $"{Slide.TabName}: {Name}";

        public string[] SynchronizePositionOptions => new[] { "Standard", "2 Pose (+90)", "2 Pose (-90)" };

        private string _synchronizePosition = "Standard";
        public string SynchronizePosition { get => _synchronizePosition; set { if (SetProperty(ref _synchronizePosition, value)) OnPropertyChanged(nameof(NeedsInput)); } }

        public bool NeedsInput => string.IsNullOrWhiteSpace(SynchronizePosition);

        private List<DcsUframeInfo> _uframes;
        /// <summary> Every DCS UFrame of the robot, by number, starting with UFrame 0 </summary>
        public List<DcsUframeInfo> Uframes { get => _uframes; private set => SetProperty(ref _uframes, value); }

        public IEnumerable<DcsUframeInfo> IncludedUframes => Uframes.Where(x => x.Include);

        /// <summary> How the screenshot last taken maps the world onto it, so UFrames found after it was taken can have their axes worked out. Null until it's taken </summary>
        ImageProjection screenshotProjection;

        /// <summary> Keeps the synchronize position, and whether each UFrame still on the robot is shown and its axes. The screenshot is kept too, so new UFrames' axes are worked out from it </summary>
        public void KeepStateFrom(IDocumentPlanTab previous)
        {
            if (!(previous is SyncPoseInfo syncPose)) return;
            SynchronizePosition = syncPose.SynchronizePosition;
            screenshotProjection = syncPose.screenshotProjection;
            KeepUframeStateFrom(syncPose.Uframes);
        }

        /// <summary>
        /// Reads the robot's DCS UFrames again, e.g. after they've been edited in RobotDcsCpcWrite. UFrames still on the robot keep whether they're shown
        /// and their axes, while new ones have their axes worked out from the screenshot already taken
        /// </summary>
        public void RereadUframes()
        {
            var previous = Uframes;
            Uframes = DcsUframeInfo.ReadFrom(robot);
            KeepUframeStateFrom(previous);
        }

        /// <summary> UFrames that weren't read before are projected onto the screenshot, if one has been taken, as no capture will raise UpdateAxes for them </summary>
        void KeepUframeStateFrom(IEnumerable<DcsUframeInfo> previous)
        {
            foreach (var uframe in Uframes)
            {
                if (previous.FirstOrDefault(x => x.Number == uframe.Number && Equals(x.Frame, uframe.Frame)) is DcsUframeInfo kept) uframe.KeepStateFrom(kept);
                else if (screenshotProjection != null) uframe.UpdateAxes(screenshotProjection.Project, screenshotProjection.ImageSize);
            }
        }

        /// <summary> Projects each UFrame's axes onto the screenshot just taken </summary>
        public void UpdateAxes(ViewerCapture capture)
        {
            screenshotProjection = capture.Projection;
            foreach (var uframe in Uframes) uframe.UpdateAxes(capture.ProjectToImageFraction, capture.Image.Size);
        }
    }

    /// <summary> One of the robot's DCS UFrames, whose orientation on the Sync Pose screenshot is drawn as X and Y arrows </summary>
    internal class DcsUframeInfo : ObservableObject
    {
        /// <param name="frame"> The frame whose axes are drawn </param>
        public DcsUframeInfo(ITxLocatableObject frame, int number, string frameDescription)
        {
            Frame = frame;
            Number = number;
            FrameDescription = frameDescription;
        }

        /// <summary>
        /// Every DCS UFrame of the robot, read as RobotDcsCpcWrite reads them. UFrame 0 is the robot's world frame: its system frame named "wf",
        /// or failing that the only one whose name ends in "wf", otherwise its base. The others are its "dcs_uf#" system frames, numbered by their names
        /// </summary>
        public static List<DcsUframeInfo> ReadFrom(ITxRobot robot)
        {
            var frames = (robot as TxRobot)?.GetAllSystemFrames().OfType<TxFrame>().ToList() ?? new List<TxFrame>();

            var endingInWf = frames.Where(x => x.Name?.EndsWith("wf", StringComparison.OrdinalIgnoreCase) == true).ToList();
            var worldFrame = frames.FirstOrDefault(x => string.Equals(x.Name, "wf", StringComparison.OrdinalIgnoreCase))
                ?? (endingInWf.Count == 1 ? endingInWf[0] : null);
            var uframes = new List<DcsUframeInfo>
            {
                worldFrame != null
                    ? new DcsUframeInfo(worldFrame, 0, $"World frame, robot system frame \"{worldFrame.Name}\"")
                    : new DcsUframeInfo(robot as ITxLocatableObject, 0, "Robot base, as the robot has no single world frame (a system frame named \"wf\")"),
            };

            uframes.AddRange(frames
                .Select(frame => (frame, match: Regex.Match(frame.Name ?? string.Empty, @"^dcs_uf(\d+)$", RegexOptions.IgnoreCase)))
                .Where(x => x.match.Success && int.TryParse(x.match.Groups[1].Value, out var number) && number > 0)
                .Select(x => (x.frame, number: int.Parse(x.match.Groups[1].Value)))
                .GroupBy(x => x.number) //A number used twice is shown once
                .OrderBy(x => x.Key)
                .Select(x => new DcsUframeInfo(x.First().frame, x.Key, $"Robot system frame \"{x.First().frame.Name}\"")));
            return uframes;
        }

        public ITxLocatableObject Frame { get; }
        /// <summary> The DCS UFrame number, 0 for the robot's world frame </summary>
        public int Number { get; }
        /// <summary> Which frame the axes are taken from </summary>
        public string FrameDescription { get; }

        private bool _include = true;
        public bool Include { get => _include; set => SetProperty(ref _include, value); }

        private double? _xAxisAngle;
        /// <summary> Direction of the frame's X axis on the screenshot, in degrees clockwise from pointing right </summary>
        public double? XAxisAngle { get => _xAxisAngle; set { if (SetProperty(ref _xAxisAngle, value)) OnPropertyChanged(nameof(AxesText)); } }

        private double? _yAxisAngle;
        public double? YAxisAngle { get => _yAxisAngle; set { if (SetProperty(ref _yAxisAngle, value)) OnPropertyChanged(nameof(AxesText)); } }

        public string AxesText => XAxisAngle.HasValue && YAxisAngle.HasValue
            ? $"X axis {XAxisAngle:0}°, Y axis {YAxisAngle:0}° (clockwise from pointing right)"
            : "Calculated when the screenshot is taken";

        public void KeepStateFrom(DcsUframeInfo previous)
        {
            Include = previous.Include;
            XAxisAngle = previous.XAxisAngle;
            YAxisAngle = previous.YAxisAngle;
        }

        /// <summary> Projects the frame's axes onto the screenshot </summary>
        /// <param name="project"> Where a world point appears on the screenshot, as a fraction of its width and height </param>
        public void UpdateAxes(Func<TxVector, PointF> project, Size imageSize)
        {
            if (Frame == null) return;

            var location = Frame.AbsoluteLocation;
            var origin = location.Translation;
            const double axisLength = 500;
            XAxisAngle = ScreenAngle(project, imageSize, origin, origin + location.RotateAndScale(new TxVector(axisLength, 0, 0)));
            YAxisAngle = ScreenAngle(project, imageSize, origin, origin + location.RotateAndScale(new TxVector(0, axisLength, 0)));
        }

        /// <summary> Null when the axis points almost straight at the camera, so it has no meaningful direction on screen </summary>
        static double? ScreenAngle(Func<TxVector, PointF> project, Size imageSize, TxVector from, TxVector to)
        {
            var a = project(from);
            var b = project(to);
            double dx = (b.X - a.X) * imageSize.Width, dy = (b.Y - a.Y) * imageSize.Height;
            if (Math.Sqrt(dx * dx + dy * dy) < 2) return null;
            return Math.Atan2(dy, dx) * 180 / Math.PI;
        }
    }

    #endregion

    #region User frames

    /// <summary> What the user frame view setups need: the frame, the tooling shown with it and the view direction chosen for them </summary>
    internal interface IUserFrameView
    {
        TxFrame Frame { get; }
        ITxObject ShownCollection { get; }
        /// <summary> Which way the camera looks, chosen so the tooling hides as little of the frame as possible, or null until it's chosen </summary>
        TxVector ViewDirection { get; set; }
        string ViewDirectionText { get; set; }
    }

    /// <summary>
    /// Centres of the bounding boxes of the top-level components in the TOOLING collections, which the user frame slides choose the tooling they show from.
    /// Kept by the job, so each is measured once for all its slides and plans, the first time a slide needs it, as measuring them all takes seconds.
    /// Measuring each TOOLING collection first and only what's inside those containing the frame was tried, and is slower,
    /// as a TOOLING collection takes as long to measure as everything in it and most of them contain the frame
    /// </summary>
    internal class ToolingScan
    {
        readonly Dictionary<ITxObject, TxVector> centres = new Dictionary<ITxObject, TxVector>();

        /// <summary>
        /// Each top-level component in the tooling collections with its centre and the station containing its TOOLING collection,
        /// leaving out any with no bounding box
        /// </summary>
        public List<(ITxObject Component, TxVector Centre, string Station)> Components(IEnumerable<ITxObject> toolingCollections)
        {
            return toolingCollections.OfType<ITxObjectCollection>()
                .SelectMany(tooling => SimObjectRetrieval.TopLevelComponents(tooling).Select(component => (Component: (ITxObject)component, Station: tooling.Collection?.Name)))
                .GroupBy(x => x.Component).Select(x => x.First())
                .Select(x => (x.Component, Centre: Centre(x.Component), x.Station))
                .Where(x => x.Centre != null)
                .ToList();
        }

        /// <summary> Centre of the object's bounding box, measured the first time it's asked for, or null if it has none </summary>
        public TxVector Centre(ITxObject obj)
        {
            if (!centres.TryGetValue(obj, out var centre)) centres[obj] = centre = BoxCentre(obj);
            return centre;
        }

        /// <summary>
        /// The tight box around the object's displayed geometry is used when it lies inside the full box,
        /// as the full box can be larger than the geometry, e.g. for kinematic devices, while the tight one can be wildly off for some devices
        /// </summary>
        static TxVector BoxCentre(ITxObject obj)
        {
            try
            {
                var calculator = new TxBoundingBoxCalculator(new TxObjectList { obj });
                var full = calculator.CalculateBoundingBox();
                if (!IsFinite(full)) return null;
                var box = full;
                var visible = calculator.CalculateVisibleObjectsBoundingBox();
                const double tolerance = 1;
                if (IsFinite(visible) && visible.Lower.X >= full.Lower.X - tolerance && visible.Lower.Y >= full.Lower.Y - tolerance && visible.Lower.Z >= full.Lower.Z - tolerance
                    && visible.Higher.X <= full.Higher.X + tolerance && visible.Higher.Y <= full.Higher.Y + tolerance && visible.Higher.Z <= full.Higher.Z + tolerance)
                {
                    box = visible;
                }
                return new TxVector((box.Lower.X + box.Higher.X) / 2, (box.Lower.Y + box.Higher.Y) / 2, (box.Lower.Z + box.Higher.Z) / 2);
            }
            catch (TxException) //E.g. a collection with nothing in it
            {
                return null;
            }
        }

        /// <summary> Empty boxes have infinite bounds, the wrong way round </summary>
        static bool IsFinite(TxBoundingBox box) => box != null && box.Lower.X <= box.Higher.X && !double.IsInfinity(box.Lower.X) && !double.IsInfinity(box.Higher.X);
    }

    /// <summary>
    /// The tooling a user frame slide shows: the top-level component in a TOOLING collection nearest its frame's origin, unless the user picks another
    /// from the list or from the selection in Process Simulate. The list is only made when it's first needed, as it needs the job's tooling scan
    /// </summary>
    internal abstract class UserFrameInfoBase : ObservableObject, IUserFrameView
    {
        readonly ToolingScan toolingScan;
        readonly List<ITxObject> toolingCollections;
        /// <summary> Objects the user showed from the selection that aren't in a tooling collection, kept at the top of the list </summary>
        readonly List<ITxObject> pickedObjects = new List<ITxObject>();

        /// <param name="toolingCollections"> The collections categorised as tooling, whose top-level components are listed </param>
        protected UserFrameInfoBase(TxFrame frame, ToolingScan toolingScan, IEnumerable<ITxObject> toolingCollections)
        {
            Frame = frame;
            this.toolingScan = toolingScan;
            this.toolingCollections = toolingCollections.ToList();
            _viewDirectionText = ViewDirectionPending;
        }

        public TxFrame Frame { get; }

        /// <summary> Describes the frame the tooling's distance is measured from in the list, e.g. "the frame" </summary>
        protected abstract string MeasuredFromText { get; }
        /// <summary> Shown until the view direction is chosen </summary>
        protected abstract string ViewDirectionPending { get; }

        private List<ToolingChoice> _toolingChoices;
        /// <summary> Any objects the user showed from the selection, then the top-level components in the tooling collections, nearest first </summary>
        public List<ToolingChoice> ToolingChoices
        {
            get
            {
                if (_toolingChoices == null) ListTooling();
                return _toolingChoices;
            }
            private set => SetProperty(ref _toolingChoices, value);
        }

        private ToolingChoice _selectedTooling;
        /// <summary> Shown on the screenshots. The nearest unless the user has chosen it </summary>
        public ToolingChoice SelectedTooling
        {
            get
            {
                if (_toolingChoices == null) ListTooling();
                return _selectedTooling;
            }
            set
            {
                //The list pushes null when it's replaced
                if (value == null) return;
                ToolingChosenByUser = true;
                Select(value);
            }
        }

        private bool _toolingChosenByUser;
        /// <summary> Whether the user chose the tooling, so it isn't replaced by the nearest when the list is made again </summary>
        public bool ToolingChosenByUser { get => _toolingChosenByUser; private set => SetProperty(ref _toolingChosenByUser, value); }

        public ITxObject ShownCollection => SelectedTooling?.Collection;

        public TxVector ViewDirection { get; set; }

        private string _viewDirectionText;
        public string ViewDirectionText { get => _viewDirectionText; set => SetProperty(ref _viewDirectionText, value); }

        void Select(ToolingChoice choice)
        {
            var changed = !Equals(_selectedTooling?.Collection, choice?.Collection);
            _selectedTooling = choice;
            OnPropertyChanged(nameof(SelectedTooling));
            if (!changed) return;
            //Different tooling hides the frame differently
            ViewDirection = null;
            ViewDirectionText = ViewDirectionPending;
        }

        /// <summary> Makes the list, showing the given object, or else the one the user chose, or else the nearest </summary>
        void ListTooling(ITxObject shown = null)
        {
            var origin = Frame.AbsoluteLocation.Translation;
            double? DistanceTo(TxVector centre) => centre == null ? (double?)null : Distance(centre, origin);
            var listed = toolingScan.Components(toolingCollections)
                .Select(x => new ToolingChoice(x.Component, DistanceTo(x.Centre), MeasuredFromText, x.Station))
                .OrderBy(x => x.Distance)
                .ToList();
            var picked = pickedObjects.Where(x => !listed.Any(choice => Equals(choice.Collection, x)))
                .Select(x => new ToolingChoice(x, DistanceTo(toolingScan.Centre(x)), MeasuredFromText, fromSelection: true));
            ToolingChoices = picked.Concat(listed).ToList();

            var target = shown ?? (ToolingChosenByUser ? _selectedTooling?.Collection : null);
            var kept = _toolingChoices.FirstOrDefault(x => target != null && Equals(x.Collection, target));
            ToolingChosenByUser = kept != null && (shown != null || ToolingChosenByUser);
            Select(kept ?? listed.FirstOrDefault());
        }

        /// <summary> Shows the object, e.g. one selected in Process Simulate, adding it to the top of the list if it isn't in it </summary>
        public void UseObject(ITxObject obj)
        {
            if (!pickedObjects.Contains(obj)) pickedObjects.Insert(0, obj);
            ToolingChosenByUser = true;
            ListTooling(obj);
        }

        /// <summary> Goes back to showing the nearest tooling </summary>
        public void UseNearest()
        {
            ToolingChosenByUser = false;
            ListTooling();
        }

        /// <summary> Keeps the tooling the user showed and chose, and the view direction while the same tooling is shown, once the list was needed </summary>
        protected void KeepToolingFrom(UserFrameInfoBase previous)
        {
            if (previous._toolingChoices == null) return;
            pickedObjects.AddRange(previous.pickedObjects.Where(x => !pickedObjects.Contains(x)));
            ToolingChosenByUser = previous.ToolingChosenByUser;
            ListTooling(previous.ToolingChosenByUser ? previous.ShownCollection : null);
            if (Equals(ShownCollection, previous.ShownCollection))
            {
                ViewDirection = previous.ViewDirection;
                ViewDirectionText = previous.ViewDirectionText;
            }
        }

        internal static double Distance(TxVector a, TxVector b)
        {
            var d = a - b;
            return Math.Sqrt(TxVector.DotProduct(d, d));
        }
    }

    /// <summary>
    /// What the user enters for a Robot User frame slide, which tooling it shows and where the frame appears on its screenshots.
    /// The station ID, tool number and the title's text in brackets aren't filled in from the study
    /// </summary>
    internal class UserFrameInfo : UserFrameInfoBase, IDocumentPlanTab
    {
        /// <param name="toolingCollections"> The collections categorised as tooling, whose top-level components can be shown </param>
        public UserFrameInfo(SlidePlan slide, ITxRobot robot, TxFrame frame, int number, ToolingScan toolingScan, IEnumerable<ITxObject> toolingCollections)
            : base(frame, toolingScan, toolingCollections)
        {
            Slide = slide;
            Number = number;
            //The tree shows a robot's system frames with the robot's name, e.g. "QA060_R03_B01.uf1"
            FrameName = frame.Name.IndexOf('.') >= 0 ? frame.Name : $"{robot.Name}.{frame.Name}";
            _labelText = $"User Frame {number}";
        }

        public SlidePlan Slide { get; }
        public string Name => "User frame";
        public string TabHeader => $"{Slide.TabName}: {Name}";

        public int Number { get; }
        /// <summary> As shown in the object tree </summary>
        public string FrameName { get; }

        protected override string MeasuredFromText => "the frame";
        //The close-up chooses it, and the overview looks the same way
        protected override string ViewDirectionPending => "Chosen when the close-up is taken";

        private string _subheader = string.Empty;
        /// <summary> The title's text in brackets, e.g. "Fixture 1" </summary>
        public string Subheader { get => _subheader; set => SetProperty(ref _subheader, value); }

        private string _stationId = string.Empty;
        public string StationId { get => _stationId; set { if (SetProperty(ref _stationId, value)) OnPropertyChanged(nameof(NeedsInput)); } }

        private string _toolNumber = string.Empty;
        public string ToolNumber { get => _toolNumber; set { if (SetProperty(ref _toolNumber, value)) OnPropertyChanged(nameof(NeedsInput)); } }

        private string _labelText;
        /// <summary> Printed by the arrow pointing at the frame on the close-up, e.g. "User Frame 1" </summary>
        public string LabelText { get => _labelText; set { if (SetProperty(ref _labelText, value)) OnPropertyChanged(nameof(NeedsInput)); } }

        /// <summary> The subheader is optional, as the title leaves out its brackets without it </summary>
        public bool NeedsInput => string.IsNullOrWhiteSpace(StationId) || string.IsNullOrWhiteSpace(ToolNumber) || string.IsNullOrWhiteSpace(LabelText);

        public string TitleText => string.IsNullOrWhiteSpace(Subheader) ? "Robot User frame" : $"Robot User frame ({Subheader.Trim()})";

        private PointF? _overviewAnchor;
        /// <summary> The frame's position on the tooling screenshot as a fraction of its width and height, circled on the slide </summary>
        public PointF? OverviewAnchor { get => _overviewAnchor; private set => SetProperty(ref _overviewAnchor, value); }

        private PointF? _closeUpAnchor;
        /// <summary> The frame's position on the close-up, where the label's arrow points </summary>
        public PointF? CloseUpAnchor { get => _closeUpAnchor; private set => SetProperty(ref _closeUpAnchor, value); }

        private string _overviewLocation = "Located when the screenshot is taken";
        public string OverviewLocation { get => _overviewLocation; private set => SetProperty(ref _overviewLocation, value); }

        private string _closeUpLocation = "Located when the screenshot is taken";
        public string CloseUpLocation { get => _closeUpLocation; private set => SetProperty(ref _closeUpLocation, value); }

        public void UpdateOverviewAnchor(ViewerCapture capture)
        {
            OverviewAnchor = Locate(capture, out var location);
            OverviewLocation = location;
        }

        /// <summary> Length of the frame's axes drawn on the close-up, in mm. Also how far along them the view direction checks the frame is unobscured </summary>
        public const double AxisLength = 60;

        private List<(string Name, PointF Tip)> _closeUpAxes = new List<(string Name, PointF Tip)>();
        /// <summary>
        /// The tip of each of the frame's axes on the close-up, as fractions like CloseUpAnchor, for drawing the axes on the slide.
        /// Only drawn when UserFrameSlide.DrawFrameAxes is on, as the close-up normally shows Process Simulate's own frame
        /// </summary>
        public List<(string Name, PointF Tip)> CloseUpAxes { get => _closeUpAxes; private set => SetProperty(ref _closeUpAxes, value); }

        public void UpdateCloseUpAnchor(ViewerCapture capture)
        {
            CloseUpAnchor = Locate(capture, out var location);
            CloseUpLocation = location;
            var frame = Frame.AbsoluteLocation;
            CloseUpAxes = new[] { ("X", new TxVector(AxisLength, 0, 0)), ("Y", new TxVector(0, AxisLength, 0)), ("Z", new TxVector(0, 0, AxisLength)) }
                .Select(axis => (axis.Item1, capture.ProjectToImageFraction(frame.Translation + frame.RotateAndScale(axis.Item2))))
                .ToList();
        }

        PointF? Locate(ViewerCapture capture, out string location)
        {
            var anchor = capture.ProjectToImageFraction(Frame.AbsoluteLocation.Translation);
            var onImage = anchor.X >= 0 && anchor.X <= 1 && anchor.Y >= 0 && anchor.Y <= 1;
            location = onImage ? $"{anchor.X:P0} across, {anchor.Y:P0} down" : "Outside the screenshot, not marked";
            return onImage ? anchor : (PointF?)null;
        }

        /// <summary> Keeps what the user entered, the tooling shown, and what was worked out from the screenshots </summary>
        public void KeepStateFrom(IDocumentPlanTab previous)
        {
            if (!(previous is UserFrameInfo info) || !Equals(info.Frame, Frame)) return;
            Subheader = info.Subheader;
            StationId = info.StationId;
            ToolNumber = info.ToolNumber;
            LabelText = info.LabelText;
            KeepToolingFrom(info);
            OverviewAnchor = info.OverviewAnchor;
            OverviewLocation = info.OverviewLocation;
            CloseUpAnchor = info.CloseUpAnchor;
            CloseUpLocation = info.CloseUpLocation;
            CloseUpAxes = info.CloseUpAxes;
        }
    }

    /// <summary> An object a user frame slide can show: a top-level component in a tooling collection, or one the user showed from the selection </summary>
    internal class ToolingChoice
    {
        /// <param name="distance"> From what the distance is measured from to the object's centre, in mm, or null if it has no bounding box </param>
        /// <param name="from"> What the distance is measured from, for the description </param>
        /// <param name="station"> The station containing its TOOLING collection, which identifies it, as they're all named "TOOLING" </param>
        /// <param name="fromSelection"> Whether the user showed it from the selection rather than it being in a tooling collection </param>
        public ToolingChoice(ITxObject collection, double? distance, string from, string station = null, bool fromSelection = false)
        {
            Collection = collection;
            Distance = distance ?? double.MaxValue;
            var where = distance is double mm ? $"{mm / 1000:0.0} m from {from}" : "no bounding box";
            if (fromSelection) Description = $"{collection.Name} (from the selection, {where})";
            else Description = $"{(string.IsNullOrEmpty(station) ? string.Empty : station + " › ")}{collection.Name} ({where})";
        }

        public ITxObject Collection { get; }
        /// <summary> In mm, the largest value when it has no bounding box </summary>
        public double Distance { get; }
        public string Description { get; }
    }

    #endregion

    #region Hemmer UFrames

    /// <summary>
    /// What the user enters for a Hemmer UFrame slide: the job name in its title and the Ref X2 and Ref Y1 positions labelled on its screenshot,
    /// with the UFrame's origin. The screenshot shows the top-level component in a TOOLING collection nearest the UFrame's origin, unless the user picks another
    /// </summary>
    internal class HemmerUFrameInfo : UserFrameInfoBase, IDocumentPlanTab
    {
        /// <param name="toolingCollections"> The collections categorised as tooling, whose top-level components can be shown </param>
        public HemmerUFrameInfo(SlidePlan slide, ITxRobot robot, TxFrame frame, int number, ToolingScan toolingScan, IEnumerable<ITxObject> toolingCollections)
            : base(frame, toolingScan, toolingCollections)
        {
            Slide = slide;
            Number = number;
            //The tree shows a robot's system frames with the robot's name, e.g. "QA060_R03_B01.uf1"
            FrameName = frame.Name.IndexOf('.') >= 0 ? frame.Name : $"{robot.Name}.{frame.Name}";

            Origin = new UFrameReferencePoint(this, "Origin", frame);
            RefX2 = new UFrameReferencePoint(this, "Ref X2");
            RefY1 = new UFrameReferencePoint(this, "Ref Y1");
        }

        public SlidePlan Slide { get; }
        public string Name => "UFrame reference";
        public string TabHeader => $"{Slide.TabName}: {Name}";

        public int Number { get; }
        /// <summary> As shown in the object tree </summary>
        public string FrameName { get; }

        private string _jobName = string.Empty;
        /// <summary> Printed after the UFrame's number in the title, e.g. "D2UC-2" </summary>
        public string JobName
        {
            get => _jobName;
            set
            {
                if (!SetProperty(ref _jobName, value)) return;
                OnPropertyChanged(nameof(TitleLines));
                OnPropertyChanged(nameof(NeedsInput));
            }
        }

        public const string Heading = "UFRAME REFERENCE";
        public string[] TitleLines => new[] { Heading, $"UFRAME {Number} {JobName?.Trim()}".TrimEnd() };

        /// <summary> The UFrame's origin, always labelled </summary>
        public UFrameReferencePoint Origin { get; }
        public UFrameReferencePoint RefX2 { get; }
        public UFrameReferencePoint RefY1 { get; }
        /// <summary> In the order they're labelled on the slide </summary>
        public IEnumerable<UFrameReferencePoint> Points => new[] { Origin, RefX2, RefY1 };

        protected override string MeasuredFromText => "the UFrame";

        public bool NeedsInput => string.IsNullOrWhiteSpace(JobName) || RefX2.Position == null || RefY1.Position == null;
        protected override string ViewDirectionPending => "Chosen when the screenshot is taken";

        /// <summary> How the screenshot shows the study, fitted when it was taken, or null before then or if no fit was found </summary>
        ImageProjection screenshotProjection;

        /// <summary> Finds a position picked after the screenshot was taken on it, without retaking it </summary>
        internal void ReferenceChanged(UFrameReferencePoint point)
        {
            if (point.Position != null && screenshotProjection != null) point.Locate(screenshotProjection.Project);
            OnPropertyChanged(nameof(NeedsInput));
        }

        /// <summary> Projects each position onto the screenshot just taken, where its label's line points </summary>
        public void UpdateAnchors(ViewerCapture capture)
        {
            screenshotProjection = capture.Projection;
            foreach (var point in Points) point.Locate(capture.ProjectToImageFraction);
        }

        /// <summary> Keeps what the user entered, the tooling shown, and where the positions were found on the screenshot </summary>
        public void KeepStateFrom(IDocumentPlanTab previous)
        {
            if (!(previous is HemmerUFrameInfo info) || !Equals(info.Frame, Frame)) return;
            JobName = info.JobName;
            //The screenshot is kept with the slide
            screenshotProjection = info.screenshotProjection;
            RefX2.Position = info.RefX2.Position;
            RefY1.Position = info.RefY1.Position;
            KeepToolingFrom(info);
            foreach (var (point, previousPoint) in Points.Zip(info.Points, (a, b) => (a, b))) point.KeepLocationFrom(previousPoint);
        }
    }

    /// <summary>
    /// A point labelled on a Hemmer UFrame slide's screenshot, with a line from the label to it: the UFrame's origin, or a reference position picked by the user,
    /// typed in or copied from a frame picked in the graphic viewer
    /// </summary>
    internal class UFrameReferencePoint : ObservableObject
    {
        readonly HemmerUFrameInfo info;
        /// <summary> The UFrame, for its origin, or null for a reference position picked by the user </summary>
        readonly TxFrame fixedFrame;

        public UFrameReferencePoint(HemmerUFrameInfo info, string label, TxFrame fixedFrame = null)
        {
            this.info = info;
            Label = label;
            this.fixedFrame = fixedFrame;
            if (fixedFrame == null) _location = NotChosen;
        }

        const string NotChosen = "No position picked, so it isn't labelled";

        /// <summary> Printed on the slide, e.g. "Ref X2" </summary>
        public string Label { get; }

        private TxTransformation _position;
        /// <summary> Where the label's line points, or null when no position has been picked and so it isn't labelled </summary>
        public TxTransformation Position
        {
            get => fixedFrame?.AbsoluteLocation ?? _position;
            set
            {
                if (fixedFrame != null || SamePosition(_position, value)) return;
                _position = value;
                OnPropertyChanged();
                Anchor = null;
                Location = value == null ? NotChosen : "Located when the screenshot is taken";
                info.ReferenceChanged(this);
            }
        }

        private PointF? _anchor;
        /// <summary> The position on the screenshot as a fraction of its width and height, or null when it isn't on it </summary>
        public PointF? Anchor { get => _anchor; private set => SetProperty(ref _anchor, value); }

        private string _location = "Located when the screenshot is taken";
        public string Location { get => _location; private set => SetProperty(ref _location, value); }

        /// <param name="project"> Where a world point appears on the screenshot, as a fraction of its width and height </param>
        public void Locate(Func<TxVector, PointF> project)
        {
            if (Position == null)
            {
                Anchor = null;
                Location = NotChosen;
                return;
            }
            var anchor = project(Position.Translation);
            var onImage = anchor.X >= 0 && anchor.X <= 1 && anchor.Y >= 0 && anchor.Y <= 1;
            Anchor = onImage ? anchor : (PointF?)null;
            Location = onImage ? $"{anchor.X:P0} across, {anchor.Y:P0} down" : "Outside the screenshot, not labelled";
        }

        /// <summary> Keeps where the position was found on the screenshot, if it's the same position </summary>
        public void KeepLocationFrom(UFrameReferencePoint previous)
        {
            if (!SamePosition(previous.Position, Position)) return;
            Anchor = previous.Anchor;
            Location = previous.Location;
        }

        /// <summary> Only the translation is labelled, so positions within a hundredth of a mm of each other are the same </summary>
        static bool SamePosition(TxTransformation a, TxTransformation b) =>
            a == null || b == null ? a == null && b == null : UserFrameInfoBase.Distance(a.Translation, b.Translation) < 0.01;
    }

    #endregion

    #region Hard stops

    /// <summary>
    /// The J1 hard stop angles for the Robot Hard Stops slide, entered by the user as they come from the J1 Hard Stop calculator,
    /// and where the robot's J1 axis and base axes appear on its screenshot so a line can be drawn from the axis at each angle
    /// </summary>
    internal class HardStopsInfo : ObservableObject, IDocumentPlanTab
    {
        /// <summary> The robot's base, whose Z is the J1 axis and whose X is J1's 0° direction </summary>
        readonly ITxLocatableObject robotBase;

        public HardStopsInfo(SlidePlan slide, ITxRobot robot)
        {
            Slide = slide;
            robotBase = robot as ITxLocatableObject;
        }

        public SlidePlan Slide { get; }
        public string Name => "Hard stops";
        public string TabHeader => $"{Slide.TabName}: {Name}";

        private string _minAngle = string.Empty;
        /// <summary> J1's negative hard stop in degrees, as typed </summary>
        public string MinAngle { get => _minAngle; set { if (SetProperty(ref _minAngle, value)) AnglesChanged(); } }

        private string _maxAngle = string.Empty;
        /// <summary> J1's positive hard stop in degrees, as typed </summary>
        public string MaxAngle { get => _maxAngle; set { if (SetProperty(ref _maxAngle, value)) AnglesChanged(); } }

        void AnglesChanged()
        {
            OnPropertyChanged(nameof(AnglesText));
            OnPropertyChanged(nameof(Preview));
            OnPropertyChanged(nameof(NeedsInput));
        }

        public bool NeedsInput => string.IsNullOrWhiteSpace(MinAngle) || string.IsNullOrWhiteSpace(MaxAngle);

        /// <summary>
        /// Roughly how the slide will look, shown in the tab so the lines can be checked while the angles are typed. Built afresh each time it's read,
        /// so PropertyChanged is raised for it whenever the angles, the screenshot or where the axis is on it change
        /// </summary>
        public SlidePreview Preview => new SlidePreview(Slide, Slide.PreviewElements());

        /// <summary> Each angle that's a number, in degrees anticlockwise from the robot's base X seen from above, with its label </summary>
        public IEnumerable<(double Angle, string Label)> Lines => new[] { MinAngle, MaxAngle }
            .Select(ParseAngle).Where(x => x.HasValue).Select(x => (x.Value, Label(x.Value)));

        public string AnglesText
        {
            get
            {
                var problems = new[] { ("J1 min", MinAngle), ("J1 max", MaxAngle) }
                    .Where(x => !string.IsNullOrWhiteSpace(x.Item2) && ParseAngle(x.Item2) == null)
                    .Select(x => $"{x.Item1} isn't a number, so it has no line");
                var lines = Lines.Select(x => $"{x.Angle:0.###}°").ToList();
                return string.Join(". ", (lines.Count == 0 ? new[] { "No lines drawn yet" } : new[] { $"Lines drawn at {string.Join(" and ", lines)}" }).Concat(problems));
            }
        }

        /// <summary> In degrees, ignoring a degree sign, in either the invariant or the user's culture. Null when it isn't a number </summary>
        static double? ParseAngle(string text)
        {
            var trimmed = (text ?? string.Empty).Trim().TrimEnd('°').Trim();
            if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var angle)) return angle;
            if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out angle)) return angle;
            return null;
        }

        /// <summary> Printed by the line without its sign, as in the example documents, as which side the line is on shows it </summary>
        static string Label(double angle) => Math.Abs(angle).ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary> Length of the robot's base axes projected onto the screenshot, in mm </summary>
        const double AxisLength = 500;

        private PointF? _axisAnchor;
        /// <summary> Where the J1 axis appears on the screenshot, as a fraction of its width and height, or null when it's off the screenshot </summary>
        public PointF? AxisAnchor { get => _axisAnchor; private set => SetProperty(ref _axisAnchor, value); }

        /// <summary> Where the tips of the robot's base X and Y axes appear on the screenshot, as fractions like AxisAnchor, giving each angle's direction on it </summary>
        public PointF XTip { get; private set; }
        public PointF YTip { get; private set; }

        private string _axisLocation = "Located when the screenshot is taken";
        public string AxisLocation { get => _axisLocation; private set => SetProperty(ref _axisLocation, value); }

        /// <summary> Projects the robot's base, whose Z is the J1 axis, onto the screenshot just taken </summary>
        public void UpdateAxes(ViewerCapture capture)
        {
            if (robotBase == null) return;
            var location = robotBase.AbsoluteLocation;
            var origin = location.Translation;
            var anchor = capture.ProjectToImageFraction(origin);
            XTip = capture.ProjectToImageFraction(origin + location.RotateAndScale(new TxVector(AxisLength, 0, 0)));
            YTip = capture.ProjectToImageFraction(origin + location.RotateAndScale(new TxVector(0, AxisLength, 0)));
            var onImage = anchor.X >= 0 && anchor.X <= 1 && anchor.Y >= 0 && anchor.Y <= 1;
            AxisAnchor = onImage ? anchor : (PointF?)null;
            AxisLocation = onImage ? $"{anchor.X:P0} across, {anchor.Y:P0} down" : "Outside the screenshot, so no lines are drawn";
            OnPropertyChanged(nameof(Preview));
        }

        /// <summary> Keeps the angles entered and where the axis was found </summary>
        public void KeepStateFrom(IDocumentPlanTab previous)
        {
            if (!(previous is HardStopsInfo info)) return;
            MinAngle = info.MinAngle;
            MaxAngle = info.MaxAngle;
            AxisAnchor = info.AxisAnchor;
            XTip = info.XTip;
            YTip = info.YTip;
            AxisLocation = info.AxisLocation;
            OnPropertyChanged(nameof(Preview));
        }
    }

    #endregion

    #region Document-wide tabs

    /// <summary> Lists every slide so they can be included or left out of the document, with each choice between slides in place of its options </summary>
    internal class SlidesOverview : IDocumentPlanTab
    {
        public SlidesOverview(IEnumerable<SlidePlan> slides, IEnumerable<SlideChoice> choices)
        {
            var choiceList = choices.ToList();
            Items = new List<object>();
            foreach (var slide in slides)
            {
                if (!(choiceList.FirstOrDefault(x => x.Options.Any(option => option.Slide == slide)) is SlideChoice choice)) Items.Add(slide);
                else if (!Items.Contains(choice)) Items.Add(choice);
            }
        }
        public SlidePlan Slide => null;
        public string Name => "Slides";
        public string TabHeader => Name;
        /// <summary> Each SlidePlan or SlideChoice, in document order </summary>
        public List<object> Items { get; }
        public bool NeedsInput => false;
        /// <summary> Each slide keeps its own state </summary>
        public void KeepStateFrom(IDocumentPlanTab previous) { }
    }

    /// <summary> The values printed in every slide's header </summary>
    internal class HeaderInfo : ObservableObject, IDocumentPlanTab
    {
        public HeaderInfo(RdsDocumentPlan plan)
        {
            Plan = plan;
            //Weakly, as the job's values outlive the plan
            PropertyChangedEventManager.AddHandler(plan.MainData, ValueChanged, string.Empty);
            plan.PropertyChanged += ValueChanged;
        }
        public SlidePlan Slide => null;
        public string Name => "Template";
        public string TabHeader => Name;
        public RdsDocumentPlan Plan { get; }
        public MainDataModel MainData => Plan.MainData;

        /// <summary> The DCS version is only needed when DCS is. The revision date and number always have a value </summary>
        public bool NeedsInput => new[] { MainData.RobotName, MainData.RobotModel, MainData.PlantName, MainData.SupplierName, MainData.SupplierContact, MainData.SupplierPhone }
            .Any(string.IsNullOrWhiteSpace) || (Plan.DcsRequired && string.IsNullOrWhiteSpace(MainData.DCSVersion));
        void ValueChanged(object sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(NeedsInput));
        /// <summary> The values belong to the job and the plan, so there's nothing to keep </summary>
        public void KeepStateFrom(IDocumentPlanTab previous) { }
    }

    #endregion
}
