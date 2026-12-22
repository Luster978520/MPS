using System.Windows;
using System.Windows.Controls;
using MPS.Apps.Models;
using MPS.Apps.Services;

namespace MPS.Apps.Views
{
    /// <summary>
    /// MESCFGView.xaml 的交互逻辑（逻辑在 ViewModel，View 仅保留必要的交互）
    /// </summary>
    public partial class MESCFGView : UserControl
    {
        public MESCFGView(Prism.Events.IEventAggregator eventAggregator)
        {
            InitializeComponent();
            Loaded += (s, e) =>
            {
                PermissionController.RegisterPageControls(this);
                var appManager = AppManager.GetInstance();
                PermissionController.UpdatePagePermissions(this, appManager.UserInfo);
            };
            eventAggregator.GetEvent<MPS.Apps.UserInfoEvent>().Subscribe(user =>
            {
                PermissionController.UpdatePagePermissions(this, user);
            }, Prism.Events.ThreadOption.PublisherThread, false); // 弱引用订阅，避免视图实例被 EventAggregator 持有而无法回收
        }

        /// <summary>
        /// PasswordBox 不回写绑定源，这里用事件把值写回对应的 PasswordConfigItem。
        /// </summary>
        private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            var pwdBox = sender as PasswordBox;
            if (pwdBox?.DataContext is PasswordConfigItem configItem)
            {
                configItem.Value = pwdBox.Password;
            }
        }

        /// <summary>
        /// 密码框加载时，把已存密码以遮罩形式(圆点)回显，避免显示为空的密码框。
        /// </summary>
        private void PasswordBox_Loaded(object sender, RoutedEventArgs e)
        {
            var pwdBox = sender as PasswordBox;
            if (pwdBox?.DataContext is PasswordConfigItem configItem &&
                !string.IsNullOrEmpty(configItem.Value?.ToString()))
            {
                pwdBox.Password = configItem.Value.ToString();
            }
        }
    }
}