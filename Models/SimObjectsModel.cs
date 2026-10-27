using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using GmRdsDocsGenerator.Services;
using Tecnomatix.Engineering;
using static GmRdsDocsGenerator.Models.CategoryRegistry;

namespace GmRdsDocsGenerator.Models
{
    /// <remarks>
    /// TxObjectList raises no change notifications, so bound controls only update when a list property is assigned.
    /// Always assign a new, already filled list; items added to or removed from the current list are not displayed.
    /// </remarks>
    public class SimObjectsModel : ObservableObject
    {
        private ITxRobot _robot;
        public ITxRobot Robot { get => _robot; set => SetProperty(ref _robot, value); }

        private TxObjectList _eoat = new TxObjectList();
        public TxObjectList EOAT { get => _eoat; set => SetProperty(ref _eoat, value); }

        private ITxComponent _riser;
        public ITxComponent Riser { get => _riser; set => SetProperty(ref _riser, value); }

        private ITxComponent _toolChanger;
        public ITxComponent ToolChanger { get => _toolChanger; set => SetProperty(ref _toolChanger, value); }

        private TxObjectList _product = new TxObjectList();
        public TxObjectList Product { get => _product; set => SetProperty(ref _product, value); }

        private TxObjectList _dcsObjects = new TxObjectList();

        public TxObjectList DcsObjects
        {
            get => _dcsObjects;
            set => SetProperty(ref _dcsObjects, value);
        }

        private TxObjectList _internalDcs = new TxObjectList();
        /// <summary> DCS models attached to the robot's own links rather than its tool </summary>
        public TxObjectList InternalDcs { get => _internalDcs; set => SetProperty(ref _internalDcs, value); }

        private TxObjectList<TxGroup> _cpcZones = new TxObjectList<TxGroup>();
        public TxObjectList<TxGroup> CpcZones
        {
            get => _cpcZones;
            set => SetProperty(ref _cpcZones, value);
        }

        private TxObjectList<ITxComponent> _eoatToolChangers = new TxObjectList<ITxComponent>();
        public TxObjectList<ITxComponent> EoatToolChangers
        {
            get => _eoatToolChangers;
            set => SetProperty(ref _eoatToolChangers, value);
        }

        public ITxObject RestrictedVolume { get; set; }

        private TxObjectList<TxGroup> _cpcSharedZones = new TxObjectList<TxGroup>();

        public TxObjectList<TxGroup> CPCSharedZones
        {
            get { return _cpcSharedZones; }
            set { _cpcSharedZones = value; }
        }
        private TxObjectList<TxGroup> _cpcSharedZonesCSC = new TxObjectList<TxGroup>();

        public TxObjectList<TxGroup> CPCSharedZonesCSC
        {
            get { return _cpcSharedZonesCSC; }
            set { _cpcSharedZonesCSC = value; }
        }

        private TxObjectList<TxGroup> _cpcRestrictedZones = new TxObjectList<TxGroup>();
        public TxObjectList<TxGroup> CPCRestrictedZones
        {
            get { return _cpcRestrictedZones; }
            set { _cpcRestrictedZones = value; }
        }
        private TxObjectList<TxGroup> _cpcRestrictedZonesCSC = new TxObjectList<TxGroup>();

        public TxObjectList<TxGroup> CPCRestrictedZonesCSC
        {
            get { return _cpcRestrictedZonesCSC; }
            set { _cpcRestrictedZonesCSC = value; }
        }

        /// <summary> Sets the robot and finds the objects belonging to it: riser, toolchangers, EOAT, DCS objects, panels and CPC zones </summary>
        public void PopulateFromRobot(ITxRobot robot)
        {
            Robot = robot;
            Riser = SimObjectRetrieval.GetRiser(robot);
            SimObjectRetrieval.GetToolChangers((ITxObjectCollection)robot, out var robotToolChanger, out var eoatToolChangers);
            ToolChanger = robotToolChanger;
            EoatToolChangers = eoatToolChangers;

            //Fill lists before assigning them, so bound controls receive the complete list when PropertyChanged fires
            var eoat = new TxObjectList();
            foreach (var gripper in SimObjectRetrieval.GetEOAT((ITxObjectCollection)robot)) eoat.Add(gripper);
            EOAT = eoat;

            var dcsObjects = new TxObjectList();
            foreach (var item in SimObjectRetrieval.GetDCSObjects((ITxObjectCollection)robot)) dcsObjects.Add(item);
            DcsObjects = dcsObjects;

            var internalDcs = new TxObjectList();
            //Each is reached once per link it's attached through
            foreach (var item in SimObjectRetrieval.GetInbuiltRobotDcs(robot).Distinct()) internalDcs.Add(item);
            InternalDcs = internalDcs;

            var panels = new TxObjectList();
            foreach (var panel in SimObjectRetrieval.GetPanels((ITxObjectCollection)robot)) panels.Add(panel);
            Product = panels;

            var cpcZones = new TxObjectList<TxGroup>();
            foreach (var zone in SimObjectRetrieval.GetCpcZones(robot)) cpcZones.Add(zone);
            CpcZones = cpcZones;

            var categoriser = new CPCCategoriser(cpcZones, robot);
            categoriser.Process();
            CPCRestrictedZones = new TxObjectList<TxGroup>(categoriser.rob);
            CPCRestrictedZonesCSC = new TxObjectList<TxGroup>(categoriser.robCSC);
            CPCSharedZones = new TxObjectList<TxGroup>(categoriser.plc);
            CPCSharedZonesCSC = new TxObjectList<TxGroup>(categoriser.plcCSC);

            if (SimObjectRetrieval.GetRobotRestrictedVolume(SimObjectRetrieval.GetRobotContainer(robot)) is ITxObject restrictedVolume)
            {
                RestrictedVolume = restrictedVolume;
            }
        }
    }
}
