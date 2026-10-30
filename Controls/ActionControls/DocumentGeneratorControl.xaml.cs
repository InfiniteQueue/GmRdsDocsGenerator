using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using GmRdsDocsGenerator.Models;
using GmRdsDocsGenerator.Models.DocumentPlan;
using Microsoft.Win32;
using Tecnomatix.Engineering;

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
                MessageBox.Show($"Couldn't plan the document: \n{ex.Message} \n{ex.StackTrace}");
                txtStatus.Text = $"Couldn't plan the document: {ex.Message}";
                return;
            }
            var selected = lstTabs.SelectedItem as IDocumentPlanTab;
            var previewed = (ctlContent.Content as SlidePreview)?.Slide;
            var previous = Plan;
            if (previous != null) plan.KeepStateFrom(previous);
            Plan = plan;

            var tabs = new ListCollectionView(Plan.Tabs);
            tabs.GroupDescriptions.Add(new PropertyGroupDescription(nameof(IDocumentPlanTab.Slide)));
            lstTabs.ItemsSource = tabs;
            if (previewed != null && Plan.Slides.FirstOrDefault(x => x.Key == previewed.Key) is SlidePlan slide) ShowSlidePreview(slide);
            else
            {
                lstTabs.SelectedItem = Plan.Tabs.FirstOrDefault(x => selected != null && x.GetType() == selected.GetType() && x.Name == selected.Name && x.Slide?.Key == selected.Slide?.Key)
                    ?? Plan.Tabs.FirstOrDefault();
            }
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
                //Screenshots taken while the preview was shown change where their pictures and the zone labels go
                if (ctlContent.Content is SlidePreview preview) ShowSlidePreview(preview.Slide);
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

        /// <summary> Shows the tab or slide preview, highlighting the slide's heading while its preview is shown </summary>
        void ShowContent(object content)
        {
            if (ctlContent.Content is SlidePreview shown) shown.Slide.IsPreviewed = false;
            if (content is SlidePreview preview) preview.Slide.IsPreviewed = true;
            ctlContent.Content = content;
        }

        /// <summary> Shows the slide's preview in place of a tab. No tab is selected meanwhile, so clicking any of them returns to it </summary>
        void ShowSlidePreview(SlidePlan slide)
        {
            lstTabs.SelectedItem = null;
            ShowContent(Plan.Preview(slide));
        }

        private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            //Nothing is selected while a slide preview is shown, and briefly while the plan's tabs are replaced
            if (lstTabs.SelectedItem != null) ShowContent(lstTabs.SelectedItem);
        }

        private void SlideHeading_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is CollectionViewGroup group && group.Name is SlidePlan slide && Plan != null) ShowSlidePreview(slide);
        }

        /// <summary> Wheel movement not yet turned into a step, so touchpads, which scroll in small amounts, step once per notch's worth </summary>
        int wheelDelta;

        /// <summary>
        /// Scrolling on the control moves to the next or previous tab, except over something that scrolls itself, e.g. the tab list once it's too long to fit,
        /// or an open drop-down list, which scroll as usual
        /// </summary>
        private void Control_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (busy || Plan == null || Mouse.Captured is ComboBox) return;
            //Text boxes and the like have scroll viewers with nothing to scroll, so they still change tab
            for (var element = e.OriginalSource as DependencyObject; element != null && element != this;
                element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
            {
                if (element is ScrollViewer viewer && viewer.ScrollableHeight > 0) return;
            }
            e.Handled = true;
            wheelDelta += e.Delta;
            var steps = wheelDelta / Mouse.MouseWheelDeltaForOneLine;
            wheelDelta -= steps * Mouse.MouseWheelDeltaForOneLine;
            //Scrolling down gives a negative delta and moves down the list
            if (steps != 0) StepTab(-steps);
        }

        /// <summary>
        /// Selects the tab the given number of tabs after the selected one, or before it when negative, skipping the tabs of slides left out of the document
        /// and stopping at the first and last tabs. From a slide's preview, the first step down is to the slide's first tab
        /// </summary>
        void StepTab(int steps)
        {
            if (!(lstTabs.ItemsSource is CollectionView view) || view.Groups == null) return;
            var tabs = view.Groups.OfType<CollectionViewGroup>().SelectMany(group => group.Items.OfType<IDocumentPlanTab>()).ToList();
            int position;
            if (lstTabs.SelectedItem is IDocumentPlanTab selected) position = tabs.IndexOf(selected);
            else if (ctlContent.Content is SlidePreview preview && tabs.FindIndex(x => x.Slide == preview.Slide) is int first && first >= 0) position = steps > 0 ? first - 1 : first;
            else position = steps > 0 ? -1 : tabs.Count;

            var direction = Math.Sign(steps);
            IDocumentPlanTab target = null;
            for (int i = position + direction, left = Math.Abs(steps); i >= 0 && i < tabs.Count && left > 0; i += direction)
            {
                if (!(tabs[i].Slide?.Include ?? true)) continue;
                target = tabs[i];
                left--;
            }
            if (target == null) return;
            lstTabs.SelectedItem = target;
            lstTabs.ScrollIntoView(target);
        }

        private void PreviewElement_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is SlidePreviewElement element) || element.Tab == null) return;
            lstTabs.SelectedItem = element.Tab;
            lstTabs.ScrollIntoView(element.Tab);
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

        private void RereadUframes_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is SyncPoseInfo syncPose)) return;
            try
            {
                syncPose.RereadUframes();
                var missingAxes = syncPose.Uframes.Count(x => x.XAxisAngle == null && x.YAxisAngle == null);
                txtStatus.Text = $"{syncPose.TabHeader}: found DCS UFrames {string.Join(", ", syncPose.Uframes.Select(x => x.Number))}"
                    + (missingAxes > 0 && syncPose.Slide.Screenshots.Any(x => x.Png != null) ? ", retake the screenshot to work out the axes of the new ones" : string.Empty);
            }
            catch (Exception ex)
            {
                txtStatus.Text = $"{syncPose.TabHeader}: couldn't read the DCS UFrames: {ex.Message}";
            }
        }

        private void ClearFrame_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is UFrameReferencePoint point) point.Position = null;
        }

        private void UseSelectedTooling_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is UserFrameInfoBase info)) return;
            var selected = TxApplication.ActiveSelection.GetItems().OfType<ITxDisplayableObject>().FirstOrDefault() as ITxObject;
            if (selected == null)
            {
                txtStatus.Text = "Select the object to show in Process Simulate";
                return;
            }
            info.UseObject(selected);
            txtStatus.Text = $"Showing {selected.Name}, retake the screenshots to show it";
        }

        private void UseNearestTooling_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is UserFrameInfoBase info)) return;
            info.UseNearest();
            txtStatus.Text = $"Showing {info.ShownCollection?.Name ?? "nothing"}, the tooling nearest the frame";
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (Plan == null) return;

            //One warning for both, so the user isn't asked twice
            var unfilled = Plan.TabsNeedingInput;
            var missing = Plan.MissingScreenshots;
            if (unfilled.Count > 0 || missing.Count > 0)
            {
                const int listed = 10;
                string Names(IEnumerable<string> headers, int count) => string.Join(Environment.NewLine, headers.Take(listed).Select(x => "• " + x))
                    + (count > listed ? $"{Environment.NewLine}…and {count - listed} more" : string.Empty);
                var sections = new List<string>();
                if (unfilled.Count > 0)
                    sections.Add($"{unfilled.Count} tab{(unfilled.Count == 1 ? " has" : "s have")} empty fields, shown in orange, which will be left blank on the slides:"
                        + Environment.NewLine + Names(unfilled.Select(x => x.TabHeader), unfilled.Count));
                if (missing.Count > 0)
                    sections.Add($"{missing.Count} screenshot{(missing.Count == 1 ? " hasn't" : "s haven't")} been taken, so {(missing.Count == 1 ? "its slide" : "their slides")} will have a \"Screenshot missing\" placeholder in their place:"
                        + Environment.NewLine + Names(missing.Select(x => x.TabHeader), missing.Count));
                sections.Add("Export anyway?");

                var title = unfilled.Count == 0 ? "Screenshots missing" : missing.Count == 0 ? "Fields empty" : "Fields empty and screenshots missing";
                var answer = MessageBox.Show(Window.GetWindow(this), string.Join(Environment.NewLine + Environment.NewLine, sections),
                    title, MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
                if (answer != MessageBoxResult.OK)
                {
                    var todo = new[] { unfilled.Count > 0 ? "fill in the empty fields" : null, missing.Count > 0 ? "take the missing screenshots" : null };
                    txtStatus.Text = $"Export cancelled, {string.Join(" and ", todo.Where(x => x != null))} first";
                    return;
                }
            }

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
