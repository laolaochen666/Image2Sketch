using System;
using System.Collections.Generic;
using Bitmap = System.Drawing.Bitmap;
using Rectangle = System.Drawing.Rectangle;
using CvPoint = OpenCvSharp.Point;
using System.Linq;
using OpenCvSharp;
using OpenCvSharp.Extensions;

namespace Image2Sketch
{
    public enum ExtractionMode
    {
        AutoBackground = 0,
        DarkForeground = 1,
        LightForeground = 2,
        TransparentPng = 3
    }

    public sealed class ExtractionSettings
    {
        public ExtractionMode Mode { get; set; }
        public int Threshold { get; set; }
        public int BackgroundTolerance { get; set; }
        public double MinAreaPixels { get; set; }
        public double SmoothPixels { get; set; }
        public double SimplifyEpsilonPixels { get; set; }

        public ExtractionSettings()
        {
            Mode = ExtractionMode.AutoBackground;
            Threshold = 160;
            BackgroundTolerance = 32;
            MinAreaPixels = 18;
            SimplifyEpsilonPixels = 1.2;
        }
    }

    public sealed class ProcessedImage : IDisposable
    {
        public List<CvPoint[]> Contours { get; private set; }
        public Rectangle Bounds { get; private set; }
        public Bitmap Preview { get; private set; }
        public int ImageWidth { get; private set; }
        public int ImageHeight { get; private set; }
        internal List<Point2d[]> Spans;
        public int TotalVertices { get; internal set; }

        public ProcessedImage(List<CvPoint[]> contours, Rectangle bounds, Bitmap preview, int imageWidth, int imageHeight)
        {
            Contours = contours;
            Bounds = bounds;
            Preview = preview;
            ImageWidth = imageWidth;
            ImageHeight = imageHeight;
            TotalVertices = contours.Sum(c => c.Length);
        }

        public void Dispose()
        {
            if (Preview != null)
            {
                Preview.Dispose();
                Preview = null;
            }
        }
    }

    public static class ContourProcessor
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
        private static readonly Lazy<IntPtr> native = new Lazy<IntPtr>(() =>
        {
            string dir = System.IO.Path.GetDirectoryName(typeof(ContourProcessor).Assembly.Location);
            var handle = LoadLibraryEx(System.IO.Path.Combine(dir, "OpenCvSharpExtern.dll"), IntPtr.Zero, 0x900);
            if (handle == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            return handle;
        });

        [ThreadStatic] private static bool processing;
        private static System.Reflection.Assembly ResolveMemoryDependency(object sender, ResolveEventArgs args)
        {
            if (!processing) return null; var caller = args.RequestingAssembly;
            
            var dir = System.IO.Path.GetDirectoryName(typeof(ContourProcessor).Assembly.Location);
            if (caller != null && !string.Equals(System.IO.Path.GetDirectoryName(caller.Location), dir, StringComparison.OrdinalIgnoreCase)) return null;
            var name = new System.Reflection.AssemblyName(args.Name);
            if (name.Name != "System.Runtime.CompilerServices.Unsafe" || name.Version.ToString() != "4.0.4.1") return null;
            return System.Reflection.Assembly.LoadFrom(System.IO.Path.Combine(dir, name.Name + ".dll"));
        }

        public static ProcessedImage Process(string imagePath, ExtractionSettings settings)
        {
            var handle = native.Value;
            processing = true;
            AppDomain.CurrentDomain.AssemblyResolve += ResolveMemoryDependency;
            try { return ProcessCore(imagePath, settings); }
            finally { processing = false; AppDomain.CurrentDomain.AssemblyResolve -= ResolveMemoryDependency; }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static ProcessedImage ProcessCore(string imagePath, ExtractionSettings settings)
        {
            if (string.IsNullOrWhiteSpace(imagePath))
                throw new ArgumentException("请先选择图片。", "imagePath");

            using (Mat source = Cv2.ImDecode(System.IO.File.ReadAllBytes(imagePath), ImreadModes.Unchanged))
            {
                if (source.Empty())
                    throw new InvalidOperationException("图片无法读取，请确认文件格式或路径。 ");

                int width = source.Cols;
                int height = source.Rows;
                if (source.Channels() != 1 && source.Channels() != 3 && source.Channels() != 4)
                    throw new InvalidOperationException("暂不支持这种图片通道格式，请另存为普通 RGB 或 RGBA PNG/JPG 后重试。");

                using (Mat gray = ToGray(source))
                using (Mat mask = BuildMask(source, gray, settings))
                {
                    CvPoint[][] rawContours;
                    HierarchyIndex[] hierarchy;
                    using (Mat contourInput = mask.Clone())
                    {
                        Cv2.FindContours(contourInput, out rawContours, out hierarchy,
                            RetrievalModes.Tree, settings.SmoothPixels > 0 ? ContourApproximationModes.ApproxNone : ContourApproximationModes.ApproxSimple);
                    }

                    List<CvPoint[]> simplified = new List<CvPoint[]>();
                    var spans = new List<Point2d[]>();
                    double epsilon = Math.Max(0.15, settings.SimplifyEpsilonPixels);

                    foreach (CvPoint[] contour in rawContours)
                    {
                        if (contour == null || contour.Length < 3)
                            continue;

                        double area = Math.Abs(Cv2.ContourArea(contour));
                        if (area < settings.MinAreaPixels)
                            continue;

                        CvPoint[] approx = Cv2.ApproxPolyDP(contour, epsilon, true);
                        approx = RemoveAdjacentDuplicates(approx);
                        if (approx.Length >= 3 && Math.Abs(Cv2.ContourArea(approx)) > 0)
                        {
                            if (settings.SmoothPixels > 0)
                            {
                                var fit = CurveFit.Fit(contour, settings.SmoothPixels, epsilon);
                                spans.AddRange(fit);
                                simplified.Add(fit.SelectMany(span => span.Take(span.Length-1))
                                    .Select(p => new CvPoint((int)Math.Round(p.X), (int)Math.Round(p.Y))).ToArray());
                            }
                            else simplified.Add(approx);
                        }
                    }

                    if (simplified.Count == 0)
                        throw new InvalidOperationException("没有识别到有效闭合轮廓。请尝试切换识别模式、降低最小面积或调整阈值。 ");

                    int minX = simplified.SelectMany(c => c).Min(p => p.X);
                    int minY = simplified.SelectMany(c => c).Min(p => p.Y);
                    int maxX = simplified.SelectMany(c => c).Max(p => p.X);
                    int maxY = simplified.SelectMany(c => c).Max(p => p.Y);
                    Rectangle bounds = Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);

                    using (Mat preview = MakePreview(source, simplified))
                    {
                        Bitmap bitmap = BitmapConverter.ToBitmap(preview);
                        return new ProcessedImage(simplified, bounds, bitmap, width, height) { Spans = spans };
                    }
                }
            }
        }

        private static Mat ToGray(Mat source)
        {
            Mat gray = new Mat();
            if (source.Channels() == 1)
                source.CopyTo(gray);
            else if (source.Channels() == 4)
                Cv2.CvtColor(source, gray, ColorConversionCodes.BGRA2GRAY);
            else
                Cv2.CvtColor(source, gray, ColorConversionCodes.BGR2GRAY);
            return gray;
        }

        private static Mat BuildMask(Mat source, Mat gray, ExtractionSettings settings)
        {
            int width = source.Cols;
            int height = source.Rows;
            int channels = source.Channels();
            bool hasTransparency = channels == 4 && HasTransparency(source);
            Mat mask = new Mat(height, width, MatType.CV_8UC1, Scalar.Black);

            if (settings.Mode == ExtractionMode.TransparentPng && !hasTransparency)
            {
                settings = CopyWithMode(settings, ExtractionMode.AutoBackground);
            }

            if ((settings.Mode == ExtractionMode.TransparentPng || settings.Mode == ExtractionMode.AutoBackground) && hasTransparency)
            {
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        Vec4b pixel = source.At<Vec4b>(y, x);
                        mask.Set<byte>(y, x, pixel.Item3 > 12 ? (byte)255 : (byte)0);
                    }
                }
                return mask;
            }

            if (settings.Mode == ExtractionMode.DarkForeground)
            {
                Cv2.Threshold(gray, mask, settings.Threshold, 255, ThresholdTypes.BinaryInv);
                if (hasTransparency)
                    ApplyAlphaMask(source, mask);
                return mask;
            }

            if (settings.Mode == ExtractionMode.LightForeground)
            {
                Cv2.Threshold(gray, mask, settings.Threshold, 255, ThresholdTypes.Binary);
                if (hasTransparency)
                    ApplyAlphaMask(source, mask);
                return mask;
            }

            int[] background = EstimateBorderColor(source);
            int tolerance = Math.Max(0, settings.BackgroundTolerance);
            int toleranceSquared = tolerance * tolerance;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int distanceSquared;
                    if (channels == 1)
                    {
                        int value = gray.At<byte>(y, x);
                        int delta = value - background[0];
                        distanceSquared = delta * delta;
                    }
                    else
                    {
                        Vec3b pixel;
                        if (channels == 4)
                        {
                            Vec4b p4 = source.At<Vec4b>(y, x);
                            pixel = new Vec3b(p4.Item0, p4.Item1, p4.Item2);
                        }
                        else
                        {
                            pixel = source.At<Vec3b>(y, x);
                        }

                        int db = pixel.Item0 - background[0];
                        int dg = pixel.Item1 - background[1];
                        int dr = pixel.Item2 - background[2];
                        distanceSquared = db * db + dg * dg + dr * dr;
                    }

                    mask.Set<byte>(y, x, distanceSquared > toleranceSquared ? (byte)255 : (byte)0);
                }
            }

            return mask;
        }

        private static ExtractionSettings CopyWithMode(ExtractionSettings source, ExtractionMode mode)
        {
            return new ExtractionSettings
            {
                Mode = mode,
                Threshold = source.Threshold,
                BackgroundTolerance = source.BackgroundTolerance,
                MinAreaPixels = source.MinAreaPixels,
                SimplifyEpsilonPixels = source.SimplifyEpsilonPixels
            };
        }

        private static void ApplyAlphaMask(Mat source, Mat mask)
        {
            using (Mat alphaMask = new Mat(source.Rows, source.Cols, MatType.CV_8UC1, Scalar.Black))
            {
                for (int y = 0; y < source.Rows; y++)
                {
                    for (int x = 0; x < source.Cols; x++)
                    {
                        byte alpha = source.At<Vec4b>(y, x).Item3;
                        alphaMask.Set<byte>(y, x, alpha > 12 ? (byte)255 : (byte)0);
                    }
                }
                Cv2.BitwiseAnd(mask, alphaMask, mask);
            }
        }

        private static bool HasTransparency(Mat source)
        {
            for (int y = 0; y < source.Rows; y++)
            {
                for (int x = 0; x < source.Cols; x++)
                {
                    if (source.At<Vec4b>(y, x).Item3 < 250)
                        return true;
                }
            }
            return false;
        }

        // Estimates the background from a thin band around the image border using channel medians.
        private static int[] EstimateBorderColor(Mat source)
        {
            int width = source.Cols;
            int height = source.Rows;
            int channels = source.Channels();
            int band = Math.Max(1, Math.Min(width, height) / 40);
            int step = Math.Max(1, Math.Min(width, height) / 300);
            List<int> c0 = new List<int>();
            List<int> c1 = new List<int>();
            List<int> c2 = new List<int>();

            for (int y = 0; y < height; y += step)
            {
                for (int x = 0; x < width; x += step)
                {
                    if (x >= band && x < width - band && y >= band && y < height - band)
                        continue;

                    if (channels == 1)
                    {
                        c0.Add(source.At<byte>(y, x));
                    }
                    else if (channels == 4)
                    {
                        Vec4b p = source.At<Vec4b>(y, x);
                        c0.Add(p.Item0);
                        c1.Add(p.Item1);
                        c2.Add(p.Item2);
                    }
                    else
                    {
                        Vec3b p = source.At<Vec3b>(y, x);
                        c0.Add(p.Item0);
                        c1.Add(p.Item1);
                        c2.Add(p.Item2);
                    }
                }
            }

            if (channels == 1)
                return new[] { Median(c0), 0, 0 };
            return new[] { Median(c0), Median(c1), Median(c2) };
        }

        private static int Median(List<int> values)
        {
            if (values.Count == 0)
                return 255;
            values.Sort();
            return values[values.Count / 2];
        }

        private static CvPoint[] RemoveAdjacentDuplicates(CvPoint[] points)
        {
            if (points == null || points.Length == 0)
                return new CvPoint[0];

            List<CvPoint> result = new List<CvPoint>();
            CvPoint previous = points[0];
            result.Add(previous);
            for (int i = 1; i < points.Length; i++)
            {
                if (points[i].X != previous.X || points[i].Y != previous.Y)
                {
                    result.Add(points[i]);
                    previous = points[i];
                }
            }

            if (result.Count > 1 && result[0].X == result[result.Count - 1].X && result[0].Y == result[result.Count - 1].Y)
                result.RemoveAt(result.Count - 1);
            return result.ToArray();
        }

        private static Mat MakePreview(Mat source, List<CvPoint[]> contours)
        {
            Mat preview = new Mat();
            if (source.Channels() == 4)
                Cv2.CvtColor(source, preview, ColorConversionCodes.BGRA2BGR);
            else if (source.Channels() == 1)
                Cv2.CvtColor(source, preview, ColorConversionCodes.GRAY2BGR);
            else
                source.CopyTo(preview);

            IEnumerable<IEnumerable<CvPoint>> enumerable = contours.Select(c => (IEnumerable<CvPoint>)c);
            Cv2.DrawContours(preview, enumerable, -1, new Scalar(40, 210, 70), 2, LineTypes.AntiAlias);
            return preview;
        }
    }
}





