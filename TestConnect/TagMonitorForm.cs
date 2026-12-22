using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using MPS.Tool;

namespace TestComm
{
    public partial class TagMonitorForm : Form
    {
        private Tag _tag;
        private Group _group;
        private TagValueHistory _history;
        private TagValueLogger _logger;
        private Timer _updateTimer;
        private bool _isMonitoring;
        private DateTime _startTime;

        // 采样间隔（毫秒）- 最快采样
        private const int SAMPLE_INTERVAL = 100;

        // 图表显示的最大点数（用于性能优化）
        private const int MAX_DISPLAY_POINTS = 1000;

        public TagMonitorForm(Tag tag, Group group)
        {
            InitializeComponent();
            _tag = tag;
            _group = group;
            _startTime = DateTime.Now;

            // 初始化历史数据管理器
            _history = new TagValueHistory(tag);

            // 初始化日志记录器
            _logger = new TagValueLogger(tag.TagName);
            _logger.Enabled = true;

            // 设置窗体标题
            this.Text = $"Tag 监控 - {tag.TagName} [{tag.DataType}]";

            // 初始化 Chart
            InitializeChart();

            // 初始化 Timer
            _updateTimer = new Timer();
            _updateTimer.Interval = SAMPLE_INTERVAL;
            _updateTimer.Tick += UpdateTimer_Tick;

            // 加载现有历史数据（如果有）
            LoadExistingHistory();

            // 开始监控
            StartMonitoring();
        }

        /// <summary>
        /// 初始化图表
        /// </summary>
        private void InitializeChart()
        {
            // 清除默认的 Series
            chart1.Series.Clear();

            // 创建新的 Series
            Series series = new Series("TagValue");
            series.ChartType = SeriesChartType.Line;
            series.Color = Color.Blue;
            series.BorderWidth = 2;
            series.XValueType = ChartValueType.DateTime;
            series.YValueType = ChartValueType.Double;
            series.IsXValueIndexed = false;

            chart1.Series.Add(series);

            // 配置 ChartArea
            ChartArea area = chart1.ChartAreas[0];
            area.AxisX.LabelStyle.Format = "HH:mm:ss";
            area.AxisX.Title = "时间";
            area.AxisX.TitleFont = new Font("微软雅黑", 10);
            area.AxisX.LabelStyle.Font = new Font("微软雅黑", 8);
            area.AxisX.IntervalType = DateTimeIntervalType.Seconds;
            area.AxisX.Interval = 5;
            area.AxisX.MajorGrid.LineColor = Color.LightGray;
            area.AxisX.MajorGrid.LineDashStyle = ChartDashStyle.Dash;

            area.AxisY.Title = "数值";
            area.AxisY.TitleFont = new Font("微软雅黑", 10);
            area.AxisY.LabelStyle.Font = new Font("微软雅黑", 8);
            area.AxisY.MajorGrid.LineColor = Color.LightGray;
            area.AxisY.MajorGrid.LineDashStyle = ChartDashStyle.Dash;

            // 根据数据类型设置 Y 轴范围
            SetYAxisRange();

            // 配置图例
            chart1.Legends[0].Font = new Font("微软雅黑", 10);

            // 配置标题
            chart1.Titles.Clear();
            Title title = new Title($"{_tag.TagName} - 实时曲线");
            title.Font = new Font("微软雅黑", 12, FontStyle.Bold);
            chart1.Titles.Add(title);
        }

        /// <summary>
        /// 根据数据类型设置 Y 轴范围
        /// </summary>
        private void SetYAxisRange()
        {
            ChartArea area = chart1.ChartAreas[0];

            switch (_tag.DataType)
            {
                case DataType.BIT:
                    area.AxisY.Minimum = -0.5;
                    area.AxisY.Maximum = 1.5;
                    area.AxisY.Interval = 1;
                    break;
                case DataType.BYTE:
                    area.AxisY.Minimum = 0;
                    area.AxisY.Maximum = 255;
                    break;
                case DataType.UINT:
                    area.AxisY.Minimum = 0;
                    area.AxisY.Maximum = 65535;
                    break;
                case DataType.INT:
                    area.AxisY.Minimum = -32768;
                    area.AxisY.Maximum = 32767;
                    break;
                case DataType.DINT:
                case DataType.UDINT:
                    area.AxisY.Minimum = double.NaN;
                    area.AxisY.Maximum = double.NaN;
                    area.AxisY.Interval = double.NaN;
                    break;
                case DataType.REAL:
                case DataType.LREAL:
                    area.AxisY.Minimum = double.NaN;
                    area.AxisY.Maximum = double.NaN;
                    area.AxisY.Interval = double.NaN;
                    break;
            }
        }

        /// <summary>
        /// 加载现有的历史数据
        /// </summary>
        private void LoadExistingHistory()
        {
            try
            {
                // 从日志文件加载今天的数据
                var files = TagValueLogger.GetLogFiles(_tag.TagName);
                if (files.Count > 0)
                {
                    // 加载最新的文件
                    string latestFile = files[files.Count - 1];
                    var points = TagValueLogger.LoadFromFile(latestFile, _tag.DataType);

                    foreach (var point in points)
                    {
                        _history.AddPoint(point.Timestamp, point.OriginalValue);
                    }

                    // 显示到图表
                    UpdateChartDisplay();

                    lblStatus.Text = $"已加载 {points.Count} 条历史数据";
                }
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"加载历史数据失败: {ex.Message}";
            }
        }

        /// <summary>
        /// 开始监控
        /// </summary>
        private void StartMonitoring()
        {
            _isMonitoring = true;
            _updateTimer.Start();
            btnStartStop.Text = "停止";
            btnStartStop.BackColor = Color.LightCoral;
            lblStatus.Text = "监控中...";
        }

        /// <summary>
        /// 停止监控
        /// </summary>
        private void StopMonitoring()
        {
            _isMonitoring = false;
            _updateTimer.Stop();
            btnStartStop.Text = "开始";
            btnStartStop.BackColor = Color.LightGreen;
            lblStatus.Text = "已停止";
        }

        /// <summary>
        /// Timer 事件处理 - 采集数据
        /// </summary>
        private void UpdateTimer_Tick(object sender, EventArgs e)
        {
            if (!_isMonitoring || _tag == null) return;

            try
            {
                // 获取当前值
                if (_tag.Result.Available && _tag.Result.Value != null)
                {
                    DateTime timestamp = DateTime.Now;
                    object value = _tag.Result.Value;

                    // 添加到历史记录
                    _history.AddPoint(timestamp, value);

                    // 写入日志
                    _logger.WritePoint(timestamp, value, _tag.DataType);

                    // 更新显示
                    UpdateChartDisplay();
                    UpdateStatusDisplay(timestamp, value);
                }
            }
            catch (Exception ex)
            {
                lblStatus.Text = $"采集错误: {ex.Message}";
            }
        }

        /// <summary>
        /// 更新图表显示
        /// </summary>
        private void UpdateChartDisplay()
        {
            if (_history.Count == 0) return;

            Series series = chart1.Series["TagValue"];
            series.Points.Clear();

            // 如果数据点太多，只显示最近的一部分
            int startIndex = 0;
            if (_history.Count > MAX_DISPLAY_POINTS)
            {
                startIndex = _history.Count - MAX_DISPLAY_POINTS;
            }

            for (int i = startIndex; i < _history.Count; i++)
            {
                var point = _history.History[i];
                series.Points.AddXY(point.Timestamp, point.Value);
            }

            // 自动调整 X 轴显示范围（显示最近2分钟）
            DateTime now = DateTime.Now;
            DateTime minTime = now.AddMinutes(-2);
            chart1.ChartAreas[0].AxisX.Minimum = minTime.ToOADate();
            chart1.ChartAreas[0].AxisX.Maximum = now.ToOADate();

            // 自动调整 Y 轴（如果不是固定范围的类型）
            if (_tag.DataType == DataType.DINT || _tag.DataType == DataType.UDINT ||
                _tag.DataType == DataType.REAL || _tag.DataType == DataType.LREAL)
            {
                chart1.ChartAreas[0].RecalculateAxesScale();
            }

            // 刷新图表
            chart1.ChartAreas[0].RecalculateAxesScale();
        }

        /// <summary>
        /// 更新状态显示
        /// </summary>
        private void UpdateStatusDisplay(DateTime timestamp, object value)
        {
            lblCurrentValue.Text = $"当前值: {value}";
            lblDataType.Text = $"数据类型: {_tag.DataType}";
            lblTotalPoints.Text = $"数据点数: {_history.Count}";
            lblDuration.Text = $"监控时长: {DateTime.Now - _startTime:hh\\:mm\\:ss}";
            lblLastUpdate.Text = $"最后更新: {timestamp:HH:mm:ss.fff}";
        }

        /// <summary>
        /// 开始/停止按钮点击事件
        /// </summary>
        private void btnStartStop_Click(object sender, EventArgs e)
        {
            if (_isMonitoring)
            {
                StopMonitoring();
            }
            else
            {
                StartMonitoring();
            }
        }

        /// <summary>
        /// 清除数据按钮点击事件
        /// </summary>
        private void btnClear_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("确定要清除所有历史数据吗？", "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _history.Clear();
                chart1.Series["TagValue"].Points.Clear();
                lblStatus.Text = "数据已清除";
            }
        }

        /// <summary>
        /// 保存数据按钮点击事件
        /// </summary>
        private void btnSave_Click(object sender, EventArgs e)
        {
            SaveFileDialog dialog = new SaveFileDialog();
            dialog.Filter = "CSV 文件|*.csv|所有文件|*.*";
            dialog.FileName = $"{_tag.TagName}_{DateTime.Now:yyyyMMdd_HHmmss}.csv";

            if (dialog.ShowDialog() == DialogResult.OK)
            {
                try
                {
                    _logger.WritePoints(_history.History, _tag.DataType);
                    MessageBox.Show("数据已保存！", "成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"保存失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        /// <summary>
        /// 窗体关闭事件
        /// </summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopMonitoring();
            _logger?.Dispose();
            _updateTimer?.Dispose();
            base.OnFormClosing(e);
        }
    }
}
