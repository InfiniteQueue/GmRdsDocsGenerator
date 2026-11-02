using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;

namespace GmRdsDocsGenerator.Services.DocumentGeneration
{
    /// <summary>
    /// Makes the graphic viewer's background transparent. The viewer is assumed to have a solid background colour, taken as the most common colour
    /// on the image border. Background pixels are found by flood filling inwards from the border, so object faces that happen to match the background colour
    /// are kept as long as they're enclosed by edges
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

            var background = BackgroundColor(pixels, width, height);
            var difference = DifferenceFromBackground(pixels, background);

            var isBackground = FloodFillFromBorder(difference, width, height);
            MarkEnclosedBackground(isBackground, difference, width, height);
            ApplyAlpha(pixels, isBackground, difference, background, width);

            cropRect = ContentBounds(pixels, width, height);
            using (var full = WritePixels(pixels, width, height))
            {
                return full.Clone(cropRect, PixelFormat.Format32bppArgb);
            }
        }

        /// <summary> The part of an image with a transparent background that has content, with the same padding as RemoveBackground, or the whole image if it's all transparent </summary>
        public static Rectangle OpaqueBounds(Bitmap image) => ContentBounds(ReadPixels(image), image.Width, image.Height);

        /// <summary> The tight bounds of everything in the image that isn't background, or null if there's only background </summary>
        public static Rectangle? FindContent(Bitmap source)
        {
            int width = source.Width, height = source.Height;
            var pixels = ReadPixels(source);
            var difference = DifferenceFromBackground(pixels, BackgroundColor(pixels, width, height));
            //Gaps inside objects can't change the outer bounds, so only background connected to the border matters
            var isBackground = FloodFillFromBorder(difference, width, height);
            return Bounds(width, height, index => !isBackground[index]);
        }

        static byte[] DifferenceFromBackground(int[] pixels, int background)
        {
            var difference = new byte[pixels.Length];
            for (int index = 0; index < pixels.Length; index++) difference[index] = (byte)Math.Min(255, ColorDifference(pixels[index], background));
            return difference;
        }

        /// <summary> Share of the border one colour has to cover to be taken as the background without help from earlier captures </summary>
        const double ClearBackgroundShare = 0.5;
        /// <summary> The background colour from the last capture where it was clear, e.g. a view zoomed to fit with margins </summary>
        static int? knownBackground;

        /// <summary>
        /// The most common colour on the image border. In a close-up the tooling can cover more of the border than the background does,
        /// so when no colour clearly dominates, the background found in an earlier capture is used instead
        /// </summary>
        static int BackgroundColor(int[] pixels, int width, int height)
        {
            var counts = new Dictionary<int, int>();
            void Count(int index)
            {
                var color = pixels[index] | unchecked((int)0xFF000000);
                counts.TryGetValue(color, out var count);
                counts[color] = count + 1;
            }

            for (int x = 0; x < width; x++) { Count(x); Count((height - 1) * width + x); }
            for (int y = 1; y < height - 1; y++) { Count(y * width); Count(y * width + width - 1); }

            int best = pixels[0], bestCount = 0;
            foreach (var pair in counts)
            {
                if (pair.Value > bestCount) { best = pair.Key; bestCount = pair.Value; }
            }

            if (bestCount >= ClearBackgroundShare * counts.Values.Sum()) knownBackground = best;
            return knownBackground ?? best;
        }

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
        static void ApplyAlpha(int[] pixels, bool[] isBackground, byte[] difference, int background, int width)
        {
            for (int index = 0; index < pixels.Length; index++)
            {
                if (isBackground[index]) { pixels[index] = 0x00FFFFFF; continue; }

                int x = index % width, y = index / width;
                bool touchesBackground = (x > 0 && isBackground[index - 1]) || (x < width - 1 && isBackground[index + 1])
                    || (y > 0 && isBackground[index - width]) || (index + width < pixels.Length && isBackground[index + width]);
                if (!touchesBackground || difference[index] >= EdgeSoftness) continue;

                var alpha = Math.Max(0.15, (double)(difference[index] - Tolerance) / (EdgeSoftness - Tolerance));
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
