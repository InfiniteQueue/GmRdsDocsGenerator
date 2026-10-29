using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GmRdsDocsGenerator.Constants;
using GmRdsDocsGenerator.Models;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using static GmRdsDocsGenerator.Models.CategoryRegistry;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    internal class ViewSetupRestrictedSpaceEnvelope : ViewSetupBase
    {
        protected override void PerformSetup()
        {
            TxApplication.ActiveSelection.Clear();
            HideAll();
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var robotContainer = viewStateRegistry.Categories[Models.CategoryRegistry.ObjCategories.MainRobotContainers].FirstOrDefault();
            var robot = ((ITxObjectCollection)robotContainer).GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).FirstOrDefault() as TxRobot;

            var homePose = (TxPose)robot.PoseList.FirstOrDefault(x => x.Name.ToLower() == "start");
            robot.CurrentPose = homePose.PoseData;

            OrientCameraTop(viewer, robot);

            DisplayAll(viewStateRegistry.Categories[ObjCategories.RestrictedVolume]);

            HideUnwantedParts();
            ZoomToFitWithMargin(viewer);

            DisplayCategories(ObjCategories.Tooling, ObjCategories.OtherRobotsContainers, ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot,
                ObjCategories.MainRobotToolChanger, ObjCategories.Fencing);

            RecolorCategories(ObjCategories.RestrictedVolume, ObjCategories.Tooling, ObjCategories.OtherRobotsContainers, ObjCategories.OtherTxRobots,
                ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger, ObjCategories.MainRisers, ObjCategories.OtherRisers, ObjCategories.MainEOAT, ObjCategories.OtherEOAT,
                ObjCategories.MainEOATToolChangers, ObjCategories.Fencing, ObjCategories.MainProduct, ObjCategories.OtherRobotProduct);
            foreach (var item in viewStateRegistry.Categories[ObjCategories.MainRobotContainers]) ((ITxDisplayableObject)item).RestoreColor();
            RecolorCategories(ObjCategories.MainEOAT, ObjCategories.OtherEOAT, ObjCategories.MainRisers, ObjCategories.OtherRisers);

            HideCables();

            MoveRobotStart();

            FeatureLineShadedView();

        }

        private void OrientCameraTop(TxGraphicViewer viewer, ITxObject robot)
        {
            var robotContainer = viewStateRegistry.Categories[Models.CategoryRegistry.ObjCategories.MainRobotContainers].FirstOrDefault();
            var robotOrientation = new TxTransformation(((ITxLocatableObject)robot).AbsoluteLocation);
            var origin = robotOrientation.Translation;
            viewer.SetCamera(new TxCamera(
                origin,                                                         //Reference point
                origin + robotOrientation.RotateAndScale(new TxVector(0, 0, 3000)), //Position: above, along robot Z
                robotOrientation.RotateAndScale(new TxVector(-1, 0, 0))));       //Up vector: robot front at bottom of image
        }

        protected override void Cleanup()
        {
            var manager = TxApplication.CommandsManager;
            manager.ExecuteCommand("GraphicViewer.ShadedMode");
        }
    }
}
