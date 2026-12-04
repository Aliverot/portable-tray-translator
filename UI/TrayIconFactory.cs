using System.Drawing.Drawing2D;
using System.Drawing.Text;
using TraductorRapido.Interop;

namespace TraductorRapido.UI;

internal static class TrayIconFactory
{
    public static Icon CreateTrayIcon()
    {
        Size small = SystemInformation.SmallIconSize;
        int size = Math.Max(16, Math.Max(small.Width, small.Height));
        return CreateIconAtSize(size);
    }

    public static Icon CreateWindowIcon()
    {
        Size normal = SystemInformation.IconSize;
        int size = Math.Max(32, Math.Max(normal.Width, normal.Height));
        return CreateIconAtSize(size);
    }

    public static Icon CreateIconAtSize(int size)
    {
        int clamped = Math.Max(16, size);
        using Bitmap bitmap = RenderIconBitmap(clamped);

        nint hIcon = bitmap.GetHicon();
        try
        {
            using Icon temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    internal static Bitmap RenderIconBitmap(int size)
    {
        int clamped = Math.Max(16, size);
        float scale = clamped / 32f;

        var bitmap = new Bitmap(clamped, clamped);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        int margin = Math.Max(1, (int)Math.Round(1f * scale));
        var rect = new Rectangle(margin, margin, Math.Max(2, clamped - (margin * 2)), Math.Max(2, clamped - (margin * 2)));
        int radius = Math.Clamp((int)Math.Round(7f * scale), 2, Math.Max(2, (rect.Width / 2) - 1));
        float borderWidth = Math.Max(1f, 1f * scale);

        using (var path = CreateRoundedRect(rect, radius))
        using (var bgBrush = new LinearGradientBrush(
                   rect,
                   Color.FromArgb(62, 130, 255),
                   Color.FromArgb(37, 94, 214),
                   LinearGradientMode.ForwardDiagonal))
        using (var borderPen = new Pen(Color.FromArgb(120, 255, 255, 255), borderWidth))
        {
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);
        }

        float fontSize = Math.Max(8f, 14.5f * scale);
        float yOffset = 1f * scale;
        using (var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var textBrush = new SolidBrush(Color.White))
        using (var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        })
        {
            g.DrawString("T", font, textBrush, new RectangleF(0, yOffset, clamped, clamped - yOffset), format);
        }

        return bitmap;
    }

    private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
