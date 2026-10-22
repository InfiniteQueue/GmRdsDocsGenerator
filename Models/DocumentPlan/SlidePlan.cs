using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using GmRdsDocsGenerator.Services.DocumentGeneration;
using GmRdsDocsGenerator.Services.ViewSetup;

namespace GmRdsDocsGenerator.Models.DocumentPlan
{
    /// <summary> One slide of the RDS document: its screenshots, any extra information the user can review, and how it's laid out </summary>
    internal abstract class SlidePlan : ObservableObject
    {
        protected SlidePlan(string title, string tabName)
        {
            Title = title;
            TabName = tabName;
        }

        /// <summary> Heading printed on the slide </summary>
        public string Title { get; }
        /// <summary> Distinguishes repeated slides in the control's tabs, e.g. one per EOAT </summary>
        public string TabName { get; }

        private bool _include = true;
        public bool Include { get => _include; set => SetProperty(ref _include, value); }

        public List<ScreenshotPlan> Screenshots { get; } = new List<ScreenshotPlan>();

        /// <summary> Tabs for information other than screenshots, e.g. comments </summary>
        public virtual IEnumerable<IDocumentPlanTab> InfoTabs => Enumerable.Empty<IDocumentPlanTab>();

        public IEnumerable<IDocumentPlanTab> Tabs => Screenshots.Cast<IDocumentPlanTab>().Concat(InfoTabs);

        protected ScreenshotPlan AddScreenshot(string name, ViewSetupBase setup)
        {
            var screenshot = new ScreenshotPlan(this, name, setup);
            Screenshots.Add(screenshot);
            return screenshot;
        }

        public abstract void Compose(PptxSlide slide);
    }
}
