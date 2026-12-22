using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Regions;
using Prism.Services.Dialogs;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows;
using MPS.Common.AuthService.Model;
using MPS.Common.AuthService;
using MPS.Common.AuthService.Services;
using System.ComponentModel;
using System.Windows.Controls;
using System.IO;
using MPS.Apps.Views;
using System.Configuration;
using MPS.Common;
using MPS.Tool;


namespace MPS.Apps.ViewModels
{
    public class MainViewModel : BindableBase
    {
        private string _title;   // 通过 LanguageManager 惰性解析，构造时或语言切换时赋值
        private string _titleBase;
        private bool _isMenuOpen;
        private readonly IRegionManager _regionManager;
        private readonly IDialogService _dialogService;
        private readonly DispatcherTimer _autoLogoutTimer;
        private int _selectedIndex;
        private int _autoLogoutCountdown = 180;
        private int _logoutSettingTime = 180;
        private string _softwareVersion = "V1.0.0";
        private ObservableCollection<DeviceStatus> _deviceStatuses;
        private UserInfo _currentUser;

        public string Title
        {
            get => _title;
            private set => SetProperty(ref _title, value);
        }

        /// <summary>
        /// 更新标题：基础标题 + 模拟状态后缀。
        /// 任一模拟开启时追加"（模拟模式）"，用户可直观看到当前处于模拟环境。
        /// </summary>
        private void UpdateTitle()
        {
            // 关闭过程中不再修改窗口标题：改标题会操作 Window，撞 Window.VerifyNotClosing
            if (MPS.Apps.App.IsShuttingDown || MPS.Apps.App.ConfirmedExit) return;
            bool sim = false;
            try { sim = MPS.Tool.PlcSimulation.Enabled || MPS.BusinessCore.MesSimulation.Enabled; } catch { }
            Title = sim
                ? _titleBase + " (" + LanguageManager.Instance["Sim_TitleSuffix"] + ")"
                : _titleBase;
        }

        private void SetTitleBase(string baseTitle)
        {
            _titleBase = baseTitle;
            UpdateTitle();
        }

        public bool IsMenuOpen
        {
            get => _isMenuOpen;
            set => SetProperty(ref _isMenuOpen, value);
        }
        public int SelectedIndex
        {
            get => _selectedIndex;
            set => SetProperty(ref _selectedIndex, value);
        }

        public DelegateCommand ToggleMenuCommand { get; }
        public DelegateCommand HomeCommand { get; }
        public DelegateCommand MinimizeCommand { get; }
        public DelegateCommand CloseCommand { get; }
        public DelegateCommand SwitchUserCommand { get; }
        public DelegateCommand LogoutCommand { get; }
        public ICommand ShowLoginCommand { get; private set; }

        private IEventAggregator _eventAggregator;
        private readonly Services.IUserActivityMonitor _activityMonitor;
private LanguageManager.LanguageInfo _selectedLanguageInfo;
        public LanguageManager.LanguageInfo SelectedLanguageInfo
        {
            get => _selectedLanguageInfo;
            set
            {
                if (SetProperty(ref _selectedLanguageInfo, value) && value != null)
                {
                    LanguageManager.Instance.SwitchLanguage(value.Code);
                }
            }
        }

        public MainViewModel(IRegionManager regionManager, IDialogService dialogService, IEventAggregator eventAggregator, Services.IUserActivityMonitor activityMonitor)
        {
            _regionManager = regionManager;
            _dialogService = dialogService;
            _activityMonitor = activityMonitor;
            _selectedLanguageInfo = LanguageManager.Instance.SupportedLanguages
                .FirstOrDefault(l => l.Code == LanguageManager.Instance.CurrentLanguage);
            SetTitleBase(LanguageManager.Instance["App_Title"]);
            // 模拟开关切换时更新标题（显示模拟状态提示）
            MPS.Tool.PlcSimulation.EnabledChanged += OnSimulationEnabledChanged;
            MPS.BusinessCore.MesSimulation.EnabledChanged += OnSimulationEnabledChanged;

            ToggleMenuCommand = new DelegateCommand(() => IsMenuOpen = true);
            HomeCommand = new DelegateCommand(NavigateToHome);
            MinimizeCommand = new DelegateCommand(MinimizeWindow);
            CloseCommand = new DelegateCommand(CloseWindow);
            SwitchUserCommand = new DelegateCommand(SwitchUser);
            LogoutCommand = new DelegateCommand(Logout);
            ShowLoginCommand = new DelegateCommand(ShowLoginDialog);
            LoadVersion();
            InitializeMenu();
            DeviceStatuses = new ObservableCollection<DeviceStatus>();

            // 语言切换时刷新菜单标题
            LanguageManager.Instance.LanguageChanged += OnLanguageChanged;

            // 异步初始化：数据库连接 + 角色 + PLC连接（避免阻塞主界面显示）
            _ = InitializeCoreAsync();

            // 初始化自动注销计时器
            _autoLogoutTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _autoLogoutTimer.Tick += AutoLogoutTimer_Tick;
            _autoLogoutTimer.Start();
            _eventAggregator = eventAggregator;
            _eventAggregator.GetEvent<UserInfoEvent>().Publish(CurrentUser);
            GetOperationUserInfo();
            _logoutSettingTime = SystemConfigManager.Instance.Config?.UserSettings?.AutoLogoutSeconds > 0
                ? SystemConfigManager.Instance.Config.UserSettings.AutoLogoutSeconds
                : 180;

            // 用户活动监控：鼠标/按键活动时重置自动注销倒计时
            if (_activityMonitor != null)
            {
                _activityMonitor.UserActivity += OnUserActivity;
                _activityMonitor.Start();
            }

            // 涂胶计时倒计时（F3）：独立 1 秒 Timer，与自动注销/设备状态计时器互不干扰（R13）
            _glueTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _glueTimer.Tick += GlueTimer_Tick;
            _glueTimer.Start();

            // 状态变化（业务线程触发）→ 切回 UI 线程立即刷新，不必等下一次 Tick
            UpdateGlueTimerLabel();
            MPS.BusinessCore.GlueTimerState.Changed += OnGlueTimerStateChanged;
            RefreshGlueTimer();   // 程序内重启/重新登录时同步一次当前状态

        }

        /// <summary>
        /// 倒计时状态变化回调。GlueTimerState.Changed 在业务线程触发，
        /// 必须切回 UI 线程再刷新绑定属性，否则会因跨线程写绑定源而抛异常。
        /// </summary>
        private void OnGlueTimerStateChanged()
        {
            try
            {
                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher == null || dispatcher.CheckAccess())
                    RefreshGlueTimer();
                else
                    dispatcher.BeginInvoke(new Action(RefreshGlueTimer));
            }
            catch { }
        }

        private async System.Threading.Tasks.Task InitializeCoreAsync()
        {
            List<DeviceStatus> initialStatus = null;
            bool dbAvailable = true;
            string dbError = null;

            // 本方法由构造函数以 _ = InitializeCoreAsync() 方式调用（fire-and-forget），
            // 任何未捕获异常都会在 UI 线程以 async void 形式抛出，导致程序闪退。
            // 尤其数据库未启动 / 连接串错误时，必须降级为"界面可打开、部分功能不可用"，而不是退出。
            try
            {
                await System.Threading.Tasks.Task.Run(() =>
                {
                    // 数据库连接 + 角色初始化（角色属配置库，InitializeRoles 内部自行处理连接）
                    DbContext.GetInstance();
                    InitializeRoles();

                    // PLC 连接（AppManager 触发 BusinessCore 初始化）
                    var appManager = AppManager.GetInstance();
                    var status = new System.Collections.Generic.List<DeviceStatus>();
                    if (appManager.business.BusinessDic.PlcServer.Connections != null)
                    {
                        foreach (var item in appManager.business.BusinessDic.PlcServer.Connections)
                        {
                            status.Add(new DeviceStatus
                            {
                                DeviceName = item.IP,
                                IsConnected = item.Connected
                            });
                        }
                    }
                    initialStatus = status;
                });
            }
            catch (Exception ex)
            {
                // 数据库不可用：记录到错误日志（写盘失败也不影响流程），标记降级后继续初始化界面
                dbAvailable = false;
                dbError = ex.Message;
                try
                {
                    MPS.Common.DbContext.ErrorK("", "Log_StartupInitFailed", 9999, "MainViewModel", ex.Message);
                }
                catch { }
            }

            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null)
            {
                dispatcher.Invoke(() =>
                {
                    // 数据库不可用：界面照常打开，只在右下角显示未连接状态
                    if (!dbAvailable)
                    {
                        IsDbConnected = false;
                        DatabaseIp = GetDatabaseIp();
                        return;
                    }

                    if (initialStatus != null)
                    {
                        DeviceStatuses.Clear();
                        foreach (var s in initialStatus)
                            DeviceStatuses.Add(s);
                        RefreshDeviceSummary();
                    }

                    // 初始化数据库连接状态显示（解析 IP + 探测连通性）
                    DatabaseIp = GetDatabaseIp();
                    IsDbConnected = TestDbConnection();

                    // 启动时按配置加载变量表，数据库中缺失则弹窗提示
                    var missing = MPS.BusinessCore.BusinessDic.MissingTagFiles;
                    if (missing.Count > 0)
                    {
_dialogService.ShowNotification(LanguageManager.Instance["Common_CfgError"],
                        LanguageManager.Instance.L("MainConf_MissingTags", missing.Count, string.Join("\n", missing)));
                    }
                    else if (MPS.Common.SystemConfigManager.Instance.Config.BusinessConfigs.Count == 0)
                    {
                        _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"],
                            LanguageManager.Instance["MainConf_NoBusinessConfig"]);
                    }
                });
            }
        }

        /// <summary>
        /// 首次导航到默认视图。需在 View Loaded（ContentRegion 已注册）后调用。
        /// </summary>
        public void InitializeNavigation()
        {
            if (MenuItems != null && MenuItems.Count > 0)
            {
                SelectedMenuItem = MenuItems.FirstOrDefault();
            }
            else
            {
                NavigateToUserControl("LogView");
            }
        }

        private void OnUserActivity()
        {
            ResetAutoLogoutTimer();
        }



        private void InitializeRoles()
        {
            try
            {
                // 角色初始化在本地配置库
                var db = DbContext.GetConfigDb();

                var roleLevels = Enum.GetValues(typeof(RoleLevel)).Cast<RoleLevel>();
                var existingRoleNames = db.Queryable<Role>().Select(r => r.RoleName).ToList();

                foreach (var roleLevel in roleLevels)
                {
                    var roleName = roleLevel.ToString();
                    if (!existingRoleNames.Contains(roleName))
                    {
                        db.Insertable(new Role
                        {
                            RoleName = roleName,
                            Description = GetRoleDescription(roleLevel),
                            CreatedTime = DateTime.Now
                        }).ExecuteCommand();
                    }
                }

                // 角色初始化完成后，创建默认管理员（admin / Admin等级 / 密码123456），仅当不存在管理员时
                DbContext.EnsureDefaultAdminUser();

                // 同步初始化默认角色管理关系（admin管理全部，ME/PE管理PRDTL/PRDOP，PRDTL管理PRDOP）
                DbContext.EnsureDefaultRoleManages(db);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"初始化角色失败: {ex.Message}");
            }
        }
        private string GetRoleDescription(RoleLevel roleLevel)
        {
            switch (roleLevel)
            {
                case RoleLevel.Admin:
                    return LanguageManager.Instance["Role_AdminDesc"];
                case RoleLevel.ME:
                    return LanguageManager.Instance["Role_MEDesc"];
                case RoleLevel.PE:
                    return LanguageManager.Instance["Role_PEDesc"];
                case RoleLevel.PRDTL:
                    return LanguageManager.Instance["Role_PRDTLDesc"];
                case RoleLevel.PRDOP:
                    return LanguageManager.Instance["Role_PRDOPDesc"];
                default:
                    return LanguageManager.Instance["Role_NormalDesc"];
            }
        }
        public ObservableCollection<DeviceStatus> DeviceStatuses
        {
            get => _deviceStatuses;
            set => SetProperty(ref _deviceStatuses, value);
        }

        private string _deviceSummary;
        public string DeviceSummary
        {
            get => _deviceSummary;
            set => SetProperty(ref _deviceSummary, value);
        }

        private string _deviceTooltip;
        public string DeviceTooltip
        {
            get => _deviceTooltip;
            set => SetProperty(ref _deviceTooltip, value);
        }

        private int _carouselIndex;
        /// <summary>轮播当前显示的 IP 索引（IP > 3 时使用，每秒切换）</summary>
        public int CarouselIndex
        {
            get => _carouselIndex;
            set => SetProperty(ref _carouselIndex, value);
        }

        private DeviceStatus _carouselDevice;
        /// <summary>轮播当前显示的设备（IP > 3 时使用）</summary>
        public DeviceStatus CarouselDevice
        {
            get => _carouselDevice;
            set => SetProperty(ref _carouselDevice, value);
        }

        private bool _isCarouselMode;
        /// <summary>IP > 3 时启用轮播折叠模式</summary>
        public bool IsCarouselMode
        {
            get => _isCarouselMode;
            set
            {
                SetProperty(ref _isCarouselMode, value);
                RaisePropertyChanged(nameof(ShowFullList));
            }
        }

        /// <summary>IP ≤ 3 时显示完整列表（IsCarouselMode 的反向）</summary>
        public bool ShowFullList => !_isCarouselMode;

        /// <summary>
        /// 汇总显示 PLC 设备连接状态，避免 IP 过多时横向挤出屏幕。
        /// ≤3 个时直接全部横向显示；>3 个时折叠为轮播，每秒切换显示一个 IP。
        /// </summary>
        private void RefreshDeviceSummary()
        {
            int online = 0;
            for (int i = 0; i < DeviceStatuses.Count; i++)
            {
                if (DeviceStatuses[i].IsConnected) online++;
            }

            DeviceSummary = DeviceStatuses.Count == 0
                ? LanguageManager.Instance["Status_NoDevice"]
                : LanguageManager.Instance.L("Status_DeviceSummary", online, DeviceStatuses.Count);

            if (DeviceStatuses.Count > 3)
            {
                IsCarouselMode = true;
                CarouselDevice = DeviceStatuses[CarouselIndex >= DeviceStatuses.Count ? 0 : CarouselIndex];
            }
            else
            {
                IsCarouselMode = false;
            }
        }

        private string _databaseIp;
        /// <summary>数据库IP（从连接字符串解析）</summary>
        public string DatabaseIp
        {
            get => _databaseIp;
            set => SetProperty(ref _databaseIp, value);
        }

        private bool _isDbConnected;
        /// <summary>数据库是否可达（ping结果）</summary>
        public bool IsDbConnected
        {
            get => _isDbConnected;
            set => SetProperty(ref _isDbConnected, value);
        }

        private bool _dbBlinkOn;
        /// <summary>数据库连接闪烁标志（已连接时每 1 秒交替）</summary>
        public bool DbBlinkOn
        {
            get => _dbBlinkOn;
            set => SetProperty(ref _dbBlinkOn, value);
        }

        public string SoftwareVersion
        {
            get => _softwareVersion;
            set
            {
                SetProperty(ref _softwareVersion, value);                
            }
        }

    

     
        public UserInfo CurrentUser
        {
            get => _currentUser;
            set
            {
                SetProperty(ref _currentUser, value);
            }
        }

        public string AutoLogoutCountdown
        {
            get => LanguageManager.Instance.L("Status_AutoLogoutFmt", _autoLogoutCountdown);
        }

        private void LoadVersion()
        {
            try
            {
                SoftwareVersion = $"V{VersionInfo.ProductVersion}";
            }
            catch { }
        }

        private void AutoLogoutTimer_Tick(object sender, EventArgs e)
        {
            // 应用关闭过程中停止一切状态刷新/自动注销动作，避免退出期与窗口销毁流程交错
            if (MPS.Apps.App.IsShuttingDown || MPS.Apps.App.ConfirmedExit)
            {
                StopAutoLogoutTimer();
                return;
            }
            try
            {
                UpdateDeviceStatus();
            }
            catch
            {
                // 设备状态刷新失败不影响自动注销等其余逻辑
            }
            try
            {
                UpdateDatabaseStatus();
            }
            catch
            {
                // 数据库状态刷新失败不影响自动注销等其余逻辑
            }
            AppManager appManager = AppManager.GetInstance();
            if (appManager.UserInfo == null)
            {
                _autoLogoutCountdown = 0;
                RaisePropertyChanged(nameof(AutoLogoutCountdown));

                return;
            }

            // 每次 tick 重读配置，使设置页修改自动登出时间后无需重启即可生效
            int setting = SystemConfigManager.Instance?.Config?.UserSettings?.AutoLogoutSeconds ?? 0;
            if (setting > 0 && setting != _logoutSettingTime)
            {
                // 配置变化：按新值重算剩余时间。已用时间按比例保留，未开始计时则用完整新值。
                int consumed = _autoLogoutCountdown > 0 ? _logoutSettingTime - _autoLogoutCountdown : 0;
                _logoutSettingTime = setting;
                _autoLogoutCountdown = Math.Max(1, setting - Math.Min(Math.Max(0, consumed), setting - 1));
                RaisePropertyChanged(nameof(AutoLogoutCountdown));
                return;
            }

            _autoLogoutCountdown--;
            RaisePropertyChanged(nameof(AutoLogoutCountdown));

            if (_autoLogoutCountdown <= 0)
            {
                Logout();
            }
        }

        public void ResetAutoLogoutTimer()
        {
            if (CurrentUser != null)
            {
                _autoLogoutCountdown = _logoutSettingTime;
                RaisePropertyChanged(nameof(AutoLogoutCountdown));
            }
        }

        public void StopAutoLogoutTimer()
        {
            if (_autoLogoutTimer != null)
            {
                _autoLogoutTimer.Stop();
                _autoLogoutTimer.Tick -= AutoLogoutTimer_Tick;
            }
            // 涂胶倒计时 Timer 同样必须停止并退订，否则会持续持有本 ViewModel
            if (_glueTimer != null)
            {
                _glueTimer.Stop();
                _glueTimer.Tick -= GlueTimer_Tick;
            }
            // GlueTimerState.Changed 是静态事件，不退订会让本 ViewModel 被永久持有
            MPS.BusinessCore.GlueTimerState.Changed -= OnGlueTimerStateChanged;
            if (_activityMonitor != null)
            {
                _activityMonitor.UserActivity -= OnUserActivity;
                _activityMonitor.Stop();
            }
            // 语言切换事件必须退订：LanguageManager 是长生命周期单例，
            // 不退订会让本 ViewModel 被永久持有（在此方法被调用后仍无法回收）。
            LanguageManager.Instance.LanguageChanged -= OnLanguageChanged;
            // 模拟开关是静态事件，同样必须退订，否则静态事件会一直持有本实例。
            MPS.Tool.PlcSimulation.EnabledChanged -= OnSimulationEnabledChanged;
            MPS.BusinessCore.MesSimulation.EnabledChanged -= OnSimulationEnabledChanged;
        }

        #region 涂胶计时倒计时（F3）

        /// <summary>倒计时刷新 Timer（独立 1 秒，与其它计时器互不干扰）。</summary>
        private DispatcherTimer _glueTimer;

        /// <summary>仅在界面侧维护：本 Pack 是否已记录过超时埋点（每次 Set 后只记一次）。</summary>
        private string _overdueReportedSfc;

        /// <summary>已渲染的倒计时文本，用于避免每秒重复触发布局。</summary>
        private string _glueCountdownText;
        /// <summary>是否已超时（控制红字加粗）。</summary>
        private bool _isGlueOverdue;

        /// <summary>当前计时的 Pack 码（超长时已截断）。</summary>
        public string GlueTimerSfc { get; private set; }

        /// <summary>倒计时文本，如 28:34 / -02:15 / -1:05:30。</summary>
        public string GlueCountdownText
        {
            get { return _glueCountdownText; }
            private set { SetProperty(ref _glueCountdownText, value); }
        }

        /// <summary>是否已超时。超时后文字转红加粗（R10）。</summary>
        public bool IsGlueOverdue
        {
            get { return _isGlueOverdue; }
            private set { SetProperty(ref _isGlueOverdue, value); }
        }

        /// <summary>倒计时控件是否可见；未激活时 Collapsed（R10 / AC10）。</summary>
        public bool IsGlueTimerVisible
        {
            get { return !string.IsNullOrEmpty(GlueTimerSfc); }
        }

        /// <summary>SFC 前缀文案（随语言切换，R13 六语言）。</summary>
        public string GlueTimerLabel => _glueTimerLabel;
        private string _glueTimerLabel = "";

        /// <summary>完整的 Pack 码（用于 ToolTip 显示被截断的内容，AC16）。</summary>
        public string GlueTimerSfcFull { get; private set; }

        /// <summary>SFC 最大显示长度（与 UploadData.SFC 字段长度一致）。</summary>
        private const int GlueSfcMaxLength = 30;

        private void GlueTimer_Tick(object sender, EventArgs e)
        {
            RefreshGlueTimer();
        }

        /// <summary>
        /// 按当前状态刷新倒计时显示。Timer 每 1 秒调用一次；
        /// 未激活时不计算剩余时间，仅维持 Collapsed（R14）。
        /// </summary>
        private void RefreshGlueTimer()
        {
            string sfc = MPS.BusinessCore.GlueTimerState.Sfc;
            DateTime start = MPS.BusinessCore.GlueTimerState.GlueStartTime;

            if (string.IsNullOrEmpty(sfc))
            {
                // 未激活：隐藏控件
                if (!string.IsNullOrEmpty(_glueCountdownText) || IsGlueTimerVisible)
                {
                    _glueCountdownText = "";
                    GlueCountdownText = "";
                    GlueTimerSfc = null;
                    GlueTimerSfcFull = null;
                    IsGlueOverdue = false;
                    RaisePropertyChanged(nameof(IsGlueTimerVisible));
                }
                _overdueReportedSfc = null;
                return;
            }

            int timeoutSeconds = MPS.BusinessCore.GlueTimerState.TimeoutMinutes * 60;
            double remaining = timeoutSeconds - (DateTime.Now - start).TotalSeconds;

            // SFC 变化时才刷新 SFC 相关属性（避免每秒重复触发）
            if (!string.Equals(GlueTimerSfcFull, sfc, StringComparison.Ordinal))
            {
                GlueTimerSfcFull = sfc;
                GlueTimerSfc = sfc.Length > GlueSfcMaxLength ? sfc.Substring(0, GlueSfcMaxLength - 1) + "…" : sfc;
                RaisePropertyChanged(nameof(GlueTimerSfc));
                RaisePropertyChanged(nameof(GlueTimerSfcFull));
                RaisePropertyChanged(nameof(IsGlueTimerVisible));
                _overdueReportedSfc = null;      // 新 Pack：重置超时埋点标记
            }

            GlueCountdownText = FormatGlueCountdown(remaining);
            IsGlueOverdue = remaining <= 0;

            // 首次跨过超时点：记录一次埋点（PRD 7.1 Log_GlueTimerOverdue）
            if (remaining <= 0 && !string.Equals(_overdueReportedSfc, sfc, StringComparison.Ordinal))
            {
                _overdueReportedSfc = sfc;
                try { MPS.BusinessCore.GlueTimerState.ReportOverdue(sfc, timeoutSeconds / 60); } catch { }
            }
        }

        /// <summary>
        /// 倒计时格式化（R9）。
        ///   剩余 ≥ 1 小时        → M:SS        （分钟不补零，如 90:00）
        ///   0 ~ 59:59            → MM:SS       （分钟补零，如 28:34）
        ///   -59:59 ~ -1 秒       → -MM:SS      （如 -02:15）
        ///   ≤ -1 小时            → -H:MM:SS    （如 -1:05:30）
        /// </summary>
        internal static string FormatGlueCountdown(double remainingSeconds)
        {
            bool negative = remainingSeconds <= 0;
            double abs = Math.Abs(remainingSeconds);
            // 向上取整：刚写入时显示 30:00 而不是 29:59（AC11）
            // 恰好为 0 时按 1 秒处理：超时第一秒应显示 -00:01，而不是 -00:00（AC13）
            long totalSeconds = (long)Math.Ceiling(abs);
            if (totalSeconds == 0) totalSeconds = 1;
            string sign = negative ? "-" : "";

            if (!negative)
            {
                if (totalSeconds >= 3600)
                {
                    long m = totalSeconds / 60;
                    long s = totalSeconds % 60;
                    return string.Format("{0}:{1:00}", m, s);            // 90:00
                }
                return string.Format("{0}{1:00}:{2:00}", sign, totalSeconds / 60, totalSeconds % 60);  // 28:34
            }

            if (totalSeconds < 3600)
            {
                return string.Format("-{0:00}:{1:00}", totalSeconds / 60, totalSeconds % 60);          // -02:15
            }
            long h = totalSeconds / 3600;
            long mm = (totalSeconds % 3600) / 60;
            long ss = totalSeconds % 60;
            return string.Format("-{0}:{1:00}:{2:00}", h, mm, ss);                                     // -1:05:30
        }

        /// <summary>刷新倒计时前缀文案（语言切换时调用）。</summary>
        private void UpdateGlueTimerLabel()
        {
            _glueTimerLabel = LanguageManager.Instance["Main_GlueTimerLabel"];
            RaisePropertyChanged(nameof(GlueTimerLabel));
        }

        #endregion


        // 设备状态类
        public class DeviceStatus : BindableBase
        {
            private string _deviceName;
            private bool _isConnected;

            public string DeviceName
            {
                get => _deviceName;
                set => SetProperty(ref _deviceName, value);
            }

            public bool IsConnected
            {
                get => _isConnected;
                set
                {
                    if (SetProperty(ref _isConnected, value))
                    {
                        RaisePropertyChanged(nameof(StatusText));
                    }
                }
            }

            public string StatusText => IsConnected
                ? LanguageManager.Instance["Status_Connected"]
                : LanguageManager.Instance["Status_Connecting"];
        }

        /// <summary>刷新右下角设备状态。从 TagDefinition 表取实际 IP，避免删除变量后残留。</summary>
        private void UpdateDeviceStatus()
        {
            var activeIps = GetActiveIps();
            var appManager = AppManager.GetInstance();
            var connections = appManager?.business?.BusinessDic?.PlcServer?.Connections;

            var connectionByIp = new Dictionary<string, MPS.Tool.Connection>(StringComparer.OrdinalIgnoreCase);
            if (connections != null)
            {
                foreach (var c in connections)
                {
                    if (!string.IsNullOrWhiteSpace(c.IP) && !connectionByIp.ContainsKey(c.IP))
                        connectionByIp[c.IP] = c;
                }
            }

            var newStatuses = new List<DeviceStatus>();
            foreach (var ip in activeIps)
            {
                if (connectionByIp.TryGetValue(ip, out var conn))
                {
                    newStatuses.Add(new DeviceStatus
                    {
                        DeviceName = conn.IP,
                        IsConnected = conn.Connected
                    });
                }
                else
                {
                    // 连接尚未建立（启动初期或连接失败）：仍显示 IP，状态为连接中
                    newStatuses.Add(new DeviceStatus
                    {
                        DeviceName = ip,
                        IsConnected = false
                    });
                }
            }

            // 仅当有可取状态时才刷新，避免启动初期 DB 未初始化导致列表被清空
            if (newStatuses.Count == 0) return;

            DeviceStatuses.Clear();
            foreach (var s in newStatuses)
                DeviceStatuses.Add(s);
            RefreshDeviceSummary();

            if (newStatuses.Count > 3)
            {
                CarouselIndex = (CarouselIndex + 1) % newStatuses.Count;
            }
        }

        /// <summary>从 TagDefinition 表获取当前实际使用的 IP 列表。</summary>
        private List<string> GetActiveIps()
        {
            try
            {
                var db = MPS.Common.DbContext.GetConfigDb();
                return db.Queryable<MPS.Common.AuthService.Model.TagDefEntity>()
                    .Select(x => x.IP)
                    .Distinct()
                    .ToList()
                    .Where(ip => !string.IsNullOrWhiteSpace(ip))
                    .ToList();
            }
            catch
            {
                // DB 未初始化时回退到 Server 连接列表（含历史残留，但至少 UI 不空）
                var appManager = AppManager.GetInstance();
                if (appManager?.business?.BusinessDic?.PlcServer?.Connections != null)
                    return appManager.business.BusinessDic.PlcServer.Connections
                        .Select(c => c.IP)
                        .Where(ip => !string.IsNullOrWhiteSpace(ip))
                        .Distinct()
                        .ToList();
                return new List<string>();
            }
        }

        /// <summary>从数据库连接字符串解析出数据库 IP（HOST=xxx）。</summary>
        private string GetDatabaseIp()
        {
            try
            {
                if (!string.IsNullOrEmpty(DatabaseIp))
                    return DatabaseIp;
                string connStr = ConfigurationManager.AppSettings["SqlConnectStr"];
                if (string.IsNullOrWhiteSpace(connStr))
                    return "";

                // 连接串形如：PORT = 5432; DATABASE = DB; HOST = localhost; PASSWORD=xxx; USER ID=xxx;
                string[] parts = connStr.Split(';');
                foreach (var part in parts)
                {
                    string[] kv = part.Split('=');
                    if (kv.Length == 2 && kv[0].Trim().Equals("HOST", StringComparison.OrdinalIgnoreCase))
                    {
                        return kv[1].Trim();
                    }
                }
                return "";
            }
            catch
            {
                return "";
            }
        }

        /// <summary>判断数据库是否可达：尝试建立一次轻量连接。</summary>
        private bool TestDbConnection()
        {
            try
            {
                var db = MPS.Common.DbContext.GetInstance();
                db.Ado.CheckConnection();
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>刷新右下角数据库连接状态。ping 得到时绿色，ping 不到红色。</summary>
        private void UpdateDatabaseStatus()
        {
            if (string.IsNullOrEmpty(DatabaseIp))
            {
                DatabaseIp = GetDatabaseIp();
            }
            bool connected = TestDbConnection();
            IsDbConnected = connected;
            // 已连接时翻转闪烁标志产生绿色频闪；未连接时保持高亮显示纯红色（不闪）
            if (connected)
                DbBlinkOn = !DbBlinkOn;
            else
                DbBlinkOn = true;
        }

        private void NavigateToHome()
        {
            // _regionManager.RequestNavigate("ContentRegion", "LogView");
            SelectedIndex = 0;
            IsMenuOpen = false;
        }

        private void MinimizeWindow()
        {
            Application.Current.MainWindow.WindowState = WindowState.Minimized;
        }

        private void CloseWindow()
        {
            AppManager appManager = AppManager.GetInstance();
            if (appManager.UserInfo != null)
            {
                var parameters = new DialogParameters { { "title", LanguageManager.Instance["Common_Confirm"] }, { "message", LanguageManager.Instance["Main_ExitPrompt"] } };
                _dialogService.ShowDialog("ConfirmDialog", parameters, result =>
                {
                    if (result.Result == ButtonResult.OK)
                    {
                        OperationService.OperationRecord(MPS.Tool.Operation.CloseApp, LanguageManager.Instance["Main_OpCloseApp"]);
                        // 置位“已确认退出”，避免 MainView.Closing 再弹一次确认
                        MPS.Apps.App.ConfirmedExit = true;
                        // 不在对话框回调内直接 Shutdown：此时对话框窗口仍处于关闭收尾阶段，
                        // DoShutdown 会再操作这些窗口，触发 Window.VerifyNotClosing 异常。
                        // 改为投递到 Dispatcher 队列，等对话框完全关闭后再关闭应用。
                        Application.Current?.Dispatcher.BeginInvoke(
                            new Action(() =>
                            {
                                // 先停掉所有后台 PLC 轮询等线程，避免其与 WeakEventTable 关闭清理交错
                                MPS.Apps.App.StopBackgroundBeforeShutdown();
                                Application.Current.Shutdown();
                            }),
                            System.Windows.Threading.DispatcherPriority.Background);
                    }
                });
                return;
            }
            _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Main_NeedLoginToExit"]);
        }

        private void SwitchUser()
        {
            // 实现切换用户逻辑
        }

        private void Logout()
        {
            if (_logouting) return;
            _logouting = true;
            try
            {
                _eventAggregator.GetEvent<CloseAllDialogsEvent>().Publish();

                // 实现注销逻辑
                OperationService.OperationRecord(MPS.Tool.Operation.OutLogin, LanguageManager.Instance["Main_OpLogout"]);
                CurrentUser = null;
                AppManager appManager = AppManager.GetInstance();
                appManager.UserInfo = null;

                // 发布用户变化，通知各 ViewModel 刷新权限（Can*）
                _eventAggregator.GetEvent<UserInfoEvent>().Publish(null);
            }
            finally
            {
                _logouting = false;
            }
        }
        private bool _logouting = false;

        private bool LoginFlag = true;
        private void ShowLoginDialog()
        {
            if (!LoginFlag)
            {
                LoginFlag = true;
                return;
            }
            LoginFlag = false;
            var parameters = new DialogParameters();
            _dialogService.ShowDialog("CardLoginDialog", parameters, result =>
            {

                if (result.Result == ButtonResult.OK)
                {
                    var user = result.Parameters.GetValue<User>("user");

                    UserService userService = new UserService();
                    AppManager appManager = AppManager.GetInstance();
                    appManager.UserInfo = userService.Login(user.PasswordHash);
                    CurrentUser = appManager.UserInfo;
                    if (CurrentUser == null)
                    {
                        string loginBy = SystemConfigManager.Instance.Config?.AuthSource;
                        _dialogService.ShowNotification(LanguageManager.Instance["Login_Failed"], LanguageManager.Instance.L("Login_FailedSource", loginBy));
                    }
                    else
                    {
                        _eventAggregator.GetEvent<UserInfoEvent>().Publish(CurrentUser);
                        OperationService.OperationRecord(Operation.Login, LanguageManager.Instance["Main_OpLogin"]);
                        ResetAutoLogoutTimer();
                    }
                }
            });
            LoginFlag = true;
        }

        // ... 现有代码 ...

        public class MenuItem
        {
            private string _title;
            public string Title
            {
                get => _title;
                set
                {
                    if (_title != value)
                    {
                        _title = value;
                        OnPropertyChanged(nameof(Title));
                    }
                }
            }
            public string Icon { get; set; }

            public string ViewName { get; set; } // 关键：存储视图名称

            /// <summary>多语言 Key；设置后 Title 通过 LanguageManager 实时解析</summary>
            private string _titleKey;
            public string TitleKey
            {
                get => _titleKey;
                set
                {
                    _titleKey = value;
                    RefreshLanguage();
                }
            }

            /// <summary>
            /// 语言键缺失时显示的中文兜底名。
            /// 注意 LanguageManager 索引器在缺键时返回键名本身（不是 null），
            /// 因此析标题必须用 Get(key, lang) 判断，不能用索引器。
            /// </summary>
            public string FallbackTitle { get; set; }
            private ObservableCollection<MenuItem> _children = new ObservableCollection<MenuItem>();
            public ObservableCollection<MenuItem> Children
            {
                get => _children;
                set
                {
                    _children = value;
                    OnPropertyChanged(nameof(Children));

                }
            }
            public event PropertyChangedEventHandler PropertyChanged;
            protected virtual void OnPropertyChanged(string propertyName)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }

            /// <summary>语言切换后刷新 Title（若来源于多语言 Key）。缺键时使用 FallbackTitle 中文兜底。</summary>
            public void RefreshLanguage()
            {
                if (string.IsNullOrEmpty(_titleKey)) return;

                // 必须用 Get() 判断：索引器在缺键时返回键名本身，无法兜底（AC-08）
                string text = LanguageManager.Instance.Get(_titleKey, LanguageManager.Instance.CurrentLanguage);
                Title = string.IsNullOrEmpty(text)
                    ? (string.IsNullOrEmpty(FallbackTitle) ? _titleKey : FallbackTitle)
                    : text;
            }
        }

        private ObservableCollection<MenuItem> _menuItems;
        public ObservableCollection<MenuItem> MenuItems
        {
            get { return _menuItems; }
            set { SetProperty(ref _menuItems, value); }
        }

        private void InitializeMenu()
        {
            var stationName = MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.StationName ?? "";
            MenuItems = new ObservableCollection<MenuItem>();

            // 菜单由登记表驱动：默认页在前、配置启用的专用页在后（顺序即登记顺序）。
            // 页面注册（App.RegisterTypes）与本方法使用同一个 GetEnabled()，两者保持一致。
            foreach (var page in Services.LayoutRegistry.GetEnabled())
            {
                MenuItems.Add(new MenuItem
                {
                    TitleKey = page.MenuKey,
                    FallbackTitle = page.FallbackTitle,
                    Icon = page.Icon,
                    ViewName = page.ViewType.Name
                });
            }
        }

        /// <summary>模拟开关变更 → 回到 UI 线程刷新标题。</summary>
        private void OnSimulationEnabledChanged(object sender, EventArgs e)
        {
            System.Windows.Application.Current?.Dispatcher.Invoke(UpdateTitle);
        }

        private void OnLanguageChanged()
        {
            SetTitleBase(LanguageManager.Instance["App_Title"]);
            if (MenuItems != null)
            {
                foreach (var item in MenuItems)
                {
                    item.RefreshLanguage();
                    foreach (var child in item.Children)
                        child.RefreshLanguage();
                }
            }
            // 强制刷新 TreeListView 的 ItemsSource，确保所有 Title 绑定重求值
            var snapshot = MenuItems;
            MenuItems = null;
            MenuItems = snapshot;
            // 语言切换后重新计算设备状态与数据库状态文本（DeviceSummary/StatusText 为固定字符串，需重算）
            RefreshDeviceSummary();
            RaisePropertyChanged(nameof(IsDbConnected));
            RaisePropertyChanged(nameof(DbBlinkOn));
            RaisePropertyChanged(nameof(AutoLogoutCountdown));
            // 涂胶倒计时前缀文案随语言切换（AC18）
            UpdateGlueTimerLabel();
        }

        private void NavigateToUserControl(string viewName)
        {
            if (string.IsNullOrEmpty(viewName)) return;

            var region = _regionManager.Regions["ContentRegion"];
            // 先显式通知所有现存视图“即将导航离开”，触发 OnNavigatedFrom 释放逻辑
            // （region.RemoveAll() 不会触发 INavigationAware.OnNavigatedFrom，需手动调用，
            //   否则视图退订/清集/停表等释放逻辑不会执行，导致旧 VM 及大集合滞留内存）
            foreach (var oldView in region.Views.ToList())
            {
                object dc = (oldView as System.Windows.FrameworkElement)?.DataContext;
                if (dc is Prism.Regions.INavigationAware aware)
                {
                    try { aware.OnNavigatedFrom(null); } catch { }
                }
                else if (oldView is Prism.Regions.INavigationAware directAware)
                {
                    try { directAware.OnNavigatedFrom(null); } catch { }
                }
            }
            // 清理导航日志（RegionNavigationJournal 每次导航都会 RecordNavigation 累积 NavigationContext
            // 及其持有的视图/VM 引用，导致切换页面内存持续增长；通过反射清空内部条目列表）
            try
            {
                var journalType = region.NavigationService.Journal.GetType();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var journalService = region.NavigationService.Journal;
                foreach (var fieldName in new[] { "backStack", "forwardStack" })
                {
                    var f = journalType.GetField(fieldName, flags);
                    var stack = f?.GetValue(journalService);
                    if (stack == null) continue;
                    var stClear = stack.GetType().GetMethod("Clear", System.Type.EmptyTypes);
                    stClear?.Invoke(stack, null);
                }
            }
            catch { }
            // 移除所有视图（KeepAlive=false 视图导航离开后应由 Region 移除并释放）
            region.RemoveAll();
            // 清理 Views 中残留的非活动视图，避免 ContentContent 类 Region 中视图滞留
            foreach (var v in region.Views.ToList())
            {
                if (!region.ActiveViews.Contains(v))
                    region.Remove(v);
            }
            IsMenuOpen = false;  // 关闭菜单
            region.RequestNavigate(viewName, navigationResult =>
            {
                // 导航完成后兜底清理残留的非活动视图
                foreach (var v in region.Views.ToList())
                {
                    if (!region.ActiveViews.Contains(v))
                    {
                        try { region.Remove(v); } catch { }
                    }
                }
                // 异步触发 GC 整理：回收被替换视图释放的 Gen2/LOH 对象，使工作集回落
                System.Threading.Tasks.Task.Run(() =>
                {
                    System.Threading.Thread.Sleep(500);
                    System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                    System.GC.Collect(2, System.GCCollectionMode.Optimized);
                    System.GC.WaitForPendingFinalizers();
                });
            });
        }


        private MenuItem _selectedMenuItem;

        public MenuItem SelectedMenuItem
        {
            get => _selectedMenuItem;
            set
            {
                if (SetProperty(ref _selectedMenuItem, value) && _selectedMenuItem != null)
                {
                    // 直接从当前选中的菜单项获取 ViewName
                    NavigateToUserControl(_selectedMenuItem.ViewName);
                }
            }
        }


        // ... 其他导航方法 ...

        public void GetOperationUserInfo()
        {
            _eventAggregator.GetEvent<UserInfoEvent>().Subscribe(user =>
            {
                OperationService.userInfo = user;
                if (user == null && CurrentUser != null)
                    CurrentUser = null;
            });
        }

    }
    public class CloseAllDialogsEvent : PubSubEvent { }
}
