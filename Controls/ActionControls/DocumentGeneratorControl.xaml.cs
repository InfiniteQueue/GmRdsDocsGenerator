using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GmRdsDocsGenerator.Models;
using GmRdsDocsGenerator.Models.DocumentPlan;
using Microsoft.Win32;

namespace GmRdsDocsGenerator.Controls.ActionControls
{
    /// <summary>
    /// Plans the RDS PowerPoint for the job's main robot: one tab per screenshot, which can be retaken after adjusting the view,
    /// one tab per slide's extra information for review, and an export to .pptx
    /// </summary>
    public partial class DocumentGeneratorControl : UserControl
    {
        public DocumentGeneratorControl()
        {
            InitializeComponent();
        }

        internal IDocumentJob JobModel
        {
            get => this.DataContext as IDocumentJob;
            set => this.DataContext = value;
        }

        internal RdsDocumentPlan Plan { get; private set; }

        /// <summary> Set while Process Simulate is busy with the views </summary>
        bool busy;
        /// <summary> Set when the plan was asked to update while busy, so it's updated once the screenshots have been taken </summary>
        bool planOutdated;

        /// <summary>
        /// Plans the slides from the job's category registry, which must already be populated, without taking any screenshots.
        /// When there's already a plan, the slides still planned keep their screenshots and the user's edits
        /// </summary>
        internal void UpdatePlan()
        {
            if (JobModel?.ViewStates?.Categories == null)
            {
                txtStatus.Text = "Select a robot and generate the document view state before planning the document";
                return;
            }
            if (busy)
            {
                planOutdated = true;
                return;
            }

            RdsDocumentPlan plan;
            try
            {
                plan = RdsDocumentPlan.Build(JobModel);
            }
            catch (Exception ex)
            {
                txtStatus.Text = $"Couldn't plan the document: {ex.Message}";
                return;
            }
            var selected = lstTabs.SelectedItem as IDocumentPlanTab;
            var previous = Plan;
            if (previous != null) plan.KeepStateFrom(previous);
            Plan = plan;

            var tabs = new ListCollectionView(Plan.Tabs);
            tabs.GroupDescriptions.Add(new PropertyGroupDescription(nameof(IDocumentPlanTab.Slide)));
            lstTabs.ItemsSource = tabs;
            lstTabs.SelectedItem = Plan.Tabs.FirstOrDefault(x => selected != null && x.GetType() == selected.GetType() && x.Name == selected.Name && x.Slide?.Key == selected.Slide?.Key)
                ?? Plan.Tabs.FirstOrDefault();
            if (previous != null) txtStatus.Text = "Slides updated from the categories";
            UpdateActions();
        }

        async Task CaptureAllAsync()
        {
            await RunBusy(() => Plan.CaptureAllAsync(new Progress<string>(message => txtStatus.Text = message)));
        }

        /// <summary> Disables the actions while Process Simulate is busy with the views, and reports any error in the status text </summary>
        async Task RunBusy(Func<Task> action)
        {
            busy = true;
            pnlActions.IsEnabled = false;
            pnlPlan.IsEnabled = false;
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                txtStatus.Text = $"Error: {ex.Message}";
            }
            finally
            {
                busy = false;
                pnlActions.IsEnabled = true;
                pnlPlan.IsEnabled = true;
                UpdateActions();
            }
            if (planOutdated)
            {
                planOutdated = false;
                UpdatePlan();
            }
        }

        void UpdateActions()
        {
            var hasPlan = Plan != null;
            btnDocumentView.IsEnabled = hasPlan;
            btnExport.IsEnabled = hasPlan;
        }

        void RunScreenshotAction(object sender, Action<ScreenshotPlan> action, string doneMessage)
        {
            if (!((sender as FrameworkElement)?.DataContext is ScreenshotPlan screenshot) || Plan == null) return;
            try
            {
                action(screenshot);
                txtStatus.Text = $"{screenshot.TabHeader}: {doneMessage}";
            }
            catch (Exception ex)
            {
                screenshot.Status = $"Failed: {ex.Message}";
                txtStatus.Text = $"{screenshot.TabHeader}: {ex.Message}";
            }
        }

        private async void CaptureAll_Click(object sender, RoutedEventArgs e)
        {
            if (Plan == null) UpdatePlan();
            if (Plan != null) await CaptureAllAsync();
        }

        private void DocumentView_Click(object sender, RoutedEventArgs e)
        {
            Plan?.ReturnToDocumentView();
            txtStatus.Text = "Returned to the document view";
        }

        private void SetUpView_Click(object sender, RoutedEventArgs e)
        {
            RunScreenshotAction(sender, x => Plan.SetUpViewWithSetupCamera(x), "view set up, adjust it in Process Simulate then take a new screenshot");
        }

        private void TakeScreenshot_Click(object sender, RoutedEventArgs e)
        {
            RunScreenshotAction(sender, x => Plan.CaptureAndSaveCamera(x), "screenshot replaced and camera saved for Take all screenshots");
        }

        private void SetUpAndTakeScreenshot_Click(object sender, RoutedEventArgs e)
        {
            RunScreenshotAction(sender, x => { Plan.SetUpViewWithSetupCamera(x); Plan.Capture(x); }, "screenshot replaced");
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (Plan == null) return;

            var dialog = new SaveFileDialog
            {
                Filter = "PowerPoint presentation (*.pptx)|*.pptx",
                FileName = Plan.DefaultFileName,
            };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

            try
            {
                Plan.Export(dialog.FileName);
                txtStatus.Text = $"Exported {Path.GetFileName(dialog.FileName)}";
                Process.Start(dialog.FileName);
            }
            catch (IOException ex)
            {
                txtStatus.Text = $"Couldn't write the file, it may be open in PowerPoint: {ex.Message}";
            }
            catch (Exception ex)
            {
                txtStatus.Text = $"Export failed: {ex.Message}";
            }
        }
    }
}
