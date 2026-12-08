using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
    /// Shows each category of the job's document view as a tile listing its objects, the tiles of each collection (e.g. the main robot's) flowing together.
    /// Objects selected in Process Simulate can be assigned to a category, and objects selected in the tiles become the selection in Process Simulate
    /// </summary>
    public partial class CategoryEditorControl : UserControl
    {
        public CategoryEditorControl()
        {
            InitializeComponent();
            DataContextChanged += (s, e) =>
            {
                BuildTiles();
                RefreshList();
            };
        }

        internal RobotDocumentJob Job
        {
            get => this.DataContext as RobotDocumentJob;
            set => this.DataContext = value;
        }

        /// <summary> Set while the tiles' lists are refilled, or selections changed together, so Process Simulate's selection is only changed once </summary>
        bool refreshing;

        /// <summary>
        /// The collections and their tiles, built once for the job so the tiles keep their places, then refilled whenever the categories change.
        /// Main Product has no tile, as each main EOAT entry has its product
        /// </summary>
        List<CategoryCollection> collections;

        IEnumerable<CategoryTile> Tiles => collections?.SelectMany(x => x.Tiles) ?? Enumerable.Empty<CategoryTile>();

        /// <summary> The objects listed in the tiles. Their parts are nested inside them, not listed </summary>
        IEnumerable<CategoryObjectItem> RootItems => Tiles.SelectMany(x => x.Items);

        /// <summary> Objects the user has expanded, in each category, so they're expanded again when the lists are refilled. Objects start collapsed </summary>
        readonly HashSet<(ObjCategories, ITxObject)> expandedObjects = new HashSet<(ObjCategories, ITxObject)>();

        void BuildTiles()
        {
            collections = CategoryEntry.All.GroupBy(x => x.Collection)
                .Select(group => new CategoryCollection(group.Key, group.Select(entry => new CategoryTile(entry)).ToList())).ToList();
            icCollections.ItemsSource = collections;
        }

        /// <summary> Refills each tile with its category's objects as they are now, keeping which were selected </summary>
        void RefreshList()
        {
            var registry = Job?.ViewStates?.Categories;
            refreshing = true;
            try
            {
                var selected = new HashSet<(ObjCategories, ITxObject)>(RootItems.Where(x => x.IsSelected).Select(x => (x.Tile.Entry.Category, x.Object)));
                foreach (var tile in Tiles)
                {
                    tile.Items.Clear();
                    if (registry == null) continue;
                    var category = tile.Entry.Category;
                    foreach (var obj in registry.Entries(category))
                    {
                        var root = new CategoryObjectItem(tile, null, obj);
                        if (tile.IsEoat) root.SetProduct(registry.ProductOf(obj));
                        if (expandedObjects.Contains((category, obj))) Expand(root);
                        root.IsSelected = selected.Contains((category, obj));
                        tile.Items.Add(root);
                    }
                    tile.UpdateCount();
                }
                foreach (var collection in collections ?? Enumerable.Empty<CategoryCollection>()) collection.UpdateCount();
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
            var category = item.Tile.Entry.Category;
            expandedObjects.Add((category, item.Object));
            item.Children.Clear();
            foreach (var part in Parts(item.Object))
            {
                var child = new CategoryObjectItem(item.Tile, item, (ITxObject)part);
                if (expandedObjects.Contains((category, child.Object))) Expand(child);
                item.Children.Add(child);
            }
        }

        /// <summary> Hides the item's parts. They're read again when it's next expanded, so they're always as they are in the study </summary>
        void Collapse(CategoryObjectItem item)
        {
            item.IsExpanded = false;
            expandedObjects.Remove((item.Tile.Entry.Category, item.Object));
            item.Children.Clear();
        }

        private void ExpandToggle_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is CategoryObjectItem item)) return;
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
            return RootItems.SelectMany(WithParts);
        }

        /// <summary>
        /// Ticks each part that's assigned to the category, or is inside an object that is, and shows a part whose own parts are only partly ticked as indeterminate.
        /// Listed objects have no tick box, so they're noted instead when only some of their parts are assigned
        /// </summary>
        void UpdateCheckStates()
        {
            var registry = Job?.ViewStates?.Categories;
            if (registry == null) return;
            var assigned = CategoryEntry.All.ToDictionary(x => x.Category, x => registry[x.Category].Cast<ITxObject>().ToList());
            foreach (var item in AllItems())
            {
                var inCategory = assigned[item.Tile.Entry.Category];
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
            if (!((sender as FrameworkElement)?.DataContext is CategoryObjectItem item) || item.IsRoot || registry == null)
            {
                UpdateCheckStates();
                return;
            }

            var category = item.Tile.Entry;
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

        #region Selection

        /// <summary> A plain click selects in one tile only, like a single list. Ctrl or Shift adds to what's selected in the other tiles </summary>
        private void Tile_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (refreshing) return;
            if (e.AddedItems.Count > 0 && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0
                && e.AddedItems.OfType<CategoryObjectItem>().FirstOrDefault()?.Tile is CategoryTile tile)
            {
                SelectOnly(x => x.Tile == tile && x.IsSelected);
            }
            PushSelection();
        }

        /// <summary> Selects the listed objects matching the condition, and deselects the rest, without changing Process Simulate's selection </summary>
        void SelectOnly(Func<CategoryObjectItem, bool> condition)
        {
            var wasRefreshing = refreshing;
            refreshing = true;
            try
            {
                foreach (var item in RootItems.ToList()) item.IsSelected = condition(item);
            }
            finally
            {
                refreshing = wasRefreshing;
            }
        }

        /// <summary> Makes the objects selected in the tiles Process Simulate's selection, while any are selected, so deselecting everything leaves Process Simulate's alone </summary>
        void PushSelection()
        {
            var selected = new TxObjectList();
            foreach (var item in RootItems.Where(x => x.IsSelected)) selected.Add(item.Object);
            if (selected.Count > 0) TxApplication.ActiveSelection.SetItems(selected);
        }

        /// <summary> Selects all of the tile's objects, here and in Process Simulate </summary>
        private void Highlight_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.Tag is CategoryTile tile)) return;
            SelectOnly(x => x.Tile == tile);
            if (tile.Items.Count == 0)
            {
                txtStatus.Text = $"{tile.Entry.Title} has nothing assigned";
                return;
            }
            PushSelection();
            txtStatus.Text = $"Selected {tile.Items.Count} object{(tile.Items.Count == 1 ? "" : "s")} in {tile.Entry.Title}";
        }

        /// <summary>
        /// A tile's list scrolls once it's tall, but otherwise passes the mouse wheel on, as its scroll viewer would take it even with nothing to scroll,
        /// stopping the page scrolling while the mouse is over a tile
        /// </summary>
        private void Tile_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!(sender is DependencyObject list) || !(FindChild<ScrollViewer>(list) is ScrollViewer viewer)) return;
            var canScroll = e.Delta > 0 ? viewer.VerticalOffset > 0 : viewer.VerticalOffset < viewer.ScrollableHeight;
            if (canScroll) return;
            e.Handled = true;
            (VisualTreeHelper.GetParent(list) as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = sender });
        }

        static T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found) return found;
                if (FindChild<T>(child) is T nested) return nested;
            }
            return null;
        }

        #endregion

        private void AssignSelected_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is CategoryEntry category) AssignSelection(category);
        }

        private void UnassignSelected_Click(object sender, RoutedEventArgs e)
        {
            AssignSelection(null);
        }

        /// <summary>
        /// Delete removes the objects selected in the tiles from their categories, once the user confirms. A listed object's assigned parts are removed with it,
        /// as it may only be listed for them
        /// </summary>
        private void Tile_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Delete) return;
            //Handled either way, so the key goes no further than the list
            e.Handled = true;
            var registry = Job?.ViewStates?.Categories;
            if (registry == null) return;
            var selected = RootItems.Where(x => x.IsSelected).ToList();
            if (selected.Count == 0) return;

            const int listed = 10;
            var names = string.Join(Environment.NewLine, selected.Take(listed).Select(x => "• " + x.Name))
                + (selected.Count > listed ? $"{Environment.NewLine}…and {selected.Count - listed} more" : string.Empty);
            var answer = MessageBox.Show(Window.GetWindow(this),
                $"Unassign all categories from {(selected.Count == 1 ? "this object" : $"these {selected.Count} objects")}?{Environment.NewLine}{Environment.NewLine}{names}",
                "Unassign categories", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;

            var objects = selected.SelectMany(x => new[] { x.Object }.Concat(registry[x.Tile.Entry.Category].Cast<ITxObject>().Where(part => Ancestry(part).Skip(1).Contains(x.Object))))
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
                txtStatus.Text = "Select objects in Process Simulate or in the tiles first";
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

        #region EOAT products

        /// <summary> Makes the object selected in Process Simulate the EOAT's product </summary>
        private void SetProduct_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is CategoryObjectItem item) || Job?.ViewStates?.Categories == null) return;
            var product = TxApplication.ActiveSelection.GetFilteredItems(new TxTypeFilter(typeof(ITxDisplayableObject))).OfType<ITxObject>().FirstOrDefault();
            if (product == null)
            {
                txtStatus.Text = $"Select the product for {item.Name} in Process Simulate first";
                return;
            }
            if (Equals(product, item.Object) || Ancestry(product).Contains(item.Object))
            {
                txtStatus.Text = $"{product.Name} is part of {item.Name}, select its product instead";
                return;
            }
            SetProduct(item, product);
        }

        private void ClearProduct_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is CategoryObjectItem item && Job?.ViewStates?.Categories != null) SetProduct(item, null);
        }

        void SetProduct(CategoryObjectItem item, ITxObject product)
        {
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                Job.SetEoatProduct(item.Object, product);
                txtStatus.Text = product == null ? $"{item.Name} has no product now" : $"{item.Name}'s product is now {product.Name}";
            }
            catch (Exception ex)
            {
                txtStatus.Text = $"Couldn't set the product: {ex.Message}";
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
            RefreshList();
        }

        #endregion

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

        /// <summary>
        /// Every category with a tile, in the order they're tiled: the main robot's, then the other robots', then the rest. Each collection's categories must be together.
        /// Main Product has none, as it holds the main EOAT's products, which are set on each main EOAT entry
        /// </summary>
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

    /// <summary> A collection of categories tiled together, e.g. the main robot's, with how many objects its categories list. Untitled for the categories outside the collections </summary>
    internal class CategoryCollection : ObservableObject
    {
        public CategoryCollection(string title, List<CategoryTile> tiles)
        {
            Title = title;
            Tiles = tiles;
        }

        public string Title { get; }
        public List<CategoryTile> Tiles { get; }

        private int _count;
        public int Count { get => _count; private set => SetProperty(ref _count, value); }
        public void UpdateCount() => Count = Tiles.Sum(x => x.Count);

        private bool _isExpanded = true;
        /// <summary> Kept while the tiles are refilled, as the collections are only built once per job </summary>
        public bool IsExpanded { get => _isExpanded; set => SetProperty(ref _isExpanded, value); }
    }

    /// <summary> A category's tile, listing the objects in it </summary>
    internal class CategoryTile : ObservableObject
    {
        public CategoryTile(CategoryEntry entry)
        {
            Entry = entry;
        }

        public CategoryEntry Entry { get; }
        /// <summary> Main EOAT entries each have the product their slides show </summary>
        public bool IsEoat => Entry.Category == ObjCategories.MainEOAT;
        public ObservableCollection<CategoryObjectItem> Items { get; } = new ObservableCollection<CategoryObjectItem>();

        private int _count;
        public int Count { get => _count; private set { if (SetProperty(ref _count, value)) OnPropertyChanged(nameof(IsEmpty)); } }
        public bool IsEmpty => Count == 0;
        public void UpdateCount() => Count = Items.Count;
    }

    /// <summary>
    /// An object listed in its category's tile, or one of its parts listed under it while it's expanded.
    /// A part is ticked while it, or an object it's inside, is assigned to the category
    /// </summary>
    internal class CategoryObjectItem : ObservableObject
    {
        /// <param name="parent"> The item this one is a part of, or null for a listed object </param>
        public CategoryObjectItem(CategoryTile tile, CategoryObjectItem parent, ITxObject obj)
        {
            Tile = tile;
            Parent = parent;
            Object = obj;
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

        public CategoryTile Tile { get; }
        public CategoryObjectItem Parent { get; }
        /// <summary> The object's parts, read from the study while it's expanded </summary>
        public ObservableCollection<CategoryObjectItem> Children { get; } = new ObservableCollection<CategoryObjectItem>();
        public ITxObject Object { get; }
        /// <summary> A listed object, which has no tick box as it's always in the category, wholly or through its parts </summary>
        public bool IsRoot => Parent == null;
        public bool HasCheckBox => Parent != null;
        public bool HasParts { get; }
        public string Name { get; }
        public string TypeName { get; }

        private bool _isSelected;
        /// <summary> Selected in its tile's list. Only listed objects can be </summary>
        public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }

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

        /// <summary> A main EOAT entry, which shows its product below it </summary>
        public bool HasProductSlot => IsRoot && Tile.IsEoat;
        public bool HasProduct { get; private set; }
        public string ProductName { get; private set; } = string.Empty;

        public void SetProduct(ITxObject product)
        {
            HasProduct = product != null;
            try
            {
                ProductName = product?.Name ?? "none";
            }
            catch (Exception ex)
            {
                ProductName = $"(unreadable: {ex.GetType().Name})";
            }
            OnPropertyChanged(nameof(HasProduct));
            OnPropertyChanged(nameof(ProductName));
        }
    }
}
