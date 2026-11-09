using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Services
{
    /// <summary>
    /// Makes the graphic viewer's background solid white while the application is open, then puts back the colours it had.
    /// TxGraphicViewer.BackgroundColors only exists in newer versions of Process Simulate, so it's found at run time, and older versions keep their background
    /// </summary>
    internal class BackgroundSetup : System.IDisposable
    {
        /// <summary> TxGraphicViewer.BackgroundColors, a List&lt;Color&gt; of the background's colours, or null in versions without it, e.g. 16.1.1 </summary>
        static readonly PropertyInfo BackgroundColorsProperty = FindBackgroundColorsProperty();

        /// <summary> Caught, as an error in a static field's initialiser would stop the class being used at all, and with it the main window opening </summary>
        static PropertyInfo FindBackgroundColorsProperty()
        {
            try
            {
                return typeof(TxGraphicViewer).GetProperty("BackgroundColors", typeof(List<Color>));
            }
            catch (System.Exception ex)
            {
                Debug.WriteLine($"Couldn't look up TxGraphicViewer.BackgroundColors: {ex}");
                return null;
            }
        }

        /// <summary> Whether this version of Process Simulate lets the background colour be read and changed </summary>
        public static bool IsSupported => BackgroundColorsProperty != null && BackgroundColorsProperty.CanRead && BackgroundColorsProperty.CanWrite;

        bool disposed = false;
        /// <summary> The background's colours before they were made white, or null if they weren't changed </summary>
        List<Color> originalColors;

        public BackgroundSetup()
        {
            RecordBackgroundColor();
            ColorBackgroundWhite();
        }

        public void Dispose()
        {
            if (disposed) return;
            RestoreBackgroundColor();
            disposed = true;
        }

        static TxGraphicViewer Viewer => TxApplication.ViewersManager?.GraphicViewer;

        //Each step catches its own errors, as the background is only cosmetic and this runs while the main window is created and closed,
        //where an error would stop the application opening or closing. A step that fails leaves the background as it is

        void RecordBackgroundColor()
        {
            try
            {
                if (!IsSupported || Viewer == null) return;
                //Copied, so changing the viewer's list can't change the record
                originalColors = (BackgroundColorsProperty.GetValue(Viewer) as List<Color>)?.ToList();
            }
            catch (System.Exception ex)
            {
                originalColors = null;
                Debug.WriteLine($"Couldn't read the background colour: {ex}");
            }
        }

        void ColorBackgroundWhite()
        {
            if (originalColors == null) return;
            try
            {
                //As many colours as it had, all white, so a gradient background becomes solid
                SetColors(Enumerable.Repeat(Color.White, System.Math.Max(1, originalColors.Count)).ToList());
            }
            catch (System.Exception ex)
            {
                Debug.WriteLine($"Couldn't make the background white: {ex}");
                //In case it was partly changed
                RestoreBackgroundColor();
            }
        }

        void RestoreBackgroundColor()
        {
            if (originalColors == null) return;
            try
            {
                SetColors(originalColors);
            }
            catch (System.Exception ex)
            {
                Debug.WriteLine($"Couldn't restore the background colour: {ex}");
            }
        }

        static void SetColors(List<Color> colors)
        {
            if (Viewer == null) return;
            BackgroundColorsProperty.SetValue(Viewer, colors);
            TxApplication.RefreshDisplay();
        }
    }
}
