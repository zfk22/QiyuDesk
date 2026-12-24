using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Two shared, very soft gradients. Their alpha changes when the user moves
// the slider. No per-file effects, desktop captures or wallpaper polling.
static class CaptionLight
{
    static readonly ImageSource[] samples = new ImageSource[2];
    static double Soft(double x)
    {
        x = Math.Max(0, Math.Min(x, 1));
        return x * x * (3 - 2 * x);
    }
    internal static Brush Create(bool light)
    {
        int index = light ? 1 : 0;
        const int w = 192, h = 64;
        if (samples[index] == null)
        {
            var bytes = new byte[w * h * 4];
            Color c = light ? Color.FromRgb(249, 252, 255) : Color.FromRgb(5, 15, 28);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double a = Soft(Math.Min(y, h - 1 - y) / 26d) * Soft(Math.Min(x, w - 1 - x) / 19d);
                    int j = (y * w + x) * 4;
                    bytes[j] = (byte)(a * c.B);
                    bytes[j + 1] = (byte)(a * c.G);
                    bytes[j + 2] = (byte)(a * c.R);
                    bytes[j + 3] = (byte)(a * 255);
                }
            var bitmap = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, bytes, w * 4);
            bitmap.Freeze();
            samples[index] = bitmap;
        }
        return new ImageBrush(samples[index]) { Opacity = 0 };
    }
    internal static double Strength(double opacity, bool light)
    {
        // Fade out at both ends. Opaque glass is already legible, and at
        // full transparency even the optional local tint must disappear.
        return (light ? .34 : .21) * Soft(opacity / .205) * (1 - Soft(opacity / .61));
    }
}

sealed class FileRows : UniformGrid
{
    public Brush caption;
    public bool wide;
    public readonly DrawingGroup tint = new DrawingGroup();
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Rows < 1 || Columns < 1 || ActualWidth < 2 || ActualHeight < 2)
            return;
        double step = ActualHeight / Rows;
        using (var brush = tint.Open())
        {
            for (int i = 0; i < Children.Count; i += Columns)
            {
                var tile = (ActionTile)Children[i];
                int used = Math.Min(Children.Count - i, Columns);
                double width = ActualWidth * used / Columns;
                double center = (i / Columns + .5) * step;
                if (!wide)
                {
                    // StackPanel and label offsets include real font metrics and
                    // layout rounding but exclude transient hover/press transforms.
                    var stack = tile.Child as StackPanel;
                    if (stack == null || stack.Children.Count < 2)
                        continue;
                    var label = (FrameworkElement)stack.Children[1];
                    center = VisualTreeHelper.GetOffset(tile).Y + VisualTreeHelper.GetOffset(stack).Y +
                             VisualTreeHelper.GetOffset(label).Y + label.ActualHeight * .42;
                }
                double height = Math.Min(step, wide ? 76 : 84);
                double top = Math.Max(0, Math.Min(center - height / 2, ActualHeight - height + 7));
                brush.DrawRectangle(caption, null, new Rect(0, top, width, height));
            }
        }
        dc.DrawDrawing(tint);
    }
}
