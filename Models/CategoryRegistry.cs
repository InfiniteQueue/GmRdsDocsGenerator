using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading.Tasks;
using GmRdsDocsGenerator.Constants;
using Tecnomatix.Engineering;
using static GmRdsDocsGenerator.Statics.SnapshotStatics;

namespace GmRdsDocsGenerator.Models
{
    internal class CategoryRegistry
    {
        public CategoryRegistry(){
            foreach(var item in CategoryColors)
            {
                InitNewCategoryCollection(item);
            }
        }

        public IEnumerable<ITxObject> this[ObjCategories category] => categoryLists.TryGetValue(category, out var value) ? value : Enumerable.Empty<ITxObject>();

        /// <summary>
        /// The category's top-level entries, as the category editor lists them, e.g. each main EOAT: its objects that aren't inside another entry,
        /// and objects split into their parts by unticking some of them, while any of their parts is still assigned. In the order their first objects were assigned.
        /// An entry may only be in the category through its parts, see Members and UntickedParts
        /// </summary>
        public List<ITxObject> Entries(ObjCategories category)
        {
            var items = this[category].ToList();
            var split = splitObjects.TryGetValue(category, out var objects) ? objects : new List<ITxObject>();
            split.RemoveAll(obj => !items.Any(item => Ancestry(item).Contains(obj)));
            var candidates = items.Concat(split).Distinct().ToList();
            var listed = candidates.Where(candidate => !Ancestry(candidate).Skip(1).Any(candidates.Contains)).ToList();
            return items.Select(item => listed.First(obj => Ancestry(item).Contains(obj))).Distinct().ToList();
        }

        /// <summary> Keeps the object listed after it was unassigned in favour of some of its parts, so the category editor still shows it with them inside </summary>
        public void RememberSplit(ObjCategories category, ITxObject obj)
        {
            if (!splitObjects.TryGetValue(category, out var objects)) splitObjects[category] = objects = new List<ITxObject>();
            if (!objects.Contains(obj)) objects.Add(obj);
        }

        /// <summary> See Entries </summary>
        readonly Dictionary<ObjCategories, List<ITxObject>> splitObjects = new Dictionary<ObjCategories, List<ITxObject>>();

        #region EOAT products

        /// <summary> The product assigned to each main EOAT entry. The Main Product category holds exactly these, so they're coloured and shown in the cell views </summary>
        readonly Dictionary<ITxObject, ITxObject> eoatProducts = new Dictionary<ITxObject, ITxObject>();
        /// <summary> Main EOAT entries the user left without a product, so one isn't matched to them again </summary>
        readonly HashSet<ITxObject> eoatsWithoutProduct = new HashSet<ITxObject>();

        /// <summary> The product assigned to the main EOAT entry, or null if it has none </summary>
        public ITxObject ProductOf(ITxObject eoat) => eoat != null && eoatProducts.TryGetValue(eoat, out var product) ? product : null;

        /// <summary> Assigns the product to the main EOAT entry in place of any it had, or leaves the entry without one when it's null, which isn't then filled automatically </summary>
        public void SetEoatProduct(ITxObject eoat, ITxObject product)
        {
            var previous = ProductOf(eoat);
            if (product == null)
            {
                eoatProducts.Remove(eoat);
                eoatsWithoutProduct.Add(eoat);
            }
            else
            {
                eoatProducts[eoat] = product;
                eoatsWithoutProduct.Remove(eoat);
                if (product is ITxDisplayableObject displayable && !this[ObjCategories.MainProduct].Contains(product)) AssignItem(displayable, ObjCategories.MainProduct);
            }
            if (previous != null && !Equals(previous, product)) ReleaseProduct(previous);
        }

        /// <summary> Takes the product out of Main Product once no EOAT entry has it </summary>
        void ReleaseProduct(ITxObject product)
        {
            if (!eoatProducts.ContainsValue(product) && product is ITxDisplayableObject displayable && this[ObjCategories.MainProduct].Contains(product)) UnassignItem(displayable);
        }

        /// <summary>
        /// Brings the EOAT products up to date after the categories change: entries no longer in Main EOAT lose their product, products taken out of Main Product
        /// another way (e.g. Unassign selected) stop being their EOAT's, and entries without a product are given the one match finds, unless the user cleared it
        /// </summary>
        /// <param name="match"> The product for an EOAT entry that isn't one of the given products already assigned, or null if none is found </param>
        public void SyncEoatProducts(Func<ITxObject, ICollection<ITxObject>, ITxObject> match)
        {
            var entries = Entries(ObjCategories.MainEOAT);
            var inCategory = this[ObjCategories.MainProduct].ToList();
            foreach (var pair in eoatProducts.ToList())
            {
                if (!entries.Contains(pair.Key))
                {
                    eoatProducts.Remove(pair.Key);
                    ReleaseProduct(pair.Value);
                }
                else if (!inCategory.Contains(pair.Value))
                {
                    eoatProducts.Remove(pair.Key);
                    eoatsWithoutProduct.Add(pair.Key);
                }
            }
            eoatsWithoutProduct.RemoveWhere(eoat => !entries.Contains(eoat));

            var claimed = eoatProducts.Values.ToList();
            foreach (var eoat in entries.Where(x => !eoatProducts.ContainsKey(x) && !eoatsWithoutProduct.Contains(x)))
            {
                if (!(match(eoat, claimed) is ITxObject product)) continue;
                SetEoatProduct(eoat, product);
                claimed.Add(product);
            }

            //Anything else in Main Product, as it only holds the EOAT's products
            foreach (var stale in this[ObjCategories.MainProduct].Where(x => !eoatProducts.ContainsValue(x)).OfType<ITxDisplayableObject>().ToList()) UnassignItem(stale);
        }

        #endregion

        /// <summary> The objects in the category that make up the entry: the entry itself, or its ticked parts when some of its parts were unticked </summary>
        public List<ITxObject> Members(ObjCategories category, ITxObject entry) => this[category].Where(item => Ancestry(item).Contains(entry)).ToList();

        /// <summary> The entry's parts left out of the category by unticking them in the category editor, as the largest parts with nothing inside them in the category </summary>
        public List<ITxObject> UntickedParts(ObjCategories category, ITxObject entry)
        {
            var items = this[category].ToList();
            var unticked = new List<ITxObject>();
            void Visit(ITxObject obj)
            {
                if (items.Contains(obj)) return;
                if (!items.Any(item => Ancestry(item).Skip(1).Contains(obj)))
                {
                    unticked.Add(obj);
                    return;
                }
                foreach (var part in (obj as ITxObjectCollection)?.GetDirectDescendants(new TxNoTypeFilter()).OfType<ITxDisplayableObject>().Cast<ITxObject>()
                    ?? Enumerable.Empty<ITxObject>()) Visit(part);
            }
            Visit(entry);
            return unticked;
        }

        public void AssignItem(ITxDisplayableObject obj, ObjCategories category)
        {
            if (obj == null) return;
            var wasCategorised = IsCategorised(obj);
            if (!wasCategorised) originalColors[obj] = AssignedColor(obj);

            foreach (var list in categoryLists) list.Value.Remove(obj);
            categoryLists[category].Add(obj);

            //Objects in a category without a colour keep their own, so undo the colour of the category the object was moved from
            if (wasCategorised && CategoryColors[category] == null) RestoreOriginalColor(obj);
        }
        public void AssignItems(IEnumerable<ITxDisplayableObject> objects, ObjCategories category)
        {
            foreach (var obj in objects) AssignItem(obj, category);
        }

        /// <summary> Removes the object from its categories and gives it back the colour it had before it was categorised </summary>
        public void UnassignItem(ITxDisplayableObject obj)
        {
            if (!IsCategorised(obj)) return;

            foreach (var list in categoryLists) list.Value.Remove(obj);
            RestoreOriginalColor(obj);
            originalColors.Remove(obj);
        }

        bool IsCategorised(ITxDisplayableObject obj) => categoryLists.Values.Any(x => x.Contains(obj));

        void RestoreOriginalColor(ITxDisplayableObject obj)
        {
            if (originalColors.TryGetValue(obj, out var color) && color != null) obj.Color = color;
            else obj.RestoreColor();
        }

        /// <summary>
        /// The colour assigned to the object, or null if it has none, so RestoreColor gives it back its own.
        /// Also null when the object's parts are in several colours, as they can't all be given back with one
        /// </summary>
        static TxColor AssignedColor(ITxDisplayableObject obj)
        {
            if (obj == null) return null;
            try
            {
                if (obj.GetColors()?.Count > 1) return null;
                return obj.Color;
            }
            catch (TxException) //Thrown by parts with no colour assigned. Compounds return null instead
            {
                return null;
            }
        }

        private Dictionary<ObjCategories, ObservableCollection<ITxDisplayableObject>> categoryLists = new Dictionary<ObjCategories, ObservableCollection<ITxDisplayableObject>>();

        /// <summary> Colours of categorised objects from when they were first categorised. A null colour means the object had none assigned </summary>
        private Dictionary<ITxDisplayableObject, TxColor> originalColors = new Dictionary<ITxDisplayableObject, TxColor>();

        public enum ObjCategories
        {
            MainRobotContainers,
            MainTxRobot,
            MainDcs,
            OtherRobotsContainers,
            OtherTxRobots,
            MainEOAT,
            OtherEOAT,
            MainRisers,
            OtherRisers,
            /// <summary> DCS models inside the robot itself, attached to its links rather than its tool. Hidden in every view </summary>
            MainInternalDcs,
            OtherInternalDcs,
            MainRobotToolChanger,
            MainEOATToolChangers,
            /// <summary> The equipment in the main robot's container nearest the locations of its cap changer operation </summary>
            MainCapChanger,
            Fencing,
            MainProduct,
            OtherRobotProduct,
            CPCSharedZones,
            CPCSharedZonesCSC,
            CPCRestrictedZones,
            CPCRestrictedZonesCSC,
            RestrictedVolume,
            Tooling,
        }

        /// <summary> Links categories to their color for screenshots. Value may be null if color should not be overwritten </summary>
        public static Dictionary<ObjCategories, TxColor> CategoryColors => new Dictionary<ObjCategories, TxColor>()
        {
            {ObjCategories.MainRobotContainers, GMColours.Blue },
            {ObjCategories.MainTxRobot, null },
            {ObjCategories.MainDcs, GMColours.Blue },
            {ObjCategories.OtherRobotsContainers, null },
            {ObjCategories.OtherTxRobots, GMColours.Gray1 },
            {ObjCategories.MainEOAT, GMColours.Red },
            {ObjCategories.OtherEOAT, GMColours.Red },
            {ObjCategories.MainRisers, GMColours.Blue },
            {ObjCategories.OtherRisers, GMColours.Blue },
            {ObjCategories.MainInternalDcs, null },
            {ObjCategories.OtherInternalDcs, null },
            {ObjCategories.MainRobotToolChanger, GMColours.Red },
            {ObjCategories.MainEOATToolChangers, GMColours.Red },
            {ObjCategories.MainCapChanger, GMColours.Blue },
            {ObjCategories.Fencing, GMColours.Yellow },
            {ObjCategories.MainProduct, GMColours.Blue },
            {ObjCategories.OtherRobotProduct, GMColours.Blue },
            {ObjCategories.CPCSharedZones, GMColours.CPCSharedZones },
            {ObjCategories.CPCSharedZonesCSC, GMColours.CPCSharedZonesCSC },
            {ObjCategories.CPCRestrictedZones, GMColours.CPCRestrictedZones },
            {ObjCategories.CPCRestrictedZonesCSC, GMColours.CPCRestrictedZonesCSC },
            {ObjCategories.RestrictedVolume, null },
            {ObjCategories.Tooling, GMColours.Black1 },
        };
        void InitNewCategoryCollection(KeyValuePair<ObjCategories, TxColor> item)
        {
            var collection = new ObservableCollection<ITxDisplayableObject>();
            categoryLists[item.Key] = collection;
            collection.CollectionChanged += (s, e) =>
            {
                ColorAddedItems(e.NewItems, item.Value);
                CollectionChanged?.Invoke(this, e);
            };

        }

        /// <summary> Subscribes to CollectionChanged to run automatically when an object is added to a list /// </summary>
        void ColorAddedItems(IList newItems, TxColor newColor)
        {
            if (newColor == null || newItems == null || newItems.Count == 0) return;
            foreach (var item in newItems.OfType<ITxDisplayableObject>()) item.Color = newColor;
        }

        public void ColorAllItems() => ColorItems((category, item) => true);

        public void ApplyCategoryColor(ObjCategories category)
        {
            if (CategoryColors[category] is TxColor foundColor)
            {
                foreach (var item in categoryLists[category]) item.Color = foundColor;
            }
        }

        public void ApplyCategoryColors(ICollection<ObjCategories> categories) => ColorItems((category, item) => categories.Contains(category));

        /// <summary> Gives the categorised objects among or inside the given ones their category colour, e.g. after the given ones' colours have changed </summary>
        public void ColorItemsWithin(IEnumerable<ITxObject> objects)
        {
            var roots = objects.ToList();
            ColorItems((category, item) => Ancestry(item).Any(roots.Contains));
        }

        /// <summary>
        /// Gives the categorised objects containing or inside the given one the colour they had before they were categorised, so it's shown in its own colours.
        /// Containers are restored before what's inside them, as restoring a container's colour restores everything inside it
        /// </summary>
        public void RestoreOriginalColorsAround(ITxObject obj)
        {
            var ancestry = Ancestry(obj).ToList();
            var items = categoryLists.Values.SelectMany(x => x)
                .Where(item => ancestry.Contains(item) || Ancestry(item).Contains(obj))
                .Distinct()
                .OrderBy(item => Ancestry(item).Count())
                .ToList();
            foreach (var item in items) RestoreOriginalColor(item);
        }

        /// <summary> Colours the categorised objects matching the filter. Objects inside others are coloured after them, as colouring an object colours everything inside it </summary>
        void ColorItems(Func<ObjCategories, ITxDisplayableObject, bool> filter)
        {
            var colors = CategoryColors;
            var items = categoryLists
                .Where(pair => colors[pair.Key] != null)
                .SelectMany(pair => pair.Value.Where(item => filter(pair.Key, item)).Select(item => (Item: item, Color: colors[pair.Key])))
                .OrderBy(x => Ancestry(x.Item).Count())
                .ToList();
            foreach (var (item, color) in items) item.Color = color;
        }

        /// <summary> The object followed by the collections it's inside, out to the root </summary>
        static IEnumerable<ITxObject> Ancestry(ITxObject obj)
        {
            for (var current = obj; current != null; current = current.Collection) yield return current;
        }

        public event NotifyCollectionChangedEventHandler CollectionChanged;
    }
}
