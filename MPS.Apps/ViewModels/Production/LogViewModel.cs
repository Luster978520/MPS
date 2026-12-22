using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Prism.Commands;
using Prism.Mvvm;
using Prism.Regions;
using MPS.Common;
using System.Windows.Input;
using MPS.Common.Models;
using MPS.BusinessCore;
using Prism.Services.Dialogs;
using System.Linq.Expressions;
using MPS.Common.AuthService.Services;
using System.Windows;
using System.Windows.Threading;
using LiveCharts;
using LiveCharts.Wpf;

namespace MPS.Apps.ViewModels
{
    public class LogViewModel : BindableBase, IRegionMemberLifetime, INavigationAware
    {
        private readonly IDialogService _dialogService;
        #region 属性
        private bool _isUpdatePending = false;
        /// <summary>产能统计待刷新标志：业务线程只置位，UI 线程的 _refreshTimer 消费。</summary>
        private volatile bool _isCapacityRefreshPending = false;
        private bool _isRefreshEnabled = true;
        private DispatcherTimer _refreshTimer;
        private DispatcherTimer _refreshThrottleTimer;
        /// <summary>刷新按钮是否可用（点击后 2 秒内置灰，防止频繁点击）。</summary>
        public bool IsRefreshEnabled
        {
            get { return _isRefreshEnabled; }
            set { SetProperty(ref _isRefreshEnabled, value); }
        }
        private ObservableCollection<MenuItem> _menuItems;
        public ObservableCollection<MenuItem> MenuItems
        {
            get { return _menuItems; }
            set { SetProperty(ref _menuItems, value); }
        }

        private MenuItem _selectedMenuItem;
        public MenuItem SelectedMenuItem
        {
            get { return _selectedMenuItem; }
            set
            {
                if (SetProperty(ref _selectedMenuItem, value) && value != null)
                {
                    LoadLogs();
                }
            }
        }

        private LogType _selectedLogType = LogType.All;
        public LogType SelectedLogType
        {
            get { return _selectedLogType; }
            set
            {
                if (SetProperty(ref _selectedLogType, value))
                {
                    LoadLogs();
                }
            }
        }

        public List<LogType> LogTypes { get; } = new List<LogType> { LogType.All, LogType.Run, LogType.Mes, LogType.Error };
        /// <summary>类型下拉的本地化显示文本（与 LogTypes 一一对应，供 XAML 用 Converter 或直接绑定）。</summary>
        public List<string> LogTypeNames
        {
            get
            {
                var lm = LanguageManager.Instance;
                return new List<string>
                {
                    lm["Log_All"],
                    lm["Log_Run"],
                    lm["Log_Mes"],
                    lm["Log_Error"],
                };
            }
        }

        private int _selectedLogTypeIndex;
        /// <summary>类型下拉选中索引（0=全部,1=运行,2=MES,3=错误），与 LogTypes 对应。</summary>
        public int SelectedLogTypeIndex
        {
            get { return _selectedLogTypeIndex; }
            set
            {
                if (SetProperty(ref _selectedLogTypeIndex, value))
                {
                    int idx = Math.Max(0, Math.Min(value, LogTypes.Count - 1));
                    SelectedLogType = LogTypes[idx];
                }
            }
        }

        private ObservableCollection<LogModel> _allLogs;
        public ObservableCollection<LogModel> AllLogs
        {
            get { return _allLogs; }
            set { SetProperty(ref _allLogs, value); }
        }

        private ObservableCollection<LogModel> _filteredLogs;
        public ObservableCollection<LogModel> FilteredLogs
        {
            get { return _filteredLogs; }
            set { SetProperty(ref _filteredLogs, value); }
        }

        #endregion

        #region 实时上传数据面板

        private bool _isUploadPanelExpanded = false;
        public bool IsUploadPanelExpanded
        {
            get { return _isUploadPanelExpanded; }
            set
            {
                if (SetProperty(ref _isUploadPanelExpanded, value))
                {
                    RaisePropertyChanged(nameof(UploadPanelIcon));
                    RaisePropertyChanged(nameof(UploadPanelWidth));
                }
            }
        }

        /// <summary>折叠按钮图标（ChevronLeft=收起时显示，ChevronRight=展开时显示）</summary>
        public string UploadPanelIcon => _isUploadPanelExpanded ? "ChevronRight" : "ChevronLeft";

        /// <summary>面板展示宽度（展开时 820，收起时 0）</summary>
        public double UploadPanelWidth => _isUploadPanelExpanded ? 820 : 0;

        private DelegateCommand _toggleUploadPanelCommand;
        public DelegateCommand ToggleUploadPanelCommand =>
            _toggleUploadPanelCommand ?? (_toggleUploadPanelCommand = new DelegateCommand(() =>
            {
                IsUploadPanelExpanded = !IsUploadPanelExpanded;
                if (IsUploadPanelExpanded)
                {
                    LoadUploadData();
                    LoadCapacityStations();
                    // 等布局完成后再加载图表，避免 LiveCharts 在 Collapsed→Visible 过渡中标签丢失
                    System.Windows.Application.Current?.Dispatcher?.BeginInvoke(
                        new Action(LoadCapacityStats),
                        System.Windows.Threading.DispatcherPriority.Background);
                }
            }));

        private ObservableCollection<UploadRow> _uploadRows;
        public ObservableCollection<UploadRow> UploadRows
        {
            get { return _uploadRows; }
            set { SetProperty(ref _uploadRows, value); }
        }

        private ObservableCollection<SfcFilterItem> _sfcFilterOptions = new ObservableCollection<SfcFilterItem>();
        /// <summary>标题栏 SFC 下拉：uploaddata 表最近 5 条记录的 SFC，数据库更新时自动刷新。</summary>
        public ObservableCollection<SfcFilterItem> SfcFilterOptions
        {
            get { return _sfcFilterOptions; }
            set { SetProperty(ref _sfcFilterOptions, value); }
        }

        private SfcFilterItem _selectedSfcFilter;
        private bool _suppressSfcReload;
        public SfcFilterItem SelectedSfcFilter
        {
            get => _selectedSfcFilter;
            set
            {
                if (SetProperty(ref _selectedSfcFilter, value))
                {
                    // 选择变化时按 SFC 刷新上传数据网格（重建下拉时的保留选中除外）
                    if (!_suppressSfcReload)
                        LoadUploadData();
                }
            }
        }

        /// <summary>SFC 下拉项：DisplayName 显示文本，Value 用于过滤。</summary>
        public class SfcFilterItem
        {
            public string Display { get; set; }
            public string Value { get; set; }
        }

        /// <summary>
        /// 实时上传数据行：由 UploadData.jsonb 展开为多行参数明细。
        /// </summary>
        public class UploadRow : BindableBase
        {
            public int Sequence { get; set; }
            public DateTime Time { get; set; }
            public string Sfc { get; set; }
            public string Name { get; set; }
            public string ParamType { get; set; }
            public string Value { get; set; }
            public double? UpperLimit { get; set; }
            public double? LowerLimit { get; set; }
            /// <summary>是否启用上下限校验（存储时来自配置项“是否校验”）</summary>
            public bool IsCheck { get; set; }

            public string UpperText => UpperLimit?.ToString("0.######") ?? "";
            public string LowerText => LowerLimit?.ToString("0.######") ?? "";

            /// <summary>数值是否超出上下限（用于标红，仅当启用了上下限校验时判定）</summary>
            public bool IsOutOfRange
            {
                get
                {
                    if (!IsCheck) return false;
                    if (double.TryParse(Value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double v))
                    {
                        if (UpperLimit.HasValue && v > UpperLimit.Value) return true;
                        if (LowerLimit.HasValue && v < LowerLimit.Value) return true;
                    }
                    return false;
                }
            }
        }

        #endregion

        #region 产能统计

        public class CapacityShiftOption
        {
            public string Key { get; set; }
            public string DisplayName { get; set; }
        }

        private DateTime _capacityDate = DateTime.Today;
        /// <summary>产能统计选择的日期</summary>
        public DateTime CapacityDate
        {
            get { return _capacityDate; }
            set
            {
                if (SetProperty(ref _capacityDate, value))
                    LoadCapacityStats();
            }
        }

        private CapacityShiftOption _selectedCapacityShift;
        public CapacityShiftOption SelectedCapacityShift
        {
            get { return _selectedCapacityShift; }
            set
            {
                if (SetProperty(ref _selectedCapacityShift, value))
                    LoadCapacityStats();
            }
        }

        public List<CapacityShiftOption> CapacityShiftOptions { get; } = new List<CapacityShiftOption>
        {
            new CapacityShiftOption { Key = "Day", DisplayName = "" },
            new CapacityShiftOption { Key = "Night", DisplayName = "" },
        };

        private List<string> _capacityStations;
        /// <summary>产能统计工位下拉：UploadData 表出现过的全部工位，本工位置顶并默认选中。</summary>
        public List<string> CapacityStations
        {
            get { return _capacityStations; }
            set { SetProperty(ref _capacityStations, value); }
        }

        private string _selectedCapacityStation;
        /// <summary>产能统计选中的工位；null（尚未初始化）时回落到本工位。</summary>
        public string SelectedCapacityStation
        {
            get { return _selectedCapacityStation; }
            set
            {
                if (SetProperty(ref _selectedCapacityStation, value))
                    LoadCapacityStats();
            }
        }

        private SeriesCollection _capacitySeries;
        /// <summary>柱状图系列</summary>
        public SeriesCollection CapacitySeries
        {
            get { return _capacitySeries; }
            set { SetProperty(ref _capacitySeries, value); }
        }

        private string[] _capacityLabels;
        /// <summary>柱状图 X 轴时间段标签</summary>
        public string[] CapacityLabels
        {
            get { return _capacityLabels; }
            set { SetProperty(ref _capacityLabels, value); }
        }

        /// <summary>当前工站名（来自配置，用于筛选 UploadData）</summary>
        public string CurrentStationName => MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.StationName ?? "";

        public Func<double, string> CapacityLabelFormatter => value => value.ToString("0");

        /// <summary>加载工位下拉：UploadData 表出现过的全部工位，本工位置顶并默认选中。</summary>
        private void LoadCapacityStations()
        {
            try
            {
                var db = MPS.Common.DbContext.GetInstance();
                var stations = db.Queryable<UploadData>()
                    .Where(x => x.StationName != null && x.StationName != "")
                    .Select(x => x.StationName)
                    .Distinct()
                    .ToList();

                // 本工位置顶（即使本机还没上传过数据也要出现在下拉里），其余按名称排序
                string current = CurrentStationName;
                stations = stations
                    .Where(s => !string.Equals(s, current, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(s => s)
                    .ToList();
                if (!string.IsNullOrWhiteSpace(current))
                    stations.Insert(0, current);

                CapacityStations = stations;

                // 默认选中本工位；再次展开面板刷新列表时保持已选工位不变
                if (SelectedCapacityStation == null && !string.IsNullOrWhiteSpace(current))
                    SelectedCapacityStation = current;   // 触发 LoadCapacityStats
            }
            catch { }
        }

        /// <summary>加载选定日期&班次的每小时产能柱状图</summary>
        private void LoadCapacityStats()
        {
            try
            {
                string station = SelectedCapacityStation ?? CurrentStationName;
                if (string.IsNullOrWhiteSpace(station))
                    return;

                var cfg = MPS.Common.SystemConfigManager.Instance?.Config?.ShiftSettings;
                TimeSpan.TryParse(cfg?.MorningShiftStart, out TimeSpan dayStart);
                TimeSpan.TryParse(cfg?.EveningShiftStart, out TimeSpan nightStart);

                string shiftKey = SelectedCapacityShift?.Key ?? "Day";

                // 班次起止：白班 [date+dayStart, date+nightStart)；夜班 [date+nightStart, date+1+dayStart)
                DateTime shiftStart, shiftEnd;
                if (shiftKey == "Night")
                {
                    shiftStart = CapacityDate.Date + nightStart;
                    shiftEnd = CapacityDate.Date.AddDays(1) + dayStart;
                }
                else
                {
                    shiftStart = CapacityDate.Date + dayStart;
                    shiftEnd = CapacityDate.Date + nightStart;
                }

                var db = MPS.Common.DbContext.GetInstance();
                var raw = db.Queryable<UploadData>()
                    .Where(x => x.StationName == station)
                    .Where(x => x.Time >= shiftStart && x.Time < shiftEnd)
                    .ToList();

                // SFC 去重：每个 SFC 只取本班次内最早的上传时间，归属到对应整小时桶
                var sfcs = raw.Where(x => !string.IsNullOrWhiteSpace(x.SFC))
                              .GroupBy(x => x.SFC.Trim())
                              .Select(g => new { SFC = g.Key, T = g.Min(m => m.Time) });

                // 以班次起点为基准，00:00:00~11:59:59，每分钟归一到小时桶
                int hourCount = 12;
                int[] buckets = new int[hourCount];
                foreach (var s in sfcs)
                {
                    var span = s.T - shiftStart;
                    if (span.TotalMinutes < 0) continue;
                    int idx = (int)(span.TotalMinutes / 60);
                    if (idx >= 0 && idx < hourCount) buckets[idx]++;
                }

                var labels = new string[hourCount];
                var values = new double[hourCount];
                for (int i = 0; i < hourCount; i++)
                {
                    var start = shiftStart.AddHours(i);
                    // 两行显示：上行起始时间，下行结束时间（避免标签过长被省略）
                    labels[i] = start.ToString("HH:mm") + "\n|\n" + start.AddHours(1).ToString("HH:mm");
                    values[i] = buckets[i];
                }

                CapacityLabels = labels;
                var colSeries = new ColumnSeries
                {
                    Title = LanguageManager.Instance["Capacity_Title"],
                    Values = new ChartValues<double>(values),
                    DataLabels = true,
                    LabelPoint = p => p.Y.ToString("0"),
                    MaxColumnWidth = 55
                };

                CapacitySeries = new SeriesCollection
                {
                    colSeries
                };
            }
            catch
            {
                // 产能统计失败不影响其他功能
            }
        }

        #endregion

        #region 命令

        public ICommand RefreshCommand { get; private set; }
        public ICommand OpenLogQueryCommand { get; private set; }
        public ICommand OpenLogFolderCommand { get; private set; }

        public bool KeepAlive => false;

        #endregion

        public LogViewModel(IDialogService dialogService)
        {
            InitializeCommands();
            InitializeMenuItems();
            LoadLogs();
            LoadUploadData();
            InitializeDefaultValues();
            _dialogService = dialogService;
            _onProgressChanged = new Action(OnProgressChanged);
            DbContext.ProgressInfoChange += _onProgressChanged;
            _refreshTimer = new DispatcherTimer();
            _refreshTimer.Interval = TimeSpan.FromMilliseconds(2000);
            _refreshTimer.Tick += RefreshTimer_Tick;
            _refreshTimer.Start();
            // 语言切换时刷新菜单首项（"全部日志/All"）标题
            LanguageManager.Instance.LanguageChanged += OnLanguageChanged;
        }

        private void OnLanguageChanged()
        {
            if (MenuItems != null && MenuItems.Count > 0)
            {
                var all = MenuItems.FirstOrDefault(m => m.IsAllLogs);
                if (all != null)
                    all.Title = LanguageManager.Instance["Log_All"];
            }
            if (CapacityShiftOptions.Count >= 2)
            {
                CapacityShiftOptions[0].DisplayName = LanguageManager.Instance["Capacity_Shift_Day"];
                CapacityShiftOptions[1].DisplayName = LanguageManager.Instance["Capacity_Shift_Night"];
            }
            LoadLogs();
        }

        private void OpenLogFolder()
        {
            string logDir = @"D:\MPSlog";
            if (!string.IsNullOrWhiteSpace(MPS.Common.SystemConfigManager.Instance.Config.LogSettings.RunLogPath))
                logDir = MPS.Common.SystemConfigManager.Instance.Config.LogSettings.RunLogPath;
            try
            {
                if (!System.IO.Directory.Exists(logDir))
                    System.IO.Directory.CreateDirectory(logDir);
                Process.Start(new ProcessStartInfo(logDir) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(string.Format(LanguageManager.Instance["Log_OpenFolderFailed"], ex.Message),
                    LanguageManager.Instance["Log_OpenFolderTitle"],
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private Action _onProgressChanged;
        private void OnProgressChanged()
        {
            _isUpdatePending = true;
            // 本方法由业务线程（PLC 轮询线程池）经 DbContext.ProgressInfoChange 同步回调，
            // 不能直接给 CapacityLabels/CapacitySeries 这类 UI 绑定属性赋值：
            // 跨线程写绑定源会导致 wpf 抛异常，而 LoadCapacityStats 内部把异常全吞了，
            // 表现为图表偶尔静默不刷新。此处只置标志位，由 UI 线程的 _refreshTimer 消费
            // （与 UploadDataViewModel 的 _dataRefreshPending 同一范式）。
            // 附带收益：一次业务会写多条日志、触发多次本回调，合并后 2 秒内只查一次库。
            if (_isUploadPanelExpanded)
                _isCapacityRefreshPending = true;
        }

        private void RefreshTimer_Tick(object sender, EventArgs e)
        {
            // 应用关闭过程中不再刷新：避免退出期与窗口销毁流程交错
            if (MPS.Apps.App.IsShuttingDown || MPS.Apps.App.ConfirmedExit)
            {
                _refreshTimer?.Stop();
                return;
            }
            // 产能统计刷新：仅在面板展开时消费标志位（跑在 UI 线程，可安全写绑定属性）
            if (_isCapacityRefreshPending)
            {
                _isCapacityRefreshPending = false;
                if (_isUploadPanelExpanded)
                    LoadCapacityStats();
            }
            LoadUploadData();
            if (_isUpdatePending)
            {
                _isUpdatePending = false;
                LoadLogs();
            }
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;
        public void OnNavigatedTo(NavigationContext navigationContext) { }
        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            // 离开页面时退订事件并停止定时器，避免 KeepAlive=false 重建导致的泄漏
            if (_onProgressChanged != null)
                DbContext.ProgressInfoChange -= _onProgressChanged;
            // 语言切换事件必须退订：LanguageManager 是长生命周期单例，
            // 不退订会让每次进入日志页新建的 ViewModel 被永久持有（内存与 GC 压力随切换次数增长）。
            LanguageManager.Instance.LanguageChanged -= OnLanguageChanged;
            // AppManager 就绪通知同样必须退订，否则后台初始化完成时会把已离开的页面重新拉回
            AppManager.Ready -= OnAppManagerReady;
            if (_refreshTimer != null)
            {
                _refreshTimer.Tick -= RefreshTimer_Tick;
                _refreshTimer.Stop();
            }
            // 节流 Timer 只订阅一次（有 null 判断），但离开页面必须停：
            // 它是 UI 线程上的 DispatcherTimer，不停会持续持有本 ViewModel，导致无法回收。
            // 同时把刷新按钮恢复可用：若恰好在 2 秒冷却期内离开，Timer 被停后无人再置回 true，
            // 重回页面时按钮会永久置灰。
            if (_refreshThrottleTimer != null)
            {
                _refreshThrottleTimer.Stop();
            }
            IsRefreshEnabled = true;
            // 释放大型数据集合，让 GC 快速回收
            AllLogs = null;
            FilteredLogs = null;
            UploadRows = null;
        }

        private void InitializeCommands()
        {
            OpenLogQueryCommand = new DelegateCommand(OpenLogQuery);
            RefreshCommand = new DelegateCommand(RefreshLogs);
            OpenLogFolderCommand = new DelegateCommand(OpenLogFolder);
        }

        private void InitializeMenuItems()
        {
            MenuItems = new ObservableCollection<MenuItem>
            {
                new MenuItem { Title = LanguageManager.Instance["Log_All"], Icon = "ViewList", IsAllLogs = true },
            };
            // 不用阻塞版 GetInstance：首次初始化（约 1.6 秒）若尚未完成，会卡住 UI。
            // 拿不到就先只显示「全部日志」，等 AppManager 就绪后由 OnAppManagerReady 补上台位菜单。
            AppManager appManager = AppManager.TryGetInstance();
            if (appManager == null)
            {
                AppManager.Ready -= OnAppManagerReady;
                AppManager.Ready += OnAppManagerReady;
            }
            else
            {
                AppendGroupMenuItems(appManager);
            }
            SelectedMenuItem = MenuItems.FirstOrDefault();
        }

        /// <summary>把已配置的工位（PLC 分组）追加为日志筛选菜单项。</summary>
        private void AppendGroupMenuItems(AppManager appManager)
        {
            if (appManager?.business?.BusinessDic?.PlcGroups == null) return;
            foreach (var item in appManager.business.BusinessDic.PlcGroups)
            {
                if (MenuItems.Any(m => !m.IsAllLogs && m.Title == item.GroupName)) continue;   // 幂等
                MenuItems.Add(new MenuItem { Title = item.GroupName, Icon = "API" });
            }
        }

        /// <summary>AppManager 后台初始化完成（在后台线程触发）：切回 UI 线程补菜单并退订。</summary>
        private void OnAppManagerReady()
        {
            AppManager.Ready -= OnAppManagerReady;
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null) return;
            try
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    var appManager = AppManager.TryGetInstance();
                    if (appManager == null) return;
                    AppendGroupMenuItems(appManager);
                }));
            }
            catch { }
        }

        private void InitializeDefaultValues()
        {
            CapacityDate = DateTime.Today;
            CapacityShiftOptions[0].DisplayName = LanguageManager.Instance["Capacity_Shift_Day"];
            CapacityShiftOptions[1].DisplayName = LanguageManager.Instance["Capacity_Shift_Night"];
            SelectedCapacityShift = CapacityShiftOptions[0];
        }

        private void LoadLogs()
        {
            string interfaceName = null;
            if (SelectedMenuItem != null && !SelectedMenuItem.IsAllLogs)
                interfaceName = SelectedMenuItem.Title;

            // 界面只需要 200 条，去重后仍在缓存中取足够数量
            var logs = LocalLogReader.ReadLogs(SelectedLogType, interfaceName, 200);
            // 复用 ObservableCollection，避免每2秒重建导致 Gen2/LoH 大对象碎片、工作集不回落
            if (AllLogs == null)
                AllLogs = new ObservableCollection<LogModel>(logs);
            else
            {
                AllLogs.Clear();
                foreach (var l in logs) AllLogs.Add(l);
            }
            FilteredLogs = AllLogs;
        }

        private void LoadUploadData()
        {
            try
            {
                var db = MPS.Common.DbContext.GetInstance();

                // 标题栏 SFC 下拉：最近 5 个不同 SFC（数据库更新时随 LoadUploadData 自动刷新）
                var recentSfcs = db.Queryable<UploadData>()
                    .OrderByDescending(x => x.ID)
                    .Take(50)
                    .ToList()
                    .Select(x => x.SFC)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct()
                    .Take(5)
                    .ToList();
                RefreshSfcFilterOptions(recentSfcs);

                // 默认行为：界面显示谁的值，ComboBox 就选中谁。
                // 初始未选择时，自动选中最近一条记录所属的 SFC，网格随之显示该 SFC 的数据。
                if (string.IsNullOrWhiteSpace(SelectedSfcFilter?.Value) && recentSfcs.Count > 0)
                {
                    _suppressSfcReload = true;
                    SelectedSfcFilter = new SfcFilterItem { Display = recentSfcs[0], Value = recentSfcs[0] };
                    _suppressSfcReload = false;
                }

                // 上传数据网格：按选中 SFC 过滤（正常情况下始终只有一个 SFC）
                string selectedSfc = SelectedSfcFilter?.Value;
                var latest = string.IsNullOrWhiteSpace(selectedSfc)
                    ? new List<UploadData>()
                    : db.Queryable<UploadData>().Where(x => x.SFC == selectedSfc)
                          .OrderByDescending(x => x.ID).Take(30).ToList();

                System.Diagnostics.Debug.WriteLine($"[LoadUploadData] recentSfcs={recentSfcs.Count}, latest rows={latest.Count}");

                var rows = new List<UploadRow>();
                int seq = 1;
                foreach (var up in latest)
                {
                    var items = up.GetParameters();
                    System.Diagnostics.Debug.WriteLine($"[LoadUploadData] row id={up.ID}, sfc={up.SFC}, UploadDataValue=[{up.UploadDataValue}], params={items.Count}");
                    foreach (var item in items)
                    {
                        rows.Add(new UploadRow
                        {
                            Sequence = seq++,
                            Time = up.Time,
                            Sfc = up.SFC,
                            Name = item.name,
                            ParamType = item.TypeDisplay,
                            Value = item.value,
                            UpperLimit = item.upperLimit,
                            LowerLimit = item.lowerLimit,
                            IsCheck = item.isCheck
                        });
                    }
                }

                if (UploadRows == null)
                    UploadRows = new ObservableCollection<UploadRow>(rows);
                else
                {
                    UploadRows.Clear();
                    foreach (var r in rows) UploadRows.Add(r);
                }
            }
            catch (Exception ex)
            {
                // 加载上传数据失败不影响其他功能
            }
        }

        /// <summary>
        /// 刷新标题栏 SFC 下拉选项，并尽量保留当前选中项（按 Value 匹配）。
        /// 重建集合时旧选中对象引用会失效导致下拉自动清空，这里在重建后把选中项恢复。
        /// </summary>
        private void RefreshSfcFilterOptions(List<string> sfcs)
        {
            var newItems = sfcs.Select(s => new SfcFilterItem { Display = s, Value = s }).ToList();

            // 选项集合完全一致则跳过重建（避免无谓重建导致下拉闪烁）
            if (SfcFilterOptions != null
                && newItems.Count == SfcFilterOptions.Count
                && !newItems.Where((n, i) => n.Value != SfcFilterOptions[i].Value).Any())
            {
                return;
            }

            if (SfcFilterOptions == null)
                SfcFilterOptions = new ObservableCollection<SfcFilterItem>();
            SfcFilterOptions.Clear();
            foreach (var it in newItems) SfcFilterOptions.Add(it);

            // 保留选中：重建后把选中值映射回新对象
            string keep = _selectedSfcFilter?.Value;
            if (!string.IsNullOrWhiteSpace(keep))
            {
                var match = newItems.FirstOrDefault(n => n.Value == keep);
                _suppressSfcReload = true;
                SelectedSfcFilter = match; // null 表示该 SFC 已不在最近列表 → 视为清空
                _suppressSfcReload = false;
            }
            else
            {
                _suppressSfcReload = true;
                SelectedSfcFilter = null;
                _suppressSfcReload = false;
            }
        }

        private void RefreshLogs()
        {
            // 限频：点击后 2 秒内置灰，防止频繁点击刷新造成磁盘 IO 压力
            if (!IsRefreshEnabled) return;
            IsRefreshEnabled = false;
            LoadLogs();

            if (_refreshThrottleTimer == null)
            {
                _refreshThrottleTimer = new DispatcherTimer();
                _refreshThrottleTimer.Interval = TimeSpan.FromMilliseconds(2000);
                _refreshThrottleTimer.Tick += (s, e) =>
                {
                    _refreshThrottleTimer.Stop();
                    IsRefreshEnabled = true;
                };
            }
            _refreshThrottleTimer.Start();
        }

        private void OpenLogQuery()
        {
            _dialogService.ShowDialog("LogQueryDialog", null, null);
        }

    }
}
