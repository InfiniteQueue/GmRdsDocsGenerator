using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using Tecnomatix.Engineering;

namespace GmRdsDocsGenerator.Services.DocumentGeneration
{
    /// <summary>
    /// A screenshot of the graphic viewer with its background made transparent and cropped to the content.
    /// While the camera is unchanged, world points can be projected onto the image, e.g. to place labels
    /// </summary>
    internal sealed class ViewerCapture : IDisposable
    {
        /// <summary> Width in pixels of the rendered image before cropping </summary>
        public const int DefaultWidth = 2000;

        readonly TxGraphicViewer viewer;
        readonly double scaleX, scaleY;

        ViewerCapture(TxGraphicViewer viewer, Bitmap image, Rectangle cropRect, double scaleX, double scaleY)
        {
            this.viewer = viewer;
            Image = image;
            CropRect = cropRect;
            this.scaleX = scaleX;
            this.scaleY = scaleY;
        }

        /// <summary> 32bpp ARGB, background transparent </summary>
        public Bitmap Image { get; }
        /// <summary> Area of the rendered image kept after cropping </summary>
        public Rectangle CropRect { get; }

        /// <summary> Renders the current view at the viewer's aspect ratio, so the framing matches what's shown in Process Simulate </summary>
        public static ViewerCapture Take(int width = DefaultWidth)
        {
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var viewport = ViewportSize(viewer);

            //The navigation cube and frame are drawn into rendered images, so hide them for the capture
            bool showCube = TxGraphicViewer.ShowNavigationCube, showFrame = TxGraphicViewer.ShowNavigationFrame;
            try
            {
                TxGraphicViewer.ShowNavigationCube = false;
                TxGraphicViewer.ShowNavigationFrame = false;
                TxApplication.RefreshDisplay();

                //Rendered sizes are rounded down to a multiple of 4, so request one to keep the aspect ratio exact
                var scale = width / viewport.Width;
                var requested = new Size(RoundToMultipleOf4(viewport.Width * scale), RoundToMultipleOf4(viewport.Height * scale));
                using (var raw = viewer.GetImage(requested))
                {
                    var image = BackgroundRemover.RemoveBackground(raw, out var cropRect);
                    return new ViewerCapture(viewer, image, cropRect, raw.Width / viewport.Width, raw.Height / viewport.Height);
                }
            }
            finally
            {
                TxGraphicViewer.ShowNavigationCube = showCube;
                TxGraphicViewer.ShowNavigationFrame = showFrame;
                TxApplication.RefreshDisplay();
            }
        }

        /// <summary>
        /// Where a world point appears in the cropped image, as a fraction of its width and height (outside 0-1 when it's off the image).
        /// Only valid until the camera moves
        /// </summary>
        public PointF ProjectToImageFraction(TxVector worldPoint)
        {
            var screen = viewer.PointScreenCoordinates(worldPoint);
            var x = screen.X * scaleX - CropRect.X;
            var y = screen.Y * scaleY - CropRect.Y;
            return new PointF((float)(x / Image.Width), (float)(y / Image.Height));
        }

        public byte[] ToPng()
        {
            using (var stream = new MemoryStream())
            {
                Image.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }

        public void Dispose()
        {
            Image.Dispose();
        }

        /// <summary>
        /// The viewer's size in screen pixels. The camera's reference point is the centre of the view,
        /// so it projects to half the viewport size
        /// </summary>
        static SizeF ViewportSize(TxGraphicViewer viewer)
        {
            var centre = viewer.PointScreenCoordinates(viewer.CurrentCamera.ReferencePoint);
            if (centre.X > 1 && centre.Y > 1) return new SizeF((float)centre.X * 2, (float)centre.Y * 2);

            //Fallback: the visible world rectangle has the viewport's aspect ratio
            var rect = viewer.ViewRectangle;
            var aspect = rect.Height > 0 ? rect.Width / rect.Height : 4f / 3f;
            return new SizeF(DefaultWidth, DefaultWidth / aspect);
        }

        static int RoundToMultipleOf4(double value) => Math.Max(4, (int)Math.Round(value / 4) * 4);
    }
}
