using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Services.ViewSetup
{
    /// <summary>
    /// Where the DCS views put the joints of the main robot's EOAT: each driving joint at zero or the limit furthest from zero, whichever makes the box around
    /// its EOAT's visible geometry larger, so the screenshots show how far the EOAT reaches
    /// </summary>
    internal class EoatJointPositions
    {
        /// <summary> Each EOAT device's driving joint values, in the order of its DrivingJoints </summary>
        readonly List<(ITxDevice Device, double[] Values)> poses = new List<(ITxDevice, double[])>();

        EoatJointPositions() { }

        /// <summary>
        /// Measures each EOAT's driving joints at zero and at the limit furthest from zero, with the other joints' links and what's attached to them hidden,
        /// so its box only changes with the joint being measured. The limit is used when neither is larger. Joints with no limits stay at zero.
        /// Leaves the EOAT hidden and its joints at zero, as views hide everything before displaying what they show, then apply the positions
        /// </summary>
        public static EoatJointPositions Find(IEnumerable<ITxObject> eoat)
        {
            var found = new EoatJointPositions();
            foreach (var entry in eoat.OfType<ITxDisplayableObject>())
            {
                var devices = Devices(entry);
                var moved = devices.SelectMany(device => device.AllJointsAfterCompilation.OfType<TxJoint>()).Distinct()
                    .ToDictionary(joint => joint, MovedBy);
                foreach (var device in devices) SetPose(device, new double[device.DrivingJoints.Count]);

                foreach (var device in devices)
                {
                    var joints = device.DrivingJoints.OfType<TxJoint>().ToList();
                    var values = new double[joints.Count];
                    for (int i = 0; i < joints.Count; i++)
                    {
                        var extreme = FurthestLimit(joints[i]);
                        if (extreme == 0) continue;

                        entry.Display();
                        var shown = moved.TryGetValue(joints[i], out var own) ? own : new List<ITxObject>();
                        BlankAll(moved.Where(pair => !Equals(pair.Key, joints[i])).SelectMany(pair => pair.Value).Except(shown));

                        //The other joints stay at zero, so one that carries this joint's link moves it the same way for both measurements
                        var atZero = VisibleVolume(entry);
                        var trial = new double[joints.Count];
                        trial[i] = extreme;
                        SetPose(device, trial);
                        var atExtreme = VisibleVolume(entry);
                        SetPose(device, new double[joints.Count]);
                        values[i] = atZero > atExtreme * (1 + 1e-6) ? 0 : extreme;
                        Debug.WriteLine($"{entry.Name} {joints[i].Name}: box volume {atZero:E3} at 0, {atExtreme:E3} at {extreme:F3}, using {values[i]:F3}");
                    }
                    found.poses.Add((device, values));
                }
                entry.Blank();
            }
            return found;
        }

        /// <summary> Moves the joints to their positions, returning the poses they were in so Restore can put them back </summary>
        public List<(ITxDevice Device, TxPoseData Pose)> Apply()
        {
            var previous = poses.Select(pose => (pose.Device, new TxPoseData(pose.Device.CurrentPose))).ToList();
            foreach (var (device, values) in poses) SetPose(device, values);
            return previous;
        }

        public static void Restore(IEnumerable<(ITxDevice Device, TxPoseData Pose)> previous)
        {
            foreach (var (device, pose) in previous) device.CurrentPose = pose;
        }

        /// <summary> The EOAT if it's a device, and the devices inside it </summary>
        static List<ITxDevice> Devices(ITxObject eoat)
        {
            var devices = new List<ITxDevice>();
            if (eoat is ITxDevice device) devices.Add(device);
            if (eoat is ITxObjectCollection collection) devices.AddRange(collection.GetAllDescendants(new TxTypeFilter(typeof(ITxDevice))).OfType<ITxDevice>());
            return devices.Distinct().ToList();
        }

        /// <summary> The joint's child link and what's attached to it, e.g. the links of joints that depend on it in a linkage </summary>
        static List<ITxObject> MovedBy(TxJoint joint)
        {
            if (joint.ChildLink == null) return new List<ITxObject>();
            return new ITxObject[] { joint.ChildLink }.Concat(SimObjectRetrieval.GetAllAttachmentDescendants(joint.ChildLink)).Distinct().ToList();
        }

        /// <summary>
        /// The joint's soft limit furthest from zero, e.g. the lower one for a clamp that closes towards negative values, the upper one when they're equally far,
        /// or zero if it has no limits, as its range is then hundreds of turns
        /// </summary>
        static double FurthestLimit(TxJoint joint)
        {
            if (joint.HardLimits is TxJointNoneHardLimits) return 0;
            return Math.Abs(joint.LowerSoftLimit) > Math.Abs(joint.UpperSoftLimit) ? joint.LowerSoftLimit : joint.UpperSoftLimit;
        }

        static void SetPose(ITxDevice device, double[] values) => device.CurrentPose = new TxPoseData { JointValues = new ArrayList(values) };

        static void BlankAll(IEnumerable<ITxObject> objects)
        {
            foreach (var obj in objects.OfType<ITxDisplayableObject>()) obj.Blank();
        }

        /// <summary> Volume of the box around the object's displayed geometry, or zero if none is displayed </summary>
        static double VisibleVolume(ITxObject obj)
        {
            var box = new TxBoundingBoxCalculator(new TxObjectList { obj }).CalculateVisibleObjectsBoundingBox();
            var size = box.Higher - box.Lower;
            var volume = size.X * size.Y * size.Z;
            return double.IsNaN(volume) || double.IsInfinity(volume) || volume < 0 ? 0 : volume;
        }
    }
}
