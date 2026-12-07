using System;
using System.Drawing;
using System.Windows.Forms;

namespace Typper
{
    internal sealed class RegionPicker : Form
    {
        private Point _start;
        private Point _end;
        private bool _dragging;
        private bool _hasSelection;

        public Rectangle SelectedRegion { get; private set; }

        public RegionPicker()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            TopMost = true;
            BackColor = Color.Black;
            Opacity = 0.38;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _start = e.Location;
                _end = e.Location;
                _dragging = true;
                _hasSelection = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging)
            {
                _end = e.Location;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                _end = e.Location;
                Rectangle local = Normalize(_start, _end);

                if (local.Width < 12 || local.Height < 8)
                {
                    _hasSelection = false;
                    Invalidate();
                    return;
                }

                Rectangle vs = SystemInformation.VirtualScreen;
                SelectedRegion = new Rectangle(vs.Left + local.X, vs.Top + local.Y, local.Width, local.Height);
                DialogResult = DialogResult.OK;
                Close();
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;

            const string hint = "Выдели область с текстом и отпусти кнопку мыши   ·   Esc — отмена";
            using (var font = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Point))
            using (var back = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
            using (var brush = new SolidBrush(Color.White))
            {
                SizeF size = g.MeasureString(hint, font);
                float x = (ClientSize.Width - size.Width) / 2f;
                const float y = 30f;
                g.FillRectangle(back, x - 14, y - 8, size.Width + 28, size.Height + 16);
                g.DrawString(hint, font, brush, x, y);
            }

            if (_hasSelection)
            {
                Rectangle rect = Normalize(_start, _end);
                using (var border = new Pen(Color.FromArgb(255, 214, 64), 3f))
                {
                    g.DrawRectangle(border, rect);
                }
                using (var inner = new Pen(Color.FromArgb(130, 255, 255, 255), 1f))
                {
                    g.DrawRectangle(inner, Rectangle.Inflate(rect, -2, -2));
                }

                using var infoFont = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
                string info = rect.Width + " x " + rect.Height;
                SizeF size = g.MeasureString(info, infoFont);
                float tx = Math.Min(rect.Right + 10, ClientSize.Width - size.Width - 10);
                float ty = Math.Max(8, rect.Top - size.Height - 8);
                using var infoBack = new SolidBrush(Color.FromArgb(200, 0, 0, 0));
                g.FillRectangle(infoBack, tx - 6, ty - 3, size.Width + 12, size.Height + 6);
                using var infoBrush = new SolidBrush(Color.FromArgb(255, 214, 64));
                g.DrawString(info, infoFont, infoBrush, tx, ty);
            }
        }

        private static Rectangle Normalize(Point a, Point b)
        {
            int x = Math.Min(a.X, b.X);
            int y = Math.Min(a.Y, b.Y);
            return new Rectangle(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }
    }
}
