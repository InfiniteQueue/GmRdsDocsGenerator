using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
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
        public TxSnapshot DocumentViewSnapshot { get; set; }

        CategoryRegistry _categories;
        public CategoryRegistry Categories
        {
            get => _categories;
            private set
            {
                if (_categories != null) _categories.CollectionChanged -= this._categories_CollectionChanged;
                _categories = value;
                if (_categories != null) _categories.CollectionChanged += this._categories_CollectionChanged;

            }
        }

        ViewSetupBase activeView;
        /// <summary> Disposes the previous view, then sets up the assigned one. Assign null to return to the document view </summary>
        public ViewSetupBase ActiveView
        {
            get => activeView;
            set
            {
                activeView?.Dispose();
                activeView = value;
                activeView?.Setup();
            }
        }

        /// <summary> Set while several category changes are made at once, so the document view is only saved after the last of them </summary>
        bool savingPaused;

        private void _categories_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (!savingPaused) OverwriteDocumentViewStateWithCurrentView();
        }

        public ViewStateManager() { }

        public void GenerateDefaultDocumentViewState(SimObjectsModel mainObjects)
        {
            EnsureOriginalViewStateSet();

            Debug.WriteLine("Generating document view state");

            var objectLists = SimObjectScanLists.GenerateNew();

            Categories = new CategoryRegistry();
            savingPaused = true; //Saved once everything has been assigned
            try
            {
                AssignDefaultCategories(mainObjects, objectLists);
            }
            finally
            {
                savingPaused = false;
            }

            foreach (var item in TxApplication.ActiveDocument.OperationRoot.GetDirectDescendants(new TxTypeFilter(typeof(ITxDisplayableObject))).OfType<ITxDisplayableObject>()) item.Blank();

            foreach (var item in TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(TxFrame))))
            {
                ((ITxDisplayableObject)item).Blank();
            }

            Debug.WriteLine("Blanking inbuilt dcs Items:");
            foreach (var item in objectLists.InbuiltRobotDCS.OfType<ITxDisplayableObject>())
            {
                Debug.WriteLine(item.Name);
                item.Blank();
            }

            OverwriteDocumentViewStateWithCurrentView();
        }

        void AssignDefaultCategories(SimObjectsModel mainObjects, SimObjectScanLists objectLists)
        {

            var mainRobotContainer = SimObjectRetrieval.GetRobotContainer(mainObjects.Robot);
            Categories.AssignItems(mainObjects.DcsObjects.OfType<ITxDisplayableObject>(), ObjCategories.MainDcs);
            Categories.AssignItem((ITxDisplayableObject)mainRobotContainer, ObjCategories.MainRobotContainers);
            Categories.AssignItem((ITxDisplayableObject)mainObjects.Robot, ObjCategories.MainTxRobot);
            Categories.AssignItems(objectLists.AllTxRobots.Where(x => x != mainObjects.Robot).OfType<ITxDisplayableObject>(), ObjCategories.OtherTxRobots);
            Categories.AssignItems(objectLists.AllRobotContainers.OfType<ITxDisplayableObject>().Where(x => x != mainRobotContainer), ObjCategories.OtherRobotsContainers);
            Categories.AssignItems(objectLists.AllEOAT.OfType<ITxDisplayableObject>(), ObjCategories.EOAT);
            //Risers sit inside robot containers, so they're assigned after them to override the container colour
            Categories.AssignItems(objectLists.AllRisers.OfType<ITxDisplayableObject>(), ObjCategories.Risers);
            if (mainObjects.Riser is ITxDisplayableObject mainRiser) Categories.AssignItem(mainRiser, ObjCategories.Risers);
            //The tool changer also sits inside the robot container, so it's assigned after it
            if (mainObjects.ToolChanger is ITxDisplayableObject mainToolChanger) Categories.AssignItem(mainToolChanger, ObjCategories.MainRobotToolChanger);
            Categories.AssignItems(mainObjects.EoatToolChangers.OfType<ITxDisplayableObject>(), ObjCategories.MainEOATToolChangers);
            Categories.AssignItems(objectLists.Fencing.OfType<ITxDisplayableObject>(), ObjCategories.Fencing);

            Categories.AssignItems(objectLists.AllProduct
                .Where(x => !mainObjects.Product.Contains(x)) //The following category assignment should remove these anyway. This filtering is just additional safety
                .OfType<ITxDisplayableObject>(), ObjCategories.OtherRobotProduct);

            Categories.AssignItems(mainObjects.Product.OfType<ITxDisplayableObject>(), ObjCategories.MainProduct);
            Categories.AssignItems(objectLists.AllTooling.OfType<ITxDisplayableObject>(), ObjCategories.Tooling);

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

        public void OverwriteDocumentViewStateWithCurrentView()
        {
            Debug.WriteLine("Saving document view snapshot");
            var replaced = DocumentViewSnapshot;
            DocumentViewSnapshot = TxApplication.ActiveDocument.PhysicalRoot.CreateSnapshot(new TxSnapshotCreationData("DocumentView"));
            //Snapshots are added to the study, so remove the one this replaces rather than leaving one behind for every save
            DeleteSnapshot(replaced);
        }

        /// <summary> Shows the display as it was before the document view was generated, then deletes the snapshots this created from the study </summary>
        public void RestoreOriginalViewAndDeleteSnapshots()
        {
            OriginalViewSnapshot?.LoadDisplayData();
            DeleteSnapshot(DocumentViewSnapshot);
            DeleteSnapshot(OriginalViewSnapshot);
            DocumentViewSnapshot = null;
            OriginalViewSnapshot = null;
        }

        static void DeleteSnapshot(TxSnapshot snapshot)
        {
            if (snapshot != null && snapshot.IsValid() && snapshot.CanBeDeleted) snapshot.Delete();
        }

        /// <summary>
        /// Assigns objects to a category on top of the saved document view, then saves the result as the document view,
        /// so display changes made in Process Simulate since it was last saved aren't kept
        /// </summary>
        /// <param name="category"> Null to remove the objects from their categories </param>
        public void AssignCategory(IList<ITxDisplayableObject> objects, ObjCategories? category)
        {
            DocumentViewSnapshot?.LoadDisplayData();
            savingPaused = true;
            try
            {
                foreach (var obj in objects)
                {
                    if (category is ObjCategories assigned) Categories.AssignItem(obj, assigned);
                    else Categories.RemoveItem(obj);
                }
                //Without a category colour the objects would keep the one they had, so give everything its original colour back and recolour the categories
                if (!(category is ObjCategories target) || CategoryRegistry.CategoryColors[target] == null)
                {
                    OriginalViewSnapshot?.LoadColors();
                    Categories.ColorAllItems();
                }
            }
            finally
            {
                savingPaused = false;
            }
            OverwriteDocumentViewStateWithCurrentView();
        }

        public void AssignObjectCategory(ITxDisplayableObject dispObj, ObjCategories? category)
        {
            if (category != null)
            {
                Categories.AssignItem(dispObj, category.Value);
            }
            else
            {
                Categories.UnassignItem(this, dispObj);
            }
        }
    }
}
