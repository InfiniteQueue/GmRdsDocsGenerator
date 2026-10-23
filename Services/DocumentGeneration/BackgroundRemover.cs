using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;

namespace GmRdsDocsGenerator.Services.DocumentGeneration
{
    /// <summary>
    /// Makes the graphic viewer's background transparent.
    /// The background is modelled as a bilinear gradient fitted to the image border, which covers a plain (e.g. white) background
    /// as well as Process Simulate's four corner gradient. Background pixels are found by flood filling inwards from the border,
    /// so object faces that happen to match the background colour are kept as long as they're enclosed by edges
    /// </summary>
    internal static class BackgroundRemover
    {
        /// <summary> Max channel difference from the modelled background for a pixel connected to the border to count as background </summary>
        const int Tolerance = 1;
        /// <summary> Stricter limit for background showing through enclosed gaps, e.g. between ladder rungs </summary>
        const int EnclosedTolerance = 1;
        /// <summary> Pixels bordering the background fade from transparent to opaque over this difference </summary>
        const int EdgeSoftness = 40;
        const int CropPadding = 2;

        /// <summary> Returns a 32bpp ARGB copy of the image with the background made transparent, cropped to the remaining content </summary>
        /// <param name="cropRect"> The area of the source image that the result covers </param>
        public static Bitmap RemoveBackground(Bitmap source, out Rectangle cropRect)
        {
            int width = source.Width, height = source.Height;
            var pixels = ReadPixels(source);

            var model = FitBackground(pixels, width, height);
            var difference = DifferenceFromModel(pixels, model, width, height);

            var isBackground = FloodFillFromBorder(difference, width, height);
            MarkEnclosedBackground(isBackground, difference, width, height);
            ApplyAlpha(pixels, isBackground, difference, model, width, height);

            cropRect = ContentBounds(pixels, width, height);
            using (var full = WritePixels(pixels, width, height))
            {
                return full.Clone(cropRect, PixelFormat.Format32bppArgb);
            }
        }

        /// <summary> The tight bounds of everything in the image that isn't background, or null if there's only background </summary>
        public static Rectangle? FindContent(Bitmap source)
        {
            int width = source.Width, height = source.Height;
            var pixels = ReadPixels(source);
            var difference = DifferenceFromModel(pixels, FitBackground(pixels, width, height), width, height);
            //Gaps inside objects can't change the outer bounds, so only background connected to the border matters
            var isBackground = FloodFillFromBorder(difference, width, height);
            return Bounds(width, height, index => !isBackground[index]);
        }

        static byte[] DifferenceFromModel(int[] pixels, BackgroundModel model, int width, int height)
        {
            var difference = new byte[pixels.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    difference[y * width + x] = (byte)Math.Min(255, ColorDifference(pixels[y * width + x], model.At(x, y, width, height)));
                }
            }
            return difference;
        }

        #region Background model

        /// <summary> Per channel bilinear gradient: value = c0 + c1*u + c2*v + c3*u*v, where u and v run from 0 to 1 across the image </summary>
        internal class BackgroundModel
        {
            public double[][] Coefficients = new double[3][]; //Red, green, blue

            public int At(int x, int y, int width, int height)
            {
                double u = width > 1 ? (double)x / (width - 1) : 0, v = height > 1 ? (double)y / (height - 1) : 0;
                int r = Evaluate(Coefficients[0], u, v), g = Evaluate(Coefficients[1], u, v), b = Evaluate(Coefficients[2], u, v);
                return (255 << 24) | (r << 16) | (g << 8) | b;
            }

            static int Evaluate(double[] c, double u, double v)
            {
                var value = c[0] + c[1] * u + c[2] * v + c[3] * u * v;
                return (int)Math.Max(0, Math.Min(255, Math.Round(value)));
            }
        }

        /// <summary>
        /// Fits the background to the border pixels. Objects often cross the border (e.g. fencing displayed after zooming to fit),
        /// so candidate models are built from one random pixel per side and the one matching the most border pixels is refined
        /// </summary>
        static BackgroundModel FitBackground(int[] pixels, int width, int height)
        {
            var top = new List<Point>(); var bottom = new List<Point>(); var left = new List<Point>(); var right = new List<Point>();
            for (int x = 0; x < width; x++) { top.Add(new Point(x, 0)); bottom.Add(new Point(x, height - 1)); }
            for (int y = 1; y < height - 1; y++) { left.Add(new Point(0, y)); right.Add(new Point(width - 1, y)); }
            var border = new List<Point>(top); border.AddRange(bottom); border.AddRange(left); border.AddRange(right);

            var random = new Random(1); //Seeded so the same image always gives the same result
            BackgroundModel best = null;
            int bestCount = -1;
            for (int attempt = 0; attempt < 200; attempt++)
            {
                var samples = new[] { top, bottom, left, right }.Select(side => side[random.Next(side.Count)]).ToList();
                var candidate = SolveLeastSquares(pixels, samples, width, height);
                if (candidate == null) continue;

                int count = CountInliers(pixels, border, candidate, width, height, Tolerance, out _);
                if (count > bestCount) { best = candidate; bestCount = count; }
            }

            if (best == null) return Uniform(pixels[0]);

            //Refine on everything the best candidate explains, so the gradient isn't biased by the four sampled pixels
            CountInliers(pixels, border, best, width, height, Tolerance, out var inliers);
            return SolveLeastSquares(pixels, inliers, width, height) ?? best;
        }

        static int CountInliers(int[] pixels, List<Point> points, BackgroundModel model, int width, int height, int tolerance, out List<Point> inliers)
        {
            inliers = new List<Point>();
            foreach (var p in points)
            {
                if (ColorDifference(pixels[p.Y * width + p.X], model.At(p.X, p.Y, width, height)) <= tolerance) inliers.Add(p);
            }
            return inliers.Count;
        }

        static BackgroundModel Uniform(int color)
        {
            var model = new BackgroundModel();
            for (int channel = 0; channel < 3; channel++) model.Coefficients[channel] = new double[] { Channel(color, channel), 0, 0, 0 };
            return model;
        }

        /// <summary> Least squares fit of the bilinear model through the given pixels, or null if they don't constrain all four terms </summary>
        static BackgroundModel SolveLeastSquares(int[] pixels, IList<Point> points, int width, int height)
        {
            if (points.Count < 4) return null;

            var normal = new double[4, 4];
            var rhs = new double[3, 4];
            foreach (var p in points)
            {
                double u = width > 1 ? (double)p.X / (width - 1) : 0, v = height > 1 ? (double)p.Y / (height - 1) : 0;
                var basis = new[] { 1, u, v, u * v };
                var color = pixels[p.Y * width + p.X];
                for (int i = 0; i < 4; i++)
                {
                    for (int j = 0; j < 4; j++) normal[i, j] += basis[i] * basis[j];
                    for (int channel = 0; channel < 3; channel++) rhs[channel, i] += basis[i] * Channel(color, channel);
                }
            }

            var model = new BackgroundModel();
            for (int channel = 0; channel < 3; channel++)
            {
                var solution = Solve4x4(normal, new[] { rhs[channel, 0], rhs[channel, 1], rhs[channel, 2], rhs[channel, 3] });
                if (solution == null) return null;
                model.Coefficients[channel] = solution;
            }
            return model;
        }

        /// <summary> Gaussian elimination with partial pivoting. Returns null for a singular system </summary>
        static double[] Solve4x4(double[,] matrix, double[] vector)
        {
            var a = (double[,])matrix.Clone();
            var b = (double[])vector.Clone();
            for (int col = 0; col < 4; col++)
            {
                int pivot = col;
                for (int row = col + 1; row < 4; row++) if (Math.Abs(a[row, col]) > Math.Abs(a[pivot, col])) pivot = row;
                if (Math.Abs(a[pivot, col]) < 1e-9) return null;
                if (pivot != col)
                {
                    for (int k = 0; k < 4; k++) { var t = a[col, k]; a[col, k] = a[pivot, k]; a[pivot, k] = t; }
                    var tb = b[col]; b[col] = b[pivot]; b[pivot] = tb;
                }
                for (int row = col + 1; row < 4; row++)
                {
                    var factor = a[row, col] / a[col, col];
                    for (int k = col; k < 4; k++) a[row, k] -= factor * a[col, k];
                    b[row] -= factor * b[col];
                }
            }
            var x = new double[4];
            for (int row = 3; row >= 0; row--)
            {
                var sum = b[row];
                for (int k = row + 1; k < 4; k++) sum -= a[row, k] * x[k];
                x[row] = sum / a[row, row];
            }
            return x;
        }

        #endregion

        #region Masking

        static bool[] FloodFillFromBorder(byte[] difference, int width, int height)
        {
            var isBackground = new bool[difference.Length];
            var queue = new Queue<int>();
            void TrySeed(int index)
            {
                if (!isBackground[index] && difference[index] <= Tolerance) { isBackground[index] = true; queue.Enqueue(index); }
            }

            for (int x = 0; x < width; x++) { TrySeed(x); TrySeed((height - 1) * width + x); }
            for (int y = 0; y < height; y++) { TrySeed(y * width); TrySeed(y * width + width - 1); }

            while (queue.Count > 0)
            {
                int index = queue.Dequeue(), x = index % width, y = index / width;
                if (x > 0) TrySeed(index - 1);
                if (x < width - 1) TrySeed(index + 1);
                if (y > 0) TrySeed(index - width);
                if (y < height - 1) TrySeed(index + width);
            }
            return isBackground;
        }

        /// <summary>
        /// Background showing through gaps inside objects isn't connected to the border. Those gaps match the gradient almost exactly,
        /// so sizeable regions within the stricter tolerance are treated as background too. Small matches are left alone as they're more likely to be object detail
        /// </summary>
        static void MarkEnclosedBackground(bool[] isBackground, byte[] difference, int width, int height)
        {
            int minimumSize = Math.Max(64, width * height / 20000);
            var visited = new bool[difference.Length];
            var region = new List<int>();
            var queue = new Queue<int>();

            for (int start = 0; start < difference.Length; start++)
            {
                if (visited[start] || isBackground[start] || difference[start] > EnclosedTolerance) continue;

                region.Clear();
                visited[start] = true;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int index = queue.Dequeue(), x = index % width, y = index / width;
                    region.Add(index);
                    foreach (var next in new[] { x > 0 ? index - 1 : -1, x < width - 1 ? index + 1 : -1, y > 0 ? index - width : -1, y < height - 1 ? index + width : -1 })
                    {
                        if (next < 0 || visited[next] || isBackground[next] || difference[next] > EnclosedTolerance) continue;
                        visited[next] = true;
                        queue.Enqueue(next);
                    }
                }

                if (region.Count >= minimumSize) foreach (var index in region) isBackground[index] = true;
            }
        }

        /// <summary>
        /// Clears background pixels and fades the outline of the content, removing the background colour mixed into those pixels
        /// so no grey fringe is left around objects on a white slide
        /// </summary>
        static void ApplyAlpha(int[] pixels, bool[] isBackground, byte[] difference, BackgroundModel model, int width, int height)
        {
            for (int index = 0; index < pixels.Length; index++)
            {
                if (isBackground[index]) { pixels[index] = 0x00FFFFFF; continue; }

                int x = index % width, y = index / width;
                bool touchesBackground = (x > 0 && isBackground[index - 1]) || (x < width - 1 && isBackground[index + 1])
                    || (y > 0 && isBackground[index - width]) || (y < height - 1 && isBackground[index + width]);
                if (!touchesBackground || difference[index] >= EdgeSoftness) continue;

                var alpha = Math.Max(0.15, (double)(difference[index] - Tolerance) / (EdgeSoftness - Tolerance));
                var background = model.At(x, y, width, height);
                int argb = (int)Math.Round(alpha * 255) << 24;
                for (int channel = 0; channel < 3; channel++)
                {
                    var unmixed = (Channel(pixels[index], channel) - (1 - alpha) * Channel(background, channel)) / alpha;
                    argb |= (int)Math.Max(0, Math.Min(255, Math.Round(unmixed))) << (16 - channel * 8);
                }
                pixels[index] = argb;
            }
        }

        static Rectangle ContentBounds(int[] pixels, int width, int height)
        {
            var bounds = Bounds(width, height, index => (pixels[index] >> 24 & 0xFF) != 0);
            if (!(bounds is Rectangle content)) return new Rectangle(0, 0, width, height); //Nothing but background, keep the whole image

            int minX = Math.Max(0, content.Left - CropPadding), minY = Math.Max(0, content.Top - CropPadding);
            int maxX = Math.Min(width - 1, content.Right - 1 + CropPadding), maxY = Math.Min(height - 1, content.Bottom - 1 + CropPadding);
            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        static Rectangle? Bounds(int width, int height, Func<int, bool> isContent)
        {
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!isContent(y * width + x)) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxX < 0) return null;
            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        #endregion

        #region Pixel access

        static int Channel(int argb, int channel) => (argb >> (16 - channel * 8)) & 0xFF; //0 red, 1 green, 2 blue

        static int ColorDifference(int a, int b)
        {
            return Math.Max(Math.Abs(Channel(a, 0) - Channel(b, 0)), Math.Max(Math.Abs(Channel(a, 1) - Channel(b, 1)), Math.Abs(Channel(a, 2) - Channel(b, 2))));
        }

        static int[] ReadPixels(Bitmap source)
        {
            using (var argb = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(argb)) g.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height));
                var data = argb.LockBits(new Rectangle(0, 0, argb.Width, argb.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var pixels = new int[argb.Width * argb.Height];
                    for (int y = 0; y < argb.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * argb.Width, argb.Width);
                    return pixels;
                }
                finally { argb.UnlockBits(data); }
            }
        }

        static Bitmap WritePixels(int[] pixels, int width, int height)
        {
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < height; y++) Marshal.Copy(pixels, y * width, data.Scan0 + y * data.Stride, width);
            }
            finally { bitmap.UnlockBits(data); }
            return bitmap;
        }

        #endregion
    }
}
