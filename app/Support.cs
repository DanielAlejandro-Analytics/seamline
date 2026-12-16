using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

sealed class SupportButton : Button
{
    bool hot;
    public SupportButton()
    {
        Text=L.T("Donar"); AccessibleName=L.T("Donar a Duo fondos");
        Cursor=Cursors.Hand; DoubleBuffered=true;
        FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0;
        Size=new Size(UI.S(105),UI.S(42));
    }
    protected override void OnMouseEnter(EventArgs e) { hot=true;Invalidate();base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot=false;Invalidate();base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(Parent.BackColor);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var box=Rectangle.Inflate(ClientRectangle,-UI.S(3),-UI.S(3));
        using(var shape=UI.RR(box,UI.S(12)))
        using(var brush=new LinearGradientBrush(box,hot?Color.FromArgb(222,22,95):Color.FromArgb(179,12,79),
            hot?Color.FromArgb(218,60,45):Color.FromArgb(199,51,42),15f))
        using(var outline=new Pen(Focused && ShowFocusCues?Color.White:Color.FromArgb(255,120,147),UI.S(1.4f)))
        using(var heart=new Font("Segoe UI Symbol",13))
        using(var text=new Font("Segoe UI Semibold",10))
        {
            g.FillPath(brush,shape);g.DrawPath(outline,shape);
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g,"♥",heart,new Rectangle(UI.S(10),0,UI.S(26),Height),Color.White,flags);
            TextRenderer.DrawText(g,Text,text,new Rectangle(UI.S(34),0,UI.S(58),Height),Color.White,flags);
        }
    }
}

partial class MainForm
{
    static Uri DonationUrl(string raw)
    {
        Uri uri;
        if(!Uri.TryCreate(raw,UriKind.Absolute,out uri) || uri.Scheme!="https" || !uri.IsDefaultPort ||
            uri.UserInfo!="" || uri.AbsolutePath.Trim('/').Length==0) return null;
        switch(uri.IdnHost.ToLowerInvariant()) {
            case "ko-fi.com": case "www.ko-fi.com":
            case "paypal.me": case "www.paypal.me":
            case "buymeacoffee.com": case "www.buymeacoffee.com": return uri;
            case "github.com": return uri.AbsolutePath.StartsWith("/sponsors/",StringComparison.Ordinal)
                && uri.AbsolutePath.Trim('/').Split('/').Length==2 ? uri:null;
            default:return null;
        }
    }
    void Support()
    {
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"donaciones.txt");
        try {
            Uri url=File.Exists(path)?DonationUrl(File.ReadAllText(path).Trim()):null;
            if(url==null) {
                MessageBox.Show(this,L.T("Gracias por querer apoyar Duo fondos. El enlace de donaciones aún no está disponible."),
                    L.T("Apoyar Duo fondos"),MessageBoxButtons.OK,MessageBoxIcon.Information);
                return;
            }
            if(MessageBox.Show(this,L.T("¿Abrir esta página para hacer una donación voluntaria?")+"\n\n"+url.AbsoluteUri,
                L.T("Apoyar Duo fondos"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url.AbsoluteUri){UseShellExecute=true});
        } catch(Exception ex) { MessageBox.Show(this,ex.Message,L.T("No se pudo abrir el enlace")); }
    }
}
