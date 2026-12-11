using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Services
{
    /// <summary>
    /// Finds the geometry of the CPC zones programmed into a robot. Each zone is read from the robot's RJ_DCS_ZONEn parameter and its dcs_zonen
    /// system frames, as RobotDcsCpcWrite writes them. A zone's geometry is a Tx2Or3DimensionalGeometry under a collection named DCS, anywhere
    /// in the study, with the zone's number in its name and a bounding box that fits the zone
    /// </summary>
    internal static class CpcZoneDetection
    {
        const string ParameterPrefix = "RJ_DCS_ZONE";

        /// <summary>
        /// How far in mm the geometry's bounding box may be from the zone. RobotDcsCpcWrite snaps a zone's points to frames up to 10 mm from the geometry
        /// it was read from, so the geometry can be that far out
        /// </summary>
        const double Tolerance = 10;

        /// <summary> A CPC zone programmed into the robot, in world coordinates </summary>
        internal class RobotZone
        {
            public int Number;
            /// <summary> The parameter's comment, its first field </summary>
            public string Comment;
            /// <summary> The points that define the zone: a box's two opposite corners, or a lines zone's outline at its bottom and top heights </summary>
            public List<TxVector> Points;
            /// <summary> Where the zone's middle is, for a box the middle of its diagonal </summary>
            public TxVector Centre;
            public double Bottom, Top;
            public bool UsesLines;
        }

        /// <summary> The geometry of each of the robot's CPC zones that has some, with the zone's number </summary>
        public static List<(ITxObject Zone, int Number)> Find(ITxRobot robot)
        {
            var zones = ReadZones(robot);
            if (zones.Count == 0) return new List<(ITxObject, int)>();

            var candidates = DcsGeometry().Select(x => (Geometry: x, Numbers: NameNumbers(x.Name), Box: BoundingBox(x))).Where(x => x.Box != null).ToList();
            var robotPrefix = SimObjectRetrieval.FirstTwoNameParts(robot.Name);
            var found = new List<(ITxObject, int)>();
            foreach (var zone in zones)
            {
                var matches = candidates.Where(x => x.Numbers.Contains(zone.Number) && Fits(zone, x.Box)).ToList();
                if (matches.Count == 0)
                {
                    Debug.WriteLine($"{nameof(CpcZoneDetection)}: {robot.Name} zone {zone.Number} ({zone.Comment}) has no matching geometry under a DCS collection");
                    continue;
                }
                //The same zone can be modelled for several robots, e.g. a shared zone, so the robot's own copy is preferred, then the one nearest the zone
                var best = matches.OrderBy(x => InRobotsDcsFolder(x.Geometry, robotPrefix) ? 0 : 1)
                    .ThenBy(x => Distance(Centre(x.Box), zone.Centre))
                    .ThenBy(x => x.Geometry.Name, StringComparer.OrdinalIgnoreCase)
                    .First();
                found.Add((best.Geometry, zone.Number));
            }
            return found;
        }

        /// <summary> The numbers of the CPC zones programmed into the robot, whether or not they have geometry </summary>
        public static HashSet<int> ZoneNumbers(ITxRobot robot) => new HashSet<int>(ZoneParameters(robot).Select(x => x.Number));

        /// <summary> The disabling input types a zone's parameter can name, as offered in the robot's CPC settings </summary>
        static readonly string[] DisablingInputTypes = { "CSI", "SPI", "SSI", "CPC", "CSC", "JPC", "JSC", "CCL", "RPI", "FSI" };

        /// <summary>
        /// The numbers of the robot's CPC zones with a disabling input: any comma separated field of the zone's RJ_DCS_ZONEn value is one of
        /// DisablingInputTypes, e.g. CSI in "QA117-B01,Diagonal (Outside),-1,1,0,1,Power-off stop,CSI,0"
        /// </summary>
        public static HashSet<int> DisablingInputZoneNumbers(ITxRobot robot) => new HashSet<int>(ZoneParameters(robot)
            .Where(x => (x.Parameter.Value ?? string.Empty).Split(',').Any(field => DisablingInputTypes.Contains(field.Trim(), StringComparer.OrdinalIgnoreCase)))
            .Select(x => x.Number));

        /// <summary>
        /// The zone's number: the number in its name that's one of the robot's CPC zones, as Find matched it, e.g. 8 for "YD080_zone_08".
        /// Failing that, e.g. for an object the user assigned, the first number in its name
        /// </summary>
        /// <param name="robotNumbers"> The robot's zone numbers, see ZoneNumbers </param>
        public static int? ZoneNumberOf(ITxObject zone, HashSet<int> robotNumbers)
        {
            var numbers = NameNumbers(zone.Name);
            foreach (var number in numbers) if (robotNumbers.Contains(number)) return number;
            return numbers.Count > 0 ? numbers[0] : (int?)null;
        }

        /// <summary> The zones, among those given, whose zone on the robot has a disabling input, see DisablingInputZoneNumbers </summary>
        public static List<ITxObject> DisablingInputZones(ITxRobot robot, IEnumerable<ITxObject> zones)
        {
            if (robot == null) return new List<ITxObject>();
            var robotNumbers = ZoneNumbers(robot);
            var disabling = DisablingInputZoneNumbers(robot);
            return zones.Where(zone => ZoneNumberOf(zone, robotNumbers) is int number && disabling.Contains(number)).ToList();
        }

        /// <summary> Every whole number in the name, e.g. 80, 5 and 8 in "YD080_R05_zone_08" </summary>
        public static List<int> NameNumbers(string name) =>
            Regex.Matches(name ?? string.Empty, @"\d+").Cast<Match>().Select(x => int.TryParse(x.Value, out var number) ? number : -1).Where(x => x >= 0).ToList();

        #region Reading the robot

        static IEnumerable<(int Number, TxRoboticStringParam Parameter)> ZoneParameters(ITxRobot robot)
        {
            if (!(robot is TxRobot txRobot)) yield break;
            var seen = new HashSet<int>();
            //The parameter named exactly for the zone comes first, then any with a suffix, as RobotDcsCpcWrite reads them
            foreach (var parameter in txRobot.GetAllInstanceParameters().OfType<TxRoboticStringParam>().OrderBy(x => x.Type))
            {
                var match = Regex.Match(parameter.Type ?? string.Empty, $@"^{ParameterPrefix}(\d+)(?!\d)");
                if (match.Success && int.TryParse(match.Groups[1].Value, out var number) && seen.Add(number)) yield return (number, parameter);
            }
        }

        /// <summary>
        /// The robot's zones, from its parameters and system frames. The system frames' AbsoluteLocation is relative to the robot's base frame,
        /// so they're moved by it into world coordinates. Zones missing a frame they need are left out
        /// </summary>
        static List<RobotZone> ReadZones(ITxRobot robot)
        {
            var zones = new List<RobotZone>();
            if (!(robot is TxRobot txRobot)) return zones;
            try
            {
                var frames = new Dictionary<string, TxFrame>();
                foreach (var frame in txRobot.GetAllSystemFrames().OfType<TxFrame>()) if (!frames.ContainsKey(frame.Name)) frames[frame.Name] = frame;
                var basis = txRobot.Baseframe?.AbsoluteLocation ?? txRobot.AbsoluteLocation;
                TxVector World(string name) => frames.TryGetValue(name, out var frame) ? (basis * frame.AbsoluteLocation).Translation : null;

                foreach (var (number, parameter) in ZoneParameters(robot))
                {
                    var fields = (parameter.Value ?? string.Empty).Split(',');
                    var zone = new RobotZone
                    {
                        Number = number,
                        Comment = fields[0],
                        UsesLines = fields.Length > 1 && fields[1].Trim().StartsWith("Lines", StringComparison.OrdinalIgnoreCase),
                    };
                    var name = $"dcs_zone{number}";
                    if (zone.UsesLines)
                    {
                        var heights = new[] { World($"{name}_ptZ1"), World($"{name}_ptZ2") };
                        var outline = new List<TxVector>();
                        for (int i = 1; World($"{name}_pt{i}") is TxVector point; i++) outline.Add(point);
                        if (heights.Any(x => x == null) || outline.Count < 3) continue;
                        zone.Bottom = heights.Min(x => x.Z);
                        zone.Top = heights.Max(x => x.Z);
                        zone.Points = outline.SelectMany(x => new[] { new TxVector(x.X, x.Y, zone.Bottom), new TxVector(x.X, x.Y, zone.Top) }).ToList();
                        //The middle of the outline's extent, which is the middle of the prism's bounding box
                        zone.Centre = new TxVector((outline.Min(x => x.X) + outline.Max(x => x.X)) / 2, (outline.Min(x => x.Y) + outline.Max(x => x.Y)) / 2, (zone.Bottom + zone.Top) / 2);
                    }
                    else
                    {
                        var first = World($"{name}_pt1");
                        var second = World($"{name}_pt2");
                        if (first == null || second == null) continue;
                        zone.Points = new List<TxVector> { first, second };
                        zone.Bottom = Math.Min(first.Z, second.Z);
                        zone.Top = Math.Max(first.Z, second.Z);
                        zone.Centre = new TxVector((first.X + second.X) / 2, (first.Y + second.Y) / 2, (first.Z + second.Z) / 2);
                    }
                    zones.Add(zone);
                }
            }
            catch (Exception ex) //E.g. a robot without a base frame. Its zones aren't detected, and the user can still assign them
            {
                Debug.WriteLine($"{nameof(CpcZoneDetection)}: reading {robot.Name}'s CPC zones failed: {ex.Message}");
            }
            return zones;
        }

        #endregion

        #region Matching geometry

        /// <summary> Every Tx2Or3DimensionalGeometry under a collection named DCS, at any depth </summary>
        static IEnumerable<ITxObject> DcsGeometry() =>
            TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(ITxObjectCollection))).OfType<ITxObjectCollection>()
                .Where(x => string.Equals(x.Name, "DCS", StringComparison.OrdinalIgnoreCase))
                .SelectMany(x => x.GetAllDescendants(new TxTypeFilter(typeof(Tx2Or3DimensionalGeometry))))
                .Distinct();

        /// <summary>
        /// Whether the geometry's bounding box fits the zone, whichever way the zone's box is turned about its DCS user frame: it has the zone's centre and
        /// its bottom and top heights, and holds each of the zone's points. A box turned from the world axes has a larger bounding box than its own,
        /// but still centred on the middle of its diagonal, and still holding its corners
        /// </summary>
        static bool Fits(RobotZone zone, TxBoundingBox box)
        {
            if (Distance(Centre(box), zone.Centre) > Tolerance) return false;
            if (Math.Abs(box.Lower.Z - zone.Bottom) > Tolerance || Math.Abs(box.Higher.Z - zone.Top) > Tolerance) return false;
            return zone.Points.All(point => point.X >= box.Lower.X - Tolerance && point.X <= box.Higher.X + Tolerance
                && point.Y >= box.Lower.Y - Tolerance && point.Y <= box.Higher.Y + Tolerance);
        }

        /// <summary> Whether the geometry is in a DCS collection's child named for the robot, e.g. DCS/YD080_R05_B01 for YD080_R05_B01, where its own zones are kept </summary>
        static bool InRobotsDcsFolder(ITxObject geometry, string robotPrefix)
        {
            ITxObject previous = null;
            foreach (var parent in SimObjectRetrieval.StepUpParents(geometry))
            {
                if (string.Equals(parent.Name, "DCS", StringComparison.OrdinalIgnoreCase))
                {
                    return previous != null && string.Equals(SimObjectRetrieval.FirstTwoNameParts(previous.Name), robotPrefix, StringComparison.OrdinalIgnoreCase);
                }
                previous = parent;
            }
            return false;
        }

        static TxBoundingBox BoundingBox(ITxObject geometry)
        {
            try
            {
                var box = new TxBoundingBoxCalculator(new TxObjectList { geometry }).CalculateBoundingBox();
                return box != null && box.Lower.X <= box.Higher.X && !double.IsInfinity(box.Lower.X) && !double.IsInfinity(box.Higher.X) ? box : null;
            }
            catch (Exception) //E.g. geometry with nothing in it
            {
                return null;
            }
        }

        static TxVector Centre(TxBoundingBox box) => new TxVector((box.Lower.X + box.Higher.X) / 2, (box.Lower.Y + box.Higher.Y) / 2, (box.Lower.Z + box.Higher.Z) / 2);

        static double Distance(TxVector a, TxVector b)
        {
            var difference = a - b;
            return Math.Sqrt(difference.X * difference.X + difference.Y * difference.Y + difference.Z * difference.Z);
        }

        #endregion
    }
}
