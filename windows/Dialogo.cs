using System;
using System.Drawing;
using System.Windows.Forms;

// Caixa simples para pedir um texto.
static class Dialogo
{
    // Retorna null se o usuário cancelar.
    public static string Pedir(IWin32Window dono, string titulo, string rotulo, string padrao)
    {
        using (Form f = new Form())
        {
            f.Text = Idioma.T(titulo);
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
            f.ClientSize = new Size(420, 120);
            Label l = new Label();
            l.Text = Idioma.T(rotulo); l.SetBounds(12, 12, 396, 36);
            TextBox t = new TextBox();
            t.Text = padrao ?? ""; t.SetBounds(12, 52, 396, 24);
            Button ok = new Button(), cancelar = new Button();
            ok.Text = "OK"; ok.DialogResult = DialogResult.OK; ok.SetBounds(236, 86, 80, 26);
            cancelar.Text = Idioma.T("Cancelar"); cancelar.DialogResult = DialogResult.Cancel; cancelar.SetBounds(328, 86, 80, 26);
            f.Controls.AddRange(new Control[] { l, t, ok, cancelar });
            f.AcceptButton = ok; f.CancelButton = cancelar;
            t.SelectAll();
            return f.ShowDialog(dono) == DialogResult.OK ? t.Text : null;
        }
    }
}
