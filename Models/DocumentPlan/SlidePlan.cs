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
        /// <param name="key"> Identifies the slide when the plan is rebuilt, when its tab name can change. Defaults to the tab name </param>
        protected SlidePlan(string title, string tabName, string key = null)
        {
            Title = title;
            TabName = tabName;
            Key = key ?? tabName;
        }

        /// <summary> Heading printed on the slide </summary>
        public string Title { get; }
        /// <summary> Distinguishes repeated slides in the control's tabs, e.g. one per EOAT </summary>
        public string TabName { get; }
        /// <summary> The same for this slide in every plan built for the job, so what the user did on it can be kept when the plan is rebuilt </summary>
        public string Key { get; }

        private bool _include = true;
        public bool Include { get => _include; set => SetProperty(ref _include, value); }

        private bool _defaultInclude = true;
        /// <summary> Whether the categories say the slide is needed. Setting it also includes or leaves out the slide </summary>
        public bool DefaultInclude
        {
            get => _defaultInclude;
            set
            {
                _defaultInclude = value;
                Include = value;
            }
        }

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

        /// <summary>
        /// Keeps what the user did on the same slide of an earlier plan: whether it's included, unless the categories have changed whether it's needed,
        /// and the content of each of its tabs that's still planned
        /// </summary>
        public void KeepStateFrom(SlidePlan previous)
        {
            if (previous.DefaultInclude == DefaultInclude) Include = previous.Include;
            foreach (var tab in Tabs)
            {
                if (previous.Tabs.FirstOrDefault(x => x.GetType() == tab.GetType() && x.Name == tab.Name) is IDocumentPlanTab previousTab) tab.KeepStateFrom(previousTab);
            }
            OnStateKept();
        }

        /// <summary> Called once the tabs have their content from the earlier plan, e.g. to point setups kept from it at this slide's information </summary>
        protected virtual void OnStateKept() { }

        private bool _isPreviewed;
        /// <summary> Whether DocumentGeneratorControl is showing the slide's preview, which highlights the slide's heading </summary>
        public bool IsPreviewed { get => _isPreviewed; set => SetProperty(ref _isPreviewed, value); }

        public abstract void Compose(PptxSlide slide);

        /// <summary> Roughly what Compose puts on the slide, in drawing order </summary>
        public abstract IEnumerable<SlidePreviewElement> PreviewElements();
    }
}
