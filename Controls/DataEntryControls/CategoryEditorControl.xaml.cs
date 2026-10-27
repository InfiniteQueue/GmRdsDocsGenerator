using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using GmRdsDocsGenerator.Models;
using GmRdsDocsGenerator.Statics;
using Tecnomatix.Engineering;
using ObjCategories = GmRdsDocsGenerator.Models.CategoryRegistry.ObjCategories;

namespace GmRdsDocsGenerator.Controls.DataEntryControls
{
    /// <summary>
    /// Lists the objects in each category of the job's document view. Objects selected in Process Simulate can be assigned to a category,
    /// and objects selected in the list become the selection in Process Simulate
    /// </summary>
    public partial class CategoryEditorControl : UserControl
    {
        public CategoryEditorControl()
        {
            InitializeComponent();
            DataContextChanged += (s, e) => RefreshList();
        }

        internal RobotDocumentJob Job
        {
            get => this.DataContext as RobotDocumentJob;
            set => this.DataContext = value;
        }

        /// <summary> Set while the list is rebuilt, so clearing its selection doesn't change Process Simulate's </summary>
        bool refreshing;

        void RefreshList()
        {
            refreshing = true;
            try
            {
                var registry = Job?.ViewStates?.Categories;
                if (registry == null)
                {
                    lstObjects.ItemsSource = null;
                    return;
                }

                var items = CategoryEntry.All.SelectMany(category => registry[category.Category].Select(obj => new CategoryObjectItem(category, obj))).ToList();
                var view = new ListCollectionView(items);
                var grouping = new PropertyGroupDescription(nameof(CategoryObjectItem.Category));
                //Named groups are shown even when they have no objects
                foreach (var category in CategoryEntry.All) grouping.GroupNames.Add(category);
                view.GroupDescriptions.Add(grouping);
                lstObjects.ItemsSource = view;
            }
            finally
            {
                refreshing = false;
            }
        }

        /// <summary> Categories the user has collapsed, so they stay collapsed when the list is rebuilt </summary>
        readonly HashSet<ObjCategories> collapsedCategories = new HashSet<ObjCategories>();

        static CategoryEntry ExpanderCategory(object sender) => ((sender as FrameworkElement)?.DataContext as CollectionViewGroup)?.Name as CategoryEntry;

        private void CategoryExpander_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is Expander expander && ExpanderCategory(sender) is CategoryEntry category) expander.IsExpanded = !collapsedCategories.Contains(category.Category);
        }

        private void CategoryExpander_Toggled(object sender, RoutedEventArgs e)
        {
            if (!(sender is Expander expander) || !(ExpanderCategory(sender) is CategoryEntry category)) return;
            if (expander.IsExpanded) collapsedCategories.Remove(category.Category);
            else collapsedCategories.Add(category.Category);
        }

        private void lstObjects_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (refreshing) return;
            var selected = new TxObjectList();
            foreach (var item in lstObjects.SelectedItems.OfType<CategoryObjectItem>()) selected.Add(item.Object);
            //Only while something is selected here, so deselecting everything in the list leaves Process Simulate's selection alone
            if (selected.Count > 0) TxApplication.ActiveSelection.SetItems(selected);
        }

        private void AssignSelected_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is CategoryEntry category) AssignSelection(category);
        }

        private void UnassignSelected_Click(object sender, RoutedEventArgs e)
        {
            AssignSelection(null);
        }

        /// <param name="category"> Null to remove the selected objects from their categories </param>
        void AssignSelection(CategoryEntry category)
        {
            if (Job?.ViewStates?.Categories == null) return;
            var objects = TxApplication.ActiveSelection.GetFilteredItems(new TxTypeFilter(typeof(ITxDisplayableObject))).OfType<ITxDisplayableObject>().ToList();
            if (objects.Count == 0)
            {
                txtStatus.Text = "Select objects in Process Simulate or in the list first";
                return;
            }

            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                Job.AssignCategory(objects, category?.Category);
                var count = objects.Count == 1 ? "1 object" : $"{objects.Count} objects";
                txtStatus.Text = category == null ? $"Removed {count} from their categories" : $"Assigned {count} to {category.Title}";
            }
            catch (Exception ex)
            {
                txtStatus.Text = $"Couldn't assign the objects: {ex.Message}";
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
            RefreshList();
        }

        private void LoadDocumentView_Click(object sender, RoutedEventArgs e)
        {
            if (Job?.ViewStates == null) return;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                Job.ViewStates.LoadDocumentView();
                txtStatus.Text = "Loaded the document view";
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
        }
    }

    /// <summary> A category as listed by CategoryEditorControl, with the colour its objects are given </summary>
    internal class CategoryEntry
    {
        CategoryEntry(ObjCategories category, string title)
        {
            Category = category;
            Title = title;
            if (CategoryRegistry.CategoryColors[category] is TxColor color)
            {
                //Shown solid, as the GM colours' transparency is 1 for opaque colours, so it can't be used as an alpha
                var swatch = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue));
                swatch.Freeze();
                Swatch = swatch;
                var translucent = color.Transparency > 0 && color.Transparency < 1 ? ", translucent" : string.Empty;
                ColourDescription = $"Coloured #{color.Red:X2}{color.Green:X2}{color.Blue:X2}{translucent}";
            }
            else
            {
                ColourDescription = "Objects keep their own colour";
            }
        }

        public ObjCategories Category { get; }
        public string Title { get; }
        /// <summary> Null when the category doesn't change the colour </summary>
        public Brush Swatch { get; }
        public string ColourDescription { get; }

        /// <summary> Every category, as listed: the main robot's, then the other robots', then the rest </summary>
        public static IReadOnlyList<CategoryEntry> All { get; } = new[]
        {
            new CategoryEntry(ObjCategories.MainRobotContainers, "Main Robot (Equipment)"),
            new CategoryEntry(ObjCategories.MainTxRobot, "Main Robot (TxRobot)"),
            new CategoryEntry(ObjCategories.MainDcs, "Main DCS"),
            new CategoryEntry(ObjCategories.MainInternalDcs, "Main Internal DCS (always hidden)"),
            new CategoryEntry(ObjCategories.MainEOAT, "Main EOAT"),
            new CategoryEntry(ObjCategories.MainRisers, "Main Riser"),
            new CategoryEntry(ObjCategories.MainRobotToolChanger, "Main Tool Changer"),
            new CategoryEntry(ObjCategories.MainEOATToolChangers, "Main EOAT Tool Changers"),
            new CategoryEntry(ObjCategories.MainProduct, "Main Product"),
            new CategoryEntry(ObjCategories.OtherRobotsContainers, "Other Robots (Equipment)"),
            new CategoryEntry(ObjCategories.OtherTxRobots, "Other Robots (TxRobots)"),
            new CategoryEntry(ObjCategories.OtherInternalDcs, "Other Robots' Internal DCS (always hidden)"),
            new CategoryEntry(ObjCategories.OtherEOAT, "Other Robots' EOAT"),
            new CategoryEntry(ObjCategories.OtherRisers, "Other Robots' Risers"),
            new CategoryEntry(ObjCategories.OtherRobotProduct, "Other Robots' Product"),
            new CategoryEntry(ObjCategories.Fencing, "Fencing"),
            new CategoryEntry(ObjCategories.CPCSharedZones, "CPC Shared Zones"),
            new CategoryEntry(ObjCategories.CPCSharedZonesCSC, "CPC Shared Zones (CSC)"),
            new CategoryEntry(ObjCategories.CPCRestrictedZones, "CPC Restricted Zones"),
            new CategoryEntry(ObjCategories.CPCRestrictedZonesCSC, "CPC Restricted Zones (CSC)"),
            new CategoryEntry(ObjCategories.RestrictedVolume, "Restricted Volume"),
            new CategoryEntry(ObjCategories.Tooling, "Tooling"),
        };
    }

    /// <summary> An object listed under its category </summary>
    internal class CategoryObjectItem
    {
        public CategoryObjectItem(CategoryEntry category, ITxObject obj)
        {
            Category = category;
            Object = obj;
            try
            {
                Name = obj.Name;
            }
            catch (Exception ex) //E.g. the object was deleted from the study
            {
                Name = $"(unreadable: {ex.GetType().Name})";
            }
            TypeName = $"[{obj.GetType().Name}]";
        }

        public CategoryEntry Category { get; }
        public ITxObject Object { get; }
        public string Name { get; }
        public string TypeName { get; }
    }
}
