using Prism.Mvvm;
using MPS.Apps.Services;

namespace MPS.Apps.ViewModels
{
    /// <summary>
    /// 系统设置页「工位界面布局」的一个页面勾选项。
    ///
    /// 默认页面（日志、MES 配置等）始终启用，界面上只读展示、不可取消勾选；
    /// 专用页面按勾选状态写入 <c>StationSettings.EnabledPages</c>，重启生效。
    /// </summary>
    public class PageToggleItem : BindableBase
    {
        private readonly PageDescriptor _descriptor;
        private bool _isEnabled;

        public PageToggleItem(PageDescriptor descriptor, bool isEnabled)
        {
            _descriptor = descriptor;
            _isEnabled = descriptor.IsDefault || isEnabled;
        }

        /// <summary>配置中使用的稳定标识（写入 EnabledPages 的值）。</summary>
        public string Key => _descriptor.Key;

        /// <summary>界面显示名：语言文件优先，缺失时回退中文名（不会显示语言键名）。</summary>
        public string Title => LayoutRegistry.GetTitle(_descriptor);

        /// <summary>菜单图标（MaterialDesign PackIcon Kind）。</summary>
        public string Icon => _descriptor.Icon;

        /// <summary>true = 默认页面，始终启用，界面上不可取消勾选。</summary>
        public bool IsDefault => _descriptor.IsDefault;

        /// <summary>默认页面显示「始终启用」提示文本的可见性。</summary>
        public System.Windows.Visibility DefaultBadgeVisibility =>
            IsDefault ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        /// <summary>是否启用。默认页面强制为 true，setter 直接忽略 false。</summary>
        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                if (_descriptor.IsDefault && !value) return;
                SetProperty(ref _isEnabled, value);
            }
        }
    }
}
