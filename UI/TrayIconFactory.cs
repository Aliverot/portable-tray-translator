using System.Drawing.Drawing2D;
using System.Drawing.Text;
using TraductorRapido.Interop;

namespace TraductorRapido.UI;

internal static class TrayIconFactory
{
    public static Icon CreateTrayIcon()
    {
        const int size = 32;
        using var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        var rect = new Rectangle(1, 1, size - 2, size - 2);
        using (var path = CreateRoundedRect(rect, 7))
        using (var bgBrush = new LinearGradientBrush(
                   rect,
                   Color.FromArgb(62, 130, 255),
                   Color.FromArgb(37, 94, 214),
                   LinearGradientMode.ForwardDiagonal))
        using (var borderPen = new Pen(Color.FromArgb(120, 255, 255, 255), 1f))
        {
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);
        }

        using (var font = new Font("Segoe UI", 14.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var textBrush = new SolidBrush(Color.White))
        using (var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        })
        {
            g.DrawString("T", font, textBrush, new RectangleF(0, 1, size, size - 1), format);
        }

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
