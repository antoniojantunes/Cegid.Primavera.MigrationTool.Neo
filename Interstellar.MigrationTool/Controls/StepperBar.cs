using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace Interstellar.MigrationTool.Controls
{
    /// <summary>
    /// Barra de passos no topo do assistente, só gráfica: mostra quantos passos há e em qual se está (passos concluídos
    /// com visto, passo actual realçado, passos seguintes esbatidos, ligados por linhas a tracejado).
    /// </summary>
    public class StepperBar : Control
    {
        public static readonly Color Navy = Color.FromArgb(12, 12, 128);

        private string[] _titles = new string[0];
        private int _current;

        public StepperBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Navy;
            Dock = DockStyle.Top;
            Height = 64;
            TabStop = false;
        }

        public void SetSteps(IEnumerable<string> titles)
        {
            _titles = titles.ToArray();
            Invalidate();
        }

        public int Current
        {
            get => _current;
            set
            {
                _current = Math.Max(0, Math.Min(value, Math.Max(0, _titles.Length - 1)));
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.Clear(BackColor);
            if (_titles.Length == 0) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int n = _titles.Length;
            float slot = (float)Width / n;
            const float d = 30f;            // diâmetro do círculo
            float cy = 32f;                 // centro vertical dos círculos (a barra não tem texto)
            Func<int, float> cx = i => slot * (i + 0.5f);

            // ligações a tracejado
            using (var dash = new Pen(Color.FromArgb(110, Color.White), 2f) { DashStyle = DashStyle.Dot })
                for (int i = 0; i < n - 1; i++)
                {
                    float x1 = cx(i) + d / 2 + 8, x2 = cx(i + 1) - d / 2 - 8;
                    if (x2 > x1) g.DrawLine(dash, x1, cy, x2, cy);
                }

            using (var numberFont = new Font("Segoe UI", 10F, FontStyle.Bold))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                for (int i = 0; i < n; i++)
                {
                    var circle = new RectangleF(cx(i) - d / 2, cy - d / 2, d, d);
                    bool done = i < _current, now = i == _current;

                    if (now)
                    {
                        using (var fill = new SolidBrush(Color.White)) g.FillEllipse(fill, circle);
                        using (var ink = new SolidBrush(Navy)) g.DrawString((i + 1).ToString(), numberFont, ink, circle, center);
                    }
                    else if (done)
                    {
                        using (var pen = new Pen(Color.White, 2f)) g.DrawEllipse(pen, circle);
                        using (var tick = new Pen(Color.White, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        {
                            float x = circle.X, y = circle.Y;
                            g.DrawLines(tick, new[]
                            {
                                new PointF(x + d * 0.28f, y + d * 0.53f),
                                new PointF(x + d * 0.44f, y + d * 0.68f),
                                new PointF(x + d * 0.72f, y + d * 0.34f),
                            });
                        }
                    }
                    else
                    {
                        using (var pen = new Pen(Color.FromArgb(120, Color.White), 1.6f)) g.DrawEllipse(pen, circle);
                        using (var ink = new SolidBrush(Color.FromArgb(140, Color.White))) g.DrawString((i + 1).ToString(), numberFont, ink, circle, center);
                    }
                }
            }
        }
    }
}
