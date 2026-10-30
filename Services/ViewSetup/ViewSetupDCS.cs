using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GmRdsDocsGenerator.Constants;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using ObjCategories = GmRdsDocsGenerator.Models.CategoryRegistry.ObjCategories;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    internal class ViewSetupDCS : ViewSetupBase
    {

        protected void BaseDcsSetup()
        {
            HideAll();
            var graphicViewer = TxApplication.ViewersManager.GraphicViewer;

            var robot = ((ITxObjectCollection)viewStateRegistry.Categories[ObjCategories.MainRobotContainers].FirstOrDefault()).GetAllDescendants(new TxTypeFilter(typeof(TxRobot))).OfType<TxRobot>().FirstOrDefault();
            var homePose = (TxPose)robot.PoseList.FirstOrDefault(x => x.Name.ToLower() == "home");
            robot.CurrentPose = homePose.PoseData;
            ;

            //Measured, the first time, with everything hidden and the robot at home, so each EOAT is measured on its own and the same way each time
            previousEoatPoses = viewStateRegistry.EoatJointPositions.Apply();

            //Reframe on DCS objects

            var mainDcsObjects = viewStateRegistry.Categories[ObjCategories.MainDcs];

            Debug.WriteLine($"{mainDcsObjects.Count()} attached dcs objects found");
            foreach(var item in mainDcsObjects)
            {
                Debug.WriteLine(item.Name);
            }

            DisplayCategories(ObjCategories.MainDcs, ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger, ObjCategories.MainProduct);
            RecolorCategories(ObjCategories.MainDcs, ObjCategories.MainRobotContainers, ObjCategories.MainTxRobot, ObjCategories.MainRobotToolChanger,
                ObjCategories.MainProduct, ObjCategories.MainRisers, ObjCategories.MainEOAT, ObjCategories.MainEOATToolChangers);

            var robotContainer = viewStateRegistry.Categories[ObjCategories.MainRobotContainers].FirstOrDefault();

            ((ITxDisplayableObject)robotContainer).RestoreColor();

            foreach (var item in viewStateRegistry.Categories[ObjCategories.MainDcs].OfType<ITxDisplayableObject>())
            {
                item.Color = TxColor.TxColorWhite;
                item.Transparency = 0.24705882370471954;
            }

            HideUnwantedParts();
            ZoomToFitWithMargin(graphicViewer);

            //RestoreColor on the robot container above also reverts its riser and tool changer, so reapply their category colours
            //Only the main robot's riser is displayed, as part of its container; other robots' risers stay hidden
            foreach (var eoat in viewStateRegistry.Categories[ObjCategories.MainEOAT].OfType<ITxDisplayableObject>())
            {
                eoat.Color = Models.CategoryRegistry.CategoryColors[ObjCategories.MainEOAT];
            }
            foreach (var riser in viewStateRegistry.Categories[ObjCategories.MainRisers].OfType<ITxDisplayableObject>())
            {
                riser.Color = Models.CategoryRegistry.CategoryColors[ObjCategories.MainRisers];
            }
            foreach (var toolChanger in viewStateRegistry.Categories[ObjCategories.MainRobotToolChanger].OfType<ITxDisplayableObject>())
            {
                toolChanger.Color = Models.CategoryRegistry.CategoryColors[ObjCategories.MainRobotToolChanger];
            }

            var allRobotAttachments = Services.SimObjectRetrieval.GetRobotAttachments((ITxObjectCollection)robot);

            Debug.WriteLine("Attached robot EOAT found:");
            foreach(var item in allRobotAttachments)
            {
                Debug.WriteLine(item.Name);
            }

            foreach (var item in viewStateRegistry.Categories[ObjCategories.MainEOAT])
            {
                if (allRobotAttachments.Contains(item)) ((ITxDisplayableObject)item).Display();
            }

            SetupDCSDisplay();

            HideCables();

            FeatureLineShadedView();

            MoveRobotHome();

            BlankOverlappingDcs();
        }

        /// <summary> Poses of the EOAT devices before their joints were positioned, put back when the view is left so other views show them as they were </summary>
        List<(ITxDevice Device, TxPoseData Pose)> previousEoatPoses;

        protected override void Cleanup()
        {
            if (previousEoatPoses != null) EoatJointPositions.Restore(previousEoatPoses);
            var graphicViewer = TxApplication.ViewersManager.GraphicViewer;
            graphicViewer.ShowContours = false;

            var manager = TxApplication.CommandsManager;
            manager.ExecuteCommand("GraphicViewer.ShadedMode");

        }

        protected override void PerformSetup()
        {
            BaseDcsSetup();
        }

        private void SetupDCSDisplay()
        {
            var dcsObjects = viewStateRegistry.Categories[ObjCategories.MainDcs];

            foreach (var item in dcsObjects.OfType<ITxDisplayableObject>())
            {
                item.DisplayMode = TxDisplayMode.Wireframe;
                item.DisplayMode = TxDisplayMode.Shaded;
            }

        }

        private void BlankOverlappingDcs()
        {
            // select all DEVICES 

            TxObjectList device_list = TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(ITxDevice)));

            foreach (ITxDevice device_object in device_list)
            {
                // find all line_seg devices

                if (device_object.Name.Contains("line_seg"))
                {
                    // handle only lineseg that are visible

                    ITxDisplayableObject line_seg = device_object as ITxDisplayableObject;

                    string visible = "" + line_seg.Visibility;

                    if (visible == "Partial" | visible == "All")
                    {

                        line_seg.Display();

                        // find all device joints

                        TxObjectList lineseg_joints = device_object.AllJointsAfterCompilation;

                        foreach (TxJoint joint_name in lineseg_joints)
                        {
                            // find kinematic link

                            TxKinematicLink lineseg_links = joint_name.ChildLink;

                            // blank non used joint geometry

                            if (joint_name.CurrentValue == 0)
                            {

                                lineseg_links.Blank();
                            }
                        }
                    }
                }

            }


            TxApplication.RefreshDisplay();
        }
    }
}
