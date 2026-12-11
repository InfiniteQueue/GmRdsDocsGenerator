using System;
using System.Collections.Generic;
using System.IO;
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
    internal class ViewSetupCPCAngledIso : ViewSetupBase
    {
        public int ClockwiseTurns { get; set; }

        /// <summary> Shows only the elevated CPC zones, see CpcZoneLevels, for the DCS SafeZones (Elevated) slide. Otherwise every CPC zone is shown </summary>
        public bool OnlyElevatedZones { get; set; }

        protected override void PerformSetup()
        {
            TxApplication.ActiveSelection.Clear();
            HideAll();
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var robotContainer = viewStateRegistry.Categories[Models.CategoryRegistry.ObjCategories.MainRobotContainers].FirstOrDefault();
            var robot = ((ITxObjectCollection)robotContainer).GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).FirstOrDefault() as TxRobot;

            var homePose = (TxPose)robot.PoseList.FirstOrDefault(x => x.Name.ToLower() == "start");
            robot.CurrentPose = homePose.PoseData;

            OrientCameraIso(viewer, robot);

            var allCPC = AllCpcZones();
            //The zones left out, hidden again at the end as displaying the DCS and its collections displays them
            var hiddenCPC = new List<ITxObject>();
            if (OnlyElevatedZones)
            {
                var elevated = CpcZoneLevels.FindElevated(allCPC);
                hiddenCPC = allCPC.Except(elevated).ToList();
                allCPC = elevated;
            }

            DisplayAll(allCPC);
            foreach (var item in allCPC.OfType<ITxDisplayableObject>()) item.DisplayMode = TxDisplayMode.Shaded;

            DisplayCategories(ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger, ObjCategories.MainDcs);

            //Todo: Examine why the cpc zones get converted to wireframes
            //foreach (var item in allCPC) ((ITxDisplayableObject)item).DisplayMode = TxDisplayMode.Shaded;

            HideUnwantedParts();
            MoveRobotStart();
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

            BlankAll(hiddenCPC);
        }

        private void OrientCameraIso(TxGraphicViewer viewer, ITxObject robot)
        {
            //++, +-, --, -+, looping for X and Y respectively
            var xMult = Math.Pow(-1, (ClockwiseTurns + 1)/2); //Integer division
            var yMult = Math.Pow(-1, ClockwiseTurns / 2);

            var robotContainer = viewStateRegistry.Categories[Models.CategoryRegistry.ObjCategories.MainRobotContainers].FirstOrDefault();
            var robotOrientation = new TxTransformation(((ITxLocatableObject)robot).AbsoluteLocation);
            var origin = robotOrientation.Translation;
            var forwardVector = robotOrientation.RotateAndScale(new TxVector(-1 * xMult, -1 * yMult, -1) / Math.Sqrt(3));
            var upVector = robotOrientation.RotateAndScale(new TxVector(-1 * xMult, -1 * yMult, 2) / Math.Sqrt(6)); // robot Z projected perpendicular to forward
            SnapToWorldIsometric(ref forwardVector, ref upVector);
            viewer.SetCamera(new TxCamera(
                origin,                          //Reference point
                origin - forwardVector * 3000,   //Position
                upVector));                       //Up vector
        }

        /// <summary>
        /// Turns the view to the nearest isometric view of the world axes: forward along one of the eight (±1, ±1, ±1) diagonals, with world Z upright on screen.
        /// The diagonal is the one nearest in azimuth, keeping whether the view looks down or up. A robot turned 45° from the world axes looks exactly between two,
        /// so ties go anticlockwise, and each of the four turns still gets its own view
        /// </summary>
        static void SnapToWorldIsometric(ref TxVector forward, ref TxVector up)
        {
            const double quarterTurn = Math.PI / 2, tieBias = 1e-6;
            var azimuth = Math.Atan2(forward.Y, forward.X);
            var quadrant = Math.Floor((azimuth - quarterTurn / 2) / quarterTurn + 0.5 + tieBias);
            var snappedAzimuth = quarterTurn / 2 + quadrant * quarterTurn;
            var vertical = forward.Z > 0 ? 1 : -1;
            var snappedForward = new TxVector(Math.Cos(snappedAzimuth) * Math.Sqrt(2), Math.Sin(snappedAzimuth) * Math.Sqrt(2), vertical) / Math.Sqrt(3);

            //World Z projected perpendicular to forward, flipped if the robot's own up pointed the other way, e.g. for a robot hung from the ceiling
            var worldUp = new TxVector(0, 0, 1);
            var snappedUp = worldUp - snappedForward * TxVector.DotProduct(worldUp, snappedForward);
            snappedUp.Normalize();
            if (TxVector.DotProduct(snappedUp, up) < 0) snappedUp = snappedUp * -1;

            forward = snappedForward;
            up = snappedUp;
        }

        protected override void Cleanup()
        {
            var manager = TxApplication.CommandsManager;
            manager.ExecuteCommand("GraphicViewer.ShadedMode");
        }
    }
}
