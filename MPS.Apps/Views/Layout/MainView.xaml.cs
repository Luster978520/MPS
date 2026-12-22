using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MPS.Apps.ViewModels;
using Prism.Regions;
using System.ComponentModel;

namespace MPS.Apps.Views
{
    /// <summary>
    /// MainView.xaml 的交互逻辑
    /// </summary>
    public partial class MainView : Window
    {
        private MainViewModel _vm;
        IRegionManager regionManager;

        public MainView(IRegionManager region)
        {
            InitializeComponent();

            regionManager = region;
            _vm = (MainViewModel)DataContext;


            //事件订阅  同步语言选择   注册菜单权限相关信息  初始化页面导航
            this.Loaded += (s, e) =>
            {
                // 确保语言下拉框与当前选中语言同步
                var current = LanguageManager.Instance.SupportedLanguages
                    .FirstOrDefault(l => l.Code == LanguageManager.Instance.CurrentLanguage);
                if (current != null)
                    LanguageComboBox.SelectedItem = current;
                // 集中注册 Menu 权限表（一次）
                MPS.Apps.Services.MenuRegistrationService.EnsureRegistered();
                // ContentRegion 此时已注册，执行首次导航
                _vm?.InitializeNavigation();
            };

            // 统一拦截所有关闭入口（按钮关闭 / Alt+F4 / 任务栏 / 系统关闭），
            // 弹窗确认是否要退出程序；按钮路径已确认的（ConfirmedExit=true）直接放行，避免重复提示。
            this.Closing += MainWindow_Closing;
        }

        /// <summary>
        /// 关闭前的确认：未经过“已确认退出”标志的关闭一律拦截并询问用户。
        /// 按钮关闭已确认（ConfirmedExit=true，见 CloseWindow）时直接放行，避免重复提示。
        /// </summary>
        private void MainWindow_Closing(object sender, CancelEventArgs e)
        {
            if (App.ConfirmedExit || App.IsShuttingDown) return;   // 已确认/已在关闭流程，直接放行

            // 关闭过程中禁止再弹窗（关闭期弹窗会触发 Window.VerifyNotClosing 异常）
            var confirmResult = MessageBox.Show(
                LanguageManager.Instance["Main_ExitPrompt"],
                LanguageManager.Instance["Common_Confirm"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirmResult != MessageBoxResult.Yes)
            {
                e.Cancel = true;   // 用户选择不退出，取消关闭
                return;
            }

            App.ConfirmedExit = true;   // 置位，本次确认后放行（覆盖 Alt+F4 / 任务栏 / 系统关闭等入口）
            // 放行前先停掉后台 PLC 轮询等线程，避免其与 WeakEventTable 关闭清理跨线程交错
            App.StopBackgroundBeforeShutdown();
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.GetPosition(this).Y <= 80 && e.LeftButton == MouseButtonState.Pressed)
            {
                this.DragMove();
            }
        }

        /// <summary>
        /// 无边框窗口最大化时限制到工作区（保留任务栏），避免覆盖任务栏。
        /// </summary>
        private void MainWindow_StateChanged(object sender, System.EventArgs e)
        {
            if (WindowState != WindowState.Maximized) return;

            // 获取工作区（不含任务栏）
            var workArea = SystemParameters.WorkArea;
            // 设置窗口位置和大小到工作区
            Left = workArea.Left;
            Top = workArea.Top;
            MaxWidth = workArea.Width;
            MaxHeight = workArea.Height;
            Width = workArea.Width;
            Height = workArea.Height;
        }
    }
}
