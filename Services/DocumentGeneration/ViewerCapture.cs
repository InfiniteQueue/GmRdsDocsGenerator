using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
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
        /// <param name="region"> Part of the view to keep, as fractions of the viewer's width and height, or null to keep all the content </param>
        /// <param name="trimRegion"> Trims the transparent space the region leaves around the content </param>
        public static ViewerCapture Take(int width = DefaultWidth, RectangleF? region = null, bool trimRegion = false)
        {
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            var viewport = ViewportSize(viewer);
            using (var raw = Render(viewer, viewport, width))
            {
                //The background is found from the edges of the whole render, so crop to the region afterwards
                var image = BackgroundRemover.RemoveBackground(raw, out var cropRect);
                if (region is RectangleF keep)
                {
                    //Exactly the region, even where it's background, so any border it includes is kept as transparent space
                    var regionPixels = Rectangle.Intersect(new Rectangle(0, 0, raw.Width, raw.Height),
                        Rectangle.FromLTRB((int)Math.Floor(keep.Left * raw.Width), (int)Math.Floor(keep.Top * raw.Height),
                            (int)Math.Ceiling(keep.Right * raw.Width), (int)Math.Ceiling(keep.Bottom * raw.Height)));
                    if (!regionPixels.IsEmpty && regionPixels != cropRect)
                    {
                        var cropped = new Bitmap(regionPixels.Width, regionPixels.Height, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(cropped))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.DrawImageUnscaled(image, cropRect.X - regionPixels.X, cropRect.Y - regionPixels.Y);
                        }
                        image.Dispose();
                        image = cropped;
                        cropRect = regionPixels;
                    }
                    if (trimRegion)
                    {
                        var content = BackgroundRemover.OpaqueBounds(image);
                        if (content.Size != image.Size)
                        {
                            var trimmed = image.Clone(content, PixelFormat.Format32bppArgb);
                            image.Dispose();
                            image = trimmed;
                            cropRect = new Rectangle(cropRect.X + content.X, cropRect.Y + content.Y, content.Width, content.Height);
                        }
                    }
                }
                var capture = new ViewerCapture(viewer, image, cropRect, raw.Width / viewport.Width, raw.Height / viewport.Height);
                capture.Projection = ImageProjection.Fit(capture.ProjectToImageFraction, viewer.CurrentCamera, image.Size);
                return capture;
            }
        }

        /// <summary> How world points map onto the image, kept after the camera moves, or null if it couldn't be worked out </summary>
        public ImageProjection Projection { get; private set; }

        /// <summary>
        /// Where the displayed objects appear in the current view, as fractions of the viewer's width and height,
        /// or null if nothing is displayed. Rendered small, as it only needs to be accurate to a fraction of a percent
        /// </summary>
        public static RectangleF? MeasureContent(int width = 600)
        {
            var viewer = TxApplication.ViewersManager.GraphicViewer;
            using (var raw = Render(viewer, ViewportSize(viewer), width))
            {
                if (!(BackgroundRemover.FindContent(raw) is Rectangle content)) return null;
                return new RectangleF((float)content.X / raw.Width, (float)content.Y / raw.Height, (float)content.Width / raw.Width, (float)content.Height / raw.Height);
            }
        }

        /// <summary> The viewer's size in screen pixels </summary>
        public static SizeF ViewportSize() => ViewportSize(TxApplication.ViewersManager.GraphicViewer);

        static Bitmap Render(TxGraphicViewer viewer, SizeF viewport, int width)
        {
            //The navigation cube and frame are drawn into rendered images, so hide them for the capture
            bool showCube = TxGraphicViewer.ShowNavigationCube, showFrame = TxGraphicViewer.ShowNavigationFrame;
            try
            {
                TxGraphicViewer.ShowNavigationCube = false;
                TxGraphicViewer.ShowNavigationFrame = false;
                TxApplication.ActiveSelection.Clear();
                TxApplication.RefreshDisplay();

                //Rendered sizes are rounded down to a multiple of 4, so request one to keep the aspect ratio exact
                var scale = width / viewport.Width;
                return viewer.GetImage(new Size(RoundToMultipleOf4(viewport.Width * scale), RoundToMultipleOf4(viewport.Height * scale)));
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

    /// <summary>
    /// How world points map onto a captured image, fitted to the viewer's projection when the capture was taken. Unlike ViewerCapture.ProjectToImageFraction,
    /// it stays valid after the camera moves, so things found after the screenshot was taken can still be placed on it, e.g. a UFrame added to the robot
    /// </summary>
    internal sealed class ImageProjection
    {
        /// <summary> Largest difference from the viewer's projection, in image pixels, for the fit to be used </summary>
        const double MaxError = 3;
        static readonly int[] Offsets = { -1, 0, 1 };

        /// <summary> The 3x4 matrix taking (point - origin) / scale to homogeneous image fractions, row by row, without its last element, which is 1 </summary>
        readonly double[] m;
        readonly TxVector origin;
        readonly double scale;

        ImageProjection(double[] m, TxVector origin, double scale, Size imageSize)
        {
            this.m = m;
            this.origin = origin;
            this.scale = scale;
            ImageSize = imageSize;
        }

        public Size ImageSize { get; }

        /// <summary> Where the world point appears on the image, as a fraction of its width and height, like ViewerCapture.ProjectToImageFraction </summary>
        public PointF Project(TxVector worldPoint)
        {
            double x = (worldPoint.X - origin.X) / scale, y = (worldPoint.Y - origin.Y) / scale, z = (worldPoint.Z - origin.Z) / scale;
            var w = m[8] * x + m[9] * y + m[10] * z + 1;
            return new PointF((float)((m[0] * x + m[1] * y + m[2] * z + m[3]) / w), (float)((m[4] * x + m[5] * y + m[6] * z + m[7]) / w));
        }

        /// <summary>
        /// Fits the projection by least squares to where a grid of points around the camera's reference point appears. Perspective and parallel views
        /// are both projective maps, so either fits. Null if the fit misses any of the points by more than MaxError
        /// </summary>
        /// <param name="project"> The viewer's projection onto the image, valid while the camera is unchanged </param>
        public static ImageProjection Fit(Func<TxVector, PointF> project, TxCamera camera, Size imageSize)
        {
            var origin = camera.ReferencePoint;
            var toCamera = camera.Position - origin;
            //Near enough the reference point to stay in front of a perspective camera
            var scale = Math.Max(1, Math.Sqrt(TxVector.DotProduct(toCamera, toCamera)) / 4);
            var samples = (from i in Offsets from j in Offsets from k in Offsets
                           let world = new TxVector(origin.X + i * scale, origin.Y + j * scale, origin.Z + k * scale)
                           select (Grid: new TxVector(i, j, k), World: world, Image: project(world))).ToList();

            //Each sample gives an equation for each image coordinate, u * (m8 x + m9 y + m10 z + 1) = m0 x + m1 y + m2 z + m3, and likewise for v
            var normal = new double[11, 11];
            var rhs = new double[11];
            foreach (var sample in samples)
            {
                foreach (var (row, target) in new[] { (Equation(sample.Grid, sample.Image.X, 0), sample.Image.X), (Equation(sample.Grid, sample.Image.Y, 4), sample.Image.Y) })
                {
                    for (int a = 0; a < 11; a++)
                    {
                        rhs[a] += row[a] * target;
                        for (int b = 0; b < 11; b++) normal[a, b] += row[a] * row[b];
                    }
                }
            }
            if (!(Solve(normal, rhs) is double[] m)) return null;

            var projection = new ImageProjection(m, origin, scale, imageSize);
            var error = samples.Max(x =>
            {
                var fitted = projection.Project(x.World);
                return Math.Max(Math.Abs(fitted.X - x.Image.X) * imageSize.Width, Math.Abs(fitted.Y - x.Image.Y) * imageSize.Height);
            });
            return error <= MaxError ? projection : null;
        }

        /// <param name="first"> 0 for the equation of the image's X coordinate, 4 for its Y </param>
        static double[] Equation(TxVector point, double coordinate, int first)
        {
            var row = new double[11];
            row[first] = point.X;
            row[first + 1] = point.Y;
            row[first + 2] = point.Z;
            row[first + 3] = 1;
            row[8] = -coordinate * point.X;
            row[9] = -coordinate * point.Y;
            row[10] = -coordinate * point.Z;
            return row;
        }

        /// <summary> Gaussian elimination with partial pivoting, or null if the equations don't have a single solution </summary>
        static double[] Solve(double[,] a, double[] b)
        {
            int n = b.Length;
            for (int column = 0; column < n; column++)
            {
                var pivot = Enumerable.Range(column, n - column).OrderByDescending(row => Math.Abs(a[row, column])).First();
                if (Math.Abs(a[pivot, column]) < 1e-12) return null;
                for (int k = 0; k < n; k++) (a[column, k], a[pivot, k]) = (a[pivot, k], a[column, k]);
                (b[column], b[pivot]) = (b[pivot], b[column]);
                for (int row = column + 1; row < n; row++)
                {
                    var factor = a[row, column] / a[column, column];
                    for (int k = column; k < n; k++) a[row, k] -= factor * a[column, k];
                    b[row] -= factor * b[column];
                }
            }
            var x = new double[n];
            for (int row = n - 1; row >= 0; row--)
            {
                var sum = b[row];
                for (int k = row + 1; k < n; k++) sum -= a[row, k] * x[k];
                x[row] = sum / a[row, row];
            }
            return x;
        }
    }
}
