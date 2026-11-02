using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GmRdsDocsGenerator.Models;
using GmRdsDocsGenerator.Services;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Controls.DataEntryControls
{
    /// <summary>
    /// Creates one robot's RDS document: the user chooses the robot, then edits its categories and plans, captures and exports the document
    /// </summary>
    public partial class RobotDocumentControl : UserControl
    {
        public RobotDocumentControl()
        {
            InitializeComponent();
            Loaded += (s, e) =>
            {
                //Tecnomatix native libraries can't load in the XAML designer
                if (Job == null && !DesignerProperties.GetIsInDesignMode(this)) LoadRobots();
            };
        }

        /// <summary> Null until the user has chosen the robot </summary>
        internal RobotDocumentJob Job { get; private set; }

        /// <summary> Lists the robots in the study, keeping the one chosen </summary>
        void LoadRobots()
        {
            var chosen = cmbRobots.SelectedItem;
            var robots = TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).OfType<ITxRobot>()
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
            cmbRobots.ItemsSource = robots;
            cmbRobots.SelectedItem = robots.FirstOrDefault(x => Equals(x, chosen));
            if (robots.Count == 0) txtRobotStatus.Text = "There are no robots in the study";
        }

        /// <summary> A selected robot, the robot a selected object belongs to, or the only robot inside a selected group </summary>
        static ITxRobot RobotFromSelection()
        {
            foreach (var obj in TxApplication.ActiveSelection.GetItems().OfType<ITxObject>())
            {
                if (obj is ITxRobot robot) return robot;
                if (SimObjectRetrieval.StepUpParents(obj).OfType<ITxRobot>().FirstOrDefault() is ITxRobot owner) return owner;
                if (obj is ITxObjectCollection collection)
                {
                    var inside = collection.GetAllDescendants(new TxTypeFilter(typeof(ITxRobot))).OfType<ITxRobot>().ToList();
                    if (inside.Count == 1) return inside[0];
                }
            }
            return null;
        }

        private void cmbRobots_DropDownOpened(object sender, EventArgs e)
        {
            LoadRobots();
        }

        private void cmbRobots_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            btnNext.IsEnabled = cmbRobots.SelectedItem is ITxRobot;
        }

        private void UseSelectedRobot_Click(object sender, RoutedEventArgs e)
        {
            if (!(RobotFromSelection() is ITxRobot robot))
            {
                txtRobotStatus.Text = "No robot is selected in Process Simulate";
                return;
            }
            LoadRobots();
            cmbRobots.SelectedItem = cmbRobots.Items.OfType<ITxRobot>().FirstOrDefault(x => Equals(x, robot));
            txtRobotStatus.Text = cmbRobots.SelectedItem == null ? $"{robot.Name} isn't in the study's robots" : string.Empty;
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            if (!(cmbRobots.SelectedItem is ITxRobot robot)) return;

            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                Job = RobotDocumentJob.Create(robot);
            }
            catch (Exception ex)
            {
                Mouse.OverrideCursor = null;
                MessageBox.Show($"Couldn't set up the document for {robot.Name}: \n{ex.Message} \n{ex.StackTrace}");
                txtRobotStatus.Text = $"Couldn't set up the document for {robot.Name}: {ex.Message}";
                return;
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }

            ctrlCategories.Job = Job;
            ctrlGenerator.JobModel = Job;
            ctrlGenerator.UpdatePlan();
            //The slide list follows the categories
            Job.CategoriesEdited += (s, args) => ctrlGenerator.UpdatePlan();

            pnlRobotChoice.Visibility = Visibility.Collapsed;
            tabsJob.Visibility = Visibility.Visible;

            MoveRobotsToHome();
        }

        private void MoveRobotsToHome()
        {
            TxObjectList robots = TxApplication.ActiveDocument.PhysicalRoot.GetAllDescendants(new TxTypeFilter(typeof(TxRobot)));

            foreach (TxRobot robot in robots)
            {
                TxPose homePose = robot.PoseList.FirstOrDefault(x => x.Name.ToLower().Contains("at home")) as TxPose;
                if (homePose == null) homePose = robot.PoseList.FirstOrDefault(x => x.Name.ToLower().Contains("start")) as TxPose;
                if (homePose != null) robot.CurrentPose = homePose.PoseData;
                }
            }
        }
    }