using Prism.DryIoc;
using Prism.Ioc;
using System.Windows;
using MPS.Apps.Views;
using MPS.Apps.ViewModels;
using Prism.Modularity;
using MPS.Logger.Interfaces;
using MPS.Logger;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DryIoc;
using System.Diagnostics;
using Prism.Events;
using System.IO;
using System.Threading.Tasks;


namespace MPS.Apps
{
    public partial class App : PrismApplication
    {
        private static string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SystemErrorlog");
        private static string logFile = Path.Combine(logPath, $"Crash_{DateTime.Now:yyyyMMdd_HHmmss}.txt");

        /// <summary>
        /// 是否已经过用户确认退出（由关闭确认流程置位）。
        /// 用于协调各关闭入口（按钮关闭 / Alt+F4 / 任务栏 / 系统关闭）只弹一次确认。
        /// </summary>
        public static bool ConfirmedExit { get; set; }

        private static bool _isShuttingDown;
        /// <summary>
        /// 应用是否已进入关闭流程（Shutdown/DoShutdown 已发起）。
        /// 关闭期间不得再任何窗口 Show/ShowDialog/Close 或改 Visibility，
        /// 否则 WPF 抛 InvalidOperationException（Window.VerifyNotClosing）。
        /// </summary>
        public static bool IsShuttingDown
        {
            get { return _isShuttingDown; }
        }

        public App()
        {
            // 提高 MES 连接并发数（默认 2 太低，改为 20）
            System.Net.ServicePointManager.DefaultConnectionLimit = 20;   
            System.Net.ServicePointManager.Expect100Continue = false;  //调整HTTP请求的行为，避免部分MES接口返回 417 Expectation Failed 错误

            // 接口库放在 Plugins\Mes 子目录，其依赖（如 CatlMesBase）不在程序根目录，
            // 必须在任何接口库类型被 JIT 之前注册解析回调，否则会抛 FileNotFoundException。
            MPS.BusinessCore.MesInterfaceManager.RegisterInterfaceAssemblyResolver();  //业务逻辑层注册 MES 接口程序集解析逻辑

            // 注册全局异常捕获
            RegisterGlobalExceptionHandler();
        }
        protected override void OnStartup(StartupEventArgs e)
        {
            // 在 base.OnStartup（触发 Prism 初始化、CreateShell、RegisterTypes 等）之前，
            // 先初始化 SystemConfigManager 并构建 NLog 配置。
            // 这样 DbContext 静态 logger 初始化时就能使用正确的日志路径，
            // 避免启动时日志先写到默认目录、Apply 再切换失败的问题。
            MPS.Common.LogConfig.InitializeBeforeStartup();

            // 程序启动时强制关闭 PLC 与 MES 模拟开关（确保以真实 PLC/MES 连接启动，
            // 如需模拟测试请进系统设置手动开启）
            MPS.Tool.PlcSimulation.Enabled = false;
            MPS.BusinessCore.MesSimulation.Enabled = false;
            // PLC 全局通信协议开关：从 SystemConfig.json 的 StationSettings.PlcProtocol 读取
            // （一键切换所有变量的连接方式；为空回退 SIEMENSS7）
            try
            {
                MPS.Tool.PlcProtocolMode.Initialize(
                    MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.PlcProtocol);
            }
            catch { MPS.Tool.PlcProtocolMode.Initialize(null); }

            base.OnStartup(e);    // 触发 Prism 初始化、CreateShell、RegisterTypes 等
            // 系统设置界面修改路径后，此 Apply 会在保存时再次调用，确保覆盖生效
            MPS.Common.LogConfig.Apply();

            // 界面布局自检（NFR-04 / R2 / R3）：
            // 记录本次启用的页面，并对非法 Key、命名不符、缺权限关键字告警。
            ReportLayoutDiagnostics();

            // 后台预热业务核心：首次初始化要读插件、反射扫程序集、连数据库，约 1.6 秒。
            // 放在窗口显示之后的后台线程执行，用户进日志页等操作时不必再等这 1.6 秒。
            // （MainViewModel 内部也会初始化一次，二者共用同一把锁，不会重复初始化。）
            PrewarmBusinessCore();
        }

        /// <summary>
        /// 界面布局启动自检。任何异常都不影响启动。
        /// 注意：权限关键字自检（R2）不在此处执行——<c>MenuRegistrationService.EnsureRegistered</c>
        /// 要等 MainView.Loaded 才运行，在此阶段读权限表会得到不准的结论，相关日志由该方法自己输出。
        /// </summary>
        private static void ReportLayoutDiagnostics()
        {
            try
            {
                // FR-07：配置中未登记的 Key
                var unknown = Services.LayoutRegistry.GetUnknownKeys();
                if (unknown.Count > 0)
                {
                    MPS.Common.DbContext.ErrorK("", "Log_LayoutUnknownKeys", 9999, "Layout",
                        string.Join(",", unknown), string.Join(",", Services.LayoutRegistry.All.Select(p => p.Key)));
                }

                // R3：ViewModel 命名约定自检
                var namingProblems = Services.LayoutRegistry.CheckNamingConvention();
                if (namingProblems.Count > 0)
                {
                    MPS.Common.DbContext.ErrorK("", "Log_LayoutNamingViolation", 9999, "Layout",
                        string.Join(" | ", namingProblems));
                }
            }
            catch (Exception ex)
            {
                try
                {
                    MPS.Common.DbContext.ErrorK("", "Log_LayoutDiagnosticsFail", 9999, "Layout", ex.Message);
                }
                catch { }
            }
        }

        /// <summary>
        /// 后台预热 <see cref="AppManager"/>（内含 BusinessCore → BusinessDic → 插件扫描 + 数据库连接）。
        /// 纯后台执行，失败只记日志，不影响界面可用性（与 InitializeCoreAsync 的降级策略一致）。
        /// </summary>
        private static void PrewarmBusinessCore()
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    AppManager.GetInstance();
                }
                catch (Exception ex)
                {
                    try
                    {
                        MPS.Common.DbContext.ErrorK("启动预热", "Log_AppWarmupFailed", 9999, "App", ex.Message);
                    }
                    catch { }
                }
            });
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                var mainView = Application.Current.MainWindow as Views.MainView;
                if (mainView != null)
                {
                    var vm = mainView.DataContext as ViewModels.MainViewModel;
                    if (vm != null)
                    {
                        vm.StopAutoLogoutTimer();
                    }
                }
            }
            catch (Exception ex)
            {
                try { LogException(ex, "OnExit"); } catch { }
            }
            base.OnExit(e);
        }

        /// <summary>
        /// 关闭前的统一收尾：停止所有会在后台回调 UI 绑定的线程与定时器。
        /// 必须在 Application.Shutdown 之前调用，确保 WeakEventTable 执行关闭清理时
        /// 没有后台线程并发触发 PropertyChanged/Loaded 等需要 UI 线程的事件。
        /// 可重复调用（幂等）。
        /// </summary>
        public static void StopBackgroundBeforeShutdown()
        {
            try { AppManager.GetInstance().ShutdownPlcCommunication(); } catch { }
        }

        /// <summary>
        /// 优雅关闭应用：先记录日志、触发 OnExit 清理，再以非零退出码结束进程。
        /// 相比直接 Kill，会正常走 Dispatcher/OnExit 的资源释放流程，降低数据损坏风险。
        /// 幂等：若已进入关闭流程则不再重复发起，避免 DoShutdown 重入导致的窗口状态异常。
        /// </summary>
        private void ShutdownGracefully(int exitCode = 0)
        {
            if (_isShuttingDown)
            {
                // 已在关闭中：不再重复 Shutdown，直接结束进程避免挂死
                Environment.Exit(exitCode);
                return;
            }
            _isShuttingDown = true;
            ConfirmedExit = true;   // 关闭流程已发起，关闭确认框不应再弹

            // 先停止后台线程（PLC 轮询等），避免其与 WeakEventTable 关闭清理跨线程交错
            StopBackgroundBeforeShutdown();

            try
            {
                // 触发 OnExit 及其资源清理逻辑
                Application.Current.Shutdown();
            }
            catch
            {
                // 主线程 Shutdown 失败也需确保进程不挂死，回落退出
            }

            // 若资源清理已完成/正常触发，此处仅在仍需强制退出时兜底
            Environment.Exit(exitCode);
        }

        protected override Window CreateShell()
        {
            string reason;
            if (StartupGuard(out reason))
            {
                MessageBox.Show(reason, LanguageManager.Instance["Common_Toast"]);
                Environment.Exit(0);
            }
            return Container.Resolve<MainView>();
        }

        private void RegisterGlobalExceptionHandler()
        {
            // 创建log目录
            if (!Directory.Exists(logPath))
            {
                Directory.CreateDirectory(logPath);
            }

            // 全局禁用鼠标右键（防止误触右键菜单）
            EventManager.RegisterClassHandler(
                typeof(System.Windows.UIElement),
                System.Windows.UIElement.MouseRightButtonDownEvent,
                new System.Windows.Input.MouseButtonEventHandler((s, e) => e.Handled = true),
                true);

            // 全局禁止右键菜单打开（TextBox 等控件右键菜单走 ContextMenuOpening）
            EventManager.RegisterClassHandler(
                typeof(System.Windows.UIElement),
                System.Windows.FrameworkElement.ContextMenuOpeningEvent,
                new System.Windows.Controls.ContextMenuEventHandler((s, e) => e.Handled = true),
                true);

            // UI线程未处理异常   当 WPF 调度线程出现未处理异常时，框架可以触发这个事件，并执行注册好的处理代码。
            Application.Current.DispatcherUnhandledException += (sender, e) =>
            {
                LogException(e.Exception, "DispatcherUnhandledException");
                e.Handled = true;

                // 关闭过程中不得再弹任何窗口：WPF 关闭阶段弹窗会触发
                // InvalidOperationException（Window.VerifyNotClosing），仅记录日志后直接结束进程。
                if (_isShuttingDown || !IsAnyWindowAlive())
                {
                    ShutdownGracefully(1);
                    return;
                }

                // 数据库连接异常：不闪退，提示后程序继续运行（界面照常可打开）
                if (IsDatabaseConnectionError(e.Exception))
                {
                    MessageBox.Show("数据库连接失败，程序部分功能将不可用。\n请检查数据库服务是否已启动。", "数据库连接失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                MessageBox.Show(LanguageManager.Instance.L("AppError_Dispatcer", e.Exception?.Message ?? "", logFile), LanguageManager.Instance["Common_Error"], MessageBoxButton.OK, MessageBoxImage.Error);
                ShutdownGracefully(1);
            };

            // Task未处理异常
            TaskScheduler.UnobservedTaskException += (sender, e) =>
            {
                LogException(e.Exception, "UnobservedTaskException");
                e.SetObserved();

                // 数据库异常不退出：程序继续运行，界面照常可用（与 UI 线程异常处理保持一致）
                if (IsDatabaseConnectionError(e.Exception))
                {
                    return;
                }

                ShutdownGracefully(1);
            };

            // 非UI线程未处理异常
            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
            {
                LogException(e.ExceptionObject as Exception, "UnhandledException");
                if (!_isShuttingDown && IsAnyWindowAlive())
                {
                    MessageBox.Show(LanguageManager.Instance.L("AppError_Fatal", ((e.ExceptionObject as Exception)?.Message) ?? "", logFile), LanguageManager.Instance["AppError_FatalTitle"], MessageBoxButton.OK, MessageBoxImage.Error);
                }
                ShutdownGracefully(1);
            };
        }

        /// <summary>
        /// 是否仍有已加载且未关闭的主窗口（关闭流程中窗口已销毁时用于规避关闭期弹窗）。
        /// </summary>
        private static bool IsAnyWindowAlive()
        {
            try
            {
                var win = Application.Current?.MainWindow;
                return win != null && win.IsLoaded;
            }
            catch
            {
                return false;
            }
        }

        private bool IsDatabaseConnectionError(Exception ex)
        {
            Exception cur = ex;
            while (cur != null)
            {
                // PostgreSQL 驱动连接/网络错误
                if (cur is Npgsql.NpgsqlException)
                    return true;
                // ADO.NET 常规数据库异常（连接/网络中断）
                if (cur is System.Data.Common.DbException)
                    return true;
                // DbContext 初始化抛出的包裹异常：标题为"初始化数据库连接失败"
                if (cur is Exception && cur.Message != null &&
                    cur.Message.Contains("初始化数据库连接失败"))
                    return true;
                cur = cur.InnerException;
            }
            return false;
        }

        private void LogException(Exception ex, string type)
        {
            try
            {
                string logContent = $"======================================\n";
                logContent += $"异常类型: {type}\n";
                logContent += $"发生时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}\n";
                logContent += $"======================================\n";
                logContent += GetExceptionDetails(ex);
                logContent += $"\n\n";

                File.AppendAllText(logFile, logContent);
            }
            catch (Exception logEx)
            {
                // 如果日志写入失败，尝试写到系统临时目录
                string tempLog = Path.Combine(Path.GetTempPath(), "MPS_Crash.txt");
                File.AppendAllText(tempLog, $"无法写入原日志目录，临时记录:\n{logEx.Message}\n{ex?.Message}\n");
            }
        }

        private string GetExceptionDetails(Exception ex)
        {
            if (ex == null) return "异常对象为空\n";

            string details = "";
            int level = 0;
            Exception current = ex;

            while (current != null && level < 10)
            {
                details += $"\n--- 异常层级 {level} ---\n";
                details += $"异常类型: {current.GetType().FullName}\n";
                details += $"消息: {current.Message}\n";
                details += $"堆栈跟踪:\n{current.StackTrace}\n";

                if (current is System.Data.Common.DbException dbEx)
                {
                    details += $"SQL错误号: {dbEx.HResult}\n";
                }

                current = current.InnerException;
                level++;
            }

            return details;
        }

        protected override void RegisterTypes(IContainerRegistry containerRegistry)
        {
            // 确保所有依赖都已正确注册
            containerRegistry.RegisterSingleton<ILoggerHelper>(() => NLogManager.GetLogger("App"));
            containerRegistry.RegisterSingleton<IEventAggregator, EventAggregator>();
            containerRegistry.RegisterSingleton<Services.IUserActivityMonitor, Services.UserActivityMonitor>();

            LanguageManager.Instance.Initialize();

            // 注册视图和VM
            // 主菜单页面由登记表驱动注册：默认页面 + 配置启用的专用页面（顺序与菜单一致）。
            // 导航名统一取 ViewType.Name，保证与 PermissionAwareViewModelBase.PageName 推导一致。
            foreach (var page in Services.LayoutRegistry.GetEnabled())
            {
                containerRegistry.RegisterForNavigation(page.ViewType, page.ViewType.Name);
            }

            // 子页签与对话框保持硬编码注册（不在登记表中，不参与界面布局配置）
            // 注意：AuthMainView 的三个 Tab（UserView / RoleView / RoleManagerView）必须全部注册，
            // 少注册任何一个，点击该 Tab 时 Prism 找不到导航目标会抛 NullReferenceException。
            containerRegistry.RegisterForNavigation<UserView, UserViewModel>();                                  //用户列表
            containerRegistry.RegisterForNavigation<RoleManagerView, RoleManagerViewModel>();                    //角色管理
            containerRegistry.RegisterForNavigation<RoleView, RoleViewModel>();                                  //用户管理


            containerRegistry.RegisterDialog<WriteValueDialog, PlcTagWriteValueDialogViewModel>();              //写入变量
            containerRegistry.RegisterDialog<AddPlcTagDialog, PlcTagAddDialogViewModel>();                      //添加变量
            containerRegistry.RegisterDialog<BatchAddTagDialog, BatchAddTagDialogViewModel>();                  //批量添加变量



             containerRegistry.RegisterDialog<AddUserDialog, AddUserDialogViewModel>();                          //添加用户
            containerRegistry.RegisterDialog<AddRoleManagerDialog, AddRoleManagerDialogViewModel>();             //管理角色
            containerRegistry.RegisterDialog<AddRoleView, AddRoleViewModel>();                                  //添加角色
            containerRegistry.RegisterDialog<MenuSelectionDialog, MenuSelectionDialogViewModel>();              //菜单管理  
            containerRegistry.RegisterDialog<ConfirmDialog, ConfirmDialogViewModel>();                          //删除用户
            containerRegistry.RegisterDialog<NotificationDialog, NotificationDialogViewModel>();                //提示弹窗
            containerRegistry.RegisterDialog<CardLoginDialog, CardLoginDialogViewModel>();                      //刷卡登录
            containerRegistry.RegisterDialog<TranslationEditorView, TranslationEditorViewModel>();              //翻译编辑器
            containerRegistry.RegisterDialog<BatchSetMesDialog, BatchSetMesDialogViewModel>();                 //MES批量设值
            containerRegistry.RegisterDialog<UploadDataDetailDialog, UploadDataDetailDialogViewModel>();      //数据查询-上传参数值详情
            containerRegistry.RegisterDialog<LogQueryDialog, LogQueryDialogViewModel>();                      //日志历史查询
            containerRegistry.RegisterDialog<AddMaterialInfoDialog, AddMaterialInfoDialogModel>();            //物料信息-添加物料
            containerRegistry.RegisterDialog<EditCheckBarcodeDialog, EditCheckBarcodeDialogModel>();          //校验条码-编辑条码

        
            // 预加载 MES 接口 DLL，确保在 DI Resolve 之前程序集已全部加载，
            // 避免 DryIoc 表达式解释时因动态加载程序集而报"动态程序集中不支持已调用的成员"。
            try
            {
                _ = MPS.BusinessCore.MesInterfaceManager.Instance;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("预加载 MES 接口失败: " + ex.Message);
            }
        }



        /// <summary>
        /// 启动防呆校验：
        /// 1) 跨 Windows 用户（所有会话）全局单实例 —— 防止多个系统用户重复打开；
        /// 2) 当前会话内进程唯一 —— 防止同一用户重复打开；
        /// 3) 若配置了允许运行IP，校验本机IP —— 防止程序被部署到非授权电脑运行。
        /// 返回 true 表示应终止启动，reason 为提示信息。
        /// </summary>
        static bool StartupGuard(out string reason)
        {
            reason = null;

            // 2) 当前会话进程唯一
            var processName = Process.GetCurrentProcess().ProcessName;
            var items = Process.GetProcessesByName(processName);
            if (items != null && items.Length >= 2)
            {
                reason = LanguageManager.Instance["Startup_AlreadyRunning"];
                return true;
            }

            // 1) 跨所有 Windows 用户会话的全局互斥（命名 Mutex 默认跨会话共享）
            string mutexName = "Global\\MPS.SingleInstance." + processName;
            bool createdNew;
            Mutex globalMutex = new Mutex(true, mutexName, out createdNew);
            if (!createdNew)
            {
                reason = LanguageManager.Instance["Startup_OtherSession"];
                return true;
            }
            // 持有 mutex 直到进程退出（通过静态字段防止被 GC 回收）
            _globalMutex = globalMutex;

            // 3) 允许运行IP校验（从系统配置读取，留空不校验）
            try
            {
                string allowed = MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.AllowedIP;
                if (!string.IsNullOrWhiteSpace(allowed))
                {
                    var allowedSet = new HashSet<string>(
                        allowed.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0),
                        StringComparer.OrdinalIgnoreCase);

                    var localIPs = System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName())
                        .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                        .Select(a => a.ToString())
                        .ToList();

                    if (!localIPs.Any(ip => allowedSet.Contains(ip)))
                    {
                        reason = LanguageManager.Instance.L("Startup_IPNotAllowed", string.Join(", ", localIPs), string.Join(", ", allowedSet));
                        return true;
                    }
                }
            }
            catch
            {
                // 配置读取异常时不阻塞启动，交由后续登录流程发现
            }

            return false;
        }

        // 持有跨会话互斥锁，防止被 GC 回收导致锁失效
        private static Mutex _globalMutex;
    }
}
