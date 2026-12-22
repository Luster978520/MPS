using System;
using System.ComponentModel;
using System.Reflection;
using Prism.Events;
using Prism.Mvvm;
using Prism.Regions;
using MPS.Common.AuthService;
using MPS.Common.AuthService.Model;
using MPS.Common.AuthService.Services;

namespace MPS.Apps.ViewModels
{
    /// <summary>
    /// 支持权限的 ViewModel 基类。
    /// 统一实现 IRegionMemberLifetime(KeepAlive=true，减少页面重建压力) + INavigationAware，
    /// 订阅 UserInfoEvent，用户变化时自动刷新所有 Can* 权限属性。
    /// 子类用法：
    ///   public bool CanAdd => HasPermission("添加用户");
    /// </summary>
    public abstract class PermissionAwareViewModelBase : BindableBase, IRegionMemberLifetime, INavigationAware
    {
        protected readonly IEventAggregator EventAggregator;

        /// <summary>当前登录用户（每次实时读取，保证登录/注销后权限即时生效）。</summary>
        protected UserInfo CurrentUser => MPS.Apps.AppManager.GetInstance()?.UserInfo;

        protected PermissionAwareViewModelBase(IEventAggregator eventAggregator)
        {
            EventAggregator = eventAggregator;
            // 弱引用订阅：导航离开(RemoveAll)导致视图被移除后，VM 无强引用即可被 GC，
            // 避免 EventAggregator 长期持有已废弃 VM 造成内存泄漏/实例累积。
            EventAggregator.GetEvent<UserInfoEvent>().Subscribe(OnUserChanged, ThreadOption.PublisherThread, false);
        }

        /// <summary>
        /// 判断当前用户是否拥有指定页面(即本 ViewModel 所在视图)下某权限关键字的权限。
        /// 管理员（role=Admin 或 Firstadmin）拥有所有权限，跳过细粒度检查。
        /// </summary>
        protected bool HasPermission(string elementName)
        {
            var user = CurrentUser;
            if (user == null) return false;

            // 管理员拥有所有权限，无需检查 UserMenus
            if (string.Equals(user.RoleName, "Admin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(user.Name, "Firstadmin", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return PermissionService.HasPermission(user, PageName, elementName);
        }

        /// <summary>当前对应 View 的类名(即 Menu.Page)。默认按约定：
        /// ViewModel 类名去 "ViewModel" 补 "View"（如 UserViewModel -> UserView）。
        /// 子类如命名不符可重写。</summary>
        protected virtual string PageName =>
            GetType().Name.Replace("ViewModel", "View");

        private void OnUserChanged(UserInfo user)
        {
            RaiseAllCanProperties();
            OnUserLoggedIn(user);
        }

        /// <summary>用户登录/切换后调用。子类可重写以刷新业务数据。</summary>
        protected virtual void OnUserLoggedIn(UserInfo user) { }

        /// <summary>
        /// 刷新所有 Can* 前缀的属性通知（用户登录切换后调用）。
        /// </summary>
        protected void RaiseAllCanProperties()
        {
            var props = GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
            foreach (var p in props)
            {
                if (p.PropertyType == typeof(bool) && p.Name.StartsWith("Can"))
                {
                    RaisePropertyChanged(p.Name);
                }
            }

            // 派生的只读/可用性属性（如 PageReadOnly => !CanSave）不以 Can 开头，
            // 上面按前缀筛选不会通知到，若不额外刷新，登录后输入框会一直保持初始只读状态。
            RaiseDerivedStateProperties();
        }

        /// <summary>
        /// 刷新由 Can* 派生的界面状态属性。子类重写时先调用 base，再补充自己的派生属性。
        /// </summary>
        protected virtual void RaiseDerivedStateProperties() { }

        public bool KeepAlive => false;

        public virtual void OnNavigatedTo(NavigationContext navigationContext)
        {
            // 每次导航进入时刷新权限（KeepAlive=false 重建后确保 Can* 正确）
            RaiseAllCanProperties();
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        public virtual void OnNavigatedFrom(NavigationContext navigationContext) { }
    }
}