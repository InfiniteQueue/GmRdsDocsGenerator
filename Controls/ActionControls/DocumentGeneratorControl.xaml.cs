using System;
using System.IO;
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

        internal DocumentJobModel JobModel
        {
            get => this.DataContext as DocumentJobModel;
            set => this.DataContext = value;
        }

        internal RdsDocumentPlan Plan { get; private set; }

        /// <summary>
        /// Builds the document plan from the job's category registry, which must already be populated, then takes every screenshot
        /// </summary>
        internal async Task InitialiseAsync(DocumentJobModel job)
        {
            Plan = RdsDocumentPlan.Build(job);
            var tabs = new ListCollectionView(Plan.Tabs);
            tabs.GroupDescriptions.Add(new PropertyGroupDescription(nameof(IDocumentPlanTab.Slide)));
            lstTabs.ItemsSource = tabs;
            lstTabs.SelectedIndex = 0;
            await CaptureAllAsync();
        }

        async Task CaptureAllAsync()
        {
            await RunBusy(() => Plan.CaptureAllAsync(new Progress<string>(message => txtStatus.Text = message)));
        }

        /// <summary> Disables the actions while Process Simulate is busy with the views, and reports any error in the status text </summary>
        async Task RunBusy(Func<Task> action)
        {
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
                pnlActions.IsEnabled = true;
                pnlPlan.IsEnabled = true;
                var hasPlan = Plan != null;
                btnRetakeAll.IsEnabled = hasPlan;
                btnDocumentView.IsEnabled = hasPlan;
                btnExport.IsEnabled = hasPlan;
            }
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

        private async void Initialise_Click(object sender, RoutedEventArgs e)
        {
            if (JobModel?.ViewStates?.Categories == null)
            {
                txtStatus.Text = "Select a robot and generate the document view state before generating the document plan";
                return;
            }
            await RunBusy(() => InitialiseAsync(JobModel));
        }

        private async void RetakeAll_Click(object sender, RoutedEventArgs e)
        {
            if (Plan != null) await CaptureAllAsync();
        }

        private void DocumentView_Click(object sender, RoutedEventArgs e)
        {
            Plan?.ReturnToDocumentView();
            txtStatus.Text = "Returned to the document view";
        }

        private void SetUpView_Click(object sender, RoutedEventArgs e)
        {
            RunScreenshotAction(sender, x => Plan.SetUpView(x), "view set up, adjust it in Process Simulate then take a new screenshot");
        }

        private void TakeScreenshot_Click(object sender, RoutedEventArgs e)
        {
            RunScreenshotAction(sender, x => Plan.Capture(x), "screenshot replaced");
        }

        private void SetUpAndTakeScreenshot_Click(object sender, RoutedEventArgs e)
        {
            RunScreenshotAction(sender, x => { Plan.SetUpView(x); Plan.Capture(x); }, "screenshot replaced");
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
