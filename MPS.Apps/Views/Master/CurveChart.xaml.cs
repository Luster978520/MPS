using MPS.Common.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MPS.Apps.Views
{
    /// <summary>
    /// 曲线绘制控件：Canvas 自绘 T1~T12 及平均温度曲线、温度上下限参考线、坐标刻度与图例。
    ///
    /// 通过 <see cref="Records"/> 依赖属性接收数据（实时曲线与导入 JSON 共用同一控件），
    /// 数据变化或控件尺寸变化时自动重绘。绘制算法沿用原参考实现（角度、线宽、颜色一致）。
    /// </summary>
    public partial class CurveChart : UserControl
    {
        private const double MarginLeft = 64;
        private const double MarginRight = 24;
        private const double MarginTop = 58;
        private const double MarginBottom = 48;

        /// <summary>16 个点位的曲线颜色（按点位序号 1~16 取用）。</summary>
        private static readonly string[] CurveColors =
        {
            "#FFE53935", "#FFFB8C00", "#FFFDD835", "#FF43A047",
            "#FF00897B", "#FF00ACC1", "#FF1E88E5", "#FF3949AB",
            "#FF5E35B5", "#FF8E24AA", "#FFD81B60", "#FF6D4C41",
            "#FF7CB342", "#FFC0CA33", "#FF039BE5", "#FF8D6E63"
        };

        /// <summary>点位数量（CurveValue1 ~ CurveValue16）。</summary>
        private const int PointCount = 16;

        /// <summary>曲线数据源（按时间升序）。</summary>
        public static readonly DependencyProperty RecordsProperty =
            DependencyProperty.Register(
                nameof(Records),
                typeof(IList<CurveProcessRecord>),
                typeof(CurveChart),
                new PropertyMetadata(null, OnRecordsChanged));

        /// <summary>为空时的提示文本（如「等待 PLC 触发采集」）。</summary>
        public static readonly DependencyProperty EmptyTextProperty =
            DependencyProperty.Register(
                nameof(EmptyText),
                typeof(string),
                typeof(CurveChart),
                new PropertyMetadata("", OnRecordsChanged));

        public IList<CurveProcessRecord> Records
        {
            get => (IList<CurveProcessRecord>)GetValue(RecordsProperty);
            set => SetValue(RecordsProperty, value);
        }

        public string EmptyText
        {
            get => (string)GetValue(EmptyTextProperty);
            set => SetValue(EmptyTextProperty, value);
        }

        public CurveChart()
        {
            InitializeComponent();
            Loaded += (s, e) => DrawChart();
            SizeChanged += (s, e) => DrawChart();
        }

        private static void OnRecordsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            (d as CurveChart)?.DrawChart();
        }

        /// <summary>按点位序号取曲线值（1~16）。</summary>
        private static double GetCurveValue(CurveProcessRecord r, int index)
        {
            switch (index)
            {
                case 1: return r.CurveValue1;
                case 2: return r.CurveValue2;
                case 3: return r.CurveValue3;
                case 4: return r.CurveValue4;
                case 5: return r.CurveValue5;
                case 6: return r.CurveValue6;
                case 7: return r.CurveValue7;
                case 8: return r.CurveValue8;
                case 9: return r.CurveValue9;
                case 10: return r.CurveValue10;
                case 11: return r.CurveValue11;
                case 12: return r.CurveValue12;
                case 13: return r.CurveValue13;
                case 14: return r.CurveValue14;
                case 15: return r.CurveValue15;
                case 16: return r.CurveValue16;
                default: return 0;
            }
        }

        private void DrawChart()
        {
            if (ChartCanvas == null) return;
            ChartCanvas.Children.Clear();

            double width = ChartCanvas.ActualWidth > 0 ? ChartCanvas.ActualWidth : 1060;
            double height = ChartCanvas.ActualHeight > 0 ? ChartCanvas.ActualHeight : 500;

            var records = Records;
            if (records == null || records.Count == 0)
            {
                DrawText(string.IsNullOrEmpty(EmptyText) ? "—" : EmptyText,
                    width / 2 - 120, height / 2, Brushes.Gray, 14);
                return;
            }

            double plotLeft = MarginLeft;
            double plotRight = Math.Max(plotLeft + 10, width - MarginRight);
            double plotTop = MarginTop;
            double plotBottom = Math.Max(plotTop + 10, height - MarginBottom);
            double plotWidth = plotRight - plotLeft;
            double plotHeight = plotBottom - plotTop;

            // 曲线定义：平均值为黑色加粗虚线，CurveValue1~CurveValue16 各一条彩色实线
            var series = new List<KeyValuePair<string, Func<CurveProcessRecord, double>>>
            {
                new KeyValuePair<string, Func<CurveProcessRecord, double>>("平均", r => r.CurveAverage)
            };
            for (int p = 1; p <= PointCount; p++)
            {
                int index = p;
                series.Add(new KeyValuePair<string, Func<CurveProcessRecord, double>>(
                    "V" + index, r => GetCurveValue(r, index)));
            }

            // 温度上下限（取最新一条非 0 配置）
            double upperLimit = 0;
            double lowerLimit = 0;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                if (upperLimit <= 0 && records[i].CurveValueUpperLimit > 0) upperLimit = records[i].CurveValueUpperLimit;
                if (lowerLimit <= 0 && records[i].CurveValueLowerLimit > 0) lowerLimit = records[i].CurveValueLowerLimit;
                if (upperLimit > 0 && lowerLimit > 0) break;
            }

            // Y 轴范围
            double yMin = double.MaxValue;
            double yMax = double.MinValue;
            foreach (var s in series)
            {
                foreach (var r in records)
                {
                    double v = s.Value(r);
                    if (v < yMin) yMin = v;
                    if (v > yMax) yMax = v;
                }
            }
            if (upperLimit > 0) { yMin = Math.Min(yMin, upperLimit); yMax = Math.Max(yMax, upperLimit); }
            if (lowerLimit > 0) { yMin = Math.Min(yMin, lowerLimit); yMax = Math.Max(yMax, lowerLimit); }
            if (yMin == double.MaxValue || yMax == double.MinValue || Math.Abs(yMax - yMin) < 0.001)
            {
                yMin = 0;
                yMax = 100;
            }
            double pad = (yMax - yMin) * 0.1;
            yMin -= pad;
            yMax += pad;

            int count = records.Count;
            double MapX(int i)
            {
                if (count == 1) return plotLeft + plotWidth / 2;
                return plotLeft + plotWidth * i / (count - 1);
            }
            double MapY(double v)
            {
                return plotBottom - plotHeight * (v - yMin) / (yMax - yMin);
            }

            // 横向网格 + Y 轴刻度
            const int gridCount = 5;
            for (int g = 0; g <= gridCount; g++)
            {
                double y = plotTop + plotHeight * g / gridCount;
                double value = yMax - (yMax - yMin) * g / gridCount;

                ChartCanvas.Children.Add(new Line
                {
                    X1 = plotLeft, Y1 = y, X2 = plotRight, Y2 = y,
                    Stroke = Brushes.LightGray, StrokeThickness = 0.5
                });

                var label = new TextBlock
                {
                    Text = value.ToString("F1", CultureInfo.InvariantCulture),
                    FontSize = 9,
                    Foreground = Brushes.Gray
                };
                Canvas.SetLeft(label, plotLeft - 50);
                Canvas.SetTop(label, y - 7);
                ChartCanvas.Children.Add(label);
            }

            // 纵向网格 + X 轴时间刻度（最多 8 个）
            int xTickCount = Math.Min(8, count);
            for (int g = 0; g < xTickCount; g++)
            {
                int idx = xTickCount == 1 ? 0 : (int)Math.Round((double)g * (count - 1) / (xTickCount - 1));
                double x = MapX(idx);

                ChartCanvas.Children.Add(new Line
                {
                    X1 = x, Y1 = plotTop, X2 = x, Y2 = plotBottom,
                    Stroke = Brushes.LightGray, StrokeThickness = 0.3
                });

                var label = new TextBlock
                {
                    Text = records[idx].RecordTime.ToString("HH:mm:ss"),
                    FontSize = 10,
                    FontWeight = FontWeights.Medium,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)),
                    RenderTransform = new RotateTransform(45)
                };
                Canvas.SetLeft(label, x - 16);
                Canvas.SetTop(label, plotBottom + 6);
                ChartCanvas.Children.Add(label);
            }

            // 坐标轴
            ChartCanvas.Children.Add(new Line
            {
                X1 = plotLeft, Y1 = plotBottom, X2 = plotRight, Y2 = plotBottom,
                Stroke = Brushes.DimGray, StrokeThickness = 1
            });
            ChartCanvas.Children.Add(new Line
            {
                X1 = plotLeft, Y1 = plotTop, X2 = plotLeft, Y2 = plotBottom,
                Stroke = Brushes.DimGray, StrokeThickness = 1
            });

            // 温度上下限参考线
            DrawLimitLine(upperLimit, MapY, plotLeft, plotRight, "#FFE53935",
                LanguageManager.Instance["Heating_UpperLimit"]);
            DrawLimitLine(lowerLimit, MapY, plotLeft, plotRight, "#FF1E88E5",
                LanguageManager.Instance["Heating_LowerLimit"]);

            // 曲线
            for (int s = 0; s < series.Count; s++)
            {
                Color color = (Color)ColorConverter.ConvertFromString(s == 0 ? "#FF000000" : CurveColors[s - 1]);
                var points = new PointCollection();
                for (int i = 0; i < count; i++)
                {
                    points.Add(new Point(MapX(i), MapY(series[s].Value(records[i]))));
                }

                ChartCanvas.Children.Add(new Polyline
                {
                    Points = points,
                    Stroke = new SolidColorBrush(color),
                    StrokeThickness = s == 0 ? 2.2 : 1.1,
                    StrokeDashArray = s == 0 ? new DoubleCollection(new[] { 4.0, 2.0 }) : null
                });

                // 最新点画圆点，便于实时跟踪
                var dot = new Ellipse
                {
                    Width = 5,
                    Height = 5,
                    Fill = new SolidColorBrush(color)
                };
                Canvas.SetLeft(dot, points[count - 1].X - 2.5);
                Canvas.SetTop(dot, points[count - 1].Y - 2.5);
                ChartCanvas.Children.Add(dot);
            }

            // 图例（顶部横排）
            double legendX = plotLeft;
            const double legendY = 12;
            for (int s = 0; s < series.Count; s++)
            {
                Color color = (Color)ColorConverter.ConvertFromString(s == 0 ? "#FF000000" : CurveColors[s - 1]);

                ChartCanvas.Children.Add(new Line
                {
                    X1 = legendX, Y1 = legendY + 7, X2 = legendX + 16, Y2 = legendY + 7,
                    Stroke = new SolidColorBrush(color),
                    StrokeThickness = s == 0 ? 2.2 : 1.2,
                    StrokeDashArray = s == 0 ? new DoubleCollection(new[] { 3.0, 1.5 }) : null
                });

                var legendText = new TextBlock
                {
                    Text = series[s].Key,
                    FontSize = 9,
                    Foreground = Brushes.Black
                };
                Canvas.SetLeft(legendText, legendX + 18);
                Canvas.SetTop(legendText, legendY);
                legendText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                ChartCanvas.Children.Add(legendText);

                legendX += 18 + legendText.DesiredSize.Width + 8;
            }

            // 单位标注
            var unit = new TextBlock
            {
                Text = LanguageManager.Instance["Heating_AxisUnit"],
                FontSize = 10,
                Foreground = Brushes.DimGray
            };
            Canvas.SetLeft(unit, plotLeft);
            Canvas.SetTop(unit, plotBottom + 26);
            ChartCanvas.Children.Add(unit);
        }

        private void DrawLimitLine(double limit, Func<double, double> mapY,
            double plotLeft, double plotRight, string colorHex, string label)
        {
            if (limit <= 0) return;
            Color color = (Color)ColorConverter.ConvertFromString(colorHex);
            double y = mapY(limit);
            ChartCanvas.Children.Add(new Line
            {
                X1 = plotLeft, Y1 = y, X2 = plotRight, Y2 = y,
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection(new[] { 6.0, 3.0 })
            });

            var text = new TextBlock
            {
                Text = $"{label}{limit:F1}",
                FontSize = 9,
                Foreground = new SolidColorBrush(color)
            };
            Canvas.SetLeft(text, plotRight - 60);
            Canvas.SetTop(text, y - 16);
            ChartCanvas.Children.Add(text);
        }

        private void DrawText(string text, double left, double top, Brush brush, double fontSize)
        {
            var tb = new TextBlock
            {
                Text = text,
                Foreground = brush,
                FontSize = fontSize
            };
            Canvas.SetLeft(tb, left);
            Canvas.SetTop(tb, top);
            ChartCanvas.Children.Add(tb);
        }
    }
}
