using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace GmRdsDocsGenerator.Controls.DisplayControls
{
    /// <summary>
    /// A notice shown while Process Simulate is busy with something slow, until disposed. It doesn't take focus or need closing,
    /// so it never pauses the work. Nothing redraws while the work runs, so the notice is drawn before it starts
    /// </summary>
    internal sealed class BusyNotice : IDisposable
    {
        readonly Window window;
        readonly Cursor previousCursor;

        BusyNotice(string heading, string detail)
        {
            window = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                ShowInTaskbar = false,
                ShowActivated = false,
                Focusable = false,
                Topmost = true,
                BorderBrush = Brushes.DarkOrange,
                BorderThickness = new Thickness(2),
                Background = Brushes.WhiteSmoke,
            };
            var content = new StackPanel
            {
                Margin = new Thickness(18, 12, 18, 12),
                Children =
                {
                    new TextBlock { Text = heading, FontSize = 14, FontWeight = FontWeights.SemiBold },
                    new TextBlock { Text = detail, Margin = new Thickness(0, 4, 0, 0), Foreground = Brushes.DimGray },
                },
            };
            window.Content = content;
            CentreOverDocumentWindow(content);
            window.Show();

            previousCursor = Mouse.OverrideCursor;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                //Lets the notice draw, as the UI thread is blocked until the work is done
                window.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
            }
            catch (InvalidOperationException)
            {
                //Dispatcher processing is suspended, so the notice shows once the work is done instead
            }
        }

        /// <param name="heading"> What Process Simulate is busy with </param>
        public static BusyNotice Show(string heading, string detail = "This may take some time. The notice closes once it's done.")
            => new BusyNotice(heading, detail);

        /// <summary> Centres the notice over the RDS window when it's open, otherwise over the screen </summary>
        void CentreOverDocumentWindow(FrameworkElement content)
        {
            var over = PresentationSource.CurrentSources.OfType<HwndSource>().Select(x => x.RootVisual).OfType<MainWindow>()
                .FirstOrDefault(x => x.IsVisible && x.WindowState != WindowState.Minimized);
            if (over == null)
            {
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                return;
            }
            //Sized before it's shown, so it doesn't appear elsewhere first
            content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var width = content.DesiredSize.Width + window.BorderThickness.Left + window.BorderThickness.Right;
            var height = content.DesiredSize.Height + window.BorderThickness.Top + window.BorderThickness.Bottom;
            var bounds = over.WindowState == WindowState.Maximized ? SystemParameters.WorkArea : new Rect(over.Left, over.Top, over.ActualWidth, over.ActualHeight);
            window.Left = bounds.Left + (bounds.Width - width) / 2;
            window.Top = bounds.Top + (bounds.Height - height) / 2;
        }

        public void Dispose()
        {
            Mouse.OverrideCursor = previousCursor;
            window.Close();
        }
    }
}
