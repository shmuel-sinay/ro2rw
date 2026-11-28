using System;
using System.Drawing;
using System.Windows.Forms;

namespace Ro2rwPc
{
    /// <summary>A solid green progress bar with centered caption, like SP Flash Tool's download bar.</summary>
    public sealed class GreenBar : Control
    {
        int _value;
        public int Maximum = 1000;

        public GreenBar()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(230, 232, 235);
            ForeColor = Color.FromArgb(30, 40, 50);
        }

        /// <summary>0..Maximum. Setting it repaints.</summary>
        public int Value
        {
            get { return _value; }
            set { int v = value < 0 ? 0 : value > Maximum ? Maximum : value; if (v != _value) { _value = v; Invalidate(); } }
        }

        string _caption = "";
        public string Caption { get { return _caption; } set { if (value != _caption) { _caption = value ?? ""; Invalidate(); } } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int w = Maximum > 0 ? (int)((long)Width * _value / Maximum) : 0;
            if (w > 0)
                using (var b = new SolidBrush(Color.FromArgb(46, 160, 67)))   // SP-style green
                    g.FillRectangle(b, 0, 0, w, Height);
            using (var pen = new Pen(Color.FromArgb(200, 203, 208)))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            if (_caption.Length > 0)
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                using (var b = new SolidBrush(ForeColor))
                    g.DrawString(_caption, Font, b, new RectangleF(0, 0, Width, Height), sf);
            }
        }
    }
}
