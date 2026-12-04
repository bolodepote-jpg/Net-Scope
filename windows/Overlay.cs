using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Janelinha sempre no topo com a velocidade e o ping. Arraste com o mouse; a posição fica salva.
class OverlayRede : Form
{
    string linha1 = "", linha2 = "";
    Point arrasto;
    bool arrastando;

    public OverlayRede()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(18, 20, 28);
        Size = new Size(230, 56);
        DoubleBuffered = true;
        Opacity = Config.Inteiro("overlay_opacidade", 85, 30, 100) / 100.0;
        Posicionar();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80; // NOACTIVATE | TOOLWINDOW
            return p;
        }
    }

    void Posicionar()
    {
        int x = Config.Inteiro("overlay_x", -1, -100000, 100000), y = Config.Inteiro("overlay_y", -1, -100000, 100000);
        Point p = new Point(x, y);
        bool visivel = false;
        foreach (Screen s in Screen.AllScreens)
            if (s.WorkingArea.Contains(p) && s.WorkingArea.Contains(new Point(p.X + Width - 1, p.Y + Height - 1))) visivel = true;
        if (x == -1 && y == -1 || !visivel)
        {
            Rectangle a = Screen.PrimaryScreen.WorkingArea;
            p = new Point(a.Right - Width - 20, a.Top + 80);
        }
        Location = p;
    }

    public void Atualizar(string velocidade, string ping)
    {
        if (velocidade == linha1 && ping == linha2) return;
        linha1 = velocidade; linha2 = ping;
        Invalidate();
    }

    public void MudarOpacidade(int porcento) { Opacity = Math.Max(30, Math.Min(100, porcento)) / 100.0; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Pen borda = new Pen(Color.FromArgb(70, 100, 240), 1)) g.DrawRectangle(borda, 0, 0, Width - 1, Height - 1);
        using (Font f1 = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font f2 = new Font("Segoe UI", 12, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            g.DrawString(linha1, f1, Brushes.White, 10, 8);
            g.DrawString(linha2, f2, Brushes.Silver, 10, 31);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) { arrastando = true; arrasto = e.Location; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (arrastando) Location = new Point(Left + e.X - arrasto.X, Top + e.Y - arrasto.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!arrastando) return;
        arrastando = false;
        Config.Definir("overlay_x", Left.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Config.Definir("overlay_y", Top.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
