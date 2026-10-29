using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GmRdsDocsGenerator.Models.DocumentPlan;
using GmRdsDocsGenerator.Services;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Models
{
    /// <summary>
    /// Groups all relevant information for generating a single RDS powerpoint document for one robot
    /// </summary>
    internal class DocumentJobModel : IDocumentJob
    {
        public DocumentJobModel()
        {
            SimObjects.PropertyChanged += this.SimObjects_PropertyChanged;
        }

        private void SimObjects_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SimObjectsModel.Robot))
            {
                if (SimObjects.Robot is ITxRobot robot)
                {
                    MainData.PopulateFromRobot(robot);
                    SimObjects.PopulateFromRobot(robot);
                }
            }
        }

        public MainDataModel MainData { get; set; } = new MainDataModel();
        public SimObjectsModel SimObjects { get; set; } = new SimObjectsModel();
        public ViewStateManager ViewStates { get; set; } = new ViewStateManager();
        public ToolingScan ToolingScan { get; } = new ToolingScan();
    }
}
