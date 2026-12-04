using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using TraductorRapido.Interop;

namespace TraductorRapido.UI;

/// <summary>
/// Cuadro de texto multilínea con tema oscuro nativo (uxtheme.dll) que muestra la barra
/// de desplazamiento vertical únicamente cuando el contenido supera la altura visible,
/// sin recrear el handle ni perder el historial de Ctrl+Z.
/// </summary>
internal sealed class DarkScrollTextBox : TextBox
{
    private bool _updatingScroll;

    public DarkScrollTextBox()
    {
        Multiline = true;
        WordWrap = true;
        ScrollBars = ScrollBars.Vertical;
        BorderStyle = BorderStyle.FixedSingle;
    }

    public void RefreshScrollBars()
    {
        UpdateScrollBarVisibility();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _ = NativeMethods.SetWindowTheme(Handle, "DarkMode_Explorer", null);
        UpdateScrollBarVisibility();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        UpdateScrollBarVisibility();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateScrollBarVisibility();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        UpdateScrollBarVisibility();
    }

    private void UpdateScrollBarVisibility()
    {
        if (_updatingScroll || !IsHandleCreated || Width <= 16 || Height <= 8)
        {
            return;
        }

        _updatingScroll = true;
        try
        {
            bool needsScroll = false;
            if (!string.IsNullOrEmpty(Text))
            {
                int lineCount = (int)NativeMethods.SendMessage(Handle, NativeMethods.EM_GETLINECOUNT, 0, 0);
                int innerHeight = Math.Max(1, ClientSize.Height - 2);
                needsScroll = (lineCount * Font.Height) > innerHeight;
            }

            _ = NativeMethods.ShowScrollBar(Handle, NativeMethods.SB_VERT, needsScroll);
        }
        finally
        {
            _updatingScroll = false;
        }
    }
}

/// <summary>
/// ComboBox oscuro con pintado personalizado sin parpadeo (double-buffered OnPaint),
/// escalado High-DPI y lista desplegable temática.
/// </summary>
internal sealed class DarkComboBox : ComboBox
{
    private bool _isHovered;

    public Color SurfaceColor { get; set; } = Color.FromArgb(39, 41, 48);
    public Color HoverSurfaceColor { get; set; } = Color.FromArgb(46, 49, 58);
    public Color BorderColor { get; set; } = Color.FromArgb(58, 61, 71);
    public Color FocusBorderColor { get; set; } = Color.FromArgb(79, 140, 255);
    public Color ItemSelectedColor { get; set; } = Color.FromArgb(62, 99, 173);
    public Color TextColor { get; set; } = Color.FromArgb(243, 244, 246);
    public Color ArrowColor { get; set; } = Color.FromArgb(166, 173, 186);

    public DarkComboBox()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        IntegralHeight = false;
        MaxDropDownItems = 12;
        BackColor = SurfaceColor;
        ForeColor = TextColor;
        ApplyDpiScale();
    }

    public void ApplyDpiScale()
    {
        float scale = DeviceDpi / 96f;
        int targetItemHeight = Math.Max(16, (int)Math.Round(20f * scale));
        if (ItemHeight != targetItemHeight)
        {
            ItemHeight = targetItemHeight;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDpiScale();
        _ = NativeMethods.SetWindowTheme(Handle, "DarkMode_Explorer", null);

        var info = new NativeMethods.COMBOBOXINFO
        {
            cbSize = Marshal.SizeOf<NativeMethods.COMBOBOXINFO>()
        };
        if (NativeMethods.GetComboBoxInfo(Handle, ref info) && info.hwndList != nint.Zero)
        {
            _ = NativeMethods.SetWindowTheme(info.hwndList, "DarkMode_Explorer", null);
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        ApplyDpiScale();
        Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count)
        {
            return;
        }

        bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        bool isEditArea = (e.State & DrawItemState.ComboBoxEdit) == DrawItemState.ComboBoxEdit;
        Color bg = (isSelected && !isEditArea) ? ItemSelectedColor : SurfaceColor;

        using (var bgBrush = new SolidBrush(bg))
        {
            e.Graphics.FillRectangle(bgBrush, e.Bounds);
        }

        float scale = DeviceDpi / 96f;
        int padLeft = (int)Math.Round(6f * scale);
        int padHorizontal = (int)Math.Round(10f * scale);

        string text = GetItemText(Items[e.Index]) ?? string.Empty;
        var textRect = new Rectangle(
            e.Bounds.X + padLeft,
            e.Bounds.Y,
            Math.Max(0, e.Bounds.Width - padHorizontal),
            e.Bounds.Height);

        TextRenderer.DrawText(
            e.Graphics,
            text,
            Font,
            textRect,
            TextColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 2 || Height <= 2)
        {
            return;
        }

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float scale = DeviceDpi / 96f;
        Color fill = (_isHovered || DroppedDown) ? HoverSurfaceColor : SurfaceColor;
        using (var bgBrush = new SolidBrush(fill))
        {
            g.FillRectangle(bgBrush, 0, 0, Width, Height);
        }

        if (SelectedIndex >= 0 && SelectedIndex < Items.Count)
        {
            int padLeft = (int)Math.Round(7f * scale);
            int padRight = (int)Math.Round(26f * scale);
            string text = GetItemText(Items[SelectedIndex]) ?? string.Empty;
            var textRect = new Rectangle(padLeft, 0, Math.Max(0, Width - padRight), Height);
            TextRenderer.DrawText(
                g,
                text,
                Font,
                textRect,
                TextColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        float cx = Width - (12f * scale);
        float cy = Height / 2f;
        float halfW = 3.5f * scale;
        float upY = 1.5f * scale;
        float downY = 2f * scale;
        float arrowThickness = 1.5f * scale;

        Color arrow = (_isHovered || DroppedDown) ? TextColor : ArrowColor;
        using (var arrowPen = new Pen(arrow, arrowThickness)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        })
        {
            g.DrawLines(
                arrowPen,
                [
                    new PointF(cx - halfW, cy - upY),
                    new PointF(cx, cy + downY),
                    new PointF(cx + halfW, cy - upY)
                ]);
        }

        Color border = (Focused || DroppedDown) ? FocusBorderColor : BorderColor;
        using var borderPen = new Pen(border, 1f);
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _isHovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _isHovered = false;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnDropDown(EventArgs e)
    {
        base.OnDropDown(e);
        Invalidate();
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        base.OnDropDownClosed(e);
        Invalidate();
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }
}
