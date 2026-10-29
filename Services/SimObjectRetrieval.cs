using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Tecnomatix.Engineering;
using Tecnomatix.Planning;

namespace GmRdsDocsGenerator.Services
{
    public static class SimObjectRetrieval
    {
        /// <summary> All ItxDevice attachments that aren't part of the robot equipment (e.g. dress parts).  
        /// Should allow equipments as well as the robot itself</summary>
        public static IEnumerable<ITxDevice> GetEOAT(ITxObjectCollection sourceRobot)
        {
            var allAttachments = GetRobotAttachments(sourceRobot);

            var robotGroup = sourceRobot.Collection.Collection;
            var equipment = GetRobotEquipment(sourceRobot);

            IEnumerable<ITxDevice> devices = allAttachments.OfType<ITxDevice>();

            var withoutAdapters = devices.Where(x =>
            !(x is ITxStorable storable &&
            (storable.StorageObject as TxLibraryStorage)?.FullPath?.ToLower().Contains("\\adapter") == true)
            );

            var withinRobotGroup = withoutAdapters.Where(x => StepUpParents(x).Any(y => y == robotGroup));

            var notInRobotEquipment = withinRobotGroup.Where(x => StepUpParents(x).Any(y => y == equipment) == false);

            return notInRobotEquipment;
        }

        /// <summary> The first parent of the robot that is a PmEquipmentInstance, or null if there is none </summary>
        static ITxObjectCollection GetRobotEquipment(ITxObject robot)
        {
            return StepUpParents(robot, true).FirstOrDefault(x => (x as ITxProcessModelObject)?.PlanningRepresentation?.PlanningType == "PmEquipmentInstance");
        }


        /// <summary>
        /// Components that aren't ItxDevice, are under a collection named 'PRODUCT', and are attached to the robot's toolframe or k7
        /// either directly or through other attachments (e.g. held by the EOAT)
        /// </summary>
        public static ITxComponent[] GetPanels(ITxObjectCollection sourceRobot)
        {
            var ItxComponents = GetRobotAttachments(sourceRobot).ToList();
            //var allAttachments = directAttachments.Concat(directAttachments.OfType<ITxLocatableObject>().SelectMany(x => GetAllAttachmentDescendants(x)));

            //IEnumerable<ITxComponent> ItxComponents = allAttachments.OfType<ITxComponent>();

            var filteredItems = ItxComponents.Where(x => !(x is ITxDevice) && StepUpParents(x).Any(y => y.Name.ToLower() == "product"));

            return filteredItems.Distinct().ToArray();
        }

        public static IEnumerable<ITxObjectCollection> StepUpParents(ITxObject child, bool includeSelf = false)
        {
            if (child == null) yield break;

            if (includeSelf && child is ITxObjectCollection) yield return child as ITxObjectCollection;

            var parent = child.Collection;
            while (parent != null && parent.Collection != parent)
            {
                //if (parent is TxPhysicalRoot || parent is TxPhysicalRoot || parent is TxLogicalRoot || parent is TxMfgRoot) break;
                yield return parent;
                parent = parent.Collection as ITxObjectCollection;
            }
        }

        public static IEnumerable<ITxObject> GetDCSObjects(ITxObjectCollection sourceRobot)
        {
            var topLevelComponents = GetRobotAttachments(sourceRobot);
            return topLevelComponents.Where(x => StepUpParents(x).Any(y => y.Name.ToLower() == "dcs"));
        }

        /// <summary> Returns attachments, and attachments of those objects or any of their children recursively </summary>
        public static IEnumerable<ITxObject> GetAllAttachmentDescendants(ITxLocatableObject rootObject) //Todo: run distinct on this
        {
            if (rootObject == null) yield break;

            var attachments = rootObject.GetDirectAttachmentDescendants(new TxNoTypeFilter());

            if (rootObject is ITxObjectCollection)
            {
                foreach (ITxLocatableObject subItem in ((rootObject as ITxObjectCollection)?.GetAllDescendants(new TxNoTypeFilter()).OfType<ITxLocatableObject>()))
                {
            //Return GetAllDescendants
                    yield return subItem;

                    foreach (var subAttachment in subItem.GetDirectAttachmentDescendants(new TxNoTypeFilter()).OfType<ITxLocatableObject>())
                    {
                        //Return their attachments
                        yield return subAttachment;

                        foreach (var recursiveSubitem in GetAllAttachmentDescendants(subAttachment))
                        {
                            //Recurse on their attachments
                            yield return recursiveSubitem;
                        }
                    }
                }
            }

            foreach (var attachment in attachments)
            {
                //Return attachments
                yield return attachment;

                if (attachment is ITxLocatableObject locatableAttachment)
                {
                    foreach (var descendant in GetAllAttachmentDescendants(locatableAttachment))
                    {
                        //Recurse on attachments
                        yield return descendant;
                    }
                }
            }
        }

        public static IEnumerable<ITxComponent> GetRobotAttachments(ITxObjectCollection sourceRobot)
        {

            var kinematicLink = sourceRobot.GetAllDescendants(new TxTypeFilter(typeof(TxKinematicLink))).FirstOrDefault(x => x.Name.ToLower() == "k7") as TxKinematicLink;
            var toolFrame = sourceRobot.GetAllDescendants(new TxTypeFilter(typeof(TxFrame))).FirstOrDefault(x => x.Name.ToLower() == "toolframe") as TxFrame;

            var allAttachments = GetAllAttachmentDescendants(toolFrame).Concat(GetAllAttachmentDescendants(kinematicLink)).Distinct();
            var topLevelComponents = allAttachments.OfType<ITxComponent>().Where(x => IsTopLevel(x));

            return topLevelComponents;
        }
        public static IEnumerable<ITxComponent> GetInbuiltRobotDcs(ITxRobot x)
        {
            var container = GetRobotContainer(x);
            if (container == null) return new ITxComponent[0];
            var kinematicLinks = (x as ITxObjectCollection).GetAllDescendants(new TxTypeFilter(typeof(TxKinematicLink))).OfType<TxKinematicLink>().Where(y => y.Name.ToLower() != "k7");
            var kinematicLinksDescendants = kinematicLinks.SelectMany(z => GetAllAttachmentDescendants(z));

            //Links are attached to each other (k6 -> k7), so the search above also reaches k7 and the EOAT on its toolframe. Remove anything mounted there
            var k7 = (x as ITxObjectCollection).GetAllDescendants(new TxTypeFilter(typeof(TxKinematicLink))).FirstOrDefault(y => y.Name.ToLower() == "k7");
            var toolFrame = (x as ITxObjectCollection).GetAllDescendants(new TxTypeFilter(typeof(TxFrame))).FirstOrDefault(y => y.Name.ToLower() == "toolframe");

            return kinematicLinksDescendants
                .Where(obj => obj.Name.ToLower().Contains("dcs"))
                .Where(obj => StepUpAttachmentParents(obj).Any(parent => Equals(parent, k7) || Equals(parent, toolFrame)) == false)
                .OfType<ITxComponent>();
        }

        /// <summary> Steps up through each object's AttachmentParent, or its Collection when it has no attachment parent </summary>
        static IEnumerable<ITxObject> StepUpAttachmentParents(ITxObject child)
        {
            var current = child;
            for (int depth = 0; depth < 1000; depth++) //Depth limit guards against an attachment loop
            {
                var next = (current as ITxLocatableObject)?.AttachmentParent ?? (ITxObject)current.Collection;
                if (next == null || Equals(next, current)) yield break; //The root's Collection is itself
                yield return next;
                current = next;
            }
        }
        /// <summary>
        /// All TxGroups under DCS / [robot's collection] / SafeZones, where the robot's collection is a direct child of a collection named "DCS"
        /// whose first two underscore separated name parts match the robot container's, e.g. "QA185_R01" for "QA185_R01_B01"
        /// </summary>
        public static IEnumerable<TxGroup> GetCpcZones(ITxRobot robot)
        {
            var container = GetRobotContainer(robot);
            if (container == null) return Enumerable.Empty<TxGroup>();
            var containerPrefix = FirstTwoNameParts(container.Name);

            var dcsCollections = TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(ITxObjectCollection)))
                .OfType<ITxObjectCollection>()
                .Where(x => x.Name.ToLower() == "dcs");

            var robotDcsCollections = dcsCollections
                .SelectMany(dcs => dcs.GetDirectDescendants(new TxTypeFilter(typeof(ITxObjectCollection))).OfType<ITxObjectCollection>())
                .Where(x => string.Equals(FirstTwoNameParts(x.Name), containerPrefix, StringComparison.OrdinalIgnoreCase));

            var safeZoneCollections = robotDcsCollections
                .SelectMany(x => x.GetAllDescendants(new TxTypeFilter(typeof(ITxObjectCollection))).OfType<ITxObjectCollection>())
                .Where(x => x.Name.ToLower() == "safezones");

            return safeZoneCollections.SelectMany(x => x.GetAllDescendants(new TxTypeFilter(typeof(TxGroup))).OfType<TxGroup>());
        }

        /// <summary> The first component attached to the robot's k7 or toolframe, directly or through other attachments, whose file path contains "TOOLCHANGERS" </summary>
        public static void GetToolChangers(ITxObjectCollection sourceRobot, out ITxComponent robotSideToolchanger, out TxObjectList<ITxComponent> eoatSideToolChanger)
        {
            var kinematicLink = sourceRobot.GetAllDescendants(new TxTypeFilter(typeof(TxKinematicLink))).FirstOrDefault(x => x.Name.ToLower() == "k7") as ITxLocatableObject;

            var toolFrame = sourceRobot.GetAllDescendants(new TxTypeFilter(typeof(TxFrame))).FirstOrDefault(x => x.Name.ToLower() == "toolframe") as ITxLocatableObject;

            var toolChangers = new[] { kinematicLink, toolFrame }
                .Where(x => x != null)
                .SelectMany(x => GetAllAttachmentDescendants(x))
                .OfType<ITxStorable>()
                .Where(x => SimDataRetrieval.GetFilePath(x).IndexOf("TOOLCHANGERS", StringComparison.OrdinalIgnoreCase) >= 0)
                .OfType<ITxComponent>().Where(x => x.IsTopLevel()).Distinct();

            var multiFrameToolChangers = toolChangers.Where(x => ((ITxObjectCollection)x).GetDirectDescendants(new TxTypeFilter(typeof(TxFrame))).Count > 1);

            if (multiFrameToolChangers.Count() == 1) {
                robotSideToolchanger = multiFrameToolChangers.First();
                eoatSideToolChanger = new TxObjectList<ITxComponent>(toolChangers.Where(x => x != multiFrameToolChangers.First()));
            }
            else
            {
                var pinToolChanger = multiFrameToolChangers.FirstOrDefault(x => ((ITxObjectCollection)x).GetDirectDescendants(new TxTypeFilter(typeof(TxFrame))).Any(y => y.Name.ToLower().Contains("pin"))) ?? multiFrameToolChangers.FirstOrDefault();
                robotSideToolchanger = pinToolChanger;
                eoatSideToolChanger = new TxObjectList<ITxComponent>(toolChangers.Where( x => x != pinToolChanger));
            }
        }

        /// <summary> The first component under the robot's container whose file path contains "BASE_PLATES" or "RISERS" </summary>
        public static ITxComponent GetRiser(ITxRobot robot)
        {
            var container = GetRobotContainer(robot);
            if (container == null) return null;

            return container.GetAllDescendants(new TxNoTypeFilter())
                .OfType<ITxStorable>()
                .Where(x =>
                {
                    var path = SimDataRetrieval.GetFilePath(x);
                    return path.IndexOf("BASE_PLATES", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf("RISERS", StringComparison.OrdinalIgnoreCase) >= 0;
                })
                .OfType<ITxComponent>()
                .FirstOrDefault();
        }

        /// <summary>
        /// The operation the robot changes its caps in: of the operations simulating the robot, those with "cap" in their name.
        /// If several have it, those with "capch" in their name if any do, then the one with the most direct descendants, then the first. Null if none has "cap"
        /// </summary>
        public static ITxOperation GetCapChangerOperation(ITxRobot robot)
        {
            var operations = TxApplication.ActiveDocument.OperationRoot.GetAllDescendants(new TxTypeFilter(typeof(ITxOperation)))
                .OfType<ITxOperation>()
                .Where(x => x.SimulatedObjects?.OfType<ITxObject>().Contains(robot) == true)
                .Where(x => x.Name.IndexOf("cap", StringComparison.OrdinalIgnoreCase) >= 0)
                .ToList();
            var capChangeOperations = operations.Where(x => x.Name.IndexOf("capch", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (capChangeOperations.Count > 0) operations = capChangeOperations;

            //OrderByDescending is stable, so the first is taken when several have as many
            return operations.OrderByDescending(x => (x as ITxObjectCollection)?.GetDirectDescendants(new TxNoTypeFilter()).Count ?? 0).FirstOrDefault();
        }

        /// <summary>
        /// The equipment in the robot containers whose bounding box centre is closest, on average, to the locations of the robot's cap changer operation.
        /// The robot's own equipment is left out. Null if there is no such operation, it has no locations, or there is no other equipment
        /// </summary>
        public static ITxComponent GetMainCapChanger(ITxRobot robot, IEnumerable<ITxObject> robotContainers)
        {
            var operation = GetCapChangerOperation(robot) as ITxObjectCollection;
            var locations = operation?.GetAllDescendants(new TxTypeFilter(typeof(ITxLocatableObject)))
                .OfType<ITxLocatableObject>()
                .Select(x => x.AbsoluteLocation.Translation)
                .ToList();
            if (locations == null || locations.Count == 0) return null;

            var robotParents = StepUpParents(robot).ToList<ITxObject>();
            return robotContainers.OfType<ITxObjectCollection>()
                .SelectMany(x => x.GetAllDescendants(new TxTypeFilter(typeof(ITxComponent))).OfType<ITxComponent>())
                .Where(x => x.IsEquipment && !robotParents.Contains(x))
                .Distinct()
                .Select(x => (Component: x, Box: new TxBoundingBoxCalculator(new TxObjectList { x }).CalculateBoundingBox()))
                .Where(x => x.Box != null)
                .OrderBy(x => locations.Average(location => Distance(location, (x.Box.Lower + x.Box.Higher) / 2)))
                .Select(x => x.Component)
                .FirstOrDefault();
        }

        static double Distance(TxVector a, TxVector b)
        {
            var difference = a - b;
            return Math.Sqrt(difference.X * difference.X + difference.Y * difference.Y + difference.Z * difference.Z);
        }

        static string FirstTwoNameParts(string name)
        {
            return string.Join("_", name.Split('_', ' ').Take(2)).Trim();
        }

        /// <summary>
        /// The topmost collection above the robot whose name still contains the first two underscore separated parts of the robot's name,
        /// e.g. "QA185_R01" for "QA185_R01_B01". Stepping up stops at the first collection whose name doesn't contain them
        /// </summary>
        public static ITxObjectCollection GetRobotContainer(ITxRobot rob)
        {
            var robotPrefix = FirstTwoNameParts(rob.Name);
            return StepUpParents(rob).TakeWhile(x => x.Name.IndexOf(robotPrefix, StringComparison.OrdinalIgnoreCase) >= 0).LastOrDefault();
        }

        public static Dictionary<string, ITxObject> GetRestrictedVolumesByName()
        {
            var returnDict = new Dictionary<string, ITxObject>();
            var folder = TxApplication.ActiveDocument.MainFolders.FirstOrDefault(x => x.Name.ToLower() == "motion volumes");

            if (folder == null) return returnDict;

            var subFolders = ((TxMainFolder)folder).GetDirectDescendants(new TxTypeFilter(typeof(TxFolder))).OfType<TxFolder>();

            foreach(var subFolder in subFolders)
            {

                if ((subFolder as TxFolder).GetAllDescendants(new TxNoTypeFilter()).FirstOrDefault(x => x.Name.ToLower().Contains("restricted")) is ITxObject restrictedVolume) returnDict.Add(subFolder.Name, restrictedVolume);
            }

            return returnDict;
        }

        public static ITxObject GetRobotRestrictedVolume(ITxObjectCollection robotCollection)
        {
            if (robotCollection == null) return null;

            var volumes = GetRestrictedVolumesByName();
            if (volumes.Keys.FirstOrDefault(x => FirstTwoNameParts(x) == FirstTwoNameParts(robotCollection.Name)) is string dictKey)
            {
                return volumes[dictKey];
            }

            return null;
        }

        /// <summary> The components inside the collection that aren't inside another component, e.g. each fixture in a station's TOOLING collection </summary>
        public static IEnumerable<ITxComponent> TopLevelComponents(ITxObjectCollection collection)
        {
            foreach (var child in collection.GetDirectDescendants(new TxNoTypeFilter()))
            {
                if (child is ITxComponent component) yield return component;
                else if (child is ITxObjectCollection inner)
                {
                    foreach (var nested in TopLevelComponents(inner)) yield return nested;
                }
            }
        }

        /// <summary> Every frame in the study's resources, including those inside components </summary>
        public static List<TxFrame> GetAllFrames() =>
            TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(TxFrame))).OfType<TxFrame>().ToList();

        /// <summary>
        /// The robot's user frames by number, e.g. "QA060_R03_B01.uf1" as listed in the object tree's Frames folder. These are the robot's system frames named
        /// "uf" and a number (the tree adds the robot's name), along with frames in any folder named "Frames" named "uf" and a number after the robot's name and a dot.
        /// The name before the dot only has to roughly match the robot's, ignoring case and punctuation. DCS UFrames ("dcs_uf1") aren't included
        /// </summary>
        public static List<(TxFrame Frame, int Number)> GetUserFrames(ITxRobot robot)
        {
            var robotName = NameKey(robot.Name);
            var found = new List<(TxFrame Frame, int Number)>();

            foreach (var frame in (robot as TxRobot)?.GetAllSystemFrames().OfType<TxFrame>() ?? Enumerable.Empty<TxFrame>())
            {
                if (UserFrameNumber(frame.Name, out var prefix) is int number && (prefix.Length == 0 || NamesMatch(prefix, robotName))) found.Add((frame, number));
            }

            foreach (var (frame, inRobotFolder) in FramesFolders().SelectMany(x => FolderFrames(x, robotName, false)))
            {
                if (!(UserFrameNumber(frame.Name, out var prefix) is int number)) continue;
                //Without the robot's name, the frame has to be in a folder named after the robot, as the tree's own folders are
                if (prefix.Length > 0 ? NamesMatch(prefix, robotName) : inRobotFolder) found.Add((frame, number));
            }

            //The system frames come first, so they're kept when a folder lists the same frame or another with its number
            return found.GroupBy(x => x.Frame).Select(x => x.First()).GroupBy(x => x.Number).Select(x => x.First()).OrderBy(x => x.Number).ToList();
        }

        /// <summary> The number of a user frame's name ("uf1", "QA060_R03_B01.uf12"), with the name before the dot, or null if the name isn't one </summary>
        static int? UserFrameNumber(string name, out string prefix)
        {
            var match = System.Text.RegularExpressions.Regex.Match(name ?? string.Empty, @"^(?:(?<prefix>.+)\.)?uf(?<number>\d+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            prefix = match.Success ? NameKey(match.Groups["prefix"].Value) : string.Empty;
            return match.Success && int.TryParse(match.Groups["number"].Value, out var number) ? number : (int?)null;
        }

        /// <summary> The Frames main folder and any other folder named "Frames", e.g. inside a main folder </summary>
        static IEnumerable<ITxObjectCollection> FramesFolders()
        {
            var mainFolders = TxApplication.ActiveDocument.MainFolders.OfType<ITxObjectCollection>().ToList();
            var folders = mainFolders.Concat(mainFolders.SelectMany(x => x.GetAllDescendants(new TxTypeFilter(typeof(ITxFolder))).OfType<ITxObjectCollection>()))
                .Concat(TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(ITxFolder))).OfType<ITxObjectCollection>());
            return folders.Where(x => string.Equals(x.Name, "Frames", StringComparison.OrdinalIgnoreCase)).Distinct();
        }

        /// <summary>
        /// The frames in the folder and its subfolders, with whether a folder on the way is named after the robot.
        /// Walked folder by folder, as a folder's frames can belong to another collection, e.g. the physical root
        /// </summary>
        static IEnumerable<(TxFrame Frame, bool InRobotFolder)> FolderFrames(ITxObjectCollection folder, string robotKey, bool inRobotFolder)
        {
            foreach (var child in folder.GetDirectDescendants(new TxNoTypeFilter()))
            {
                if (child is TxFrame frame) yield return (frame, inRobotFolder);
                else if (child is ITxFolder subfolder)
                {
                    foreach (var item in FolderFrames(subfolder, robotKey, inRobotFolder || NamesMatch(NameKey(subfolder.Name), robotKey))) yield return item;
                }
            }
        }

        /// <summary> Lower case letters and digits only, so names differing only in case or punctuation compare equal </summary>
        static string NameKey(string name) => new string((name ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        /// <summary> Whether one name key contains the other, e.g. "qa060r03b01" and "qa060r03b01m900" </summary>
        static bool NamesMatch(string key, string robotKey) => key.Length > 0 && robotKey.Length > 0 && (key.Contains(robotKey) || robotKey.Contains(key));

        private static bool IsTopLevel(this ITxComponent txComponent)
        {
            return StepUpParents(txComponent).Any(x => x is ITxComponent) == false;
        }
    }
}
