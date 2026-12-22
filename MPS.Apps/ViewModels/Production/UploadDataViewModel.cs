using CatlMesBase;
using Prism.Commands;
using Prism.Mvvm;
using Prism.Regions;
using Prism.Services.Dialogs;
using MPS.BusinessCore;
using MPS.Common;
using MPS.Common.AuthService.Model;
using MPS.Common.AuthService.Services;
using MPS.Common.Models;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Configuration;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Markup.Localizer;
using System.Xml.Linq;

namespace MPS.Apps.ViewModels
{
    public class UploadDataViewModel : PermissionAwareViewModelBase
    {
        protected string StationName = MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.StationName ?? "";

        private readonly IDialogService _dialogService;
        private MesInterfaceManager business = MesInterfaceManager.Instance;
        private string _dbname = "UploadData";
        private string Dbname
        {
            get => _dbname;
            set
            {
                if (_dbname == value) return;
                _dbname = value;
                RaisePropertyChanged(nameof(CurrentModeText));
                RaisePropertyChanged(nameof(IsLocalMode));
                RaisePropertyChanged(nameof(IsUploadMode));
                // 切换查询模式 = 换表：工位下拉清空后从新表加载，并重置默认为本工位
                LoadStationOptions();
            }
        }

        /// <summary>当前为本地数据查询模式（本地数据不显示接口、数据组两列）。</summary>
        public bool IsLocalMode => (Dbname ?? "").Equals("LocalData", System.StringComparison.OrdinalIgnoreCase);

        /// <summary>当前为上传数据查询模式（显示接口、数据组两列）。</summary>
        public bool IsUploadMode => !IsLocalMode;

        /// <summary>
        /// 当前查询模式指示文本：本地查询显示「本地数据」，上传查询显示「上传MES数据」。
        /// </summary>
        public string CurrentModeText
        {
            get
            {
                if ((Dbname ?? "").Equals("LocalData", System.StringComparison.OrdinalIgnoreCase))
                    return LanguageManager.Instance["Data_LocalModeText"] ?? "本地数据";
                return LanguageManager.Instance["Data_UploadModeText"] ?? "上传MES数据";
            }
        }
        #region 属性
        private List<string> _stationOptions;
        /// <summary>工位下拉：当前查询模式对应表（UploadData/LocalData）的全部工位，本工位置顶。</summary>
        public List<string> StationOptions
        {
            get { return _stationOptions; }
            set { SetProperty(ref _stationOptions, value); }
        }

        private string _selectedStation;
        /// <summary>当前查询的工位；null（尚未初始化）时回落到本工位。变更即重新查询。</summary>
        public string SelectedStation
        {
            get { return _selectedStation; }
            set { if (SetProperty(ref _selectedStation, value)) LoadDatas(); }
        }

        private string _sfc;
        public string SFC
        {
            get { return _sfc; }
            set { SetProperty(ref _sfc, value); }
        }

        private DateTime? _startDate = DateTime.Now.Date;
        public DateTime? StartDate
        {
            get { return _startDate; }
            set { SetProperty(ref _startDate, value); }
        }

        private DateTime? _startTime;
        public DateTime? StartTime
        {
            get { return _startTime; }
            set { SetProperty(ref _startTime, value); }
        }

        private DateTime? _endDate = DateTime.Now.Date.AddDays(1);
        public DateTime? EndDate
        {
            get { return _endDate; }
            set { SetProperty(ref _endDate, value); }
        }

        private DateTime? _endTime;
        public DateTime? EndTime
        {
            get { return _endTime; }
            set { SetProperty(ref _endTime, value); }
        }

        private List<UploadData> _datas;
        public List<UploadData> Datas
        {
            get { return _datas; }
            set { SetProperty(ref _datas, value); }
        }

        private List<UploadData> _selectDatas;
        public List<UploadData> SelectDatas
        {
            get { return _selectDatas; }
            set { SetProperty(ref _selectDatas, value); }
        }

        private UploadData _selectedData;
        public UploadData SelectedData
        {
            get { return _selectedData; }
            set
            {
                if (SetProperty(ref _selectedData, value))
                    RaisePropertyChanged(nameof(CanReupload));
            }
        }

        private int _pageSize =24;

        private int _currentPage = 1;
        public int CurrentPage
        {
            get => _currentPage;
            set => SetProperty(ref _currentPage, value);
        }

        private int _totalPages;
        public int TotalPages
        {
            get => _totalPages;
            set => SetProperty(ref _totalPages, value);
        }
        #endregion

        #region 命令


        public ICommand LocalRefreshCommand { get; private set; }
        public ICommand RefreshCommand { get; private set; }
        public DelegateCommand<UploadData> UploadCommand { get; private set; }
        public DelegateCommand ExportCommand { get; private set; }

        private DelegateCommand _firstPageCommand;
        public DelegateCommand FirstPageCommand
        {
            get
            {
                if (_firstPageCommand == null)
                {
                    _firstPageCommand = new DelegateCommand(() =>
                    {
                        if (CurrentPage != 1)
                        {
                            CurrentPage = 1;
                            LoadDatas();
                        }
                    });
                }
                return _firstPageCommand;
            }
        }

        private DelegateCommand _prevPageCommand;
        public DelegateCommand PrevPageCommand
        {
            get
            {
                if (_prevPageCommand == null)
                {
                    _prevPageCommand = new DelegateCommand(() =>
                    {
                        if (CurrentPage > 1)
                        {
                            CurrentPage--;
                            LoadDatas();
                        }
                    });
                }
                return _prevPageCommand;
            }
        }

        private DelegateCommand _nextPageCommand;
        public DelegateCommand NextPageCommand
        {
            get
            {
                if (_nextPageCommand == null)
                {
                    _nextPageCommand = new DelegateCommand(() =>
                    {
                        if (CurrentPage < TotalPages)
                        {
                            CurrentPage++;
                            LoadDatas();
                        }
                    });
                }
                return _nextPageCommand;
            }
        }

        private DelegateCommand _previousPageCommand;
        public DelegateCommand LastPageCommand
        {
            get
            {
                if (_previousPageCommand == null)
                {
                    _previousPageCommand = new DelegateCommand(() =>
                    {
                        if (CurrentPage != TotalPages)
                        {
                            CurrentPage = TotalPages;
                            LoadDatas();
                        }
                    });
                }
                return _previousPageCommand;
            }
        }

        public bool KeepAlive => false;

        /// <summary>上传按钮可用：有补传权限 + 选中行属于本工位。</summary>
        public bool CanReupload =>
            HasPermission(MPS.Common.AuthService.PermissionKeys.Reupload)
            && SelectedData != null
            && IsSameStation(SelectedData.StationName);

        /// <summary>某工位是否为本工位（配置中的 StationName）。</summary>
        private bool IsSameStation(string rowStation)
        {
            if (string.IsNullOrWhiteSpace(rowStation)) return false;
            return string.Equals(rowStation.Trim(), (StationName ?? "").Trim(),
                System.StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        public UploadDataViewModel(IDialogService dialogService, Prism.Events.IEventAggregator eventAggregator)
            : base(eventAggregator)
        {
            InitializeCommands();
            InitializeDefaultValues();
            LoadStationOptions();
            LoadDatas();
    
            _dialogService = dialogService;
            // 节流：UpLoad数据高频触发时合并刷新，避免每次 PLC 日志都查库重建
            _dataRefreshPending = false;
            _onProgressChanged = new Action(OnDataProgressChanged);
            DbContext.ProgressInfoChange += _onProgressChanged;
            _dataRefreshTimer = new System.Windows.Threading.DispatcherTimer()
            {
                Interval = TimeSpan.FromSeconds(3)
            };
            _dataRefreshTimer.Tick += DataRefreshTimer_Tick;
            _dataRefreshTimer.Start();
        }

        private Action _onProgressChanged;
        private void OnDataProgressChanged()
        {
            _dataRefreshPending = true;
        }

        private void DataRefreshTimer_Tick(object sender, EventArgs e)
        {
            if (_dataRefreshPending)
            {
                _dataRefreshPending = false;
                LoadDatas();
            }
        }

        public override void OnNavigatedFrom(NavigationContext navigationContext)
        {
            // 离开页面时退订事件并停止定时器，避免 KeepAlive=false 重建导致的泄漏
            if (_onProgressChanged != null)
                DbContext.ProgressInfoChange -= _onProgressChanged;
            if (_dataRefreshTimer != null)
                _dataRefreshTimer.Stop();
            base.OnNavigatedFrom(navigationContext);
        }

        private bool _dataRefreshPending;
        private System.Windows.Threading.DispatcherTimer _dataRefreshTimer;

        /// <summary>
        /// 
        /// </summary>
        private void InitializeCommands()
        {
            RefreshCommand = new DelegateCommand(RefreshLogs);
            UploadCommand = new DelegateCommand<UploadData>(UploadDatas);   
            LocalRefreshCommand = new DelegateCommand(LocalRefreshLogs);
            ExportCommand = new DelegateCommand(ExportData);
        }

        /// <summary>
        /// 
        /// </summary>
        private void InitializeDefaultValues()
        {
            StartDate = DateTime.Today;
            StartTime = DateTime.Today;
            EndDate = DateTime.Today.AddDays(1);
            EndTime = DateTime.Today;
        }

        /// <summary>
        /// 加载工位下拉：从当前查询模式对应的表（UploadData / LocalData）取全部工位，
        /// 本工位置顶并重置为默认选中（每次切换查询模式都会调用，即清空换表重载）。
        /// </summary>
        private void LoadStationOptions()
        {
            try
            {
                string dbname = Dbname;
                string current = StationName;   // 本工位（配置）

                var stations = System.Threading.Tasks.Task.Run(() =>
                    DbContext.GetInstance().Queryable<UploadData>().AS(dbname)
                        .Where(x => x.StationName != null && x.StationName != "")
                        .Select(x => x.StationName)
                        .Distinct()
                        .ToList()).Result;

                // 本工位置顶（即使本机还没数据也要出现在下拉里），其余按名称排序
                stations = stations
                    .Where(s => !string.Equals(s, current, System.StringComparison.OrdinalIgnoreCase))
                    .OrderBy(s => s)
                    .ToList();
                if (!string.IsNullOrWhiteSpace(current))
                    stations.Insert(0, current);

                StationOptions = stations;
                SelectedStation = current;   // 重置默认为本工位（触发 LoadDatas）
            }
            catch { }
        }

        /// <summary>
        ///
        /// </summary>
        private async void LoadDatas()
        {
            DateTime startDateTime = StartDate.GetValueOrDefault(DateTime.Today);
            startDateTime = startDateTime.Date + new TimeSpan(StartTime?.Hour ?? 0, StartTime?.Minute ?? 0, 0);
            DateTime endDateTime = EndDate.GetValueOrDefault(DateTime.Today);          
            endDateTime = endDateTime.Date + new TimeSpan(EndTime?.Hour ?? 0, EndTime?.Minute ?? 0, 0);

            int currentPage = CurrentPage;
            var pageSize = _pageSize;
            var stationName = SelectedStation ?? StationName;
            var dbname = Dbname;
            var sfc = SFC;

            var result = await System.Threading.Tasks.Task.Run(() =>
            {
                int totalCount = 0;
                List<UploadData> pageData = null;
                if (!string.IsNullOrEmpty(sfc))
                {
                    totalCount = DbContext.GetInstance().Queryable<UploadData>().AS(dbname).Where(p => p.StationName == stationName && p.Time >= startDateTime && p.Time < endDateTime && p.SFC.Contains(sfc)).Count();
                    pageData = DbContext.GetInstance().Queryable<UploadData>().AS(dbname).Where(p => p.StationName == stationName && p.Time >= startDateTime && p.Time < endDateTime && p.SFC.Contains(sfc)
                    ).OrderBy(x => x.SFC, OrderByType.Desc).OrderBy(s => s.InterfaceName).ToPageList(currentPage, pageSize);
                }
                else
                {
                    totalCount = DbContext.GetInstance().Queryable<UploadData>().AS(dbname).Where(p => p.StationName == stationName && p.Time >= startDateTime && p.Time < endDateTime).Count();
                    pageData = DbContext.GetInstance().Queryable<UploadData>().AS(dbname).Where(p => p.StationName == stationName && p.Time >= startDateTime && p.Time < endDateTime
                    ).OrderBy(x => x.SFC, OrderByType.Desc).OrderBy(s => s.InterfaceName).ToPageList(currentPage, pageSize);
                }
                return new Tuple<int, List<UploadData>>(totalCount, pageData);
            });

            UpdateOnDispatcher(() =>
            {
                System.Diagnostics.Debug.WriteLine($"[LoadDatas] dbname={dbname}, station={stationName}, sfc=[{sfc}], total={result.Item1}, pageRows=" + (result.Item2?.Count ?? -1));
                TotalPages = (int)Math.Ceiling((double)result.Item1 / pageSize);
                Datas = result.Item2;
            });
        }

        private void UpdateOnDispatcher(Action action)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
                action();
            else
                dispatcher.Invoke(action);
        }

        /// <summary>
        /// 
        /// </summary>
        private void RefreshLogs()
        {
            CurrentPage = 1;
            Dbname = "UploadData";
            LoadDatas();
        }
        private void LocalRefreshLogs()
        {
            CurrentPage = 1;
            Dbname = "LocalData";
            LoadDatas();
        }
        /// <summary>
        /// 导出数据查询结果（最多5000行，格式可选 CSV/TXT）。
        /// </summary>
        private async void ExportData()
        {
            try
            {
                var sfd = new Microsoft.Win32.SaveFileDialog
                {
                    DefaultExt = ".csv",
                    Filter = "CSV|*.csv|TXT|*.txt",
                    FileName = $"数据查询_{DateTime.Now:yyyyMMddHHmmssfff}"
                };
                if (sfd.ShowDialog() != true) return;

                DateTime startDateTime = StartDate.GetValueOrDefault(DateTime.Today);
                startDateTime = startDateTime.Date + new TimeSpan(StartTime?.Hour ?? 0, StartTime?.Minute ?? 0, 0);
                DateTime endDateTime = EndDate.GetValueOrDefault(DateTime.Today);
                endDateTime = endDateTime.Date + new TimeSpan(EndTime?.Hour ?? 0, EndTime?.Minute ?? 0, 0);
                var stationName = SelectedStation ?? StationName;
                var dbname = Dbname;
                var sfc = SFC;
                const int maxRows = 5000;

                var rows = await System.Threading.Tasks.Task.Run(() =>
                {
                    var q = DbContext.GetInstance().Queryable<UploadData>().AS(dbname)
                        .Where(p => p.StationName == stationName && p.Time >= startDateTime && p.Time < endDateTime);
                    if (!string.IsNullOrEmpty(sfc))
                        q = q.Where(p => p.SFC.Contains(sfc));
                    return q.OrderBy(x => x.SFC, OrderByType.Desc).OrderBy(s => s.InterfaceName)
                            .Take(maxRows).ToList();
                });

                // 生成导出内容
                bool isCsv = System.IO.Path.GetExtension(sfd.FileName)?.ToLower() == ".csv";
                char sep = isCsv ? ',' : '\t';
                var sb = new System.Text.StringBuilder();
                sb.Append("ID").Append(sep);
                sb.Append("SFC").Append(sep);
                sb.Append("InterfaceName").Append(sep);
                sb.Append("StationName").Append(sep);
                sb.Append("Time").Append(sep);
                sb.Append("UploadDataValue").Append("\r\n");
                foreach (var r in rows)
                {
                    sb.Append(r.ID).Append(sep);
                    sb.Append(Escape(r.SFC, sep)).Append(sep);
                    sb.Append(Escape(r.InterfaceName, sep)).Append(sep);
                    sb.Append(Escape(r.StationName, sep)).Append(sep);
                    sb.Append(r.Time.ToString("yyyy-MM-dd HH:mm:ss")).Append(sep);
                    sb.Append(Escape(r.UploadDataValue, sep)).Append("\r\n");
                }

                System.IO.File.WriteAllText(sfd.FileName, sb.ToString(), System.Text.Encoding.UTF8);
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"],
                    LanguageManager.Instance.L("Data_ExportOk", rows.Count));
            }
            catch (Exception ex)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], ex.Message);
            }
        }

        /// <summary>给分隔符转义字段（含分隔符/引号/换行时加引号）。</summary>
        private static string Escape(string s, char sep)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOf(sep) >= 0 || s.IndexOf('"') >= 0 || s.IndexOf('\n') >= 0 || s.IndexOf('\r') >= 0)
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }
        /// <summary>
        /// 
        /// </summary>
        private void UploadDatas(UploadData selectedData)
        {
            if (selectedData != null && Dbname == "UploadData")
            {
                // 非本工位的数据禁止重传：每台上位机只能补传自己工位的数据
                if (!IsSameStation(selectedData.StationName))
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"],
                        LanguageManager.Instance["Data_ReuploadOtherStation"]);
                    return;
                }

                var parameters = selectedData.GetParameters();
                if (parameters.Count == 0)
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Data_NoValidParams"]);
                    return;
                }

                KeyValuePair<string, string> result = MesInvokeMesCollectData(selectedData, parameters);

                if (result.Key == "0")
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance.L("Data_UploadSuccess", parameters.Count));
                }
                else
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance.L("Data_UploadFail", result.Value));
                }
            }
            else
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Data_NeedSelectLocal"]);
            }
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="code"></param>
        public void ShowCodeDetail(int code)
        {
            var parameters = new DialogParameters { { "logEntry", code } };
            _dialogService.ShowDialog("CodeDetailDialog", parameters, _ => { });
        }

        /// <summary>
        /// 数据查询页双击「上传参数值」单元格：弹出该行参数明细对话框。
        /// 传 ID + 表名（UploadData / LocalData），详情对话框内按对应表与 ID 重新查库，
        /// 保证拿到完整 UploadDataValue（上传/本地两套查询共用该弹窗）。
        /// </summary>
        public void ShowUploadDataDetail(UploadData data)
        {
            if (data == null) return;
            var parameters = new DialogParameters
            {
                { "uploadDataId", data.ID },
                { "tableName", Dbname }
            };
            _dialogService.ShowDialog("UploadDataDetailDialog", parameters, _ => { });
        }

        /// <summary>
        /// 批量上传 MES 数据（出站补传）。
        /// 传入选中行及其 JSON 数组中解析出的整批参数。
        ///
        /// 入参结构随接口库而异，统一交给 BuildMesInputs 按接口契约组装：
        ///   dataCollectForSfcEx 等            → [ sfc, List&lt;machineIntegrationParametricData&gt; ]
        ///   MiBatchdataCollectForSfc          → [ List&lt;sfcObj&gt; ]
        ///   DataCollectForResourceInspectTask → [ List&lt;machineIntegrationParametricData&gt; ]（不带 sfc）
        /// 不能自行拼 [sfc, dataList]：MiBatchdataCollectForSfc 会判定 "Invalid input params" 并返回 null。
        /// </summary>
        private KeyValuePair<string, string> MesInvokeMesCollectData(UploadData row, List<UploadData.UploadParameterItem> parameters)
        {
            try
            {
                if (row == null || parameters == null || parameters.Count == 0)
                    return new KeyValuePair<string, string>("-9999", "data is empty");

                var items = parameters
                    .Select(p => Tuple.Create(p.name, p.value, ParseDataTypeInt(p.type)))
                    .ToList();

                var input = business.BuildMesInputs(row.InterfaceName, row.SFC, items);
                if (input == null)
                    return new KeyValuePair<string, string>("-9999",
                        "build mes input failed, see error log (interface: " + row.InterfaceName + ")");

                var output = business.Invoke(row.InterfaceName, input);
                if (output == null || output.Count < 2)
                    return new KeyValuePair<string, string>("-9999", "MES response is empty");

                return new KeyValuePair<string, string>(output[0].ToString(), output[1].ToString());
            }
            catch (Exception ex)
            {
                return new KeyValuePair<string, string>("-9999", ex.Message);
            }
        }

        /// <summary>
        /// 把存储的 dataType（支持枚举名"NUMBER"或旧整型"0"）转回枚举整型，
       
        /// </summary>
        private static int ParseDataTypeInt(string type)
        {
            if (string.IsNullOrWhiteSpace(type)) return 0;
            if (int.TryParse(type, out int v)) return v;
            if (Enum.TryParse(type, true, out MPS.Tool.ParameterDataType pd))
                return (int)pd;
            return 0;
        }
    }
}
