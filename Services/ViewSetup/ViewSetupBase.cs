using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static GmRdsDocsGenerator.Statics.SnapshotStatics;
using GmRdsDocsGenerator.Models;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using System.Diagnostics;
using System.Drawing;
using GmRdsDocsGenerator.Services.DocumentGeneration;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    internal abstract class ViewSetupBase : IDisposable
    {
        protected ViewStateManager viewStateRegistry;
        protected ViewSetupBase() { }


        protected static void HideAll()
        {
            foreach(var item in TxApplication.ActiveDocument.PhysicalRoot.GetDirectDescendants(new TxNoTypeFilter()).OfType<ITxDisplayableObject>()
                .Concat(TxApplication.ActiveDocument.OperationRoot.GetDirectDescendants(new TxNoTypeFilter()).OfType<ITxDisplayableObject>()))
            {
                //Debug.WriteLine(item.Name);
                item.Blank();
            }
        }
        protected abstract void PerformSetup();
        protected abstract void Cleanup();
        public void Dispose()
        {
            Cleanup();
            foreach (var (device, pose) in previousPoses) device.CurrentPose = pose;
            previousPoses.Clear();
        }

        /// <summary> Poses of the devices this view moved, from before it moved them, put back when the view is left so other views show them as they were </summary>
        readonly List<(ITxDevice Device, TxPoseData Pose)> previousPoses = new List<(ITxDevice, TxPoseData)>();

        /// <summary> Moves the device to the pose until the view is left </summary>
        protected void SetPose(ITxDevice device, TxPoseData pose)
        {
            if (!previousPoses.Any(previous => Equals(previous.Device, device))) previousPoses.Add((device, new TxPoseData(device.CurrentPose)));
            device.CurrentPose = pose;
        }

        /// <summary> Puts the devices in the EOAT in their open pose, see EoatPoses.OpenPose, until the view is left. Devices without one are left as they are </summary>
        protected void OpenEoat(IEnumerable<ITxObject> eoat)
        {
            foreach (var device in eoat.SelectMany(EoatPoses.Devices).Distinct())
            {
                if (EoatPoses.OpenPose(device) is TxPose pose) SetPose(device, pose.PoseData);
            }
        }

        protected static void DisplayAll(IEnumerable<ITxObject> objects)
        {
            foreach (var dispObject in objects.OfType<ITxDisplayableObject>()) dispObject.Display();
        }
        protected static void BlankAll(IEnumerable<ITxObject> objects)
        {
            foreach (var dispObject in objects.OfType<ITxDisplayableObject>()) dispObject.Blank();
        }

        /// <summary> Every CPC zone: restricted and shared, CSC or not </summary>
        protected List<ITxObject> AllCpcZones() => viewStateRegistry.Categories[CategoryRegistry.ObjCategories.CPCRestrictedZones]
            .Concat(viewStateRegistry.Categories[CategoryRegistry.ObjCategories.CPCRestrictedZonesCSC])
            .Concat(viewStateRegistry.Categories[CategoryRegistry.ObjCategories.CPCSharedZones])
            .Concat(viewStateRegistry.Categories[CategoryRegistry.ObjCategories.CPCSharedZonesCSC])
            .ToList();



        /// <summary> Applies this view to the document. Called by ViewStateManager.ActiveView after the previous view is disposed </summary>
        public void Setup()
        {
            //First, so views that display the other robots frame them where they'll be captured
            MoveOtherRobotsToStart();
            PerformSetup();
            //Displaying a container displays everything inside it again, so this is repeated once the view's objects are all displayed
            HideUnwantedParts();
            ShowFrames();
        }

        /// <summary> Displays the frames this view shows, once every frame has been hidden by HideUnwantedParts. Most views show none </summary>
        protected virtual void ShowFrames() { }

        /// <summary>
        /// Hides what no view shows even though it's inside displayed objects: frames, the robots' internal DCS and oversized EOAT parts.
        /// Call after displaying the robots and EOAT and before zooming to fit, so they aren't framed
        /// </summary>
        protected void HideUnwantedParts()
        {
            BlankAll(TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(TxFrame))));
            BlankAll(TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(ITxPlcSensor))));
            BlankAll(viewStateRegistry.Categories[CategoryRegistry.ObjCategories.MainInternalDcs]);
            BlankAll(viewStateRegistry.Categories[CategoryRegistry.ObjCategories.OtherInternalDcs]);
            HideOversizedEoatParts();
        }

        /// <summary> Largest size in mm, along any world axis, of a displayed EOAT part before it's taken to be stray geometry and hidden </summary>
        const double MaxEoatPartSize = 3000;

        /// <summary>
        /// Hides the lowest-level parts of the displayed EOAT whose displayed geometry is over MaxEoatPartSize along any axis, as stray geometry
        /// far from the tool would make it tiny once zoomed to fit. Measures only what's displayed, as CalculateBoundingBox can be far larger than the part,
        /// e.g. hundreds of metres for a small annotation group
        /// </summary>
        void HideOversizedEoatParts()
        {
            var displayedEoat = viewStateRegistry.Categories[CategoryRegistry.ObjCategories.MainEOAT]
                .Concat(viewStateRegistry.Categories[CategoryRegistry.ObjCategories.OtherEOAT]).OfType<ITxDisplayableObject>()
                .Where(x => x.Visibility == TxDisplayableObjectVisibility.All || x.Visibility == TxDisplayableObjectVisibility.Partial);
            foreach (var eoat in displayedEoat)
            {
                foreach (var part in Children(eoat).SelectMany(LowestLevelParts))
                {
                    if (!(part is ITxDisplayableObject displayable)) continue;
                    var box = new TxBoundingBoxCalculator(new TxObjectList { part }).CalculateVisibleObjectsBoundingBox();
                    //A part with nothing displayed has an empty box, whose infinite bounds fail the comparison
                    var size = box.Higher - box.Lower;
                    if (size.X > MaxEoatPartSize || size.Y > MaxEoatPartSize || size.Z > MaxEoatPartSize)
                    {
                        Debug.WriteLine($"Hiding {part.Name} of {eoat.Name}: {size.X:F0} x {size.Y:F0} x {size.Z:F0} mm");
                        displayable.Blank();
                    }
                }
            }
        }

        static List<ITxObject> Children(ITxObject obj) =>
            (obj as ITxObjectCollection)?.GetDirectDescendants(new TxNoTypeFilter()).OfType<ITxObject>().ToList() ?? new List<ITxObject>();

        /// <summary> The object if it has no children, otherwise its descendants without any, e.g. geometry, annotation groups and components whose insides aren't listed </summary>
        static IEnumerable<ITxObject> LowestLevelParts(ITxObject obj)
        {
            var children = Children(obj);
            return children.Count == 0 ? new[] { obj } : children.SelectMany(LowestLevelParts);
        }

        //Generics are used here to allow the static function NewSetup to return a correctly typed instance of the overriding subclass
        /// <summary> Creates the view without applying it; call Setup, or assign it to ViewStateManager.ActiveView, to apply it </summary>
        public static T NewSetup<T>(ViewStateManager viewStateRegistry) where T : ViewSetupBase, new()
        {
            var newObject = new T();

            newObject.viewStateRegistry = viewStateRegistry;

            return newObject;
        }
        protected void RecolorCategory(CategoryRegistry.ObjCategories category)
        {
            viewStateRegistry.Categories.ApplyCategoryColor(category);
        }

        /// <summary>
        /// Gives the categories' objects their category colours, as previous views may have changed them.
        /// Objects inside others are coloured after them, so they keep their own category's colour
        /// </summary>
        protected void RecolorCategories(params CategoryRegistry.ObjCategories[] categories)
        {
            viewStateRegistry.Categories.ApplyCategoryColors(categories);
        }

        /// <summary>
        /// Colours the CPC zones with a disabling input GM green, in place of their category colour, see CpcZoneDetection.DisablingInputZoneNumbers.
        /// Call after recolouring the CPC categories, which would give them their category colour again
        /// </summary>
        protected void ColourDisablingInputZones()
        {
            var robot = viewStateRegistry.Categories[CategoryRegistry.ObjCategories.MainTxRobot].OfType<ITxRobot>().FirstOrDefault();
            foreach (var zone in CpcZoneDetection.DisablingInputZones(robot, AllCpcZones()).OfType<ITxDisplayableObject>())
            {
                //As transparent as the CPC category colours
                zone.Color = new TxColor(Constants.GMColours.Green) { Transparency = 0.2 };
            }
        }

        /// <summary> Displays every object in the categories </summary>
        protected void DisplayCategories(params CategoryRegistry.ObjCategories[] categories)
        {
            foreach (var category in categories) DisplayAll(viewStateRegistry.Categories[category]);
        }

        /// <summary>
        /// The main robot's EOAT to show: the given one, or every one categorised as the main robot's EOAT when it's null.
        /// Taken from the categories rather than what's attached to the robot, so objects the user assigned are shown and framed
        /// </summary>
        protected List<ITxObject> ShownEoat(ITxObject eoat) =>
            eoat != null ? new List<ITxObject> { eoat } : viewStateRegistry.Categories.Entries(CategoryRegistry.ObjCategories.MainEOAT);

        /// <summary> What to display of the EOAT ShownEoat gives: each one, or only its ticked parts when some were unticked in the category editor </summary>
        protected List<ITxObject> ShownEoatParts(ITxObject eoat) =>
            ShownEoat(eoat).SelectMany(x => viewStateRegistry.Categories.Members(CategoryRegistry.ObjCategories.MainEOAT, x)).Distinct().ToList();

        /// <summary> The products assigned to the EOAT ShownEoat gives, see CategoryRegistry.ProductOf </summary>
        protected List<ITxObject> ShownEoatProducts(ITxObject eoat) =>
            ShownEoat(eoat).Select(viewStateRegistry.Categories.ProductOf).Where(x => x != null).Distinct().ToList();

        /// <summary>
        /// The main robot's EOAT to hide, as EOAT inside the robot container are displayed along with it: the others and their products when only the given one is shown,
        /// and the parts of the shown ones that were unticked in the category editor
        /// </summary>
        protected List<ITxObject> OtherEoat(ITxObject eoat)
        {
            var categories = viewStateRegistry.Categories;
            var others = eoat == null ? new List<ITxObject>() : categories.Entries(CategoryRegistry.ObjCategories.MainEOAT).Where(x => !Equals(x, eoat)).ToList();
            var shownProducts = ShownEoatProducts(eoat);
            var otherProducts = others.Select(categories.ProductOf).Where(x => x != null && !shownProducts.Contains(x));
            return others.Concat(otherProducts).Concat(ShownEoat(eoat).SelectMany(x => categories.UntickedParts(CategoryRegistry.ObjCategories.MainEOAT, x))).ToList();
        }

        /// <summary> Gap left between the displayed objects and the edges of the view, as a fraction of its height (top and bottom) or width (sides) </summary>
        const double ZoomMargin = 0.04;

        /// <summary>
        /// ZoomToFit frames the bounding sphere of the displayed objects, which leaves a border that depends on their shape and the view direction.
        /// This measures where the objects actually appear after zooming to fit, then centres them and zooms so the tightest border is ZoomMargin
        /// </summary>
        protected static void ZoomToFitWithMargin(TxGraphicViewer viewer)
        {
            viewer.ZoomToFit();
            if (!(ViewerCapture.MeasureContent() is RectangleF content)) return;

            //Pan so the content's centre moves to the centre of the view. How far a world step moves on screen is found by projecting it,
            //so this doesn't rely on the camera's handedness or projection
            var viewport = ViewerCapture.ViewportSize();
            var camera = viewer.CurrentCamera;
            CameraAxes(camera, out _, out var right, out var up);

            var step = viewer.ViewRectangle.Height > 0 ? viewer.ViewRectangle.Height / 4 : 1000;
            var centre = viewer.PointScreenCoordinates(camera.ReferencePoint);
            var rightOnScreen = viewer.PointScreenCoordinates(camera.ReferencePoint + right * step) - centre;
            var upOnScreen = viewer.PointScreenCoordinates(camera.ReferencePoint + up * step) - centre;
            double dx = (content.X + content.Width / 2 - 0.5) * viewport.Width, dy = (content.Y + content.Height / 2 - 0.5) * viewport.Height;
            var determinant = rightOnScreen.X * upOnScreen.Y - rightOnScreen.Y * upOnScreen.X;
            if (Math.Abs(determinant) > 1e-9)
            {
                var alongRight = (dx * upOnScreen.Y - dy * upOnScreen.X) / determinant;
                var alongUp = (rightOnScreen.X * dy - rightOnScreen.Y * dx) / determinant;
                var offset = right * (alongRight * step) + up * (alongUp * step);
                viewer.SetCamera(new TxCamera(camera.ReferencePoint + offset, camera.Position + offset, camera.UpVector));
            }

            var zoom = (1 - 2 * ZoomMargin) / Math.Max(content.Width, content.Height);
            viewer.CameraDistance /= zoom;
            TxApplication.RefreshDisplay();
        }

        /// <summary>
        /// Centres the view on a shape described by how far it reaches in each direction, e.g. the space something can move through,
        /// and zooms so it just fits with the given margin
        /// </summary>
        /// <param name="reach"> How far the shape reaches from origin along a world direction </param>
        /// <param name="margin"> Gap to leave as a fraction of the view's width or height, like ZoomMargin </param>
        protected static void ZoomToFitShape(TxGraphicViewer viewer, TxVector origin, Func<TxVector, double> reach, double margin)
        {
            var view = viewer.ViewRectangle;
            if (view.Width <= 0 || view.Height <= 0) return;

            var camera = viewer.CurrentCamera;
            CameraAxes(camera, out _, out var right, out var up);
            double rightReach = reach(right), leftReach = reach(-right), upReach = reach(up), downReach = reach(-up);
            var zoom = Math.Max((leftReach + rightReach) / view.Width, (downReach + upReach) / view.Height) / (1 - 2 * margin);
            if (zoom <= 0) return;

            var centre = origin + right * ((rightReach - leftReach) / 2) + up * ((upReach - downReach) / 2);
            var toReference = camera.ReferencePoint - camera.Position;
            viewer.SetCamera(new TxCamera(centre, centre - toReference, camera.UpVector));
            viewer.CameraDistance *= zoom;
            TxApplication.RefreshDisplay();
        }

        /// <summary> Where a shape described by how far it reaches in each direction appears in the view, as fractions of the viewer's width and height </summary>
        protected static RectangleF ShapeOnScreen(TxGraphicViewer viewer, TxVector origin, Func<TxVector, double> reach)
        {
            CameraAxes(viewer.CurrentCamera, out _, out var right, out var up);
            var viewport = ViewerCapture.ViewportSize();
            var leftEdge = viewer.PointScreenCoordinates(origin - right * reach(-right)).X / viewport.Width;
            var rightEdge = viewer.PointScreenCoordinates(origin + right * reach(right)).X / viewport.Width;
            var topEdge = viewer.PointScreenCoordinates(origin + up * reach(up)).Y / viewport.Height;
            var bottomEdge = viewer.PointScreenCoordinates(origin - up * reach(-up)).Y / viewport.Height;
            return RectangleF.FromLTRB((float)Math.Min(leftEdge, rightEdge), (float)Math.Min(topEdge, bottomEdge),
                (float)Math.Max(leftEdge, rightEdge), (float)Math.Max(topEdge, bottomEdge));
        }

        /// <summary>
        /// Part of the view the screenshot is cropped to, as fractions of the viewer's width and height, or null to keep everything displayed.
        /// Worked out when the screenshot is taken, so it follows any adjustments made to the camera after the setup
        /// </summary>
        public virtual RectangleF? CaptureRegion(TxGraphicViewer viewer) => null;

        /// <summary> Whether the transparent space CaptureRegion leaves around the content is trimmed from the screenshot </summary>
        public virtual bool TrimCaptureRegion => false;

        /// <summary>
        /// How far the displayed geometry of an object reaches from origin along a direction, or NaN if none of it is displayed.
        /// Uses the tight box around the geometry, as CalculateBoundingBox can be far larger than the object, e.g. for kinematic devices
        /// </summary>
        protected static double VisibleReach(ITxObject obj, TxVector origin, TxVector direction)
        {
            var x = new TxVector(direction.X, direction.Y, direction.Z);
            x.Normalize();
            var y = TxVector.CrossProduct(Math.Abs(x.Z) < 0.9 ? new TxVector(0, 0, 1) : new TxVector(1, 0, 0), x);
            y.Normalize();
            var z = TxVector.CrossProduct(x, y);
            var frame = new TxTransformation();
            for (int row = 0; row < 3; row++)
            {
                frame[row, 0] = row == 0 ? x.X : row == 1 ? x.Y : x.Z;
                frame[row, 1] = row == 0 ? y.X : row == 1 ? y.Y : y.Z;
                frame[row, 2] = row == 0 ? z.X : row == 1 ? z.Y : z.Z;
            }
            frame[0, 3] = origin.X; frame[1, 3] = origin.Y; frame[2, 3] = origin.Z;

            //The corners of the tight rectangle in the frame's XY plane, as world points, so their reach along the frame's X axis is the reach along direction
            var calculator = new TxBoundingBoxCalculator(new TxObjectList { obj }) { Orientation = frame };
            var corners = calculator.CalculateVisibleMinimalPlaneBoundingBoxVertices()?.OfType<TxVector>().ToList();
            return corners == null || corners.Count == 0 ? double.NaN : corners.Max(corner => TxVector.DotProduct(corner - origin, x));
        }

        /// <summary>
        /// Looks straight down world Z at the point, with world Y pointing up the image and so world X to the right, as the top and plan views do.
        /// Taken from the world rather than the robot's base, so these views are the same way round whichever way the robot faces.
        /// The Robot Hard Stops view doesn't use it, as it keeps J1's 0° direction pointing up the screenshot as in the example documents
        /// </summary>
        protected static void LookDownWithWorldYUp(TxGraphicViewer viewer, TxVector target)
        {
            viewer.SetCamera(new TxCamera(target, target + new TxVector(0, 0, 3000), new TxVector(0, 1, 0)));
        }

        /// <summary> Unit vectors along the view direction and the screen's right and up directions </summary>
        static void CameraAxes(TxCamera camera, out TxVector forward, out TxVector right, out TxVector up)
        {
            forward = camera.ReferencePoint - camera.Position;
            forward.Normalize();
            up = camera.UpVector - forward * TxVector.DotProduct(camera.UpVector, forward);
            up.Normalize();
            right = TxVector.CrossProduct(forward, up);
        }

        protected void HideCables()
        {
            foreach (var item in TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(TxCable))).OfType<TxCable>())
            {
                item.Blank();
            }
        }

        protected void FeatureLineShadedView()
        {
            var manager = TxApplication.CommandsManager;
            manager.ExecuteCommand("GraphicViewer.FLShadedView");
        }

        /// <summary> Moves the main robot to its home pose. The other robots are always at their start pose, see MoveOtherRobotsToStart </summary>
        protected void MoveRobotHome()
        {
            var robot = viewStateRegistry.Categories[CategoryRegistry.ObjCategories.MainTxRobot].FirstOrDefault() as TxRobot;
            MoveRobotToPose(robot, "home");
        }

        /// <summary> Moves the main robot to its start pose. The other robots are always at their start pose, see MoveOtherRobotsToStart </summary>
        protected void MoveRobotStart()
        {
            var robot = viewStateRegistry.Categories[CategoryRegistry.ObjCategories.MainTxRobot].FirstOrDefault() as TxRobot;
            MoveRobotToPose(robot, "start");
        }

        /// <summary>
        /// Moves every robot categorised as another robot to its start pose, never its home pose, until the view is left, whether or not the view displays it.
        /// Called for every view before it's set up. Robots without a start pose are left as they are
        /// </summary>
        void MoveOtherRobotsToStart()
        {
            var mainRobot = viewStateRegistry.Categories[CategoryRegistry.ObjCategories.MainTxRobot].FirstOrDefault();
            foreach (var robot in viewStateRegistry.Categories[CategoryRegistry.ObjCategories.OtherTxRobots].OfType<TxRobot>().Where(x => !Equals(x, mainRobot)))
            {
                if (FindPose(robot, "start") is TxPose start) SetPose(robot, start.PoseData);
            }
        }

        private void MoveRobotToPose(TxRobot robot, string poseName)
        {
            if (FindPose(robot, poseName) is TxPose foundPose) robot.CurrentPose = foundPose.PoseData;
        }

        /// <summary> The robot's pose with this name, ignoring case, or null if it has none </summary>
        static TxPose FindPose(TxRobot robot, string poseName) =>
            robot?.PoseList.OfType<TxPose>().FirstOrDefault(x => string.Equals(x.Name, poseName, StringComparison.OrdinalIgnoreCase));

    }

}
