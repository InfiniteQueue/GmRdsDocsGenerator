using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    /// <summary> Finds the devices in an EOAT and the poses the EOAT views show them in </summary>
    internal static class EoatPoses
    {
        /// <summary> The EOAT if it's a device, and the devices inside it </summary>
        public static List<ITxDevice> Devices(ITxObject eoat)
        {
            var devices = new List<ITxDevice>();
            if (eoat is ITxDevice device) devices.Add(device);
            if (eoat is ITxObjectCollection collection) devices.AddRange(collection.GetAllDescendants(new TxTypeFilter(typeof(ITxDevice))).OfType<ITxDevice>());
            return devices.Distinct().ToList();
        }

        /// <summary>
        /// The device's first pose named 'open', else its first named 'load', else the one with 'open' in its name followed by the largest number,
        /// e.g. OPEN_2 over OPEN_1, else the same for 'load'. Ignores case. Null if it has none of these
        /// </summary>
        public static TxPose OpenPose(ITxDevice device)
        {
            var poses = device.PoseList.OfType<TxPose>().ToList();
            return Named(poses, "open") ?? Named(poses, "load") ?? LargestNumbered(poses, "open") ?? LargestNumbered(poses, "load");
        }

        static TxPose Named(List<TxPose> poses, string name) => poses.FirstOrDefault(pose => string.Equals(pose.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary> The first of the poses whose name has the phrase followed somewhere by the largest number, or null if none has a number after it </summary>
        static TxPose LargestNumbered(List<TxPose> poses, string phrase)
        {
            var pattern = new Regex(Regex.Escape(phrase) + @".*?(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
            return poses
                .Select(pose => (Pose: pose, Match: pattern.Match(pose.Name ?? "")))
                .Where(x => x.Match.Success)
                .OrderByDescending(x => double.Parse(x.Match.Groups[1].Value, CultureInfo.InvariantCulture))
                .Select(x => x.Pose)
                .FirstOrDefault();
        }
    }
}
