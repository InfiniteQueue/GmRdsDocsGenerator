using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GmRdsDocsGenerator.Services;
using GmRdsDocsGenerator.Services.DocumentGeneration;
using GmRdsDocsGenerator.Services.ViewSetup;
using Tecnomatix.Engineering;
using static GmRdsDocsGenerator.Services.ViewSetup.ViewSetupBase;
using ObjCategories = GmRdsDocsGenerator.Models.CategoryRegistry.ObjCategories;

namespace GmRdsDocsGenerator.Models.DocumentPlan
{
    /// <summary>
    /// The slides of one robot's RDS document, built from the job's category registry following the RDS form instructions:
    /// which slides are needed, which views each one shows and the text printed on them
    /// </summary>
    internal class RdsDocumentPlan : ObservableObject
    {
        RdsDocumentPlan(IDocumentJob job)
        {
            Job = job;
        }

        public IDocumentJob Job { get; }
        public MainDataModel MainData => Job.MainData;
        ViewStateManager ViewStates => Job.ViewStates;

        public List<SlidePlan> Slides { get; } = new List<SlidePlan>();

        /// <summary> Slides of which only one can be included, e.g. the kinds of slide for each user frame </summary>
        public List<SlideChoice> SlideChoices { get; } = new List<SlideChoice>();

        /// <summary> The slides overview, the header, then each slide's screenshots and information in document order </summary>
        public List<IDocumentPlanTab> Tabs { get; } = new List<IDocumentPlanTab>();

        private bool _dcsRequired;
        /// <summary> Printed in the header. Defaults to whether the main robot has DCS objects or CPC zones </summary>
        public bool DcsRequired { get => _dcsRequired; set => SetProperty(ref _dcsRequired, value); }

        /// <summary> Whether the categories say DCS is used, which DcsRequired and the DCS slides start from </summary>
        bool DefaultDcsRequired { get; set; }

        public string DefaultFileName => $"rds_{(string.IsNullOrWhiteSpace(MainData.RobotName) ? "robot" : MainData.RobotName.ToLowerInvariant())}.pptx";

        #region Building

        /// <summary> Requires the job's view state to have been generated, so its category registry is populated. No screenshots are taken </summary>
        public static RdsDocumentPlan Build(IDocumentJob job)
        {
            var categories = job.ViewStates.Categories ?? throw new InvalidOperationException("The categories haven't been assigned yet. Generate the document view state first");
            var container = categories[ObjCategories.MainRobotContainers].OfType<ITxObjectCollection>().FirstOrDefault()
                ?? throw new InvalidOperationException("No main robot container has been categorised");
            var robot = categories[ObjCategories.MainTxRobot].OfType<ITxRobot>().FirstOrDefault()
                ?? container.GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).OfType<ITxRobot>().FirstOrDefault();

            var plan = new RdsDocumentPlan(job);
            if (job.MainData.RevisionDate == default(DateTime)) job.MainData.RevisionDate = DateTime.Today;
            if (job.MainData.RevisionNumber < 1) job.MainData.RevisionNumber = 1; //Releases start at 001

            //Everything is taken from the categories, so objects the user assigns are planned for, and their parts aren't planned separately
            var mainEoat = categories.Entries(ObjCategories.MainEOAT);
            var toolChanger = categories[ObjCategories.MainRobotToolChanger].FirstOrDefault();
            //One in the robot's container if there is one, as the user may have assigned another
            var riser = categories[ObjCategories.MainRisers].OrderBy(x => SimObjectRetrieval.StepUpParents(x).Any(parent => parent == container) ? 0 : 1).FirstOrDefault();

            List<CommentLine> Comments(ITxObject eoat)
            {
                var lines = new List<CommentLine>();
                if (toolChanger != null) lines.Add(new CommentLine("ATI", toolChanger, PartName(toolChanger)));
                if (eoat != null) lines.Add(new CommentLine("EOAT", eoat, PartName(eoat)));
                if (riser != null) lines.Add(new CommentLine("RISER", riser, PartName(riser)));
                return lines;
            }
            //One slide per EOAT, showing only that EOAT. Without any, a single slide shows the robot as it is
            var eoatSlides = mainEoat.Count > 0 ? mainEoat : new List<ITxObject> { null };
            string EoatTabName(string slideName, int position)
            {
                if (!(eoatSlides[position] is ITxObject eoat)) return slideName;
                var number = mainEoat.Count > 1 ? $" {position + 1} of {mainEoat.Count}" : string.Empty;
                return $"{slideName} (EOAT{number}: {eoat.Name})";
            }
            for (int i = 0; i < eoatSlides.Count; i++)
            {
                plan.Slides.Add(new SyncPoseSlide(job.ViewStates, EoatTabName("Sync Pose", i), eoatSlides[i], toolChanger != null, Comments(eoatSlides[i])));
            }
            if (toolChanger != null)
            {
                for (int i = 0; i < eoatSlides.Count; i++)
                {
                    plan.Slides.Add(new ToolchangerSlide(job.ViewStates, EoatTabName("Toolchanger", i), eoatSlides[i], Comments(eoatSlides[i])));
                }
            }

            //Planned for every robot, so it can be ticked when the cap changer wasn't found, but only included when it was
            plan.Slides.Add(new CapChangerSetupSlide(job.ViewStates) { DefaultInclude = categories[ObjCategories.MainCapChanger].Any() });

            plan.Slides.Add(new SingleScreenshotSlide("Restricted Space Envelope", "Restricted Space Envelope", "Restricted Space Envelope",
                NewSetup<ViewSetupRestrictedSpaceEnvelope>(job.ViewStates)));
            //Planned for every robot, but left out unless the user ticks it
            plan.Slides.Add(new HardStopsSlide(job.ViewStates, robot) { DefaultInclude = false });

            //The DCS slides are only required when DCS is used, but they're always planned so the user can include them
            var zoneLabels = ZoneLabels(categories, robot);
            plan.DefaultDcsRequired = categories[ObjCategories.MainDcs].Any() || zoneLabels.Any();
            plan.DcsRequired = plan.DefaultDcsRequired;
            //Zones above others are left out of the plan views, which only label the zones they show, and get a slide of their own after the first
            var elevated = new HashSet<ITxObject>(CpcZoneLevels.FindElevated(zoneLabels.Select(x => x.Zone)));
            var dcsViews = new DcsUserModelViewsSlide(job.ViewStates);
            var dcsSlides = new List<SlidePlan>
            {
                dcsViews,
                new DcsUserModelValuesSlide(job.ViewStates, dcsViews),
                new SafeZonesSlide(job.ViewStates, zoneLabels.Where(x => !elevated.Contains(x.Zone))),
            };
            if (elevated.Count > 0) dcsSlides.Add(new ElevatedSafeZonesSlide(job.ViewStates, zoneLabels.Where(x => elevated.Contains(x.Zone))));
            dcsSlides.Add(new SafeZonesSyncPoseSlide(job.ViewStates, robot));
            for (int view = 1; view <= 3; view++)
            {
                var setup = NewSetup<ViewSetupCPCAngledIso>(job.ViewStates);
                setup.ClockwiseTurns = view - 1; //A different side of the robot for each view
                dcsSlides.Add(new SingleScreenshotSlide($"DCS SafeZones (ISO VIEW {view})", $"DCS SafeZones (ISO VIEW {view})", "CPC Angled Iso", setup));
            }
            //An elevated zone is a CPC zone, so DCS is required by default whenever the elevated slide is planned, and it's included by default
            foreach (var slide in dcsSlides) slide.DefaultInclude = plan.DefaultDcsRequired;
            plan.Slides.AddRange(dcsSlides);

            plan.Slides.Add(new PlaceholderSlide("L10 RV Life Estimation", "Paste the image of the L10 RV analysis summary here"));

            //One slide per user frame, after the L10 slide as in the example documents: a Robot User frame slide, or for a hemming robot a Hemmer UFrame slide
            var tooling = categories[ObjCategories.Tooling].ToList();
            var userFrames = SimObjectRetrieval.GetUserFrames(robot);
            foreach (var (frame, number) in userFrames)
            {
                var robotUserFrame = new UserFrameSlide(job.ViewStates, robot, frame, number, job.ToolingScan, tooling);
                var hemmerUFrame = new HemmerUFrameSlide(job.ViewStates, robot, frame, number, job.ToolingScan, tooling);
                plan.Slides.Add(robotUserFrame);
                plan.Slides.Add(hemmerUFrame);
                plan.SlideChoices.Add(new SlideChoice($"User Frame {number}", new SlideOption("Robot User frame", robotUserFrame), new SlideOption("Hemmer UFrame", hemmerUFrame)));
            }

            plan.Tabs.Add(new SlidesOverview(plan.Slides, plan.SlideChoices));
            plan.Tabs.Add(new HeaderInfo(plan));
            plan.Tabs.AddRange(plan.Slides.SelectMany(x => x.Tabs));
            plan.ShareCommentLines(Enumerable.Empty<CommentLine>());
            return plan;
        }

        /// <summary>
        /// Makes the slides printing a line for the same object share it, so the user's edits apply to all of them, see CommentLine.SharedKey.
        /// Each EOAT has its own line, shared by its slides, while e.g. the riser's is shared by every slide
        /// </summary>
        /// <param name="preferred"> Used in place of the other lines with the same key, e.g. ones kept from an earlier plan with the user's edits </param>
        void ShareCommentLines(IEnumerable<CommentLine> preferred)
        {
            var comments = Slides.SelectMany(x => x.InfoTabs.OfType<CommentsInfo>()).ToList();
            var shared = new Dictionary<string, CommentLine>();
            foreach (var line in preferred.Concat(comments.SelectMany(x => x.Lines)))
            {
                if (!shared.ContainsKey(line.SharedKey)) shared[line.SharedKey] = line;
            }
            foreach (var info in comments)
            {
                for (int i = 0; i < info.Lines.Count; i++)
                {
                    if (shared[info.Lines[i].SharedKey] != info.Lines[i]) info.Lines[i] = shared[info.Lines[i].SharedKey];
                }
            }
        }

        /// <summary>
        /// Keeps what the user did on an earlier plan for the same job, e.g. one built before the categories were last edited.
        /// Slides still planned keep their screenshots and edits, and choices the categories decide are kept unless the categories have changed them
        /// </summary>
        public void KeepStateFrom(RdsDocumentPlan previous)
        {
            if (previous.DefaultDcsRequired == DefaultDcsRequired) DcsRequired = previous.DcsRequired;
            var replaced = previous.Slides.Where(x => !Slides.Any(slide => slide.Key == x.Key)).ToList();
            foreach (var slide in Slides)
            {
                if (previous.Slides.FirstOrDefault(x => x.Key == slide.Key) is SlidePlan previousSlide) slide.KeepStateFrom(previousSlide);
                //A slide of the same kind that's no longer planned, e.g. for the EOAT this one's EOAT replaced. Its screenshots don't apply, but its comments mostly do
                else if (replaced.FirstOrDefault(x => x.GetType() == slide.GetType()) is SlidePlan replacedSlide)
                {
                    replaced.Remove(replacedSlide);
                    slide.KeepCommentsFrom(replacedSlide);
                }
            }
            //Slides with nothing to keep, e.g. one newly planned, take the edited lines the others kept
            var previousLines = new HashSet<CommentLine>(previous.Slides.SelectMany(x => x.InfoTabs.OfType<CommentsInfo>()).SelectMany(x => x.Lines));
            ShareCommentLines(Slides.SelectMany(x => x.InfoTabs.OfType<CommentsInfo>()).SelectMany(x => x.Lines).Where(previousLines.Contains).ToList());
            foreach (var choice in SlideChoices)
            {
                if (previous.SlideChoices.FirstOrDefault(x => x.Name == choice.Name) is SlideChoice previousChoice) choice.KeepStateFrom(previousChoice);
            }
        }

        /// <summary> Shared zones are PLC controlled and restricted zones are robot controlled, whether or not they're CSC zones </summary>
        static List<ZoneLabel> ZoneLabels(CategoryRegistry categories, ITxRobot robot)
        {
            var robotNumbers = robot == null ? new HashSet<int>() : CpcZoneDetection.ZoneNumbers(robot);
            int? ZoneNumber(ITxObject zone) => ZoneNumberOf(zone, robotNumbers);
            string ZoneTitle(ITxObject zone) => ZoneNumber(zone) is int number ? $"Zone {number}" : zone.Name;

            var plcZones = categories[ObjCategories.CPCSharedZones].Concat(categories[ObjCategories.CPCSharedZonesCSC])
                .Select(zone => new ZoneLabel(zone, ZoneTitle(zone), "PLC controlled"));
            var robotZones = categories[ObjCategories.CPCRestrictedZones].Concat(categories[ObjCategories.CPCRestrictedZonesCSC])
                .Select(zone => new ZoneLabel(zone, ZoneTitle(zone), "Robot controlled"));
            return plcZones.Concat(robotZones).OrderBy(x => ZoneNumber(x.Zone) ?? int.MaxValue).ToList();
        }

        /// <summary>
        /// The zone's number: the number in its name that's one of the robot's CPC zones, as CpcZoneDetection matched it, e.g. 8 for "YD080_zone_08".
        /// Failing that, e.g. for an object the user assigned, the first number in its name
        /// </summary>
        static int? ZoneNumberOf(ITxObject zone, HashSet<int> robotNumbers)
        {
            var numbers = CpcZoneDetection.NameNumbers(zone.Name);
            foreach (var number in numbers) if (robotNumbers.Contains(number)) return number;
            return numbers.Count > 0 ? numbers[0] : (int?)null;
        }

        /// <summary> The part's library file name (e.g. "MAB59569S"), falling back to its name in the study </summary>
        static string PartName(ITxObject part)
        {
            return part.Name;

            //var fileName = part is ITxStorable storable ? SimDataRetrieval.GetFileName(storable) : string.Empty;
            //return string.IsNullOrWhiteSpace(fileName) ? part.Name : fileName;
        }

        #endregion

        #region Screenshots

        /// <summary> Applies the screenshot's view setup, replacing the active view </summary>
        public void SetUpView(ScreenshotPlan screenshot)
        {
            ViewStates.ActiveView = screenshot.Setup;
        }

        /// <summary> Applies the screenshot's view setup with its own camera, forgetting any camera saved from a manual screenshot </summary>
        public void SetUpViewWithSetupCamera(ScreenshotPlan screenshot)
        {
            screenshot.SavedCamera = null;
            SetUpView(screenshot);
        }

        /// <summary> Captures the graphic viewer as it is now, including any adjustments the user made after setting up the view </summary>
        /// <param name="sameView"> Other screenshots of the same view, given the same image </param>
        public void Capture(ScreenshotPlan screenshot, IEnumerable<ScreenshotPlan> sameView = null)
        {
            //Again, as the user may have moved the camera since the view was set up
            ViewStates.MoveWorkingFrameOutOfShot();
            using (var capture = ViewerCapture.Take(region: screenshot.Setup.CaptureRegion(TxApplication.ViewersManager.GraphicViewer), trimRegion: screenshot.Setup.TrimCaptureRegion))
            {
                screenshot.SetImage(capture);
                foreach (var other in sameView ?? Enumerable.Empty<ScreenshotPlan>())
                {
                    other.SetImage(capture);
                    other.Status += $", along with {screenshot.TabHeader}";
                }
            }
        }

        /// <summary> Captures the graphic viewer as it is now, and saves the camera so Take all screenshots captures from the same place </summary>
        public void CaptureAndSaveCamera(ScreenshotPlan screenshot)
        {
            var camera = CameraState.Read(TxApplication.ViewersManager.GraphicViewer);
            Capture(screenshot);
            screenshot.SavedCamera = camera;
            screenshot.Status += ", camera saved";
        }

        public void ReturnToDocumentView()
        {
            ViewStates.ActiveView = null;
        }

        /// <summary> Sets up and captures every screenshot of the included slides, then returns to the document view </summary>
        public async Task CaptureAllAsync(IProgress<string> progress)
        {
            var screenshots = Slides.Where(x => x.Include).SelectMany(x => x.Screenshots).ToList();
            //Captured along with the screenshot of the same view, unless either was manually adjusted, so the view is only set up once
            var shared = screenshots.Where(x => x.SameViewAs != null && screenshots.Contains(x.SameViewAs) && x.SavedCamera == null && x.SameViewAs.SavedCamera == null).ToList();
            var taken = screenshots.Except(shared).ToList();
            try
            {
                for (int i = 0; i < taken.Count; i++)
                {
                    var sameView = shared.Where(x => x.SameViewAs == taken[i]).ToList();
                    progress?.Report($"Capturing {taken[i].TabHeader} ({i + 1} of {taken.Count})");
                    await Dispatcher.Yield(DispatcherPriority.Background); //Lets the progress text show before Process Simulate is busy again
                    try
                    {
                        SetUpView(taken[i]);
                        if (taken[i].SavedCamera is CameraState camera)
                        {
                            camera.Apply(TxApplication.ViewersManager.GraphicViewer);
                            Capture(taken[i]);
                            taken[i].Status += ", from the saved camera";
                        }
                        else Capture(taken[i], sameView);
                    }
                    catch (Exception ex)
                    {
                        foreach (var screenshot in sameView.Prepend(taken[i])) screenshot.Status = $"Failed: {ex.Message}";
                    }
                }
            }
            finally
            {
                ReturnToDocumentView();
            }
            var failed = screenshots.Count(x => x.Png == null);
            progress?.Report(failed == 0 ? $"Captured {screenshots.Count} screenshots" : $"Captured {screenshots.Count - failed} of {screenshots.Count} screenshots, see the tabs for errors");
        }

        #endregion

        #region Export

        /// <summary> Screenshots of the included slides that haven't been taken, which export as placeholders </summary>
        public List<ScreenshotPlan> MissingScreenshots => Slides.Where(x => x.Include).SelectMany(x => x.Screenshots).Where(x => x.Png == null).ToList();

        /// <summary> Tabs shown in orange, of the whole document or an included slide, which export with their empty fields blank </summary>
        public List<IDocumentPlanTab> TabsNeedingInput => Tabs.Where(x => x.NeedsInput && (x.Slide == null || x.Slide.Include)).ToList();

        public void Export(string path)
        {
            using (var document = PptxDocument.CreateFromTemplate(path))
            {
                document.SetTitle($"Robot Data Sheet {MainData.RobotName}");
                document.FillHeader(HeaderTokens());
                foreach (var slide in Slides.Where(x => x.Include)) slide.Compose(document.AddSlide());
            }
        }

        /// <summary> Roughly how the slide will look in the exported document, under the header printed on every slide </summary>
        public SlidePreview Preview(SlidePlan slide)
        {
            var tokens = HeaderTokens();
            var header = new TextPreview(RdsSlideLayout.HeaderBand, Tabs.OfType<HeaderInfo>().FirstOrDefault(),
                $"{tokens["ROBOT_NAME"]}   {tokens["ROBOT_MODEL"]}",
                new[]
                {
                    $"DCS required: {tokens["DCS_REQUIRED"]}   DCS version: {tokens["DCS_VERSION"]}   Plant: {tokens["PLANT_NAME"]}   " +
                    $"Supplier: {tokens["SUPPLIER_NAME"]}, {tokens["SUPPLIER_CONTACT"]}, {tokens["SUPPLIER_PHONE"]}   " +
                    $"Revision {tokens["REVISION_NUMBER"]}, {tokens["REVISION_DATE"]}",
                },
                boxed: true);
            return new SlidePreview(slide, new SlidePreviewElement[] { header }.Concat(slide.PreviewElements()));
        }

        /// <summary> Values for the {TOKENS} in the template's header layout </summary>
        Dictionary<string, string> HeaderTokens()
        {
            return new Dictionary<string, string>
            {
                ["ROBOT_NAME"] = MainData.RobotName,
                ["ROBOT_MODEL"] = MainData.RobotModel,
                ["DCS_REQUIRED"] = DcsRequired ? "YES" : "NO",
                ["DCS_VERSION"] = DcsRequired ? MainData.DCSVersion : string.Empty, //Blank when DCS isn't used
                ["PLANT_NAME"] = MainData.PlantName,
                ["SUPPLIER_NAME"] = MainData.SupplierName,
                ["SUPPLIER_CONTACT"] = MainData.SupplierContact,
                ["SUPPLIER_PHONE"] = MainData.SupplierPhone,
                ["REVISION_DATE"] = MainData.RevisionDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                ["REVISION_NUMBER"] = MainData.RevisionNumber.ToString("D3"),
            };
        }

        #endregion
    }
}
