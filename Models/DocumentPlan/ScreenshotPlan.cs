using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using GmRdsDocsGenerator.Services.DocumentGeneration;
using GmRdsDocsGenerator.Services.ViewSetup;

namespace GmRdsDocsGenerator.Models.DocumentPlan
{
    /// <summary> Tab shown by DocumentGeneratorControl, either a screenshot or extra information for a slide </summary>
    internal interface IDocumentPlanTab
    {
        /// <summary> The slide this tab's content is for, or null for document-wide tabs. Tabs are grouped by it </summary>
        SlidePlan Slide { get; }
        /// <summary> Name within the slide's group </summary>
        string Name { get; }
        /// <summary> Full name including the slide, e.g. for status messages </summary>
        string TabHeader { get; }

        /// <summary> Takes the content of the same tab from an earlier plan, where it's still valid for this one </summary>
        void KeepStateFrom(IDocumentPlanTab previous);

        /// <summary>
        /// Whether a field the user needs to fill in is empty, which shows the tab's name in orange. Screenshots aren't fields, so never count.
        /// Tabs whose fields can change raise PropertyChanged for it
        /// </summary>
        bool NeedsInput { get; }
    }

    internal static class ItemWatching
    {
        /// <summary>
        /// Calls changed when the collection changes or any property of an item in it does. Items are watched weakly, as a later plan keeps
        /// the user's edited items, which mustn't keep this plan alive. So changed must be a method of the tab, not a lambda, which would be collected
        /// </summary>
        public static void Watch<T>(ObservableCollection<T> items, EventHandler<PropertyChangedEventArgs> changed) where T : INotifyPropertyChanged
        {
            foreach (var item in items) PropertyChangedEventManager.AddHandler(item, changed, string.Empty);
            items.CollectionChanged += (s, e) =>
            {
                foreach (var item in e.OldItems?.OfType<T>() ?? Enumerable.Empty<T>()) PropertyChangedEventManager.RemoveHandler(item, changed, string.Empty);
                foreach (var item in e.NewItems?.OfType<T>() ?? Enumerable.Empty<T>()) PropertyChangedEventManager.AddHandler(item, changed, string.Empty);
                changed(items, new PropertyChangedEventArgs(null));
            };
        }
    }

    /// <summary> One screenshot on a slide, with the view setup that produces it </summary>
    internal class ScreenshotPlan : ObservableObject, IDocumentPlanTab
    {
        /// <param name="setup"> The view setup with any options already set, e.g. the EOAT index </param>
        public ScreenshotPlan(SlidePlan slide, string name, ViewSetupBase setup)
        {
            Slide = slide;
            Name = name;
            Setup = setup;
        }

        public SlidePlan Slide { get; }
        public string Name { get; }
        public string TabHeader => $"{Slide.TabName}: {Name}";
        public bool NeedsInput => false;

        /// <summary> Kept for the plan's lifetime, so options changed on it (e.g. clockwise turns) apply to every retake </summary>
        public ViewSetupBase Setup { get; private set; }

        /// <summary> Raised straight after a capture, while the camera still matches the image </summary>
        public event Action<ViewerCapture> Captured;

        private byte[] _png;
        /// <summary> Background is transparent and the image is cropped to its content </summary>
        public byte[] Png { get => _png; private set => SetProperty(ref _png, value); }

        public int PixelWidth { get; private set; }
        public int PixelHeight { get; private set; }

        private BitmapSource _preview;
        public BitmapSource Preview { get => _preview; private set => SetProperty(ref _preview, value); }

        /// <summary> Camera from the last screenshot taken manually, which Take all screenshots uses in place of the setup's. Null to use the setup's </summary>
        public CameraState SavedCamera { get; set; }

        /// <summary>
        /// Another slide's screenshot of the same view, which Take all screenshots captures once for both while neither has a saved camera.
        /// Each is still its own tab and can be retaken on its own
        /// </summary>
        public ScreenshotPlan SameViewAs { get; set; }

        private string _status = "Not captured";
        public string Status { get => _status; set => SetProperty(ref _status, value); }

        /// <summary> Only offered for the angled CPC views </summary>
        public bool HasClockwiseTurns => Setup is ViewSetupCPCAngledIso;
        public int[] ClockwiseTurnOptions => new[] { 0, 1, 2, 3 };
        public int ClockwiseTurns
        {
            get => (Setup as ViewSetupCPCAngledIso)?.ClockwiseTurns ?? 0;
            set
            {
                if (Setup is ViewSetupCPCAngledIso angled && angled.ClockwiseTurns != value)
                {
                    angled.ClockwiseTurns = value;
                    OnPropertyChanged();
                }
            }
        }

        public void SetImage(ViewerCapture capture)
        {
            PixelWidth = capture.Image.Width;
            PixelHeight = capture.Image.Height;
            Png = capture.ToPng();
            Preview = LoadPreview(Png);
            Status = $"Captured {DateTime.Now:HH:mm:ss}";
            Captured?.Invoke(capture);
        }

        public void KeepStateFrom(IDocumentPlanTab previous)
        {
            if (!(previous is ScreenshotPlan screenshot) || screenshot.Setup.GetType() != Setup.GetType()) return;

            //The earlier setup has the options changed on it and anything it worked out when the view was set up, e.g. where to crop
            Setup = screenshot.Setup;
            OnPropertyChanged(nameof(ClockwiseTurns));
            SavedCamera = screenshot.SavedCamera;
            PixelWidth = screenshot.PixelWidth;
            PixelHeight = screenshot.PixelHeight;
            Png = screenshot.Png;
            Preview = screenshot.Preview;
            Status = screenshot.Status;
        }

        static BitmapSource LoadPreview(byte[] png)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(png);
            image.EndInit();
            image.Freeze();
            return image;
        }
    }
}
