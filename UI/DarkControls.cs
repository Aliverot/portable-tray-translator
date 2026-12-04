using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using TraductorRapido.Interop;

namespace TraductorRapido.UI;

/// <summary>
/// Cuadro de texto multilínea con tema oscuro nativo (uxtheme.dll) que muestra la barra
/// de desplazamiento vertical únicamente cuando el contenido supera la altura visible.
/// </summary>
internal sealed class DarkScrollTextBox : TextBox
{
    private bool _updatingScroll;

    public DarkScrollTextBox()
    {
        Multiline = true;
        WordWrap = true;
        ScrollBars = ScrollBars.None;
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
                int textWidth = Math.Max(16, Width - 10);
                Size measured = TextRenderer.MeasureText(
                    Text,
                    Font,
                    new Size(textWidth, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);

                int lineCount = (int)NativeMethods.SendMessage(Handle, NativeMethods.EM_GETLINECOUNT, 0, 0);
                int innerHeight = Math.Max(1, ClientSize.Height - 2);
                needsScroll = measured.Height > innerHeight || (lineCount * Font.Height) > innerHeight;
            }

            ScrollBars desired = needsScroll ? ScrollBars.Vertical : ScrollBars.None;
            if (ScrollBars != desired)
            {
                int selStart = SelectionStart;
                int selLen = SelectionLength;
                bool wasFocused = Focused;

                ScrollBars = desired;

                int safeStart = Math.Min(selStart, TextLength);
                int safeLen = Math.Min(selLen, TextLength - safeStart);
                SelectionStart = safeStart;
                SelectionLength = safeLen;

                if (wasFocused && !Focused)
                {
                    Focus();
                }
            }
        }
        finally
        {
            _updatingScroll = false;
        }
    }
}

/// <summary>
/// ComboBox oscuro con pintado personalizado ligero en WM_PAINT y lista desplegable temática.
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
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        IntegralHeight = false;
        MaxDropDownItems = 12;
        ItemHeight = 20;
        BackColor = SurfaceColor;
        ForeColor = TextColor;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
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

        string text = GetItemText(Items[e.Index]) ?? string.Empty;
        var textRect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            text,
            Font,
            textRect,
            TextColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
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

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        if (m.Msg == NativeMethods.WM_PAINT)
        {
            PaintCustomControl();
        }
    }

    private void PaintCustomControl()
    {
        if (!IsHandleCreated || Width <= 2 || Height <= 2)
        {
            return;
        }

        using Graphics g = Graphics.FromHwnd(Handle);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Color fill = (_isHovered || DroppedDown) ? HoverSurfaceColor : SurfaceColor;
        using (var bgBrush = new SolidBrush(fill))
        {
            g.FillRectangle(bgBrush, 0, 0, Width, Height);
        }

        if (SelectedIndex >= 0 && SelectedIndex < Items.Count)
        {
            string text = GetItemText(Items[SelectedIndex]) ?? string.Empty;
            var textRect = new Rectangle(7, 0, Math.Max(0, Width - 26), Height);
            TextRenderer.DrawText(
                g,
                text,
                Font,
                textRect,
                TextColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        float cx = Width - 12f;
        float cy = Height / 2f;
        Color arrow = (_isHovered || DroppedDown) ? TextColor : ArrowColor;
        using (var arrowPen = new Pen(arrow, 1.5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        })
        {
            g.DrawLines(
                arrowPen,
                [
                    new PointF(cx - 3.5f, cy - 1.5f),
                    new PointF(cx, cy + 2f),
                    new PointF(cx + 3.5f, cy - 1.5f)
                ]);
        }

        Color border = (Focused || DroppedDown) ? FocusBorderColor : BorderColor;
        using var borderPen = new Pen(border, 1f);
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
    }
}
