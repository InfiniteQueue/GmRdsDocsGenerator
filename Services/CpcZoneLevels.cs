using System;
using System.Collections.Generic;
using System.Linq;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Services
{
    /// <summary>
    /// Finds elevated CPC zones: those whose base is higher than another zone's and that overlap it when seen from above. The plan views hide them,
    /// as they'd cover the zones below, and the DCS SafeZones (Elevated) slide shows them from an angle instead
    /// </summary>
    internal static class CpcZoneLevels
    {
        /// <summary> How much higher in mm a zone's base must be than another's to be above it, so zones modelled at slightly different heights aren't </summary>
        const double HeightTolerance = 25;

        /// <summary> How far in mm two zones' footprints must overlap, so zones that only share an edge don't </summary>
        const double OverlapTolerance = 1;

        /// <summary> The footprint is measured across this many directions, in steps of 90° / Steps, each giving two directions at right angles </summary>
        const int Steps = 12;

        /// <summary> The zones whose base is higher than that of a zone their footprint overlaps. Zones that can't be measured are never elevated </summary>
        public static List<ITxObject> FindElevated(IEnumerable<ITxObject> zones)
        {
            var measured = zones.Where(x => x != null).Distinct().Select(Measure).Where(x => x != null).ToList();
            return measured.Where(zone => measured.Any(lower => lower.Base < zone.Base - HeightTolerance && Overlap(zone, lower))).Select(x => x.Zone).ToList();
        }

        class Footprint
        {
            public ITxObject Zone;
            /// <summary> Lowest point's height in mm </summary>
            public double Base;
            /// <summary> The extent of the zone along each measured direction, the same directions for every zone </summary>
            public (double Min, double Max)[] Extents;
        }

        /// <summary>
        /// The zone's base height and its extents along directions around world Z, from its bounding box in frames turned about Z. Together the extents
        /// outline its footprint to within a few percent, closely enough to tell zones that overlap from ones beside each other, even when turned from the world axes
        /// </summary>
        static Footprint Measure(ITxObject zone)
        {
            try
            {
                var calculator = new TxBoundingBoxCalculator(new TxObjectList { zone });
                var world = calculator.CalculateBoundingBox();
                if (!IsFinite(world)) return null;

                var extents = new (double, double)[Steps * 2];
                for (int step = 0; step < Steps; step++)
                {
                    var angle = step * Math.PI / 2 / Steps;
                    calculator.Orientation = new TxTransformation(new TxVector(), new TxVector(0, 0, angle), TxTransformation.TxRotationType.RPY_XYZ);
                    var box = calculator.CalculateBoundingBox();
                    //Turned, Lower can be above Higher in world X or Y, so only infinite bounds mean it's empty
                    if (box == null || new[] { box.Lower.X, box.Lower.Y, box.Higher.X, box.Higher.Y }.Any(double.IsInfinity)) return null;
                    //Lower and Higher are the turned box's opposite corners in world coordinates, so they're turned back to measure along the frame's axes
                    double cos = Math.Cos(angle), sin = Math.Sin(angle);
                    double AlongX(TxVector point) => point.X * cos + point.Y * sin;
                    double AlongY(TxVector point) => point.Y * cos - point.X * sin;
                    extents[step * 2] = (Math.Min(AlongX(box.Lower), AlongX(box.Higher)), Math.Max(AlongX(box.Lower), AlongX(box.Higher)));
                    extents[step * 2 + 1] = (Math.Min(AlongY(box.Lower), AlongY(box.Higher)), Math.Max(AlongY(box.Lower), AlongY(box.Higher)));
                }
                return new Footprint { Zone = zone, Base = world.Lower.Z, Extents = extents };
            }
            catch (Exception) //E.g. a zone with no geometry
            {
                return null;
            }
        }

        /// <summary> Whether the footprints overlap along every measured direction, i.e. no direction separates them </summary>
        static bool Overlap(Footprint a, Footprint b) =>
            a.Extents.Zip(b.Extents, (x, y) => Math.Min(x.Max, y.Max) - Math.Max(x.Min, y.Min)).All(overlap => overlap > OverlapTolerance);

        /// <summary> Empty boxes have infinite bounds, the wrong way round </summary>
        static bool IsFinite(TxBoundingBox box) => box != null && box.Lower.X <= box.Higher.X && !double.IsInfinity(box.Lower.X) && !double.IsInfinity(box.Higher.X);
    }
}
