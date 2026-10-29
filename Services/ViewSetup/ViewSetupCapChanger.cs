using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using static GmRdsDocsGenerator.Models.CategoryRegistry;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    /// <summary>
    /// The main robot at its home pose with its riser, the EOAT mounted on it and its cap changer, for the Cap Changer Setup slide.
    /// The view and the screenshot are framed on the riser and the cap changer, so the rest of the robot is cut off at the edges as in the example documents
    /// </summary>
    internal abstract class ViewSetupCapChangerBase : ViewSetupBase
    {
        /// <summary> Gap around the riser and cap changer, as a fraction of the screenshot's height (top and bottom) or width (sides) </summary>
        const double FrameBorder = 0.04;

        /// <summary> Kept from the setup so the screenshot can be cropped to them </summary>
        List<ITxObject> framed = new List<ITxObject>();
        TxVector frameOrigin;

        protected override void PerformSetup()
        {
            TxApplication.ActiveSelection.Clear();
            HideAll();
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var robotContainer = viewStateRegistry.Categories[ObjCategories.MainRobotContainers].FirstOrDefault() as ITxObjectCollection;
            var robot = robotContainer?.GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).FirstOrDefault() as TxRobot
                ?? throw new InvalidOperationException("No robot in the main robot container");

            //A robot without a home pose is left as it is
            if (robot.PoseList.OfType<TxPose>().FirstOrDefault(x => string.Equals(x.Name, "home", StringComparison.OrdinalIgnoreCase)) is TxPose home)
            {
                robot.CurrentPose = home.PoseData;
            }

            var location = robot.AbsoluteLocation;
            frameOrigin = location.Translation;
            OrientCamera(viewer, location);

            DisplayCategories(ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger, ObjCategories.MainRisers, ObjCategories.MainCapChanger);
            //Only the EOAT mounted on the robot, so tools left on stands aren't shown
            var attached = SimObjectRetrieval.GetRobotAttachments(robotContainer).ToList();
            DisplayAll(viewStateRegistry.Categories[ObjCategories.MainEOAT].Concat(viewStateRegistry.Categories[ObjCategories.MainEOATToolChangers])
                .Where(x => attached.Contains(x)));
            //The cap changer is inside the container, so it's shown in its own colours too
            foreach (var item in viewStateRegistry.Categories[ObjCategories.MainRobotContainers].OfType<ITxDisplayableObject>()) item.RestoreColor();
            RecolorCategories(ObjCategories.MainRobotToolChanger, ObjCategories.MainRisers, ObjCategories.MainEOAT, ObjCategories.MainEOATToolChangers);
            HideCables();
            HideUnwantedParts();

            framed = viewStateRegistry.Categories[ObjCategories.MainRisers].Where(x => SimObjectRetrieval.StepUpParents(x).Contains(robotContainer))
                .Concat(viewStateRegistry.Categories[ObjCategories.MainCapChanger])
                .ToList();
            if (FramedReach() is Func<TxVector, double> reach) ZoomToFitShape(viewer, frameOrigin, reach, FrameBorder);
            else ZoomToFitWithMargin(viewer);
            MoveRobotHome();
            FeatureLineShadedView();
        }

        /// <summary> Points the camera at the robot, given its base location </summary>
        protected abstract void OrientCamera(TxGraphicViewer viewer, TxTransformation robotLocation);

        /// <summary> Crops to the riser and cap changer plus FrameBorder, so camera adjustments made after the setup are followed </summary>
        public override RectangleF? CaptureRegion(TxGraphicViewer viewer)
        {
            if (!(FramedReach() is Func<TxVector, double> reach)) return null;
            var shape = ShapeOnScreen(viewer, frameOrigin, reach);
            //The border is a fraction of the screenshot's own size, so the riser and cap changer take up the rest of it
            var width = shape.Width / (float)(1 - 2 * FrameBorder);
            var height = shape.Height / (float)(1 - 2 * FrameBorder);
            return new RectangleF(shape.X - (width - shape.Width) / 2, shape.Y - (height - shape.Height) / 2, width, height);
        }

        /// <summary> How far the displayed riser and cap changer reach from the robot's base along a world direction, or null when neither is displayed </summary>
        Func<TxVector, double> FramedReach()
        {
            if (frameOrigin == null || framed.Count == 0) return null;
            double Reach(TxVector direction) => framed.Select(x => VisibleReach(x, frameOrigin, direction)).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max();
            return double.IsNaN(Reach(new TxVector(1, 0, 0))) ? null : (Func<TxVector, double>)Reach;
        }

        protected override void Cleanup()
        {
            TxApplication.CommandsManager.ExecuteCommand("GraphicViewer.ShadedMode");
        }
    }

    /// <summary> Looking down the robot's base Z, with its base X, the direction it points at its home pose, pointing down the screenshot </summary>
    internal class ViewSetupCapChangerPlan : ViewSetupCapChangerBase
    {
        protected override void OrientCamera(TxGraphicViewer viewer, TxTransformation robotLocation)
        {
            var origin = robotLocation.Translation;
            viewer.SetCamera(new TxCamera(
                origin,                                                         //Reference point
                origin + robotLocation.RotateAndScale(new TxVector(0, 0, 3000)), //Position: above, along robot Z
                robotLocation.RotateAndScale(new TxVector(-1, 0, 0))));          //Up vector: robot front at the bottom of the image
        }
    }

    /// <summary> Looking at the front of the robot, back along its base X, with its base Z up </summary>
    internal class ViewSetupCapChangerFront : ViewSetupCapChangerBase
    {
        protected override void OrientCamera(TxGraphicViewer viewer, TxTransformation robotLocation)
        {
            var origin = robotLocation.Translation;
            viewer.SetCamera(new TxCamera(
                origin,                                                         //Reference point
                origin + robotLocation.RotateAndScale(new TxVector(3000, 0, 0)), //Position: in front, along robot X
                robotLocation.RotateAndScale(new TxVector(0, 0, 1))));           //Up vector: robot Z
        }
    }
}
