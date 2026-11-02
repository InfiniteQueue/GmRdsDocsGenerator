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

                var collections = CategoryEntry.All.Select(x => x.Collection).Where(x => x != null).Distinct()
                    .ToDictionary(x => x, x => new CollectionGroup(x, CategoryEntry.All.Where(y => y.Collection == x).Sum(y => registry[y.Category].Count())));
                var items = new List<CategoryObjectItem>();
                foreach (var category in CategoryEntry.All)
                {
                    var objects = registry[category.Category].ToList();
                    var group = new CategoryGroup(category, objects.Count);
                    var collection = category.Collection == null ? null : collections[category.Collection];
                    //Named groups would be shown in every collection, so a hidden placeholder keeps each empty category in its own
                    items.Add(new CategoryObjectItem(collection, group, null));
                    items.AddRange(objects.Select(obj => new CategoryObjectItem(collection, group, obj)));
                }
                var view = new ListCollectionView(items);
                view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CategoryObjectItem.Collection)));
                view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CategoryObjectItem.Group)));
                lstObjects.ItemsSource = view;
            }
            finally
            {
                refreshing = false;
            }
        }

        /// <summary> Collections and categories the user has collapsed, so they stay collapsed when the list is rebuilt </summary>
        readonly HashSet<string> collapsedGroups = new HashSet<string>();

        /// <summary> Identifies the expander's collection or category across rebuilds of the list, or null if it's neither </summary>
        static string ExpanderKey(object sender)
        {
            switch (((sender as FrameworkElement)?.DataContext as CollectionViewGroup)?.Name)
            {
                case CollectionGroup collection: return $"Collection {collection.Title}";
                case CategoryGroup group: return $"Category {group.Entry.Category}";
                default: return null;
            }
        }

        private void GroupExpander_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is Expander expander && ExpanderKey(sender) is string key) expander.IsExpanded = !collapsedGroups.Contains(key);
        }

        private void GroupExpander_Toggled(object sender, RoutedEventArgs e)
        {
            //Expanded and Collapsed bubble, so a category's toggle would otherwise also be handled by its collection's expander
            if (e.OriginalSource != sender || !(sender is Expander expander) || !(ExpanderKey(sender) is string key)) return;
            if (expander.IsExpanded) collapsedGroups.Remove(key);
            else collapsedGroups.Add(key);
        }

        private void lstObjects_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (refreshing) return;
            var selected = new TxObjectList();
            foreach (var item in lstObjects.SelectedItems.OfType<CategoryObjectItem>().Where(x => !x.IsPlaceholder)) selected.Add(item.Object);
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

        /// <summary> Delete removes the objects selected in the list from their categories, once the user confirms </summary>
        private void lstObjects_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Delete) return;
            //Handled either way, so the key goes no further than the list
            e.Handled = true;
            if (Job?.ViewStates?.Categories == null) return;
            var objects = lstObjects.SelectedItems.OfType<CategoryObjectItem>().Where(x => !x.IsPlaceholder).Select(x => x.Object).OfType<ITxDisplayableObject>().Distinct().ToList();
            if (objects.Count == 0) return;

            const int listed = 10;
            var names = string.Join(Environment.NewLine, objects.Take(listed).Select(x => "• " + ((ITxObject)x).Name))
                + (objects.Count > listed ? $"{Environment.NewLine}…and {objects.Count - listed} more" : string.Empty);
            var answer = MessageBox.Show(Window.GetWindow(this),
                $"Unassign all categories from {(objects.Count == 1 ? "this object" : $"these {objects.Count} objects")}?{Environment.NewLine}{Environment.NewLine}{names}",
                "Unassign categories", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (answer == MessageBoxResult.Yes) AssignObjects(objects, null);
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
            AssignObjects(objects, category);
        }

        /// <param name="category"> Null to remove the objects from their categories </param>
        void AssignObjects(List<ITxDisplayableObject> objects, CategoryEntry category)
        {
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
        const string MainRobot = "Main Robot", OtherRobots = "Other Robots";

        CategoryEntry(ObjCategories category, string title, string collection = null)
        {
            Category = category;
            Title = title;
            Collection = collection;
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
        /// <summary> The collection the category is listed in, e.g. the main robot's objects, or null to list it outside them </summary>
        public string Collection { get; }
        /// <summary> Null when the category doesn't change the colour </summary>
        public Brush Swatch { get; }
        public string ColourDescription { get; }

        /// <summary> Every category, as listed: the main robot's, then the other robots', then the rest. Each collection's categories must be together </summary>
        public static IReadOnlyList<CategoryEntry> All { get; } = new[]
        {
            new CategoryEntry(ObjCategories.MainRobotContainers, "Main Robot (Equipment)", MainRobot),
            new CategoryEntry(ObjCategories.MainTxRobot, "Main Robot (TxRobot)", MainRobot),
            new CategoryEntry(ObjCategories.MainDcs, "Main DCS", MainRobot),
            new CategoryEntry(ObjCategories.MainInternalDcs, "Main Internal DCS (always hidden)", MainRobot),
            new CategoryEntry(ObjCategories.MainEOAT, "Main EOAT", MainRobot),
            new CategoryEntry(ObjCategories.MainRisers, "Main Riser", MainRobot),
            new CategoryEntry(ObjCategories.MainRobotToolChanger, "Main Tool Changer", MainRobot),
            new CategoryEntry(ObjCategories.MainEOATToolChangers, "Main EOAT Tool Changers", MainRobot),
            new CategoryEntry(ObjCategories.MainCapChanger, "Main Cap Changer", MainRobot),
            new CategoryEntry(ObjCategories.MainProduct, "Main Product", MainRobot),
            new CategoryEntry(ObjCategories.CPCSharedZones, "CPC Shared Zones", MainRobot),
            new CategoryEntry(ObjCategories.CPCSharedZonesCSC, "CPC Shared Zones (CSC)", MainRobot),
            new CategoryEntry(ObjCategories.CPCRestrictedZones, "CPC Restricted Zones", MainRobot),
            new CategoryEntry(ObjCategories.CPCRestrictedZonesCSC, "CPC Restricted Zones (CSC)", MainRobot),
            new CategoryEntry(ObjCategories.RestrictedVolume, "Restricted Volume", MainRobot),
            new CategoryEntry(ObjCategories.OtherRobotsContainers, "Other Robots (Equipment)", OtherRobots),
            new CategoryEntry(ObjCategories.OtherTxRobots, "Other Robots (TxRobots)", OtherRobots),
            new CategoryEntry(ObjCategories.OtherInternalDcs, "Other Robots' Internal DCS (always hidden)", OtherRobots),
            new CategoryEntry(ObjCategories.OtherEOAT, "Other Robots' EOAT", OtherRobots),
            new CategoryEntry(ObjCategories.OtherRisers, "Other Robots' Risers", OtherRobots),
            new CategoryEntry(ObjCategories.OtherRobotProduct, "Other Robots' Product", OtherRobots),
            new CategoryEntry(ObjCategories.Fencing, "Fencing"),
            new CategoryEntry(ObjCategories.Tooling, "Tooling"),
        };
    }

    /// <summary> A collection of categories as grouped in the list, e.g. the main robot's, with how many objects its categories hold </summary>
    internal class CollectionGroup
    {
        public CollectionGroup(string title, int count)
        {
            Title = title;
            Count = count;
        }

        public string Title { get; }
        public int Count { get; }
    }

    /// <summary> A category as grouped in the list, with how many objects it holds, as the group's own count includes its placeholder </summary>
    internal class CategoryGroup
    {
        public CategoryGroup(CategoryEntry entry, int count)
        {
            Entry = entry;
            Count = count;
        }

        public CategoryEntry Entry { get; }
        public int Count { get; }
    }

    /// <summary> An object listed under its category, or the category's hidden placeholder when the object is null </summary>
    internal class CategoryObjectItem
    {
        /// <param name="collection"> Null for categories listed outside the collections </param>
        public CategoryObjectItem(CollectionGroup collection, CategoryGroup group, ITxObject obj)
        {
            Collection = collection;
            Group = group;
            Object = obj;
            if (obj == null) return;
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

        public CollectionGroup Collection { get; }
        public CategoryGroup Group { get; }
        public ITxObject Object { get; }
        public bool IsPlaceholder => Object == null;
        public string Name { get; }
        public string TypeName { get; }
    }
}
