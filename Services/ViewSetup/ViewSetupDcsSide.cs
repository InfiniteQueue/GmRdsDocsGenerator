using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    internal class ViewSetupDcsSide : ViewSetupDCS
    {
        protected override void PerformSetup()
        {
            TxApplication.ActiveSelection.Clear();
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var robotContainer = viewStateRegistry.Categories[Models.CategoryRegistry.ObjCategories.MainRobotContainers].FirstOrDefault();
            var robot = ((ITxObjectCollection)robotContainer).GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).FirstOrDefault();
            var robotOrientation = new TxTransformation(((ITxLocatableObject)robot).AbsoluteLocation);
            var origin = robotOrientation.Translation;
            viewer.SetCamera(new TxCamera(
                origin,                                                            //Reference point
                origin + robotOrientation.RotateAndScale(new TxVector(0, -3000, 0)), //Position: robot's -Y side
                robotOrientation.RotateAndScale(new TxVector(0, 0, 1))));           //Up vector: robot Z
            BaseDcsSetup();
        }
    }
}
