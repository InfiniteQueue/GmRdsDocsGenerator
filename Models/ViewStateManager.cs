using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GmRdsDocsGenerator.Controls.DisplayControls;
using GmRdsDocsGenerator.Services;
using GmRdsDocsGenerator.Services.ViewSetup;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using ObjCategories = GmRdsDocsGenerator.Models.CategoryRegistry.ObjCategories;

namespace GmRdsDocsGenerator.Models
{
    internal class ViewStateManager
    {
        public TxSnapshot OriginalViewSnapshot { get; set; }

        public CategoryRegistry Categories { get; private set; }

        ViewSetupBase activeView;
        /// <summary>
        /// Disposes the previous view, then sets up the assigned one. Assign null to return to the document view.
        /// While a view is set up, the working frame is kept out of shot, and leaving the views gives back the working frame and view mode they replaced
        /// </summary>
        public ViewSetupBase ActiveView
        {
            get => activeView;
            set
            {
                var previous = activeView;
                previous?.Dispose();
                activeView = value;
                if (activeView != null)
                {
                    EnterViews();
                    activeView.Setup();
                    MoveWorkingFrameOutOfShot();
                }
                else if (previous != null)
                {
                    LoadDocumentView();
                    LeaveViews();
                }
            }
        }

        /// <summary>
        /// Disposes the active view without showing the document view, e.g. when the window closes, so the view's cleanup runs and the poses it set are put back,
        /// and gives back the working frame and view mode
        /// </summary>
        public void CloseActiveView()
        {
            activeView?.Dispose();
            activeView = null;
            LeaveViews();
        }

        #region Working frame and view mode

        /// <summary> The view mode commands the views switch between. Another mode can't be read, so it isn't given back </summary>
        static readonly string[] ViewModeCommands = { "GraphicViewer.FLShadedView", "GraphicViewer.ShadedMode" };

        /// <summary> How far in mm the working frame is moved from the camera, sideways and up, so it's out of shot. It can't be hidden </summary>
        const double WorkingFrameDistance = 1e7;

        bool inViews;
        TxTransformation workingFrameBeforeViews;
        string viewModeBeforeViews;

        /// <summary> Records the working frame and view mode when the first view is set up from the document view </summary>
        void EnterViews()
        {
            if (inViews) return;
            inViews = true;
            try
            {
                workingFrameBeforeViews = new TxTransformation(TxApplication.ActiveDocument.WorkingFrame);
                viewModeBeforeViews = ViewModeCommands.FirstOrDefault(TxApplication.CommandsManager.IsCommandChecked);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Recording the working frame and view mode failed: {ex.Message}");
            }
        }

        /// <summary> Gives back the working frame and view mode recorded by EnterViews </summary>
        void LeaveViews()
        {
            if (!inViews) return;
            inViews = false;
            try
            {
                if (workingFrameBeforeViews != null) TxApplication.ActiveDocument.WorkingFrame = workingFrameBeforeViews;
                if (viewModeBeforeViews != null) TxApplication.CommandsManager.ExecuteCommand(viewModeBeforeViews);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Giving back the working frame and view mode failed: {ex.Message}");
            }
            workingFrameBeforeViews = null;
            viewModeBeforeViews = null;
        }

        /// <summary>
        /// Moves the working frame far to the side of and above the camera, keeping its orientation, so it's out of shot whichever way the camera looks.
        /// Called once a view is set up and again just before each capture, as the camera may have been moved since. Does nothing outside the views
        /// </summary>
        public void MoveWorkingFrameOutOfShot()
        {
            if (!inViews) return;
            try
            {
                var camera = TxApplication.ViewersManager.GraphicViewer.CurrentCamera;
                var forward = camera.ReferencePoint - camera.Position;
                var right = TxVector.CrossProduct(forward, camera.UpVector);
                right.Normalize();
                var up = new TxVector(camera.UpVector);
                up.Normalize();
                var frame = new TxTransformation(TxApplication.ActiveDocument.WorkingFrame)
                {
                    Translation = camera.Position + right * WorkingFrameDistance + up * WorkingFrameDistance
                };
                TxApplication.ActiveDocument.WorkingFrame = frame;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Moving the working frame out of shot failed: {ex.Message}");
            }
        }

        #endregion

        public ViewStateManager() { }

        EoatJointPositions eoatJointPositions;
        /// <summary> The main EOAT the joint positions were found for </summary>
        List<ITxObject> eoatJointPositionsFor;
        /// <summary>
        /// Where the DCS views put the joints of the main EOAT. Found when first needed, and again only when the objects categorised as main EOAT change,
        /// as it measures every joint
        /// </summary>
        public EoatJointPositions EoatJointPositions
        {
            get
            {
                var mainEoat = Categories[ObjCategories.MainEOAT].ToList();
                if (eoatJointPositions == null || mainEoat.Count != eoatJointPositionsFor.Count || mainEoat.Except(eoatJointPositionsFor).Any())
                {
                    eoatJointPositions = EoatJointPositions.Find(Categories.Entries(ObjCategories.MainEOAT));
                    eoatJointPositionsFor = mainEoat;
                }
                return eoatJointPositions;
            }
        }

        public void GenerateDefaultDocumentViewState(SimObjectsModel mainObjects)
        {
            EnsureOriginalViewStateSet();

            Debug.WriteLine("Generating document view state");

            var objectLists = SimObjectScanLists.GenerateNew();

            Categories = new CategoryRegistry();
            robotProducts = mainObjects.Product.Cast<ITxObject>().ToList();
            AssignDefaultCategories(mainObjects, objectLists);
            SyncEoatProducts();
            ApplyDocumentDisplay();
        }

        /// <summary> The products found attached to the main robot, which the main EOAT's products are matched from </summary>
        List<ITxObject> robotProducts = new List<ITxObject>();

        /// <summary> Gives each main EOAT entry without a product the one EoatProductMatcher finds, and drops the products of entries that are gone, see CategoryRegistry.SyncEoatProducts </summary>
        void SyncEoatProducts()
        {
            Categories?.SyncEoatProducts((eoat, claimed) => EoatProductMatcher.Match(eoat, robotProducts, claimed));
        }

        /// <summary> Assigns the product to the main EOAT entry, so its slides show it, or leaves the entry without one when it's null </summary>
        public void SetEoatProduct(ITxObject eoat, ITxObject product)
        {
            Categories.SetEoatProduct(eoat, product);
            SyncEoatProducts();
        }

        /// <summary>
        /// Categories whose objects the document view never shows. A property rather than a static field, as hot reload doesn't run the initialisers
        /// of static fields it adds, which left a field null
        /// </summary>
        static ObjCategories[] AlwaysHidden => new[] { ObjCategories.MainInternalDcs, ObjCategories.OtherInternalDcs };

        /// <summary>
        /// Displays every categorised object, including any hidden in the study, then hides the operations, the frames and the robots' internal DCS,
        /// as displaying an object displays everything inside it
        /// </summary>
        void ApplyDocumentDisplay()
        {
            if (Categories != null)
            {
                foreach (var category in Enum.GetValues(typeof(ObjCategories)).Cast<ObjCategories>().Except(AlwaysHidden))
                {
                    foreach (var item in Categories[category].OfType<ITxDisplayableObject>()) item.Display();
                }
            }

            foreach (var item in TxApplication.ActiveDocument.OperationRoot.GetDirectDescendants(new TxTypeFilter(typeof(ITxDisplayableObject))).OfType<ITxDisplayableObject>()) item.Blank();

            foreach (var item in TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(TxFrame))))
            {
                ((ITxDisplayableObject)item).Blank();
            }

            if (Categories == null) return;
            foreach (var category in AlwaysHidden)
            {
                foreach (var item in Categories[category].OfType<ITxDisplayableObject>()) item.Blank();
            }
        }

        void AssignDefaultCategories(SimObjectsModel mainObjects, SimObjectScanLists objectLists)
        {

            var mainRobotContainer = SimObjectRetrieval.GetRobotContainer(mainObjects.Robot);
            Categories.AssignItems(mainObjects.DcsObjects.OfType<ITxDisplayableObject>(), ObjCategories.MainDcs);
            Categories.AssignItem((ITxDisplayableObject)mainRobotContainer, ObjCategories.MainRobotContainers);
            Categories.AssignItem((ITxDisplayableObject)mainObjects.Robot, ObjCategories.MainTxRobot);
            Categories.AssignItems(objectLists.AllTxRobots.Where(x => x != mainObjects.Robot).OfType<ITxDisplayableObject>(), ObjCategories.OtherTxRobots);
            Categories.AssignItems(objectLists.AllRobotContainers.OfType<ITxDisplayableObject>().Where(x => x != mainRobotContainer), ObjCategories.OtherRobotsContainers);
            //The main robot's are assigned after everyone's, moving them from the other robots' categories
            Categories.AssignItems(objectLists.AllEOAT.OfType<ITxDisplayableObject>(), ObjCategories.OtherEOAT);
            Categories.AssignItems(mainObjects.EOAT.OfType<ITxDisplayableObject>(), ObjCategories.MainEOAT);
            //Risers sit inside robot containers, so they're assigned after them to override the container colour
            Categories.AssignItems(objectLists.AllRisers.OfType<ITxDisplayableObject>(), ObjCategories.OtherRisers);
            if (mainObjects.Riser is ITxDisplayableObject mainRiser) Categories.AssignItem(mainRiser, ObjCategories.MainRisers);
            Categories.AssignItems(objectLists.InbuiltRobotDCS.OfType<ITxDisplayableObject>(), ObjCategories.OtherInternalDcs);
            Categories.AssignItems(mainObjects.InternalDcs.OfType<ITxDisplayableObject>(), ObjCategories.MainInternalDcs);
            //The tool changer also sits inside the robot container, so it's assigned after it
            if (mainObjects.ToolChanger is ITxDisplayableObject mainToolChanger) Categories.AssignItem(mainToolChanger, ObjCategories.MainRobotToolChanger);
            Categories.AssignItems(mainObjects.EoatToolChangers.OfType<ITxDisplayableObject>(), ObjCategories.MainEOATToolChangers);
            //Found among the robot container's equipment, so it's assigned after it
            Categories.AssignItem(SimObjectRetrieval.GetMainCapChanger(mainObjects.Robot, Categories[ObjCategories.MainRobotContainers]) as ITxDisplayableObject, ObjCategories.MainCapChanger);
            Categories.AssignItems(objectLists.Fencing.OfType<ITxDisplayableObject>(), ObjCategories.Fencing);

            Categories.AssignItems(objectLists.AllProduct
                .Where(x => !mainObjects.Product.Contains(x)) //The following category assignment should remove these anyway. This filtering is just additional safety
                .OfType<ITxDisplayableObject>(), ObjCategories.OtherRobotProduct);

            //The main robot's products are assigned to Main Product by matching them to its EOAT, see SyncEoatProducts
            Categories.AssignItems(objectLists.AllTooling.OfType<ITxDisplayableObject>(), ObjCategories.Tooling);

            Categories.AssignItem(mainObjects.RestrictedVolume as ITxDisplayableObject, ObjCategories.RestrictedVolume);
            Categories.AssignItems(mainObjects.CPCRestrictedZones.OfType<ITxDisplayableObject>(), ObjCategories.CPCRestrictedZones);
            Categories.AssignItems(mainObjects.CPCRestrictedZonesCSC.OfType<ITxDisplayableObject>(), ObjCategories.CPCRestrictedZonesCSC);
            Categories.AssignItems(mainObjects.CPCSharedZones.OfType<ITxDisplayableObject>(), ObjCategories.CPCSharedZones);
            Categories.AssignItems(mainObjects.CPCSharedZonesCSC.OfType<ITxDisplayableObject>(), ObjCategories.CPCSharedZonesCSC);
        }
        public void EnsureOriginalViewStateSet()
        {
            if (OriginalViewSnapshot == null)
            {
                Debug.WriteLine("Recording original view state");
                OriginalViewSnapshot = TxApplication.ActiveDocument.PhysicalRoot.CreateSnapshot(new TxSnapshotCreationData("OriginalView"));
            }
        }

        /// <summary>
        /// Shows the display as it was before the document view was generated, with every categorised object displayed in its category colour,
        /// and the operations, frames and internal DCS hidden as they were when it was generated
        /// </summary>
        public void LoadDocumentView()
        {
            LoadOriginalView();
            ApplyDocumentDisplay();
            Categories?.ColorAllItems();
        }

        /// <summary> Shows the display as it was before the document view was generated, then deletes the snapshot of it from the study </summary>
        public void RestoreOriginalViewAndDeleteSnapshot()
        {
            //The active view's cleanup has to run, or e.g. its view mode and poses stay as it set them
            CloseActiveView();
            if (OriginalViewSnapshot == null) return;
            LoadOriginalView();
            if (OriginalViewSnapshot.IsValid() && OriginalViewSnapshot.CanBeDeleted) OriginalViewSnapshot.Delete();
            OriginalViewSnapshot = null;
        }

        /// <summary> Shows the display as it was before the document view was generated, with a notice meanwhile as it can take a while in a large study </summary>
        public void LoadOriginalView()
        {
            if (OriginalViewSnapshot == null) return;
            using (BusyNotice.Show("Reloading the original view in Process Simulate..."))
            {
                OriginalViewSnapshot.LoadDisplayData();
            }
        }

        /// <summary>
        /// Assigns objects to a category, then gives the categorised objects inside them their category colour again,
        /// as changing an object's colour changes the colour of everything inside it
        /// </summary>
        /// <param name="category"> Null to remove the objects from their categories </param>
        public void AssignCategory(IList<ITxDisplayableObject> objects, ObjCategories? category)
        {
            foreach (var obj in objects)
            {
                if (category is ObjCategories assigned) Categories.AssignItem(obj, assigned);
                else Categories.UnassignItem(obj);
            }
            SyncEoatProducts();
            Categories.ColorItemsWithin(objects);
        }

        /// <summary>
        /// Removes some objects from their categories and assigns others to the category, e.g. an object's parts in place of the object.
        /// Unassigned first, as that gives back each object's own colour and everything inside it, then the categorised objects within all of them are coloured again
        /// </summary>
        public void ReassignCategory(IList<ITxDisplayableObject> unassign, IList<ITxDisplayableObject> assign, ObjCategories category)
        {
            foreach (var obj in unassign) Categories.UnassignItem(obj);
            foreach (var obj in assign) Categories.AssignItem(obj, category);
            SyncEoatProducts();
            Categories.ColorItemsWithin(unassign.Concat(assign));
        }
    }
}
