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
    internal class ViewSetupCPCPlan : ViewSetupBase
    {
        public bool SyncPose { get; set; }

        protected override void PerformSetup()
        {
            TxApplication.ActiveSelection.Clear();
            HideAll();
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var robotContainer = viewStateRegistry.Categories[Models.CategoryRegistry.ObjCategories.MainRobotContainers].FirstOrDefault();
            var robot = ((ITxObjectCollection)robotContainer).GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).FirstOrDefault() as TxRobot;

            var robotPose = (TxPose)robot.PoseList.FirstOrDefault(x => x.Name.ToLower() == (SyncPose ? "home" : "start"));
            robot.CurrentPose = robotPose.PoseData;

            LookDownWithWorldYUp(viewer, robot.AbsoluteLocation.Translation);

            //Elevated zones would cover the zones below them from above, so they're left out, and shown on the DCS SafeZones (Elevated) slide instead
            var elevated = CpcZoneLevels.FindElevated(AllCpcZones());
            var allCPC = AllCpcZones().Except(elevated).ToList();

            DisplayAll(allCPC);
            foreach (var item in allCPC.OfType<ITxDisplayableObject>()) item.DisplayMode = TxDisplayMode.Shaded;

            DisplayCategories(ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger, ObjCategories.MainDcs);

            //Todo: Examine why the cpc zones get converted to wireframes
            //foreach (var item in allCPC) ((ITxDisplayableObject)item).DisplayMode = TxDisplayMode.Shaded;

            HideUnwantedParts();
            if (SyncPose) MoveRobotHome(); else MoveRobotStart();
            ZoomToFitWithMargin(viewer);

            var graphicViewer = TxApplication.ViewersManager.GraphicViewer;
            if (graphicViewer.CameraDistance < 20000) graphicViewer.CameraDistance = 20000;

            DisplayCategories(ObjCategories.Tooling, ObjCategories.OtherRobotsContainers, ObjCategories.Fencing, ObjCategories.OtherRobotProduct);

            //foreach (var item in viewStateRegistry.Categories[ObjCategories.MainRobotContainers]) ((ITxDisplayableObject)item).RestoreColor();
            RecolorCategories(ObjCategories.CPCRestrictedZones, ObjCategories.CPCRestrictedZonesCSC, ObjCategories.CPCSharedZones, ObjCategories.CPCSharedZonesCSC,
                ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger, ObjCategories.MainDcs, ObjCategories.Tooling,
                ObjCategories.OtherRobotsContainers, ObjCategories.OtherTxRobots, ObjCategories.Fencing, ObjCategories.MainRisers, ObjCategories.OtherRisers, ObjCategories.MainEOAT, ObjCategories.OtherEOAT,
                ObjCategories.MainEOATToolChangers, ObjCategories.MainProduct, ObjCategories.OtherRobotProduct);
            ColourDisablingInputZones();


            HideCables();


            FeatureLineShadedView();

            foreach (var item in viewStateRegistry.Categories[ObjCategories.MainDcs].OfType<ITxDisplayableObject>())
            {
                item.Color = new TxColor(GMColours.Blue) { Transparency = 1 };
                item.Transparency = 1;
            }

            //Last, as displaying the DCS and its collections above displays them again
            BlankAll(elevated);
        }

        protected override void Cleanup()
        {
            var manager = TxApplication.CommandsManager;
            manager.ExecuteCommand("GraphicViewer.ShadedMode");
        }
    }
}
