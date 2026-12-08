using Tecnomatix.Engineering;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GmRdsDocsGenerator.Services
{
    /// <summary>
    /// Sorts a robot's CPC zones by their zone number: zones 1 to 7 are shared (PLC controlled) and the rest restricted (robot controlled),
    /// and a zone is a CSC zone when one of the robot's RJ_DCS_SPEED parameters ends with its number
    /// </summary>
    public class CPCCategoriser
    {
        /// <param name="zones"> Each zone's geometry with the number of the zone it was matched to, see CpcZoneDetection </param>
        public CPCCategoriser(IEnumerable<(ITxObject Zone, int Number)> zones, ITxRobot robot)
        {
            this.zones = zones.ToList();
            this.robot = robot;
        }

        public void Process()
        {
            var cscIndexes = CSCIndexes(robot);
            var sorted = zones.Select(x => (x.Zone, IsPLC: x.Number <= 7, IsCSC: cscIndexes.Contains(x.Number))).ToList();

            plc = sorted.Where(x => x.IsPLC && !x.IsCSC).Select(x => x.Zone).ToList();
            plcCSC = sorted.Where(x => x.IsPLC && x.IsCSC).Select(x => x.Zone).ToList();
            rob = sorted.Where(x => !x.IsPLC && !x.IsCSC).Select(x => x.Zone).ToList();
            robCSC = sorted.Where(x => !x.IsPLC && x.IsCSC).Select(x => x.Zone).ToList();
        }

        /// <summary>
        /// The last whole number in the value of each of the robot's RJ_DCS_SPEED parameters, the CPC zone the speed limit applies to,
        /// e.g. 2 in "YD080_R05 corner,-1,500.00,Power-off stop,2". Read from the robot's instance parameters, where they're programmed, never its attributes
        /// </summary>
        HashSet<int> CSCIndexes(ITxRobot rob)
        {
            var indexes = new HashSet<int>();
            if (!(rob is TxRobot txRobot)) return indexes;
            foreach (var parameter in txRobot.GetAllInstanceParameters().OfType<TxRoboticStringParam>())
            {
                if ((parameter.Type ?? string.Empty).StartsWith("RJ_DCS_SPEED", StringComparison.Ordinal)
                    && (parameter.Value ?? string.Empty).Split(' ', ',').LastOrDefault(x => int.TryParse(x, out _)) is string last)
                {
                    indexes.Add(int.Parse(last));
                }
            }
            return indexes;
        }

        readonly List<(ITxObject Zone, int Number)> zones;
        readonly ITxRobot robot;

        public List<ITxObject> plc;
        public List<ITxObject> plcCSC;
        public List<ITxObject> rob;
        public List<ITxObject> robCSC;
    }
}
