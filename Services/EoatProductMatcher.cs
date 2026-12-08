using System;
using System.Collections.Generic;
using System.Linq;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Services
{
    /// <summary> Finds the product a main EOAT entry handles, for its slides to show </summary>
    internal static class EoatProductMatcher
    {
        /// <summary>
        /// The product the EOAT handles, other than those already claimed by other EOAT: the nearest product attached to it, or failing that the nearest of the
        /// robot's products in a folder named after part of the EOAT's name, e.g. PRODUCT/T01 for EE_MAB59865S_T01. Null if neither finds one
        /// </summary>
        /// <param name="robotProducts"> The products found attached to the robot, see SimObjectRetrieval.GetPanels </param>
        public static ITxObject Match(ITxObject eoat, IEnumerable<ITxObject> robotProducts, ICollection<ITxObject> claimed)
        {
            if (eoat == null) return null;
            try
            {
                var attached = SimObjectRetrieval.GetAllAttachmentDescendants(eoat as ITxLocatableObject)
                    .Where(x => IsProduct(x) && !claimed.Contains(x)).Distinct().ToList();
                if (Nearest(eoat, attached) is ITxObject product) return product;

                var tokens = eoat.Name.Split(new[] { '_', ' ', '-', '.' }, StringSplitOptions.RemoveEmptyEntries);
                var named = robotProducts.Where(x => !claimed.Contains(x) && FoldersWithinProduct(x).Any(folder => tokens.Contains(folder.Name, StringComparer.OrdinalIgnoreCase))).ToList();
                return Nearest(eoat, named);
            }
            catch (Exception) //E.g. an object deleted from the study. The user can still assign the product themselves
            {
                return null;
            }
        }

        /// <summary> A component that isn't a device, in a collection named PRODUCT, the same as the robot's products are found </summary>
        static bool IsProduct(ITxObject obj) =>
            obj is ITxComponent && !(obj is ITxDevice) && SimObjectRetrieval.StepUpParents(obj).Any(x => string.Equals(x.Name, "product", StringComparison.OrdinalIgnoreCase));

        /// <summary> The collections between the product and its PRODUCT collection, e.g. T01 in PRODUCT/T01 </summary>
        static IEnumerable<ITxObjectCollection> FoldersWithinProduct(ITxObject product) =>
            SimObjectRetrieval.StepUpParents(product).TakeWhile(x => !string.Equals(x.Name, "product", StringComparison.OrdinalIgnoreCase));

        /// <summary> The product whose origin is nearest the EOAT's, by name when several are as near, e.g. copies at the same place </summary>
        static ITxObject Nearest(ITxObject eoat, List<ITxObject> products)
        {
            if (products.Count == 0) return null;
            if (!(eoat is ITxLocatableObject locatable)) return products[0];
            var origin = locatable.AbsoluteLocation.Translation;
            return products.OrderBy(x => x is ITxLocatableObject product ? Distance(product.AbsoluteLocation.Translation, origin) : double.MaxValue)
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).First();
        }

        static double Distance(TxVector a, TxVector b)
        {
            var difference = a - b;
            return Math.Sqrt(difference.X * difference.X + difference.Y * difference.Y + difference.Z * difference.Z);
        }
    }
}
