using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GmRdsDocsGenerator.Services.DocumentGeneration;
using GmRdsDocsGenerator.Services.ViewSetup;
using Tecnomatix.Engineering;
using static GmRdsDocsGenerator.Services.DocumentGeneration.RdsSlideLayout;
using static GmRdsDocsGenerator.Services.ViewSetup.ViewSetupBase;

namespace GmRdsDocsGenerator.Models.DocumentPlan
{
    /// <summary> EOAT iso and rear iso views, with the robot side of the toolchanger in the top right when there is one </summary>
    internal class SyncPoseSlide : SlidePlan
    {
        static readonly RectangleF IsoRegion = Region(0.10f, 1.12f, 4.95f, 5.85f);
        static readonly RectangleF RearRegion = Region(5.05f, 1.12f, 9.90f, 5.85f);
        //With a toolchanger picture, the rear view goes below it, and the toolchanger picture sits in the top right corner above the rear view's picture
        static readonly RectangleF RearRegionBelowToolChanger = Region(5.05f, 2.50f, 9.90f, 5.85f);
        const float ToolChangerLeft = 8.15f, ToolChangerTop = 0.75f;

        /// <param name="eoat"> The only one of the main robot's EOAT shown, or null to show all of them. Identifies the slide, as its screenshots only apply to it </param>
        public SyncPoseSlide(ViewStateManager viewStates, string tabName, ITxObject eoat, bool hasToolChanger, IEnumerable<CommentLine> comments)
            : base("SYNCHRONIZED POSE WITH EOAT MOUNTING", tabName, $"{nameof(SyncPoseSlide)} {eoat?.Id}")
        {
            var iso = NewSetup<ViewSetupEOATIso>(viewStates);
            iso.Eoat = eoat;
            Iso = AddScreenshot("EOAT Iso", iso);

            var rearIso = NewSetup<ViewSetupEOATRearIso>(viewStates);
            rearIso.Eoat = eoat;
            RearIso = AddScreenshot("EOAT Rear Iso", rearIso);

            if (hasToolChanger) ToolChangerFront = AddScreenshot("Toolchanger Front", NewSetup<ViewSetupToolchangerFront>(viewStates));

            Comments = new CommentsInfo(this, comments);
        }

        public ScreenshotPlan Iso { get; }
        public ScreenshotPlan RearIso { get; }
        public ScreenshotPlan ToolChangerFront { get; }
        public CommentsInfo Comments { get; }

        public override IEnumerable<IDocumentPlanTab> InfoTabs => new[] { Comments };

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            PlaceScreenshot(slide, Iso, IsoRegion);
            if (ToolChangerFront != null)
            {
                if (ToolChangerFront.Png != null) slide.AddPicture(ToolChangerFront.Png, ToolChangerBounds(), ToolChangerFront.Name);
                else AddPlaceholder(slide, ToolChangerRegion(), $"Screenshot missing: {ToolChangerFront.Name}");
            }
            PlaceScreenshot(slide, RearIso, RearIsoRegion);
            AddCommentsBox(slide, Comments.GetText());
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            yield return PreviewScreenshot(Iso, IsoRegion);
            if (ToolChangerFront != null) yield return new ScreenshotPreview(ToolChangerFront.Png != null ? ToolChangerBounds() : ToolChangerRegion(), ToolChangerFront);
            yield return PreviewScreenshot(RearIso, RearIsoRegion);
            foreach (var element in PreviewCommentsBox(Comments)) yield return element;
        }

        RectangleF RearIsoRegion => ToolChangerFront == null ? RearRegion : RearRegionBelowToolChanger;

        /// <summary> The space for the toolchanger picture: from the top right corner of the slide's content down to the top of the rear view's picture </summary>
        RectangleF ToolChangerRegion() => Region(ToolChangerLeft, ToolChangerTop, SlideWidth, (PictureBounds(RearIso, RearIsoRegion) ?? RearIsoRegion).Top);

        /// <summary> The toolchanger picture as large as fits its region, with its right edge on the slide's and its bottom edge on the top of the rear view's picture </summary>
        RectangleF ToolChangerBounds()
        {
            var region = ToolChangerRegion();
            var fitted = Fit(ToolChangerFront, region);
            return new RectangleF(region.Right - fitted.Width, region.Bottom - fitted.Height, fitted.Width, fitted.Height);
        }
    }

    /// <summary> The robot side of the toolchanger on the left and the EOAT mounted on it on the right </summary>
    internal class ToolchangerSlide : SlidePlan
    {
        static readonly RectangleF ToolChangerRegion = Region(0.10f, 1.12f, 4.95f, 5.85f);
        static readonly RectangleF EoatRegion = Region(5.05f, 1.12f, 9.90f, 5.85f);

        /// <param name="eoat"> The one of the main robot's EOAT shown on the right, or null to leave it out. Identifies the slide, as its screenshots only apply to it </param>
        public ToolchangerSlide(ViewStateManager viewStates, string tabName, ITxObject eoat, IEnumerable<CommentLine> comments)
            : base("Toolchanger", tabName, $"{nameof(ToolchangerSlide)} {eoat?.Id}")
        {
            ToolChangerIso = AddScreenshot("Toolchanger Iso", NewSetup<ViewSetupToolchangerIso>(viewStates));
            if (eoat != null)
            {
                var individual = NewSetup<ViewSetupEOATIndividual>(viewStates);
                individual.Eoat = eoat;
                Eoat = AddScreenshot("EOAT Individual", individual);
            }
            Comments = new CommentsInfo(this, comments);
        }

        public ScreenshotPlan ToolChangerIso { get; }
        public ScreenshotPlan Eoat { get; }
        public CommentsInfo Comments { get; }

        public override IEnumerable<IDocumentPlanTab> InfoTabs => new[] { Comments };

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            PlaceScreenshot(slide, ToolChangerIso, ToolChangerRegion);
            if (Eoat != null) PlaceScreenshot(slide, Eoat, EoatRegion);
            AddCommentsBox(slide, Comments.GetText());
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            yield return PreviewScreenshot(ToolChangerIso, ToolChangerRegion);
            if (Eoat != null) yield return PreviewScreenshot(Eoat, EoatRegion);
            foreach (var element in PreviewCommentsBox(Comments)) yield return element;
        }
    }

    /// <summary>
    /// Two copies of a plan view of the robot and its cap changer above two copies of a front view, framed on the riser and cap changer.
    /// The slide doesn't measure the cap changer's setup: template angles and dimensions are drawn where the example documents have them,
    /// for the user to line up and fill in. Each picture is grouped with its templates, so they move together
    /// </summary>
    internal class CapChangerSetupSlide : SlidePlan
    {
        //Room is left to the right of and below the pictures for the templates that reach past them
        static readonly RectangleF PlanAnglesRegion = Region(0.15f, 1.15f, 4.10f, 4.40f);
        static readonly RectangleF PlanDimensionsRegion = Region(5.15f, 1.15f, 9.10f, 4.40f);
        static readonly RectangleF FrontHeightRegion = Region(0.15f, 4.50f, 4.10f, 7.15f);
        static readonly RectangleF FrontDistanceRegion = Region(5.15f, 4.50f, 9.10f, 7.15f);

        public CapChangerSetupSlide(ViewStateManager viewStates) : base("Cap Changer Setup", "Cap Changer Setup")
        {
            Plan = AddScreenshot("Cap Changer Plan", NewSetup<ViewSetupCapChangerPlan>(viewStates));
            Front = AddScreenshot("Cap Changer Front", NewSetup<ViewSetupCapChangerFront>(viewStates));
        }

        public ScreenshotPlan Plan { get; }
        public ScreenshotPlan Front { get; }

        /// <summary> Each copy of a screenshot, where it goes and the templates drawn over it </summary>
        IEnumerable<(ScreenshotPlan Screenshot, RectangleF Region, Func<RectangleF, CapChangerTemplates> Templates)> Copies()
        {
            yield return (Plan, PlanAnglesRegion, CapChangerPlanAngles);
            yield return (Plan, PlanDimensionsRegion, CapChangerPlanDimensions);
            yield return (Front, FrontHeightRegion, CapChangerFrontHeight);
            yield return (Front, FrontDistanceRegion, CapChangerFrontDistance);
        }

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            foreach (var copy in Copies())
            {
                using (slide.BeginGroup(copy.Screenshot.Name))
                {
                    if (PlaceScreenshot(slide, copy.Screenshot, copy.Region) is RectangleF picture) AddCapChangerTemplates(slide, copy.Templates(picture));
                }
            }
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            foreach (var copy in Copies())
            {
                yield return PreviewScreenshot(copy.Screenshot, copy.Region);
                if (!(PictureBounds(copy.Screenshot, copy.Region) is RectangleF picture)) continue;
                foreach (var element in PreviewCapChangerTemplates(copy.Templates(picture))) yield return element;
            }
        }
    }

    /// <summary> A title and one large screenshot, e.g. the restricted space envelope and the angled SafeZones views </summary>
    internal class SingleScreenshotSlide : SlidePlan
    {
        static readonly RectangleF ScreenshotRegion = BelowTitle;

        public SingleScreenshotSlide(string title, string tabName, string screenshotName, ViewSetupBase setup) : base(title, tabName)
        {
            Screenshot = AddScreenshot(screenshotName, setup);
        }

        public ScreenshotPlan Screenshot { get; }

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            PlaceScreenshot(slide, Screenshot, ScreenshotRegion);
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            yield return PreviewScreenshot(Screenshot, ScreenshotRegion);
        }
    }

    /// <summary> DCS top view top left, side view bottom left and a large iso view on the right </summary>
    internal class DcsUserModelViewsSlide : SlidePlan
    {
        static readonly RectangleF TopRegion = Region(0.05f, 1.12f, 4.60f, 3.15f);
        static readonly RectangleF SideRegion = Region(0.05f, 3.20f, 4.60f, 7.45f);
        /// <summary> Shared with the User Model Values slide, which shows the same view in the same place </summary>
        public static readonly RectangleF IsoRegion = Region(4.65f, 1.12f, 9.95f, 5.75f);

        public DcsUserModelViewsSlide(ViewStateManager viewStates) : base("DCS User Model Views", "DCS User Model Views")
        {
            Top = AddScreenshot("DCS Top", NewSetup<ViewSetupDcsTop>(viewStates));
            Side = AddScreenshot("DCS Side", NewSetup<ViewSetupDcsSide>(viewStates));
            Iso = AddScreenshot("DCS Iso", NewSetup<ViewSetupDcsIso>(viewStates));
        }

        public ScreenshotPlan Top { get; }
        public ScreenshotPlan Side { get; }
        public ScreenshotPlan Iso { get; }

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            PlaceScreenshot(slide, Top, TopRegion);
            PlaceScreenshot(slide, Side, SideRegion);
            PlaceScreenshot(slide, Iso, IsoRegion);
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            yield return PreviewScreenshot(Top, TopRegion);
            yield return PreviewScreenshot(Side, SideRegion);
            yield return PreviewScreenshot(Iso, IsoRegion);
        }
    }

    /// <summary> The DCS iso view, with space bottom left for the user to paste the User Model values from dcs_zone.csv </summary>
    internal class DcsUserModelValuesSlide : SlidePlan
    {
        static readonly RectangleF ValuesRegion = Region(0.13f, 5.85f, 7.45f, 7.40f);
        const string ValuesPlaceholder = "Paste the User Model values from dcs_zone.csv here (rounded to the nearest mm)";

        /// <param name="views"> Has the same iso view, so Take all screenshots captures it once for both slides </param>
        public DcsUserModelValuesSlide(ViewStateManager viewStates, DcsUserModelViewsSlide views) : base("DCS User Model Values", "DCS User Model Values")
        {
            Iso = AddScreenshot("DCS Iso", NewSetup<ViewSetupDcsIso>(viewStates));
            Iso.SameViewAs = views.Iso;
        }

        public ScreenshotPlan Iso { get; }

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            PlaceScreenshot(slide, Iso, DcsUserModelViewsSlide.IsoRegion);
            AddPlaceholder(slide, ValuesRegion, ValuesPlaceholder);
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            yield return PreviewScreenshot(Iso, DcsUserModelViewsSlide.IsoRegion);
            yield return new PlaceholderPreview(ValuesRegion, ValuesPlaceholder);
        }
    }

    /// <summary> Top view of the CPC zones at the start pose, with a label and arrow for each zone. Elevated zones are left out, see CpcZoneLevels </summary>
    internal class SafeZonesSlide : SlidePlan
    {
        //Leaves bands above and below for the labels, but reaches the sides of the slide
        static readonly RectangleF ScreenshotRegion = Region(0, TopLabelBand.Bottom + 0.05f, SlideWidth, BottomLabelBand.Top - 0.05f);

        public SafeZonesSlide(ViewStateManager viewStates, IEnumerable<ZoneLabel> labels)
            : this("DCS SafeZones", "CPC Plan", PlanSetup(viewStates), labels) { }

        /// <param name="labels"> Only the zones the screenshot shows </param>
        protected SafeZonesSlide(string title, string screenshotName, ViewSetupBase setup, IEnumerable<ZoneLabel> labels) : base(title, title)
        {
            Screenshot = AddScreenshot(screenshotName, setup);
            ZoneLabels = new ZoneLabelsInfo(this, labels);
            Screenshot.Captured += ZoneLabels.UpdateAnchors;
        }

        static ViewSetupBase PlanSetup(ViewStateManager viewStates)
        {
            var setup = NewSetup<ViewSetupCPCPlan>(viewStates);
            setup.SyncPose = false;
            return setup;
        }

        public ScreenshotPlan Screenshot { get; }
        public ZoneLabelsInfo ZoneLabels { get; }

        public override IEnumerable<IDocumentPlanTab> InfoTabs => new[] { ZoneLabels };

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            var picture = PlaceScreenshot(slide, Screenshot, ScreenshotRegion);
            AddZoneLabels(slide, picture, ZoneLabels.Labels);
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            yield return PreviewScreenshot(Screenshot, ScreenshotRegion);
            foreach (var element in PreviewZoneLabels(PictureBounds(Screenshot, ScreenshotRegion), ZoneLabels)) yield return element;
        }
    }

    /// <summary>
    /// Iso view of only the elevated CPC zones the DCS SafeZones slide leaves out, see CpcZoneLevels, at the start pose, each labelled.
    /// Only planned when there are elevated zones. The view can be turned to another side of the robot, like the angled SafeZones views
    /// </summary>
    internal class ElevatedSafeZonesSlide : SafeZonesSlide
    {
        public ElevatedSafeZonesSlide(ViewStateManager viewStates, IEnumerable<ZoneLabel> elevatedLabels)
            : base("DCS SafeZones (Elevated)", "CPC Elevated Iso", ElevatedSetup(viewStates), elevatedLabels) { }

        static ViewSetupBase ElevatedSetup(ViewStateManager viewStates)
        {
            var setup = NewSetup<ViewSetupCPCAngledIso>(viewStates);
            setup.OnlyElevatedZones = true;
            return setup;
        }
    }

    /// <summary> Top view of the CPC zones at the home (synchronized) pose, with the synchronize position and the orientation of each DCS UFrame </summary>
    internal class SafeZonesSyncPoseSlide : SlidePlan
    {
        //Leaves a column on the left for the UFrame graphics, stacked up from the bottom, and reaches the other edges of the slide
        static readonly RectangleF ScreenshotRegion = Region(1.15f, BelowTitle.Top, SlideWidth, SlideHeight);
        static readonly RectangleF UFrameColumn = Region(0.05f, 1.12f, 1.12f, 7.45f);

        /// <param name="robot"> The robot whose DCS UFrames are each drawn as a graphic of their axes </param>
        public SafeZonesSyncPoseSlide(ViewStateManager viewStates, ITxRobot robot)
            : base("DCS SafeZones (Sync Pose)", "DCS SafeZones (Sync Pose)")
        {
            var setup = NewSetup<ViewSetupCPCPlan>(viewStates);
            setup.SyncPose = true;
            Screenshot = AddScreenshot("CPC Plan (Sync Pose)", setup);
            SyncPose = new SyncPoseInfo(this, robot);
            Screenshot.Captured += SyncPose.UpdateAxes;
        }

        public ScreenshotPlan Screenshot { get; }
        public SyncPoseInfo SyncPose { get; }

        public override IEnumerable<IDocumentPlanTab> InfoTabs => new[] { SyncPose };

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            AddSynchronizePosition(slide, SyncPose.SynchronizePosition);
            PlaceScreenshot(slide, Screenshot, ScreenshotRegion);
            foreach (var (uframe, area) in UFrameAreas()) AddUFrameOrientation(slide, area, uframe.XAxisAngle, uframe.YAxisAngle, uframe.Number);
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            yield return PreviewSynchronizePosition(SyncPose);
            yield return PreviewScreenshot(Screenshot, ScreenshotRegion);
            foreach (var (uframe, area) in UFrameAreas())
            {
                foreach (var element in PreviewUFrameOrientation(area, uframe, SyncPose)) yield return element;
            }
        }

        /// <summary> Each included UFrame with where its graphic goes, the lowest numbered at the bottom </summary>
        IEnumerable<(DcsUframeInfo Uframe, RectangleF Area)> UFrameAreas()
        {
            var uframes = SyncPose.IncludedUframes.ToList();
            return uframes.Zip(UFrameSlots(UFrameColumn, uframes.Count), (uframe, area) => (uframe, area));
        }
    }

    /// <summary>
    /// One of the robot's user frames: the tooling it's on at the left with the frame circled, and a close-up of the frame at the right
    /// with a labelled arrow pointing at it. The title's text in brackets, the station ID and the tool number are entered by the user
    /// </summary>
    internal class UserFrameSlide : SlidePlan
    {
        /// <param name="toolingScan"> The job's, which measures the tooling once for all its slides </param>
        /// <param name="toolingCollections"> The collections categorised as tooling, whose top-level components can be shown </param>
        public UserFrameSlide(ViewStateManager viewStates, ITxRobot robot, TxFrame frame, int number, ToolingScan toolingScan, IEnumerable<ITxObject> toolingCollections)
            : base("Robot User frame", $"User Frame {number}", $"{nameof(UserFrameSlide)} {number}")
        {
            Info = new UserFrameInfo(this, robot, frame, number, toolingScan, toolingCollections);

            //The close-up is taken first, as it chooses the view direction the overview uses
            var closeUp = NewSetup<ViewSetupUserFrameCloseUp>(viewStates);
            closeUp.Info = Info;
            CloseUp = AddScreenshot("UFrame Close-up", closeUp);
            CloseUp.Captured += Info.UpdateCloseUpAnchor;

            var overview = NewSetup<ViewSetupUserFrameOverview>(viewStates);
            overview.Info = Info;
            Overview = AddScreenshot("UFrame Tooling", overview);
            Overview.Captured += Info.UpdateOverviewAnchor;
        }

        public ScreenshotPlan CloseUp { get; }
        public ScreenshotPlan Overview { get; }
        public UserFrameInfo Info { get; }

        public override IEnumerable<IDocumentPlanTab> InfoTabs => new[] { Info };

        /// <summary>
        /// Whether to draw the frame's axes over the close-up. Off, as the close-up shows Process Simulate's own frame,
        /// but kept for frames the tooling hides, which the screenshot can't show
        /// </summary>
        static readonly bool DrawFrameAxes = false;

        /// <summary> Setups kept from the earlier plan still point at its information </summary>
        protected override void OnStateKept()
        {
            foreach (var setup in Screenshots.Select(x => x.Setup).OfType<ViewSetupUserFrameBase>()) setup.Info = Info;
        }

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Info.TitleText);
            AddUserFrameStation(slide, Info.StationId, Info.ToolNumber);
            var overview = PlaceScreenshot(slide, Overview, UserFrameOverviewRegion, alignTop: true);
            if (overview is RectangleF picture && Info.OverviewAnchor is PointF anchor) AddUserFrameCircle(slide, OnPicture(picture, anchor));
            var closeUp = PlaceScreenshot(slide, CloseUp, UserFrameCloseUpRegion, alignTop: true);
            if (DrawFrameAxes) AddUserFrameAxes(slide, closeUp, Info.CloseUpAnchor, Info.CloseUpAxes);
            AddUserFrameLabel(slide, Info.LabelText, closeUp, Info.CloseUpAnchor);
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Info.TitleText);
            yield return PreviewUserFrameStation(Info);
            yield return PreviewScreenshot(Overview, UserFrameOverviewRegion, alignTop: true);
            if (PictureBounds(Overview, UserFrameOverviewRegion, alignTop: true) is RectangleF picture && Info.OverviewAnchor is PointF anchor)
            {
                yield return new EllipsePreview(UserFrameCircle(OnPicture(picture, anchor)));
            }
            yield return PreviewScreenshot(CloseUp, UserFrameCloseUpRegion, alignTop: true);
            var closeUp = PictureBounds(CloseUp, UserFrameCloseUpRegion, alignTop: true);
            if (DrawFrameAxes)
            {
                foreach (var element in PreviewUserFrameAxes(Info, closeUp)) yield return element;
            }
            foreach (var element in PreviewUserFrameLabel(Info, closeUp)) yield return element;
        }
    }

    /// <summary>
    /// One of a hemming robot's user frames, offered in place of its Robot User frame slide: the tooling the frame is on, with the UFrame's origin
    /// and the Ref X2 and Ref Y1 positions picked by the user labelled, under a title giving the UFrame's number and the job name entered by the user.
    /// It has no comments box, so the screenshot can use the rest of the slide
    /// </summary>
    internal class HemmerUFrameSlide : SlidePlan
    {
        /// <param name="toolingScan"> The job's, which measures the tooling once for all its slides </param>
        /// <param name="toolingCollections"> The collections categorised as tooling, whose top-level components can be shown </param>
        public HemmerUFrameSlide(ViewStateManager viewStates, ITxRobot robot, TxFrame frame, int number, ToolingScan toolingScan, IEnumerable<ITxObject> toolingCollections)
            : base(HemmerUFrameInfo.Heading, $"Hemmer UFrame {number}", $"{nameof(HemmerUFrameSlide)} {number}")
        {
            Info = new HemmerUFrameInfo(this, robot, frame, number, toolingScan, toolingCollections);
            var setup = NewSetup<ViewSetupUserFrameOverview>(viewStates);
            setup.Info = Info;
            Screenshot = AddScreenshot("UFrame Reference", setup);
            Screenshot.Captured += Info.UpdateAnchors;
        }

        public ScreenshotPlan Screenshot { get; }
        public HemmerUFrameInfo Info { get; }

        public override IEnumerable<IDocumentPlanTab> InfoTabs => new IDocumentPlanTab[] { Info };

        /// <summary> The setup kept from the earlier plan still points at its information </summary>
        protected override void OnStateKept()
        {
            foreach (var setup in Screenshots.Select(x => x.Setup).OfType<ViewSetupUserFrameBase>()) setup.Info = Info;
        }

        IEnumerable<(string Label, PointF? Anchor)> Points() => Info.Points.Select(x => (x.Label, x.Anchor));

        public override void Compose(PptxSlide slide)
        {
            using (slide.BeginGroup(Screenshot.Name))
            {
                var picture = PlaceScreenshot(slide, Screenshot, UFrameReferenceRegion(Screenshot));
                AddUFrameReferences(slide, picture, Points());
            }
            //After the picture, so it's never hidden behind it
            AddUFrameReferenceTitle(slide, Info.TitleLines);
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            var region = UFrameReferenceRegion(Screenshot);
            yield return PreviewScreenshot(Screenshot, region);
            foreach (var element in PreviewUFrameReferences(PictureBounds(Screenshot, region), Points(), Info)) yield return element;
            foreach (var element in PreviewUFrameReferenceTitle(Info.TitleLines)) yield return element;
        }
    }

    /// <summary>
    /// Top view of the robot at the right with a red line out from its J1 axis at each J1 hard stop angle, and a space at the top left
    /// for the user to paste the J1 Hard Stop calculator. The angles are entered by the user rather than read from the study.
    /// Left out of the document unless the user ticks it
    /// </summary>
    internal class HardStopsSlide : SlidePlan
    {
        static readonly RectangleF CalculatorRegion = Region(0.15f, 1.12f, 6.35f, 3.65f);
        const string CalculatorPlaceholder = "Paste the image of the J1 Hard Stop calculator here";
        static readonly RectangleF RobotRegion = Region(6.40f, 1.12f, 9.70f, 7.40f);

        public HardStopsSlide(ViewStateManager viewStates, ITxRobot robot) : base("Robot Hard Stops", "Robot Hard Stops")
        {
            Screenshot = AddScreenshot("Robot Top", NewSetup<ViewSetupHardStops>(viewStates));
            HardStops = new HardStopsInfo(this, robot);
            Screenshot.Captured += HardStops.UpdateAxes;
        }

        public ScreenshotPlan Screenshot { get; }
        public HardStopsInfo HardStops { get; }

        public override IEnumerable<IDocumentPlanTab> InfoTabs => new[] { HardStops };

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            AddPlaceholder(slide, CalculatorRegion, CalculatorPlaceholder);
            var picture = PlaceScreenshot(slide, Screenshot, PictureRegion());
            AddHardStopLines(slide, picture, HardStops);
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            yield return new PlaceholderPreview(CalculatorRegion, CalculatorPlaceholder);
            var region = PictureRegion();
            yield return PreviewScreenshot(Screenshot, region);
            foreach (var element in PreviewHardStopLines(PictureBounds(Screenshot, region), HardStops)) yield return element;
        }

        /// <summary> The screenshot fitted into RobotRegion, then moved so the lines fit on the slide at their full length. The screenshot exactly fills it </summary>
        RectangleF PictureRegion() => PictureBounds(Screenshot, RobotRegion) is RectangleF picture ? FitHardStopLines(picture, HardStops) : RobotRegion;
    }

    /// <summary> A title and a space for the user to paste an image made outside Process Simulate </summary>
    internal class PlaceholderSlide : SlidePlan
    {
        static readonly RectangleF PlaceholderRegion = Region(0.30f, 2.40f, 9.70f, 4.60f);

        readonly string placeholderText;

        public PlaceholderSlide(string title, string placeholderText) : base(title, title)
        {
            this.placeholderText = placeholderText;
        }

        public override void Compose(PptxSlide slide)
        {
            AddTitle(slide, Title);
            AddPlaceholder(slide, PlaceholderRegion, placeholderText);
        }

        public override IEnumerable<SlidePreviewElement> PreviewElements()
        {
            yield return PreviewTitle(Title);
            yield return new PlaceholderPreview(PlaceholderRegion, placeholderText);
        }
    }
}
