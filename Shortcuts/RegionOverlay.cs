using System.Drawing;
using System.Windows.Forms;

namespace ZaparoBar.Shortcuts;

/// <summary>
/// Fullscreen dimmer: drag a region, or press Enter (or click without dragging) for the whole
/// desktop. Escape backs out. Windows Forms rather than WPF because the capture works in the
/// same device pixels the overlay reports, with no DPI conversion in between.
/// </summary>
internal sealed class RegionOverlay : Form
{
    private readonly Rectangle _virtualScreen;

    private Point _start;
    private bool _dragging;
    private Rectangle _rect;

    public Rectangle Selection { get; private set; }

    public RegionOverlay()
    {
        _virtualScreen = SystemInformation.VirtualScreen;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = _virtualScreen;
        BackColor = Color.Black;
        Opacity = 0.35;
        TopMost = true;
        ShowInTaskbar = false;
        Cursor = Cursors.Cross;
        DoubleBuffered = true;
        KeyPreview = true;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        // Shown from a WPF window, the overlay can come up without focus, and then Enter and
        // Escape go to whatever had it instead.
        Activate();
        BringToFront();
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
        else if (e.KeyCode == Keys.Enter)
        {
            Finish(_virtualScreen);
        }

        base.OnKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        _dragging = true;
        _start = e.Location;
        _rect = Rectangle.Empty;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging) return;

        _rect = Rectangle.FromLTRB(
            Math.Min(_start.X, e.X), Math.Min(_start.Y, e.Y),
            Math.Max(_start.X, e.X), Math.Max(_start.Y, e.Y));
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;

        // A click with no real drag means "grab everything".
        bool tiny = _rect.Width < 4 || _rect.Height < 4;
        Finish(tiny
            ? _virtualScreen
            : new Rectangle(_rect.X + _virtualScreen.X, _rect.Y + _virtualScreen.Y, _rect.Width, _rect.Height));
    }

    private void Finish(Rectangle region)
    {
        Selection = region;
        Hide();
        System.Windows.Forms.Application.DoEvents();
        Thread.Sleep(120); // let the overlay really vanish before the pixels are copied
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_rect.Width <= 0 || _rect.Height <= 0) return;

        using (var fill = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
            e.Graphics.FillRectangle(fill, _rect);
        using (var edge = new Pen(Color.White, 1))
            e.Graphics.DrawRectangle(edge, _rect);
    }
}
