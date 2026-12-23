using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LocalFanControl
{
    public sealed class HistoryChart : Panel
    {
        private readonly List<double> _temperatures = new List<double>();
        private readonly List<double> _duties = new List<double>();
        private const int MaxSamples = 120;
        private string _temperatureLabel = "温度源";

        public string TemperatureLabel
        {
            get { return _temperatureLabel; }
            set
            {
                _temperatureLabel = string.IsNullOrWhiteSpace(value) ? "温度源" : value;
                Invalidate();
            }
        }

        public HistoryChart()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(17, 24, 39);
            ResizeRedraw = true;
        }

        public void AddSample(double? temperature, double duty)
        {
            _temperatures.Add(temperature ?? double.NaN);
            _duties.Add(duty);
            if (_temperatures.Count > MaxSamples)
            {
                _temperatures.RemoveAt(0);
                _duties.RemoveAt(0);
            }
            Invalidate();
        }

        public void Clear()
        {
            _temperatures.Clear();
            _duties.Clear();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Rectangle plot = new Rectangle(42, 22, Width - 58, Height - 48);
            using (Pen gridPen = new Pen(Color.FromArgb(39, 51, 72)))
            using (Font axisFont = new Font("Microsoft YaHei UI", 8))
            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(148, 163, 184)))
            {
                for (int i = 0; i <= 4; i++)
                {
                    int y = plot.Top + plot.Height * i / 4;
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                    int temperature = 120 - i * 30;
                    g.DrawString(temperature.ToString(), axisFont, textBrush, 4, y - 7);
                }
                for (int i = 0; i <= 4; i++)
                {
                    int x = plot.Left + plot.Width * i / 4;
                    g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
                    g.DrawString((i * 25).ToString(), axisFont, textBrush, x - 8, plot.Bottom + 6);
                }
                g.DrawString("°C", axisFont, textBrush, 10, 4);
                g.DrawString("%", axisFont, textBrush, plot.Right + 8, 4);
            }

            DrawSeries(g, plot, _temperatures, 120, Color.FromArgb(56, 189, 248));
            DrawSeries(g, plot, _duties, 100, Color.FromArgb(251, 146, 60));

            using (Font legendFont = new Font("Microsoft YaHei UI", 9))
            using (SolidBrush tempBrush = new SolidBrush(Color.FromArgb(56, 189, 248)))
            using (SolidBrush dutyBrush = new SolidBrush(Color.FromArgb(251, 146, 60)))
            {
                g.DrawString(_temperatureLabel, legendFont, tempBrush, plot.Left + 10, 4);
                g.DrawString("目标占空比", legendFont, dutyBrush, plot.Left + 170, 4);
            }
        }

        private static void DrawSeries(Graphics g, Rectangle plot, List<double> values, double maximum, Color color)
        {
            if (values.Count < 2)
                return;
            using (Pen pen = new Pen(color, 2))
            {
                bool hasPrevious = false;
                PointF previous = PointF.Empty;
                for (int i = 0; i < values.Count; i++)
                {
                    double value = values[i];
                    if (double.IsNaN(value) || double.IsInfinity(value))
                    {
                        hasPrevious = false;
                        continue;
                    }
                    float x = plot.Left + plot.Width * (MaxSamples - values.Count + i) / (float)(MaxSamples - 1);
                    float y = plot.Bottom - plot.Height * (float)(value / maximum);
                    PointF current = new PointF(x, y);
                    if (hasPrevious)
                        g.DrawLine(pen, previous, current);
                    previous = current;
                    hasPrevious = true;
                }
            }
        }
    }
}
