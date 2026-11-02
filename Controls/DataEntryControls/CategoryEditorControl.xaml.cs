using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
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

        /// <summary> The objects listed in the categories, each after its category's placeholder. Their parts are nested inside them, not listed </summary>
        List<CategoryObjectItem> items;

        /// <summary> Objects the user has expanded, in each category, so they're expanded again when the list is rebuilt. Objects start collapsed </summary>
        readonly HashSet<(ObjCategories, ITxObject)> expandedObjects = new HashSet<(ObjCategories, ITxObject)>();

        void RefreshList()
        {
            refreshing = true;
            try
            {
                var registry = Job?.ViewStates?.Categories;
                if (registry == null)
                {
                    items = null;
                    lstObjects.ItemsSource = null;
                    return;
                }

                var listed = CategoryEntry.All.ToDictionary(x => x, x => registry.Entries(x.Category));
                var collections = CategoryEntry.All.Select(x => x.Collection).Where(x => x != null).Distinct()
                    .ToDictionary(x => x, x => new CollectionGroup(x, CategoryEntry.All.Where(y => y.Collection == x).Sum(y => listed[y].Count)));
                items = new List<CategoryObjectItem>();
                foreach (var category in CategoryEntry.All)
                {
                    var group = new CategoryGroup(category, listed[category].Count);
                    var collection = category.Collection == null ? null : collections[category.Collection];
                    //Named groups would be shown in every collection, so a hidden placeholder keeps each empty category in its own
                    items.Add(new CategoryObjectItem(collection, group, null, null));
                    foreach (var obj in listed[category])
                    {
                        var root = new CategoryObjectItem(collection, group, null, obj);
                        items.Add(root);
                        if (expandedObjects.Contains((category.Category, obj))) Expand(root);
                    }
                }
                var view = new ListCollectionView(items);
                view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CategoryObjectItem.Collection)));
                view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CategoryObjectItem.Group)));
                lstObjects.ItemsSource = view;
                UpdateCheckStates();
            }
            finally
            {
                refreshing = false;
            }
        }

        /// <summary> The object's parts as listed when it's expanded: its direct descendants, read from the study each time, which can be assigned to a category </summary>
        static List<ITxDisplayableObject> Parts(ITxObject obj)
        {
            try
            {
                return (obj as ITxObjectCollection)?.GetDirectDescendants(new TxNoTypeFilter()).OfType<ITxDisplayableObject>().ToList() ?? new List<ITxDisplayableObject>();
            }
            catch (Exception) //E.g. the object was deleted from the study
            {
                return new List<ITxDisplayableObject>();
            }
        }

        /// <summary> The object followed by the collections it's inside, out to the root </summary>
        static IEnumerable<ITxObject> Ancestry(ITxObject obj)
        {
            for (var current = obj; current != null; current = current.Collection) yield return current;
        }

        /// <summary> Reads the item's parts from the study and shows them inside it, expanding those that were expanded before </summary>
        void Expand(CategoryObjectItem item)
        {
            item.IsExpanded = true;
            var category = item.Group.Entry.Category;
            expandedObjects.Add((category, item.Object));
            item.Children.Clear();
            foreach (var part in Parts(item.Object))
            {
                var child = new CategoryObjectItem(item.Collection, item.Group, item, (ITxObject)part);
                if (expandedObjects.Contains((category, child.Object))) Expand(child);
                item.Children.Add(child);
            }
        }

        /// <summary> Hides the item's parts. They're read again when it's next expanded, so they're always as they are in the study </summary>
        void Collapse(CategoryObjectItem item)
        {
            item.IsExpanded = false;
            expandedObjects.Remove((item.Group.Entry.Category, item.Object));
            item.Children.Clear();
        }

        private void ExpandToggle_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is CategoryObjectItem item) || items == null) return;
            if (item.IsExpanded) Collapse(item);
            else Expand(item);
            UpdateCheckStates();
        }

        private void Parts_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
        }

        /// <summary> The listed objects and their parts that are shown </summary>
        IEnumerable<CategoryObjectItem> AllItems()
        {
            IEnumerable<CategoryObjectItem> WithParts(CategoryObjectItem item) => new[] { item }.Concat(item.Children.SelectMany(WithParts));
            return items?.Where(x => !x.IsPlaceholder).SelectMany(WithParts) ?? Enumerable.Empty<CategoryObjectItem>();
        }

        /// <summary>
        /// Ticks each part that's assigned to the category, or is inside an object that is, and shows a part whose own parts are only partly ticked as indeterminate.
        /// Listed objects have no tick box, so they're noted instead when only some of their parts are assigned
        /// </summary>
        void UpdateCheckStates()
        {
            var registry = Job?.ViewStates?.Categories;
            if (registry == null || items == null) return;
            var assigned = CategoryEntry.All.ToDictionary(x => x.Category, x => registry[x.Category].Cast<ITxObject>().ToList());
            foreach (var item in AllItems())
            {
                var inCategory = assigned[item.Group.Entry.Category];
                var covered = Ancestry(item.Object).Any(inCategory.Contains);
                item.SetCheckState(covered ? true : inCategory.Any(x => Ancestry(x).Skip(1).Contains(item.Object)) ? (bool?)null : false);
            }
        }

        /// <summary>
        /// Ticking a part assigns it to the category in place of its parts, or its parent in place of it and its siblings once they're all ticked, and so on up to the listed object.
        /// Unticking a part unassigns it, or the object it's inside, which is replaced by that object's other parts at each level down to the part
        /// </summary>
        private void Include_Click(object sender, RoutedEventArgs e)
        {
            var registry = Job?.ViewStates?.Categories;
            if (!((sender as FrameworkElement)?.DataContext is CategoryObjectItem item) || item.IsRoot || item.IsPlaceholder || registry == null)
            {
                UpdateCheckStates();
                return;
            }

            var category = item.Group.Entry;
            var assigned = registry[category.Category].Cast<ITxObject>().ToList();
            var path = new List<CategoryObjectItem>();
            for (var current = item; current != null; current = current.Parent) path.Insert(0, current);
            var covering = path.FindIndex(x => assigned.Contains(x.Object));
            List<ITxObject> unassign, assign;
            if (covering < 0)
            {
                //Climbs while every part of the parent would be ticked, as the parent is then assigned in place of its parts
                var top = item;
                while (top.Parent != null && Parts(top.Parent.Object).All(part => Equals(part, top.Object) || assigned.Contains(part))) top = top.Parent;
                unassign = assigned.Where(x => Ancestry(x).Skip(1).Contains(top.Object)).ToList();
                assign = new List<ITxObject> { top.Object };
            }
            else
            {
                unassign = path.Skip(covering).Select(x => x.Object).Where(assigned.Contains)
                    .Concat(assigned.Where(x => Ancestry(x).Skip(1).Contains(item.Object))).Distinct().ToList();
                assign = new List<ITxObject>();
                for (int i = covering; i < path.Count - 1; i++)
                {
                    var next = path[i + 1].Object;
                    assign.AddRange(Parts(path[i].Object).Cast<ITxObject>().Where(part => !Equals(part, next)));
                }
            }

            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                //Keeps the listed object, with its parts inside, once it's no longer assigned itself
                registry.RememberSplit(category.Category, path[0].Object);
                Job.ReassignCategory(unassign.OfType<ITxDisplayableObject>(), assign.OfType<ITxDisplayableObject>(), category.Category);
                txtStatus.Text = covering < 0 ? $"Assigned {assign[0].Name} to {category.Title}" : $"Removed {item.Name} from {category.Title}";
            }
            catch (Exception ex)
            {
                txtStatus.Text = $"Couldn't assign the objects: {ex.Message}";
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
            UpdateCheckStates();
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

        /// <summary>
        /// Delete removes the objects selected in the list from their categories, once the user confirms. A listed object's assigned parts are removed with it,
        /// as it may only be listed for them
        /// </summary>
        private void lstObjects_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Delete) return;
            //Handled either way, so the key goes no further than the list
            e.Handled = true;
            var registry = Job?.ViewStates?.Categories;
            if (registry == null) return;
            var selected = lstObjects.SelectedItems.OfType<CategoryObjectItem>().Where(x => !x.IsPlaceholder).ToList();
            if (selected.Count == 0) return;

            const int listed = 10;
            var names = string.Join(Environment.NewLine, selected.Take(listed).Select(x => "• " + x.Name))
                + (selected.Count > listed ? $"{Environment.NewLine}…and {selected.Count - listed} more" : string.Empty);
            var answer = MessageBox.Show(Window.GetWindow(this),
                $"Unassign all categories from {(selected.Count == 1 ? "this object" : $"these {selected.Count} objects")}?{Environment.NewLine}{Environment.NewLine}{names}",
                "Unassign categories", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;

            var objects = selected.SelectMany(x => new[] { x.Object }.Concat(registry[x.Group.Entry.Category].Cast<ITxObject>().Where(part => Ancestry(part).Skip(1).Contains(x.Object))))
                .OfType<ITxDisplayableObject>().Distinct().ToList();
            AssignObjects(objects, null);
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

    /// <summary>
    /// An object listed under its category, one of its parts listed under it while it's expanded, or the category's hidden placeholder when the object is null.
    /// A part is ticked while it, or an object it's inside, is assigned to the category
    /// </summary>
    internal class CategoryObjectItem : ObservableObject
    {
        /// <param name="collection"> Null for categories listed outside the collections </param>
        /// <param name="parent"> The item this one is a part of, or null for a listed object </param>
        public CategoryObjectItem(CollectionGroup collection, CategoryGroup group, CategoryObjectItem parent, ITxObject obj)
        {
            Collection = collection;
            Group = group;
            Parent = parent;
            Object = obj;
            if (obj == null) return;
            HasParts = obj is ITxObjectCollection collectionObject && SafeHasParts(collectionObject);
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

        static bool SafeHasParts(ITxObjectCollection obj)
        {
            try
            {
                return obj.GetDirectDescendants(new TxNoTypeFilter()).OfType<ITxDisplayableObject>().Any();
            }
            catch (Exception)
            {
                return false;
            }
        }

        public CollectionGroup Collection { get; }
        public CategoryGroup Group { get; }
        public CategoryObjectItem Parent { get; }
        /// <summary> The object's parts, read from the study while it's expanded </summary>
        public ObservableCollection<CategoryObjectItem> Children { get; } = new ObservableCollection<CategoryObjectItem>();
        public ITxObject Object { get; }
        public bool IsPlaceholder => Object == null;
        /// <summary> A listed object, which has no tick box as it's always in the category, wholly or through its parts </summary>
        public bool IsRoot => Parent == null && !IsPlaceholder;
        public bool HasCheckBox => Parent != null;
        public bool HasParts { get; }
        public string Name { get; }
        public string TypeName { get; }

        private bool _isExpanded;
        public bool IsExpanded { get => _isExpanded; set { _isExpanded = value; OnPropertyChanged(); } }

        /// <summary> True when ticked, null when only some of its parts are, false otherwise </summary>
        public bool? CheckState { get; private set; }

        /// <summary> Shown after a listed object when only some of its parts are assigned </summary>
        public string Note => IsRoot && CheckState != true ? "(some parts unticked)" : string.Empty;

        /// <summary> Always notifies, so a tick box the user clicked shows the state again even when it didn't change </summary>
        public void SetCheckState(bool? state)
        {
            CheckState = state;
            OnPropertyChanged(nameof(CheckState));
            OnPropertyChanged(nameof(Note));
        }
    }
}
