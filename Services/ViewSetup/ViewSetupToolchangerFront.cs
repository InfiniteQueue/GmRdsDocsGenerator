using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using static GmRdsDocsGenerator.Models.CategoryRegistry;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    internal class ViewSetupToolchangerFront : ViewSetupBase
    {
        //Dress pack brackets such as LSH3_M900_260_280_350_tennis_bracket_3250S rotate around the wrist and reach well past the toolchanger.
        //Their size scales roughly with the toolchanger's, so the space a bracket sweeps through is described by its profile around the
        //toolchanger's Z axis, relative to the toolchanger's body radius: how far it reaches from the axis at each position along it.
        //These points outline that profile. Measured on that bracket's main_bracket link (the swivel arm isn't included) against an
        //ATI-9121-310DM with a body radius of 145.9mm: a plate reaching 517mm from the axis, 25mm to 59mm behind the toolchanger's origin
        static readonly (double Radius, double Along)[] BracketProfile =
        {
            (0, -0.41), (3.55, -0.41), (3.55, -0.17), (0, -0.17),
        };

        /// <summary>
        /// Gap between the bracket's sweep and the edges of the screenshot, as a fraction of the screenshot's height (top and bottom)
        /// or width (sides), so there's still a gap when the bracket points straight at an edge
        /// </summary>
        const double BracketBorder = 0.05;

        /// <summary> Kept from the setup so the screenshot can be cropped to the space the bracket sweeps through </summary>
        ITxLocatableObject toolchanger;

        protected override void PerformSetup()
        {
            TxApplication.ActiveSelection.Clear();
            HideAll();
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var robotContainer = viewStateRegistry.Categories[Models.CategoryRegistry.ObjCategories.MainRobotContainers].FirstOrDefault();
            var robot = ((ITxObjectCollection)robotContainer).GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).FirstOrDefault() as TxRobot;

            var homePose = (TxPose)robot.PoseList.FirstOrDefault(x => x.Name.ToLower() == "home");
            robot.CurrentPose = homePose.PoseData;

            OrientCameraFront(viewer, robot);


            toolchanger = viewStateRegistry.Categories[ObjCategories.MainRobotToolChanger].FirstOrDefault() as ITxLocatableObject;
            ((ITxDisplayableObject)toolchanger).Display();
            ((ITxDisplayableObject)toolchanger).RestoreColor();

            HideUnwantedParts();
            ZoomToFitWithMargin(viewer);
            //The screenshot is cropped to the bracket's sweep and its border, so fill the view with them to get the most detail
            if (BracketReach(toolchanger) is Func<TxVector, double> reach) ZoomToFitShape(viewer, toolchanger.AbsoluteLocation.Translation, reach, BracketBorder);


            var disp = (ITxDisplayableObject)robotContainer;
            DisplayCategories(ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot);
            RecolorCategories(ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger, ObjCategories.MainRisers);
            //Also reverts the toolchanger inside it, which is shown in its own colours
            disp.RestoreColor();
            foreach (var eoat in viewStateRegistry.Categories[ObjCategories.MainEOAT]) ((ITxDisplayableObject)eoat).Blank();

            BlankAll(viewStateRegistry.Categories[ObjCategories.MainEOATToolChangers]);
            HideCables();


            RecolorCategory(ObjCategories.MainRisers);

            FeatureLineShadedView();

        }

        private static void OrientCameraFront(TxGraphicViewer viewer, ITxObject robot)
        {
            var robotOrientation = new TxTransformation(((ITxLocatableObject)robot).AbsoluteLocation);
            var origin = robotOrientation.Translation;
            var forwardVector = robotOrientation.RotateAndScale(new TxVector(-1, 0,0));
            var upVector = new TxVector(0,0,1); // robot Z projected perpendicular to forward
            viewer.SetCamera(new TxCamera(
                origin,                          //Reference point
                origin - forwardVector * 3000,   //Position
                upVector));                       //Up vector
        }

        /// <summary>
        /// Crops to the space a bracket rotating around the wrist sweeps through, so it's fully visible whatever its rotation,
        /// plus BracketBorder around it
        /// </summary>
        /// <summary> The region still crops off what's beyond the bracket's sweep, but the slide places the screenshot by its content, so the border is trimmed </summary>
        public override bool TrimCaptureRegion => true;

        public override RectangleF? CaptureRegion(TxGraphicViewer viewer)
        {
            if (toolchanger == null || !(BracketReach(toolchanger) is Func<TxVector, double> reach)) return null;
            var sweep = ShapeOnScreen(viewer, toolchanger.AbsoluteLocation.Translation, reach);
            //The border is a fraction of the screenshot's own size, so the sweep takes up the rest of it
            var width = sweep.Width / (float)(1 - 2 * BracketBorder);
            var height = sweep.Height / (float)(1 - 2 * BracketBorder);
            return new RectangleF(sweep.X - (width - sweep.Width) / 2, sweep.Y - (height - sweep.Height) / 2, width, height);
        }

        /// <summary>
        /// How far a bracket rotating around the toolchanger's Z axis can reach from the toolchanger's origin along a world direction,
        /// or null if the toolchanger's size can't be measured
        /// </summary>
        private static Func<TxVector, double> BracketReach(ITxLocatableObject toolchanger)
        {
            var bodyRadius = BodyRadius(toolchanger);
            if (!(bodyRadius > 0)) return null; //Also when it's NaN, as the toolchanger isn't displayed

            var axis = toolchanger.AbsoluteLocation.RotateAndScale(new TxVector(0, 0, 1));
            axis.Normalize();
            //Rotating a point around the axis takes it furthest along a direction when it's on the direction's side of the axis,
            //where it reaches its distance along the axis times the direction's axial part, plus its radius times the rest
            return direction =>
            {
                var along = TxVector.DotProduct(direction, axis);
                var across = Math.Sqrt(Math.Max(0, 1 - along * along));
                return BracketProfile.Max(point => (point.Radius * across + point.Along * along) * bodyRadius);
            };
        }

        /// <summary>
        /// Radius of the toolchanger's main body around its Z axis: the smallest reach from the axis along its X and Y axes,
        /// so modules sticking out of one side, which vary between models, are ignored
        /// </summary>
        private static double BodyRadius(ITxLocatableObject toolchanger)
        {
            var location = toolchanger.AbsoluteLocation;
            var origin = location.Translation;
            var xAxis = location.RotateAndScale(new TxVector(1, 0, 0));
            var yAxis = location.RotateAndScale(new TxVector(0, 1, 0));
            return new[] { xAxis, -xAxis, yAxis, -yAxis }.Min(direction => VisibleReach(toolchanger, origin, direction));
        }

        protected override void Cleanup()
        {
            var manager = TxApplication.CommandsManager;
            manager.ExecuteCommand("GraphicViewer.ShadedMode");
        }
    }
}
