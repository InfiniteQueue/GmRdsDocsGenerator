using System;
using System.Linq;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using static GmRdsDocsGenerator.Models.CategoryRegistry;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    /// <summary>
    /// Top view of the main robot at its home pose, with its riser and the EOAT mounted on it, for the Robot Hard Stops slide.
    /// Looks down its base Z with its base X, J1's 0° direction, pointing up the screenshot as in the example documents.
    /// The hard stop lines are drawn over it from where the J1 axis appears
    /// </summary>
    internal class ViewSetupHardStops : ViewSetupBase
    {
        protected override void PerformSetup()
        {
            TxApplication.ActiveSelection.Clear();
            HideAll();
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var robotContainer = viewStateRegistry.Categories[ObjCategories.MainRobotContainers].FirstOrDefault() as ITxObjectCollection;
            var robot = robotContainer?.GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).FirstOrDefault() as TxRobot
                ?? throw new InvalidOperationException("No robot in the main robot container");

            //The arm then lies along J1's 0° line. A robot without a home pose is left as it is
            if (robot.PoseList.OfType<TxPose>().FirstOrDefault(x => string.Equals(x.Name, "home", StringComparison.OrdinalIgnoreCase)) is TxPose home)
            {
                robot.CurrentPose = home.PoseData;
            }

            var location = robot.AbsoluteLocation;
            var origin = location.Translation;
            viewer.SetCamera(new TxCamera(
                origin,                                                 //Reference point
                origin + location.RotateAndScale(new TxVector(0, 0, 3000)), //Position: above, along robot Z
                location.RotateAndScale(new TxVector(1, 0, 0))));       //Up vector: robot front at top of image

            DisplayCategories(ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger, ObjCategories.MainRisers);
            //Only the EOAT mounted on the robot, so tools left on stands don't widen the view
            var attached = SimObjectRetrieval.GetRobotAttachments(robotContainer).ToList();
            DisplayAll(viewStateRegistry.Categories[ObjCategories.MainEOAT].Concat(viewStateRegistry.Categories[ObjCategories.MainEOATToolChangers])
                .Where(x => attached.Contains(x)));
            foreach (var item in viewStateRegistry.Categories[ObjCategories.MainRobotContainers].OfType<ITxDisplayableObject>()) item.RestoreColor();
            RecolorCategories(ObjCategories.MainRobotToolChanger, ObjCategories.MainRisers, ObjCategories.MainEOAT, ObjCategories.MainEOATToolChangers);
            HideCables();

            HideUnwantedParts();
            ZoomToFitWithMargin(viewer);
            MoveRobotHome();
            FeatureLineShadedView();
        }

        protected override void Cleanup()
        {
            TxApplication.CommandsManager.ExecuteCommand("GraphicViewer.ShadedMode");
        }
    }
}
