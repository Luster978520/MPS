using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;
using Prism.Mvvm;
using Prism.Commands;
using Prism.Services.Dialogs;
using MPS.Apps.Services;
using MPS.Common;
using MPS.Common.Models;
using MPS.Common.AuthService.Services;

namespace MPS.Apps.ViewModels
{
    public class SystemSettingsViewModel : PermissionAwareViewModelBase
    {
        private readonly SystemConfigManager _manager;
        private readonly IDialogService _dialogService;

        protected override string PageName => "SystemSettingsView";

        public bool CanSave => HasPermission(MPS.Common.AuthService.PermissionKeys.Save);
        public bool CanReset => HasPermission(MPS.Common.AuthService.PermissionKeys.Reset);
        /// <summary>有备份权限且当前没有正在进行的备份时才允许点击「立即备份」。</summary>
        public bool CanBackup => HasPermission(MPS.Common.AuthService.PermissionKeys.Backup) && !IsBackingUp;
        public bool CanAddRow => HasPermission(MPS.Common.AuthService.PermissionKeys.AddRow);
        public bool CanRemoveRow => HasPermission(MPS.Common.AuthService.PermissionKeys.RemoveRow);
        public bool CanEditLanguage => true;

        /// <summary>无保存权限时，页面所有输入控件改为只读（只读查看）。</summary>
        public bool PageReadOnly => !CanSave;

        /// <summary>PageReadOnly 由 CanSave 派生，登录/切换用户后需一并通知界面刷新。</summary>
        protected override void RaiseDerivedStateProperties()
        {
            RaisePropertyChanged(nameof(PageReadOnly));
        }

        public SystemSettingsViewModel(Prism.Events.IEventAggregator eventAggregator, IDialogService dialogService)
            : base(eventAggregator)
        {
            _manager = SystemConfigManager.Instance;
            _dialogService = dialogService;
            ShiftTimeOptions = BuildShiftTimeOptions();
            CleanupTimeOptions = BuildCleanupTimeOptions();
            LoadFromConfig();
            LoadBusinessConfigs();
            SaveCommand = new DelegateCommand(Save);
            ResetCommand = new DelegateCommand(Reset);
            BackupCommand = new DelegateCommand(BackupDatabase);
            AddRowCommand = new DelegateCommand(AddRow);
            RemoveRowCommand = new DelegateCommand<BusinessConfigRow>(RemoveRow);
            RefreshBusinessConfigsCommand = new DelegateCommand(RefreshBusinessConfigs);
            OpenTranslationCommand = new DelegateCommand(OpenTranslation);
            BrowseMesLogPathCommand = new DelegateCommand(BrowseMesLogPath);
            BrowseRunLogPathCommand = new DelegateCommand(BrowseRunLogPath);
            BrowseBackupPathCommand = new DelegateCommand(BrowseBackupPath);
            BrowseMesDataPathCommand = new DelegateCommand(BrowseMesDataPath);
            BrowseExportPathCommand = new DelegateCommand(BrowseExportPath);
            CheckDiskSpace();
            _ = LoadDropdownSourcesSafeAsync();
        }

        #region dirty tracking
        private readonly HashSet<string> _dirtyFields = new HashSet<string>();
        private bool _suppressDirty;

        private bool _hasUnsavedChanges;
        /// <summary>是否有未保存的修改（界面显示 * 标记）。</summary>
        public bool HasUnsavedChanges
        {
            get => _hasUnsavedChanges;
            set => SetProperty(ref _hasUnsavedChanges, value);
        }

        public bool HasChanges => _dirtyFields.Count > 0;

        private void MarkDirty(string field)
        {
            if (_suppressDirty) return;
            _dirtyFields.Add(field);
            HasUnsavedChanges = true;
            RaisePropertyChanged(nameof(HasChanges));
            RaisePropertyChanged(nameof(DirtyItems));
            RaisePropertyChanged(nameof(DirtyState));
        }

        private void ClearDirty()
        {
            _dirtyFields.Clear();
            HasUnsavedChanges = false;
            RaisePropertyChanged(nameof(HasChanges));
            RaisePropertyChanged(nameof(DirtyItems));
            RaisePropertyChanged(nameof(DirtyState));
        }

        /// <summary>供 XAML 星号绑定：绑定 DirtyState 后通过 ConverterParameter 判断字段是否脏。</summary>
        public SystemSettingsViewModel DirtyState => this;

        public bool GetFieldDirty(string fieldName)
        {
            return _dirtyFields.Contains(fieldName);
        }

        public IEnumerable<string> DirtyItems => _dirtyFields;
        #endregion

        #region properties
        private int _mesLogRetentionDays;
        public int MesLogRetentionDays { get => _mesLogRetentionDays; set { if (SetProperty(ref _mesLogRetentionDays, value)) MarkDirty(nameof(MesLogRetentionDays)); } }
        private int _runLogRetentionDays;
        public int RunLogRetentionDays { get => _runLogRetentionDays; set { if (SetProperty(ref _runLogRetentionDays, value)) MarkDirty(nameof(RunLogRetentionDays)); } }
        private string _mesLogPath;
        public string MesLogPath { get => _mesLogPath; set { if (SetProperty(ref _mesLogPath, value)) MarkDirty(nameof(MesLogPath)); } }
        private string _runLogPath;
        public string RunLogPath { get => _runLogPath; set { if (SetProperty(ref _runLogPath, value)) MarkDirty(nameof(RunLogPath)); } }
        private string _mesDataPath;
        public string MesDataPath { get => _mesDataPath; set { if (SetProperty(ref _mesDataPath, value)) MarkDirty(nameof(MesDataPath)); } }

        /// <summary>MESLOG 报文落盘方向：Vertical（纵向）/ Horizontal（横向）。存配置值。</summary>
        private string _mesLogLayout = "Vertical";
        public string MesLogLayout { get => _mesLogLayout; set { if (SetProperty(ref _mesLogLayout, value)) MarkDirty(nameof(MesLogLayout)); } }
        /// <summary>落盘方向下拉选项（本地化文本）。</summary>
        public List<string> MesLogLayoutOptions
        {
            get
            {
                var lm = LanguageManager.Instance;
                return new List<string> { lm["Settings_MesLogLayoutVertical"], lm["Settings_MesLogLayoutHorizontal"] };
            }
        }
        /// <summary>下拉选中索引（0=纵向, 1=横向），与 MesLogLayout 双向对应。</summary>
        public int SelectedMesLogLayoutIndex
        {
            get { return string.Equals(MesLogLayout, "Horizontal", StringComparison.OrdinalIgnoreCase) ? 1 : 0; }
            set { MesLogLayout = value == 1 ? "Horizontal" : "Vertical"; RaisePropertyChanged(nameof(SelectedMesLogLayoutIndex)); }
        }
        private int _autoLogoutSeconds;
        public int AutoLogoutSeconds { get => _autoLogoutSeconds; set { if (SetProperty(ref _autoLogoutSeconds, value)) MarkDirty(nameof(AutoLogoutSeconds)); } }
        private string _stationName;
        public string StationName { get => _stationName; set { if (SetProperty(ref _stationName, value)) MarkDirty(nameof(StationName)); } }
        private string _allowedIP;
        public string AllowedIP { get => _allowedIP; set { if (SetProperty(ref _allowedIP, value)) MarkDirty(nameof(AllowedIP)); } }
        private string _backupPath;
        public string BackupPath { get => _backupPath; set { if (SetProperty(ref _backupPath, value)) MarkDirty(nameof(BackupPath)); } }
        private int _dataRetentionDays;
        public int DataRetentionDays { get => _dataRetentionDays; set { if (SetProperty(ref _dataRetentionDays, value)) MarkDirty(nameof(DataRetentionDays)); } }
        private string _cleanupTime = "02:00";
        public string CleanupTime { get => _cleanupTime; set { if (SetProperty(ref _cleanupTime, value)) MarkDirty(nameof(CleanupTime)); } }
        private int _migrateTriggerDays;
        public int MigrateTriggerDays { get => _migrateTriggerDays; set { if (SetProperty(ref _migrateTriggerDays, value)) MarkDirty(nameof(MigrateTriggerDays)); } }
        private int _deleteTriggerDays;
        public int DeleteTriggerDays { get => _deleteTriggerDays; set { if (SetProperty(ref _deleteTriggerDays, value)) MarkDirty(nameof(DeleteTriggerDays)); } }
        private int _coldRetentionDays;
        public int ColdRetentionDays { get => _coldRetentionDays; set { if (SetProperty(ref _coldRetentionDays, value)) MarkDirty(nameof(ColdRetentionDays)); } }
        private int _operationLogRetentionDays;
        public int OperationLogRetentionDays { get => _operationLogRetentionDays; set { if (SetProperty(ref _operationLogRetentionDays, value)) MarkDirty(nameof(OperationLogRetentionDays)); } }
        private string _exportPath;
        public string ExportPath { get => _exportPath; set { if (SetProperty(ref _exportPath, value)) MarkDirty(nameof(ExportPath)); } }

        private bool _plcSimulationEnabled;
        public bool PlcSimulationEnabled
        {
            get => _plcSimulationEnabled;
            set { if (SetProperty(ref _plcSimulationEnabled, value)) MarkDirty(nameof(PlcSimulationEnabled)); }
        }

        private string _plcProtocol = "SIEMENSS7";
        /// <summary>PLC 全局通信协议：一键切换所有变量的连接方式（SIEMENSS7 / SIEMENSS7PLUS）。</summary>
        public string PlcProtocol
        {
            get => _plcProtocol;
            set { if (SetProperty(ref _plcProtocol, value)) MarkDirty(nameof(PlcProtocol)); }
        }

        /// <summary>PLC 协议可选项。</summary>
        public List<string> PlcProtocolOptions { get; } = new List<string> { "SIEMENSS7", "SIEMENSS7PLUS" };

        private bool _mesSimulationEnabled;
        public bool MesSimulationEnabled
        {
            get => _mesSimulationEnabled;
            set { if (SetProperty(ref _mesSimulationEnabled, value)) MarkDirty(nameof(MesSimulationEnabled)); }
        }

        private double _mesSimulationNgRate;
        /// <summary>MES 仿真 NG 率（0-100，%）。</summary>
        public double MesSimulationNgRate
        {
            get => _mesSimulationNgRate;
            set { if (SetProperty(ref _mesSimulationNgRate, Math.Max(0, Math.Min(100, value)))) MarkDirty(nameof(MesSimulationNgRate)); }
        }

        private string _authSource = "local";
        /// <summary>登录权限来源：local=本地数据库用户，MHR=MHR 刷卡用户。</summary>
        public string AuthSource
        {
            get => _authSource;
            set { if (SetProperty(ref _authSource, value)) MarkDirty(nameof(AuthSource)); }
        }

        private string _logFileLanguage = "zh-CN";
        /// <summary>日志文件语言：日志落盘渲染使用的语言（与界面语言解耦）。</summary>
        public string LogFileLanguage
        {
            get => _logFileLanguage;
            set { if (SetProperty(ref _logFileLanguage, value)) MarkDirty(nameof(LogFileLanguage)); }
        }

        private bool _syncingShift;
        private string _morningShiftStart;
        public string MorningShiftStart
        {
            get => _morningShiftStart;
            set
            {
                if (SetProperty(ref _morningShiftStart, value))
                {
                    MarkDirty(nameof(MorningShiftStart));
                    SyncShift(nameof(EveningShiftStart), value, isEvening: false);
                }
            }
        }
        private string _eveningShiftStart;
        public string EveningShiftStart
        {
            get => _eveningShiftStart;
            set
            {
                if (SetProperty(ref _eveningShiftStart, value))
                {
                    MarkDirty(nameof(EveningShiftStart));
                    SyncShift(nameof(MorningShiftStart), value, isEvening: true);
                }
            }
        }

        private bool _configRowsDirty;
        public bool ConfigRowsDirty
        {
            get => _configRowsDirty;
            set { if (SetProperty(ref _configRowsDirty, value)) { if (value) MarkDirty(nameof(ConfigRowsDirty)); } }
        }

        #region 工位界面布局（EnabledPages 勾选）
        private ObservableCollection<PageToggleItem> _pageToggles = new ObservableCollection<PageToggleItem>();

        /// <summary>界面布局勾选列表：默认页在前且不可取消，专用页在后可勾选。</summary>
        public ObservableCollection<PageToggleItem> PageToggles
        {
            get => _pageToggles;
            set => SetProperty(ref _pageToggles, value);
        }

        /// <summary>
        /// 是否有「已勾选但尚未保存」的专用页变化。
        /// 只需与当前配置里的 EnabledPages 比对，不必逐项记录脏字段。
        /// </summary>
        public bool LayoutSelectionChanged()
        {
            var configured = new HashSet<string>(
                (_manager.Config.StationSettings?.EnabledPages) ?? new List<string>(),
                StringComparer.OrdinalIgnoreCase);
            configured.RemoveWhere(string.IsNullOrWhiteSpace);

            var selected = new HashSet<string>(
                PageToggles.Where(t => !t.IsDefault && t.IsEnabled).Select(t => t.Key),
                StringComparer.OrdinalIgnoreCase);

            return !configured.SetEquals(selected);
        }

        /// <summary>勾选变化时调用，刷新未保存标记（供界面星号绑定）。</summary>
        public void NotifyPageToggleChanged()
        {
            if (LayoutSelectionChanged()) MarkDirty(nameof(PageToggles));
            else
            {
                _dirtyFields.Remove(nameof(PageToggles));
                RaisePropertyChanged(nameof(HasChanges));
                RaisePropertyChanged(nameof(DirtyItems));
                RaisePropertyChanged(nameof(DirtyState));
                if (_dirtyFields.Count == 0) HasUnsavedChanges = false;
            }
        }

        /// <summary>
        /// 按登记表重建勾选列表。<paramref name="selectedKeys"/> 为 null 表示从配置读取。
        /// 写入 EnabledPages 的必须是 <see cref="PageDescriptor.Key"/>（如 Material），
        /// 不能是 View 名（MaterialInfoView）——<c>LayoutRegistry.GetEnabled()</c> 按 Key 匹配。
        /// </summary>
        private void LoadPageToggles(IEnumerable<string> selectedKeys = null)
        {
            var keys = new HashSet<string>(
                selectedKeys ?? (_manager.Config.StationSettings?.EnabledPages ?? new List<string>()),
                StringComparer.OrdinalIgnoreCase);

            var list = new ObservableCollection<PageToggleItem>();
            foreach (var page in LayoutRegistry.All)
            {
                if (page.IsDefault)
                {
                    list.Add(new PageToggleItem(page, true));
                    continue;
                }
                if (string.IsNullOrWhiteSpace(page.Key)) continue;
                list.Add(new PageToggleItem(page, keys.Contains(page.Key)));
            }

            PageToggles = list;
        }
        #endregion

        public void NotifyConfigRowEdited()
        {
            _configRowsDirty = true;
            RaisePropertyChanged(nameof(ConfigRowsDirty));
            MarkDirty(nameof(ConfigRowsDirty));
        }

        /// <summary>Tab 切换时调用：放弃当前所有未保存修改，重新加载配置 + 刷新显示（星号消失）。</summary>
        public void OnTabChanged()
        {
            LoadFromConfig();
            // 切换界面即放弃未保存的业务配置修改（含新增行），重新从配置源加载
            LoadBusinessConfigs();
            ClearDirty();
            CheckDiskSpace();
        }

        /// <summary>
        /// 当白班/夜班任一时间改变时，自动将对方设为相差12小时。
        /// </summary>
        private void SyncShift(string targetFieldName, string sourceValue, bool isEvening)
        {
            if (_syncingShift) return;
            if (string.IsNullOrWhiteSpace(sourceValue)) return;

            if (!System.TimeSpan.TryParse(sourceValue, out var ts)) return;

            _syncingShift = true;
            try
            {
                var targetTs = isEvening ? ts.Subtract(new System.TimeSpan(12, 0, 0))
                                         : ts.Add(new System.TimeSpan(12, 0, 0));
                if (targetTs < System.TimeSpan.Zero) targetTs = targetTs.Add(new System.TimeSpan(24, 0, 0));
                if (targetTs.TotalHours >= 24) targetTs = targetTs.Subtract(new System.TimeSpan(24, 0, 0));

                string newVal = $"{targetTs.Hours:D2}:{targetTs.Minutes:D2}";

                if (targetFieldName == nameof(MorningShiftStart))
                    SetProperty(ref _morningShiftStart, newVal, nameof(MorningShiftStart));
                else
                    SetProperty(ref _eveningShiftStart, newVal, nameof(EveningShiftStart));
            }
            finally
            {
                _syncingShift = false;
            }
        }

        /// <summary>生成班次时间下拉选项：00:00 ~ 23:45，每隔15分钟。</summary>
        private static List<string> BuildShiftTimeOptions()
        {
            var list = new List<string>();
            for (int m = 0; m < 24 * 60; m += 15)
            {
                int h = m / 60, mm = m % 60;
                list.Add($"{h:D2}:{mm:D2}");
            }
            return list;
        }

        /// <summary>生成定时清理时间点下拉选项：整点与半点，24小时制（00:00 ~ 23:30 共48项）。</summary>
        private static List<string> BuildCleanupTimeOptions()
        {
            var list = new List<string>();
            for (int h = 0; h < 24; h++)
            {
                list.Add($"{h:D2}:00");
                list.Add($"{h:D2}:30");
            }
            return list;
        }

        /// <summary>将一天中的分钟数(0-1439)转为 "HH:mm"。</summary>
        private static string MinuteToTimeStr(int minutes)
        {
            try
            {
                minutes = Math.Max(0, Math.Min(1439, minutes));
                return $"{(minutes / 60):D2}:{(minutes % 60):D2}";
            }
            catch { return "02:00"; }
        }

        /// <summary>将 "HH:mm" 转为一天中的分钟数。</summary>
        private static int TimeStrToMinute(string time)
        {
            try
            {
                var parts = (time ?? "").Split(':');
                if (parts.Length == 2 && int.TryParse(parts[0], out int h) && int.TryParse(parts[1], out int m))
                    return (h * 60 + m) % 1440;
            }
            catch { }
            return 120;
        }

        private string _statusMessage;
        public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
        private bool _isSuccess;
        public bool IsSuccess { get => _isSuccess; set => SetProperty(ref _isSuccess, value); }
        private string _diskSpaceInfo;
        public string DiskSpaceInfo { get => _diskSpaceInfo; set => SetProperty(ref _diskSpaceInfo, value); }

        private bool _isBackingUp;
        /// <summary>是否正在备份（用于显示进度区并禁用备份按钮）。</summary>
        public bool IsBackingUp { get => _isBackingUp; set { if (SetProperty(ref _isBackingUp, value)) RaisePropertyChanged(nameof(CanBackup)); } }

        private int _backupPercent;
        /// <summary>备份进度 0-100。</summary>
        public int BackupPercent { get => _backupPercent; set => SetProperty(ref _backupPercent, value); }

        private bool _isBackupProgressIndeterminate = true;
        /// <summary>进度不确定（文件尚未产生或无法预估体积）时为 true。</summary>
        public bool IsBackupProgressIndeterminate { get => _isBackupProgressIndeterminate; set => SetProperty(ref _isBackupProgressIndeterminate, value); }
        #endregion

        #region dropdown sources
        public List<string> ShiftTimeOptions { get; private set; }
        public List<string> CleanupTimeOptions { get; private set; }
        public List<string> ConfigFiles { get; private set; }
        public List<string> MesInterfaceLibs { get; private set; }
        public List<string> BusinessTypes { get; private set; }
        /// <summary>调用顺序选项（1-10）。</summary>
        public List<int> StepOptions { get; } = Enumerable.Range(1, 10).ToList();
        /// <summary>登录权限来源选项：local / MHR。</summary>
        public List<string> AuthSourceOptions { get; } = new List<string> { "local", "MHR" };
        /// <summary>日志文件语言选项（语言码）。</summary>
        public List<string> LogFileLanguageOptions { get; } = new List<string> { "zh-CN", "en-US", "es", "id", "hu", "de" };
        #endregion

        #region business config rows
        private ObservableCollection<BusinessConfigRow> _configRows;
        public ObservableCollection<BusinessConfigRow> ConfigRows { get => _configRows; set => SetProperty(ref _configRows, value); }
        private BusinessConfigRow _selectedRow;
        public BusinessConfigRow SelectedRow { get => _selectedRow; set => SetProperty(ref _selectedRow, value); }
        #endregion

        public ICommand SaveCommand { get; }
        public ICommand RefreshBusinessConfigsCommand { get; }
        public ICommand ResetCommand { get; }
        public DelegateCommand BackupCommand { get; }
        public DelegateCommand AddRowCommand { get; }
        public DelegateCommand<BusinessConfigRow> RemoveRowCommand { get; }
        public DelegateCommand OpenTranslationCommand { get; }
        public DelegateCommand BrowseMesLogPathCommand { get; }
        public DelegateCommand BrowseRunLogPathCommand { get; }
        public DelegateCommand BrowseBackupPathCommand { get; }
        public DelegateCommand BrowseMesDataPathCommand { get; }
        public DelegateCommand BrowseExportPathCommand { get; }

        private void LoadFromConfig()
        {
            _suppressDirty = true;
            try
            {
                var c = _manager.Config;
                MesLogRetentionDays = c.LogSettings.MesLogRetentionDays;
                RunLogRetentionDays = c.LogSettings.RunLogRetentionDays;
                MesLogPath = c.LogSettings.MesLogPath;
                RunLogPath = c.LogSettings.RunLogPath;
                MesDataPath = c.LogSettings.MesDataPath;
                MesLogLayout = string.IsNullOrWhiteSpace(c.LogSettings.MesLogLayout) ? "Vertical" : c.LogSettings.MesLogLayout;
                RaisePropertyChanged(nameof(SelectedMesLogLayoutIndex));
                AutoLogoutSeconds = c.UserSettings.AutoLogoutSeconds;
                StationName = c.StationSettings.StationName;
                AllowedIP = c.StationSettings.AllowedIP;
                DataRetentionDays = c.DatabaseSettings.DataRetentionDays;
                CleanupTime = MinuteToTimeStr(c.DatabaseSettings.CleanupMinute);
                BackupPath = c.DatabaseSettings.BackupPath;
                MigrateTriggerDays = c.DatabaseSettings.MigrateTriggerDays;
                DeleteTriggerDays = c.DatabaseSettings.DeleteTriggerDays;
                ColdRetentionDays = c.DatabaseSettings.ColdRetentionDays;
                OperationLogRetentionDays = c.DatabaseSettings.OperationLogRetentionDays;
                ExportPath = c.DatabaseSettings.ExportPath;
                MorningShiftStart = c.ShiftSettings.MorningShiftStart;
                EveningShiftStart = c.ShiftSettings.EveningShiftStart;

                // PLC 模拟默认关闭；MES 模拟默认关闭。界面从运行时静态值读取（不持久化运行态）
                try { PlcSimulationEnabled = MPS.Tool.PlcSimulation.Enabled; } catch { PlcSimulationEnabled = false; }
                // 全局 PLC 协议存 SystemConfig.json（StationSettings.PlcProtocol），优先读配置；
                // 配置为空时回退到运行时开关值，再回退默认 SIEMENSS7。
                try
                {
                    string cfgProtocol = c.StationSettings?.PlcProtocol;
                    if (string.IsNullOrWhiteSpace(cfgProtocol))
                        cfgProtocol = MPS.Tool.PlcProtocolMode.Protocol;
                    // 归一化到下拉框可选项，避免大小写/旧值导致 SelectedItem 匹配不上而显示空白
                    PlcProtocol = string.Equals((cfgProtocol ?? "").Trim(), "SIEMENSS7PLUS", StringComparison.OrdinalIgnoreCase)
                        ? "SIEMENSS7PLUS"
                        : "SIEMENSS7";
                }
                catch { PlcProtocol = "SIEMENSS7"; }
                try { MesSimulationEnabled = MPS.BusinessCore.MesSimulation.Enabled; } catch { MesSimulationEnabled = false; }
                // 权限来源与 NG 率存 SystemConfig.json
                try { MesSimulationNgRate = Math.Max(0, Math.Min(100, c.MesSimulationNgRate)); }
                catch { MesSimulationNgRate = 0; }
                try { AuthSource = c.AuthSource != null && c.AuthSource.Trim().Equals("MHR", StringComparison.OrdinalIgnoreCase) ? "MHR" : "local"; }
                catch { AuthSource = "local"; }
                // 日志文件语言（落盘渲染语言）存 SystemConfig.json 的 LogSettings
                try { LogFileLanguage = string.IsNullOrWhiteSpace(c.LogSettings.LogFileLanguage) ? "zh-CN" : c.LogSettings.LogFileLanguage; }
                catch { LogFileLanguage = "zh-CN"; }

                // 工位界面布局勾选：读 EnabledPages（无配置时专用页全部未勾选）
                try { LoadPageToggles(); }
                catch { PageToggles = new ObservableCollection<PageToggleItem>(); }
            }
            finally
            {
                _suppressDirty = false;
            }
        }

        private async System.Threading.Tasks.Task LoadDropdownSourcesAsync()
        {
            try
            {
                var dispatcher = System.Windows.Application.Current?.Dispatcher;

                var configFilesTask = System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        var names = MPS.BusinessCore.VariableTableService.GetAllGroupNames();
                        return names ?? new List<string>();
                    }
                    catch
                    {
                        return new List<string>();
                    }
                });

                var mesLibsTask = System.Threading.Tasks.Task.Run(() =>
                {
                    List<string> libs = new List<string>();
                    try { libs = MPS.BusinessCore.MesInterfaceManager.Instance.GetAllMesInterfaceLibs(); } catch { }
                    return libs;
                });

                var bizTypesTask = System.Threading.Tasks.Task.Run(() =>
                {
                    List<string> types = new List<string>();
                    try { types = MPS.BusinessCore.BusinessDic.ScanBusinessTypeNames(); }
                    catch { types = new List<string> { "PlcProcessDataCollectForSfcEx", "PlcProcessGetMHRUsers" }; }
                    // 基类已声明为 abstract，扫描时自动排除，此处无需再硬编码过滤
                    return types;
                });

                await System.Threading.Tasks.Task.WhenAll(configFilesTask, mesLibsTask, bizTypesTask);

                var filesResult = await configFilesTask;
                var mesLibsResult = await mesLibsTask;
                var bizTypesResult = await bizTypesTask;

                if (dispatcher == null)
                {
                    ConfigFiles = filesResult;
                    MesInterfaceLibs = mesLibsResult;
                    BusinessTypes = bizTypesResult;
                }
                else
                {
                    dispatcher.Invoke(() =>
                    {
                        ConfigFiles = filesResult;
                        MesInterfaceLibs = mesLibsResult;
                        BusinessTypes = bizTypesResult;
                    });
                }
            }
            catch (Exception ex)
            {
                // 三个数据源各自已有兜底，走到这里说明是意料外的问题（如 Dispatcher 已关闭），
                // 记录到运行日志便于排查，但不要把异常抛给调用方影响界面初始化。
                try
                {
                    MPS.Common.DbContext.ErrorK("系统设置", "Log_SettingsDropdownLoadFailed", 9999, "SystemSettings", ex.Message);
                }
                catch { }
            }
        }

        /// <summary>
        /// 界面构造时即发即忘地加载下拉数据源。
        /// 用于替代裸的 <c>_ = LoadDropdownSourcesAsync()</c>：后者若任务抛异常，
        /// 会变成无人观察的 Task 异常，界面静默缺项且无从排查。
        /// </summary>
        private async System.Threading.Tasks.Task LoadDropdownSourcesSafeAsync()
        {
            try
            {
                await LoadDropdownSourcesAsync();
            }
            catch (Exception ex)
            {
                try
                {
                    MPS.Common.DbContext.ErrorK("系统设置", "Log_SettingsDropdownLoadFailed", 9999, "SystemSettings", ex.Message);
                }
                catch { }
            }
        }

        private void LoadBusinessConfigs()
        {
            var rows = _manager.Config.BusinessConfigs;
            foreach (var r in rows)
            {
                if (r.ConfigFile == null) r.ConfigFile = "";
                if (r.MesInterfaceLib == null) r.MesInterfaceLib = "";
                else r.MesInterfaceLib = r.MesInterfaceLib.Trim();
                if (r.BusinessType == null) r.BusinessType = "";
                if (r.FunctionName == null) r.FunctionName = "";
            }
            ConfigRows = new ObservableCollection<BusinessConfigRow>(
                rows.OrderBy(r => r.ConfigFile, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(r => r.Step));
        }

        private void AddRow()
        {
            // 双保险：按钮已按 CanSave 置灰，这里再拦一次，防止未登录时通过代码路径添加行
            if (!CanSave) return;
            ConfigRows.Add(new BusinessConfigRow { ConfigFile = "", MesInterfaceLib = "", BusinessType = "", FunctionName = "", Step = null });
            ConfigRowsDirty = true;
            // 直接标记脏，确保即使 ConfigRowsDirty 已为 true 也能记录修改状态
            MarkDirty("ConfigRows");
        }

        private void RemoveRow(BusinessConfigRow row)
        {
            if (!CanSave) return;
            if (row != null) { ConfigRows.Remove(row); ConfigRowsDirty = true; MarkDirty("ConfigRows"); }
        }

        /// <summary>刷新：放弃当前未保存修改，重新从 SystemConfig.json 加载业务配置。</summary>
        private void RefreshBusinessConfigs()
        {
            _manager.Load();
            LoadFromConfig();
            LoadBusinessConfigs();
            if (_dirtyFields.Contains(nameof(ConfigRowsDirty)))
            {
                _dirtyFields.Remove(nameof(ConfigRowsDirty));
                ConfigRowsDirty = false;
            }
            ClearDirty();
            ShowStatus(LanguageManager.Instance["Set_Refreshed"], true);
        }

        private void Save()
        {
            // 勾选状态与配置不一致时视为有变化（下拉/复选不经过 MarkDirty 的场景兜底）
            if (LayoutSelectionChanged()) MarkDirty(nameof(PageToggles));

            if (!HasChanges) { ShowStatus(LanguageManager.Instance["Set_NoChanges"], false); return; }

            if (MesLogRetentionDays < 1) { ShowStatus(LanguageManager.Instance["Set_MesRetentionMin"], false); return; }
            if (RunLogRetentionDays < 1) { ShowStatus(LanguageManager.Instance["Set_RunRetentionMin"], false); return; }
            if (AutoLogoutSeconds < 10) { ShowStatus(LanguageManager.Instance["Set_LogoutMin"], false); return; }
            if (string.IsNullOrWhiteSpace(StationName)) { ShowStatus(LanguageManager.Instance["Set_StationNameRequired"], false); return; }
            if (string.IsNullOrWhiteSpace(MesLogPath)) { ShowStatus(LanguageManager.Instance["Set_MesPathRequired"], false); return; }
            if (string.IsNullOrWhiteSpace(RunLogPath)) { ShowStatus(LanguageManager.Instance["Set_RunPathRequired"], false); return; }
            if (DataRetentionDays < 1) { ShowStatus(LanguageManager.Instance["Set_DataRetentionMin"], false); return; }
            if (!CleanupTimeOptions.Contains(CleanupTime)) { ShowStatus(LanguageManager.Instance["Set_CleanupTimeInvalid"], false); return; }
            if (!TimeSpan.TryParse(MorningShiftStart, out _) || !TimeSpan.TryParse(EveningShiftStart, out _))
            { ShowStatus(LanguageManager.Instance["Set_ShiftFormat"], false); return; }
            if (!ValidateAllowedIP(AllowedIP)) { return; }

            foreach (var row in ConfigRows)
            {
                bool hasConfigFile = !string.IsNullOrWhiteSpace(row.ConfigFile);
                bool hasBusinessType = !string.IsNullOrWhiteSpace(row.BusinessType);
                bool hasMesLib = !string.IsNullOrWhiteSpace(row.MesInterfaceLib);
                bool hasFuncName = !string.IsNullOrWhiteSpace(row.FunctionName);

                if (!hasConfigFile && !hasBusinessType && !hasMesLib && !hasFuncName && !row.Step.HasValue)
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"],
                        LanguageManager.Instance["Set_EmptyRowNotAllowed"]);
                    return;
                }

                // ConfigFile 和 BusinessType 都不能为空
                if (!hasConfigFile) { _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"], LanguageManager.Instance["Set_NeedConfigFile"]); return; }
                if (!hasBusinessType) { _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"], LanguageManager.Instance["Set_NeedBusinessType"]); return; }

                // 业务类本身不调用 MES（如加热过程采集）时，MES 三列允许留空
                if (!MPS.BusinessCore.BusinessDic.RequiresMes(row.BusinessType))
                {
                    continue;
                }

                if (!hasMesLib) { _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"], LanguageManager.Instance["Set_NeedMesLib"]); return; }
                if (!hasFuncName) { _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"], LanguageManager.Instance["Set_NeedFuncName"]); return; }
                if (!row.Step.HasValue || row.Step < 1) { _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"], LanguageManager.Instance["Set_NeedStep"]); return; }
            }

            // 同一个 ConfigFile 不能对应多个 BusinessType
            var configFileGroups = ConfigRows
                .Where(r => !string.IsNullOrWhiteSpace(r.ConfigFile))
                .GroupBy(r => r.ConfigFile, StringComparer.OrdinalIgnoreCase);
            foreach (var grp in configFileGroups)
            {
                var bizTypes = grp.Select(r => r.BusinessType).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (bizTypes.Count > 1)
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"],
                        string.Format(LanguageManager.Instance["Set_ConfigFileMultiBiz"], grp.Key));
                    return;
                }
            }

            // 同一个 ConfigFile 不能重复选择同一个调用顺序
            foreach (var grp in configFileGroups)
            {
                var steps = grp.Where(r => r.Step.HasValue).Select(r => r.Step.Value).OrderBy(s => s).ToList();
                if (steps.Distinct().Count() != steps.Count)
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"],
                        string.Format(LanguageManager.Instance["Set_DuplicateStep"], grp.Key));
                    return;
                }
                // 调用顺序必须从 1 开始依次递增（1,2,3...），不能跳号
                for (int i = 0; i < steps.Count; i++)
                {
                    if (steps[i] != i + 1)
                    {
                        _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"],
                            string.Format(LanguageManager.Instance["Set_StepNotSequential"], grp.Key));
                        return;
                    }
                }
            }

            // 记录将被移除的业务配置 Section（本地持久化的旧列表 - 新列表），保存成功后同步删除对应 MESCFG
            // 不调用 MES 的配置行没有 SectionName（MES 类库/函数名为空），不参与 MESCFG 段的增删
            var oldSections = _manager.Config.BusinessConfigs
                .Select(r => r.SectionName)
                .Where(s => !string.IsNullOrWhiteSpace(s) && s != "_")
                .ToList();
            var newSectionSet = new HashSet<string>(
                ConfigRows.Select(r => r.SectionName)
                          .Where(s => !string.IsNullOrWhiteSpace(s) && s != "_"),
                StringComparer.OrdinalIgnoreCase);
            var removedSections = oldSections
                .Where(s => !newSectionSet.Contains(s))
                .ToList();

            var c = _manager.Config;
            c.LogSettings.MesLogRetentionDays = MesLogRetentionDays;
            c.LogSettings.RunLogRetentionDays = RunLogRetentionDays;
            c.LogSettings.MesLogPath = MesLogPath;
            c.LogSettings.RunLogPath = RunLogPath;
            c.LogSettings.MesDataPath = MesDataPath;
            c.LogSettings.MesLogLayout = string.IsNullOrWhiteSpace(MesLogLayout) ? "Vertical" : MesLogLayout;
            c.UserSettings.AutoLogoutSeconds = AutoLogoutSeconds;
            c.StationSettings.StationName = StationName;
            c.StationSettings.AllowedIP = AllowedIP;
            c.DatabaseSettings.DataRetentionDays = DataRetentionDays;
            c.DatabaseSettings.CleanupMinute = TimeStrToMinute(CleanupTime);
            c.DatabaseSettings.BackupPath = BackupPath;
            c.DatabaseSettings.MigrateTriggerDays = MigrateTriggerDays;
            c.DatabaseSettings.DeleteTriggerDays = DeleteTriggerDays;
            c.DatabaseSettings.ColdRetentionDays = ColdRetentionDays;
            c.DatabaseSettings.OperationLogRetentionDays = OperationLogRetentionDays;
            c.DatabaseSettings.ExportPath = ExportPath;
            c.ShiftSettings.MorningShiftStart = MorningShiftStart;
            c.ShiftSettings.EveningShiftStart = EveningShiftStart;
            c.MesSimulationNgRate = MesSimulationNgRate;
            c.AuthSource = AuthSource;
            c.LogSettings.LogFileLanguage = LogFileLanguage;
            c.StationSettings.PlcProtocol = PlcProtocol;
            // 界面布局：只写专用页的 Key（默认页始终启用，不入配置）。
            // 必须写 PageDescriptor.Key（如 Material），不能写 View 名（MaterialInfoView），
            // 否则 LayoutRegistry.GetEnabled() 按 Key 匹配不上，页面会直接消失。
            c.StationSettings.EnabledPages = PageToggles
                .Where(t => !t.IsDefault && t.IsEnabled && !string.IsNullOrWhiteSpace(t.Key))
                .Select(t => t.Key)
                .ToList();
            c.BusinessConfigs = ConfigRows
                .Where(r => !(string.IsNullOrWhiteSpace(r.ConfigFile)
                              && string.IsNullOrWhiteSpace(r.MesInterfaceLib)
                              && string.IsNullOrWhiteSpace(r.BusinessType)
                              && string.IsNullOrWhiteSpace(r.FunctionName)
                              && !r.Step.HasValue))
                .OrderBy(r => r.ConfigFile, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Step)
                .ToList();

            if (_manager.TrySave(out string error))
            {
                // 保存成功后，同步删除被移除业务配置对应的 MESCFG.ini 段
                if (removedSections.Count > 0)
                {
                    string mesCfgPath = Path.Combine(Directory.GetCurrentDirectory(), "MESCFG.ini");
                    foreach (var seg in removedSections)
                    {
                        try { MPS.BusinessCore.MesInterfaceManager.Instance.DeleteMesCfgSection(seg); } catch { }
                        OperationService.OperationRecord(MPS.Tool.Operation.Delete,
                            LanguageManager.Instance["Op_LogDelMesCfg"] + ": " + seg);
                    }
                    try { MPS.BusinessCore.MesInterfaceManager.Instance.ReloadBusinessConfigs(); } catch { }
                }

                // 保存成功后统一应用 PLC 全局协议变更：一键切换所有变量的连接方式
                if (_dirtyFields.Contains(nameof(PlcProtocol)))
                {
                    MPS.Tool.PlcProtocolMode.Initialize(_plcProtocol);
                    try { AppManager.GetInstance().RebuildPlcCommunication(); } catch { }
                    OperationService.OperationRecord(MPS.Tool.Operation.Update,
                        LanguageManager.Instance["Op_LogPlcProtocol"] + ": " + _plcProtocol);
                }
                // 保存成功后统一应用模拟开关变更
                if (_dirtyFields.Contains(nameof(PlcSimulationEnabled)))
                {
                    MPS.Tool.PlcSimulation.Enabled = _plcSimulationEnabled;
                    PersistPlcSimConfig(_plcSimulationEnabled);
                    try { AppManager.GetInstance().RebuildPlcCommunication(); } catch { }
                    OperationService.OperationRecord(MPS.Tool.Operation.Update,
                        LanguageManager.Instance["Op_LogPlcSim"] + ": " + (_plcSimulationEnabled ? "ON" : "OFF"));
                }
                if (_dirtyFields.Contains(nameof(MesSimulationEnabled)))
                {
                    MPS.BusinessCore.MesInterfaceManager.Instance.SetMesSimulation(_mesSimulationEnabled);
                    PersistMesSimConfig(_mesSimulationEnabled);
                    OperationService.OperationRecord(MPS.Tool.Operation.Update,
                        LanguageManager.Instance["Op_LogMesSim"] + ": " + (_mesSimulationEnabled ? "ON" : "OFF"));
                }
                if (_dirtyFields.Contains(nameof(MesSimulationNgRate)))
                {
                    PersistMesNgRateAppConfig(MesSimulationNgRate);
                    OperationService.OperationRecord(MPS.Tool.Operation.Update, "MES仿真NG率: " + MesSimulationNgRate.ToString("0.##") + "%");
                }
                if (_dirtyFields.Contains(nameof(AuthSource)))
                {
                    OperationService.OperationRecord(MPS.Tool.Operation.Update, "登录权限来源: " + AuthSource);
                }
                if (_dirtyFields.Contains(nameof(ConfigRowsDirty)))
                {
                    OperationService.OperationRecord(MPS.Tool.Operation.Update, LanguageManager.Instance["Op_LogAddRow"]);
                }
                if (_dirtyFields.Contains(nameof(PageToggles)))
                {
                    OperationService.OperationRecord(MPS.Tool.Operation.Update,
                        LanguageManager.Instance["Op_LogLayoutPages"] + ": " + DescribeSpecialPages());
                }

                // 业务配置决定 BusinessDic.PlcGroups（PLC 轮询、日志界面左侧分组均依赖它），
                // 工位名被业务实例在构造时读取；两者运行期不重建，需重启 MPS 后生效。
                var needRestart = new System.Collections.Generic.List<string>();
                if (_dirtyFields.Contains(nameof(ConfigRowsDirty)))
                    needRestart.Add(LanguageManager.Instance["Settings_TabBusiness"]);
                if (_dirtyFields.Contains(nameof(StationName)))
                    needRestart.Add(LanguageManager.Instance["Settings_StationName"]);
                if (_dirtyFields.Contains(nameof(AllowedIP)))
                    needRestart.Add(LanguageManager.Instance["Settings_AllowedIP"]);
                if (_dirtyFields.Contains(nameof(PageToggles)))
                    needRestart.Add(LanguageManager.Instance["Settings_LayoutTitle"]);

                // 若本次修改了 MES 日志路径，即时同步给 MES 接口插件（改路径不用重启）
                if (_dirtyFields.Contains(nameof(MesLogPath)) && !string.IsNullOrWhiteSpace(MesLogPath))
                {
                    CatlMesBase.MesInvokeBase.ConfiguredMesLogPath = MesLogPath.Trim().TrimEnd('\\', '/');
                }

                // MESLOG 报文落盘方向（横向/纵向）即时生效
                if (_dirtyFields.Contains(nameof(MesLogLayout)))
                {
                    MPS.BusinessCore.MesInterfaceManager.ApplyMesLogLayout();
                }

                MPS.Common.LogConfig.Apply();
                if (needRestart.Count > 0)
                {
                    // 有需重启项：明确列出，避免用户以为已生效
                    ShowStatus(LanguageManager.Instance.L("Set_RestartRequiredItems", string.Join("、", needRestart)), true);
                }
                else
                {
                    ShowStatus(LanguageManager.Instance["Set_SaveOk"], true);
                }
                OperationService.OperationRecord(MPS.Tool.Operation.Update, LanguageManager.Instance["Set_SaveOk"]);
                ClearDirty();
            }
            else
                ShowStatus(LanguageManager.Instance.L("Set_SaveFailed", error), false);
        }

        /// <summary>拼出「已勾选的专用页面」文本，供操作记录使用。</summary>
        private string DescribeSpecialPages()
        {
            var names = PageToggles
                .Where(t => !t.IsDefault && t.IsEnabled)
                .Select(t => t.Title)
                .ToList();
            return names.Count == 0
                ? LanguageManager.Instance["Settings_LayoutNone"]
                : string.Join("、", names);
        }

        private void PersistPlcSimConfig(bool enabled)
        {
            try
            {
                var config = System.Configuration.ConfigurationManager.OpenExeConfiguration(System.Configuration.ConfigurationUserLevel.None);
                var appSettings = config.AppSettings;
                if (appSettings.Settings["Simulation"] == null)
                    appSettings.Settings.Add("Simulation", enabled.ToString());
                else
                    appSettings.Settings["Simulation"].Value = enabled.ToString();
                config.Save(System.Configuration.ConfigurationSaveMode.Modified);
            }
            catch { }
        }

        private void PersistMesSimConfig(bool enabled)
        {
            try
            {
                var config = System.Configuration.ConfigurationManager.OpenExeConfiguration(System.Configuration.ConfigurationUserLevel.None);
                var appSettings = config.AppSettings;
                if (appSettings.Settings["MesSimulation"] == null)
                    appSettings.Settings.Add("MesSimulation", enabled.ToString());
                else
                    appSettings.Settings["MesSimulation"].Value = enabled.ToString();
                config.Save(System.Configuration.ConfigurationSaveMode.Modified);
            }
            catch { }
        }

        /// <summary>MES 仿真 NG 率同步写入 app.config（供 CatlMesBase/MesInvokeBase.SimulateVerdict 读取）。</summary>
        private void PersistMesNgRateAppConfig(double rate)
        {
            try
            {
                var config = System.Configuration.ConfigurationManager.OpenExeConfiguration(System.Configuration.ConfigurationUserLevel.None);
                var appSettings = config.AppSettings;
                if (appSettings.Settings["MesSimulationNgRate"] == null)
                    appSettings.Settings.Add("MesSimulationNgRate", rate.ToString("0.##"));
                else
                    appSettings.Settings["MesSimulationNgRate"].Value = rate.ToString("0.##");
                config.Save(System.Configuration.ConfigurationSaveMode.Modified);
            }
            catch { }
        }

        private void Reset()
        {
            LoadFromConfig();
            LoadBusinessConfigs();
            ClearDirty();
            ShowStatus(LanguageManager.Instance["Set_ResetDone"], true);
        }

        private void ShowStatus(string msg, bool success)
        {
            StatusMessage = msg;
            IsSuccess = success;
            _dialogService.ShowNotification(success ? LanguageManager.Instance["Common_Toast"] : LanguageManager.Instance["Set_ValidateTitle"], msg);
        }

        /// <summary>
        /// 只更新状态栏文本，不弹任何对话框。
        /// 用于备份进行中：此时弹 NotificationDialog 会带一个「确定」按钮，
        /// 逼操作员为一条纯提示多点一次，属于无操作弹窗。
        /// </summary>
        private void SetStatusWithoutDialog(string msg, bool success)
        {
            StatusMessage = msg;
            IsSuccess = success;
        }

        private void OpenTranslation()
        {
            _dialogService.ShowDialog("TranslationEditorView", null, result => { });
        }

        private void BackupDatabase()
        {
            // 备份会导出整个数据库（业务库 + 本地配置库），耗时长且不可中途重来，必须先让用户确认。
            // 注意：备份只导出、不删除任何数据（历史数据清理由自动维护负责）。
            var parameters = new DialogParameters
            {
                { "title", LanguageManager.Instance["Common_Confirm"] },
                { "message", LanguageManager.Instance["Set_BackupConfirm"] }
            };
            _dialogService.ShowDialog("ConfirmDialog", parameters, confirmResult =>
            {
                if (confirmResult.Result != ButtonResult.OK) return;
                RunBackup();
            });
        }

        private void RunBackup()
        {
            // 进度回调在后台轮询线程触发，需切回 UI 线程再更新绑定属性
            var dispatcher = System.Windows.Application.Current.Dispatcher;
            var progress = new Progress<int?>(pct => dispatcher.BeginInvoke(new Action(() =>
            {
                if (pct.HasValue)
                {
                    IsBackupProgressIndeterminate = false;
                    BackupPercent = pct.Value;
                }
                else
                {
                    // 无法预估体积或文件尚未产生：退化为不确定进度
                    IsBackupProgressIndeterminate = true;
                    BackupPercent = 0;
                }
            })));

            IsBackingUp = true;
            BackupPercent = 0;
            IsBackupProgressIndeterminate = true;
            // 备份进行中只更新状态栏：进度条本身就是反馈，不需要再弹一个要确认的对话框
            SetStatusWithoutDialog(LanguageManager.Instance["Set_BackingUp"], true);
            OperationService.OperationRecord(MPS.Tool.Operation.Select, LanguageManager.Instance["Set_BackingUp"]);
            System.Threading.Tasks.Task.Run(() =>
            {
                bool ok = DatabaseMaintenanceService.BackupDatabase(out string result, progress);
                dispatcher.Invoke(() =>
                {
                    IsBackingUp = false;
                    IsBackupProgressIndeterminate = false;
                    ShowStatus(result, ok);
                    CheckDiskSpace();
                });
            });
        }

        private void BrowseMesLogPath()
        {
            try
            {
                var dialog = new System.Windows.Forms.FolderBrowserDialog();
                dialog.Description = LanguageManager.Instance["Settings_MesLogPath"];
                dialog.SelectedPath = MesLogPath;

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    string chosen = dialog.SelectedPath;
                    string folderName = System.IO.Path.GetFileName(chosen);
                    if (!string.Equals(folderName, "MESLOG", StringComparison.OrdinalIgnoreCase))
                        chosen = System.IO.Path.Combine(chosen, "MESLOG");
                    if (MesLogPath != chosen)
                        MesLogPath = chosen;
                }
            }
            catch (Exception ex)
            {
                ShowStatus(ex.Message, false);
            }
        }

        private void BrowseMesDataPath()
        {
            try
            {
                var dialog = new System.Windows.Forms.FolderBrowserDialog();
                dialog.Description = LanguageManager.Instance["Settings_MesDataPath"];
                dialog.SelectedPath = MesDataPath;

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    string chosen = dialog.SelectedPath;
                    string folderName = System.IO.Path.GetFileName(chosen);
                    if (!string.Equals(folderName, "MESDATA", StringComparison.OrdinalIgnoreCase))
                        chosen = System.IO.Path.Combine(chosen, "MESDATA");
                    if (MesDataPath != chosen)
                        MesDataPath = chosen;
                }
            }
            catch (Exception ex)
            {
                ShowStatus(ex.Message, false);
            }
        }

        private void BrowseRunLogPath()
        {
            try
            {
                var dialog = new System.Windows.Forms.FolderBrowserDialog();
                dialog.Description = LanguageManager.Instance["Settings_RunLogPath"];
                dialog.SelectedPath = RunLogPath;

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    string chosen = dialog.SelectedPath;
                    string folderName = System.IO.Path.GetFileName(chosen);
                    // 默认目录名为 MPSlog，保持与 LogSettings.RunLogPath 默认值一致
                    if (!string.Equals(folderName, "MPSlog", StringComparison.OrdinalIgnoreCase))
                        chosen = System.IO.Path.Combine(chosen, "MPSlog");
                    if (RunLogPath != chosen)
                        RunLogPath = chosen;
                }
            }
            catch (Exception ex)
            {
                ShowStatus(ex.Message, false);
            }
        }

        private void BrowseBackupPath()
        {
            try
            {
                var dialog = new System.Windows.Forms.FolderBrowserDialog();
                dialog.Description = LanguageManager.Instance["Settings_BackupPath"];
                dialog.SelectedPath = BackupPath;

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    if (BackupPath != dialog.SelectedPath)
                        BackupPath = dialog.SelectedPath;
                }
            }
            catch (Exception ex)
            {
                ShowStatus(ex.Message, false);
            }
        }

        private void BrowseExportPath()
        {
            try
            {
                var dialog = new System.Windows.Forms.FolderBrowserDialog();
                dialog.Description = LanguageManager.Instance["Settings_ExportPath"];
                dialog.SelectedPath = ExportPath;
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    if (ExportPath != dialog.SelectedPath)
                        ExportPath = dialog.SelectedPath;
                }
            }
            catch (Exception ex)
            {
                ShowStatus(ex.Message, false);
            }
        }

        /// <summary>
        /// 校验允许运行IP：留空表示不校验；非空时逐项（逗号分隔）校验IP格式并 ping 通。
        /// </summary>
        private bool ValidateAllowedIP(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return true;

            var ips = raw.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries)
                         .Select(x => x.Trim())
                         .Where(x => x.Length > 0)
                         .ToList();

            if (ips.Count == 0)
                return true;

            foreach (var ip in ips)
            {
                if (!System.Net.IPAddress.TryParse(ip, out System.Net.IPAddress parsed) ||
                    parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    ShowStatus(LanguageManager.Instance.L("Set_IpFormatError", ip), false);
                    return false;
                }

                if (!CanPing(ip))
                {
                    ShowStatus(LanguageManager.Instance.L("Set_IpPingFail", ip), false);
                    return false;
                }
            }

            return true;
        }

        /// <summary>尝试 ping 指定IP，若无法 ping 通返回 false。</summary>
        private static bool CanPing(string ip)
        {
            try
            {
                using (var p = new System.Net.NetworkInformation.Ping())
                {
                    var localIPs = System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName())
                        .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                        .Select(a => a.ToString())
                        .ToList();
                    if (localIPs.Contains(ip, StringComparer.OrdinalIgnoreCase))
                        return true;

                    var reply = p.Send(ip, 1500);
                    return reply != null && reply.Status == System.Net.NetworkInformation.IPStatus.Success;
                }
            }
            catch
            {
                return false;
            }
        }

        private void CheckDiskSpace()
        {
            try
            {
                var config = _manager.Config;
                long dataDisk = DatabaseMaintenanceService.GetAvailableDiskSpaceMB(config.LogSettings.MesLogPath);
                long backupDisk = DatabaseMaintenanceService.GetAvailableDiskSpaceMB(config.DatabaseSettings.BackupPath);
                DiskSpaceInfo = "";
            }
            catch { DiskSpaceInfo = ""; }
        }
    }
}