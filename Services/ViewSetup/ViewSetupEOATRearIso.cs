using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using static GmRdsDocsGenerator.Models.CategoryRegistry;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    internal class ViewSetupEOATRearIso : ViewSetupBase
    {
        /// <summary> The only one of the main robot's EOAT to display, or null to display all of them </summary>
        public ITxObject Eoat { get; set; }

        protected override void PerformSetup()
        {
            TxApplication.ActiveSelection.Clear();
            HideAll();

            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var robotContainer = viewStateRegistry.Categories[Models.CategoryRegistry.ObjCategories.MainRobotContainers].FirstOrDefault();
            var robot = ((ITxObjectCollection)robotContainer).GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).FirstOrDefault();
            //Before framing, as the EOAT on the robot move with it, so framing them at another pose (e.g. the start pose left by the CPC views) puts them off the screenshot
            MoveRobotHome();
            OrientCameraRearIso(viewer, robot);

            var robotEquipment = viewStateRegistry.Categories[Models.CategoryRegistry.ObjCategories.MainRobotContainers].FirstOrDefault();

            var otherEoat = OtherEoat(Eoat);

            var mainEoatAttachmentDescendants = SimObjectRetrieval.GetAllAttachmentDescendants(Eoat as ITxLocatableObject);
            var panelDescendants = viewStateRegistry.Categories[ObjCategories.MainProduct].Where(x => mainEoatAttachmentDescendants.Contains(x));
            DisplayAll(panelDescendants);

            //Zoomed to fit below, so only the displayed EOAT and their toolchangers are framed
            //Before framing, so the EOAT fit in the screenshot when opened
            OpenEoat(ShownEoat(Eoat));
            DisplayAll(ShownEoatParts(Eoat));
            DisplayCategories(ObjCategories.MainEOATToolChangers);


            HideUnwantedParts();
            ZoomToFitWithMargin(viewer);

            var disp = (ITxDisplayableObject)robotEquipment;
            DisplayCategories(ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger);
            //EOAT inside the robot container are shown along with it, so hide the others again
            BlankAll(otherEoat);

            RecolorCategories(ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger,
                ObjCategories.MainRisers, ObjCategories.MainEOAT, ObjCategories.MainEOATToolChangers, ObjCategories.MainProduct);
            disp.RestoreColor();

            HideCables();

            RecolorCategory(ObjCategories.MainRisers);
            RecolorCategory(ObjCategories.MainEOAT);

            FeatureLineShadedView();
        }

        private static void OrientCameraRearIso(TxGraphicViewer viewer, ITxObject robot)
        {
            var robotOrientation = new TxTransformation(((ITxLocatableObject)robot).AbsoluteLocation);
            var origin = robotOrientation.Translation;
            var forwardVector = robotOrientation.RotateAndScale(new TxVector(1, -1, -1) / Math.Sqrt(3));
            var upVector = robotOrientation.RotateAndScale(new TxVector(1, -1, 2) / Math.Sqrt(6)); // robot Z projected perpendicular to forward
            viewer.SetCamera(new TxCamera(
                origin,                          //Reference point
                origin - forwardVector * 3000,   //Position
                upVector));                       //Up vector

        }

        protected override void Cleanup()
        {
            var manager = TxApplication.CommandsManager;
            manager.ExecuteCommand("GraphicViewer.ShadedMode");
        }
    }
}
