using Prism.Events;
using Prism.Mvvm;
using Prism.Regions;
using MPS.Common.AuthService.Model;
using MPS.Common;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MPS.Apps.ViewModels
{
    public class AuthMainViewModel : BindableBase, IRegionMemberLifetime, INavigationAware
    {
        public bool KeepAlive => false;

        public AuthMainViewModel(IEventAggregator eventAggregator, IRegionManager regionManager)
        {
            this.regionManager = regionManager;
            FuncList = new ObservableCollection<AuthTab>
            {
                new AuthTab("Auth_UserList", "UserView"),
                new AuthTab("Auth_RoleMgr", "RoleView"),
                new AuthTab("Auth_RoleRel", "RoleManagerView"),
            };
            _refreshKeys();
            // 语言切换时刷新 Tab 文字
            LanguageManager.Instance.LanguageChanged += OnLanguageChanged;
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;
        public void OnNavigatedTo(NavigationContext navigationContext) { }

        /// <summary>
        /// 离开页面时退订语言切换事件。
        /// 本类 KeepAlive=false，每次进入都会新建实例；LanguageManager 是长生命周期单例，
        /// 不退订会让旧实例被永久持有，内存与 GC 压力随进入次数持续增长。
        /// </summary>
        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            LanguageManager.Instance.LanguageChanged -= OnLanguageChanged;
        }

        private void OnLanguageChanged()
        {
            _refreshKeys();
        }

        private void _refreshKeys()
        {
            foreach (var t in FuncList)
                t.DisplayName = LanguageManager.Instance[t.Key];
        }

        /// <summary>
        /// 默认导航到"用户列表"。需在 View Loaded（UserRegion 已注册）后调用。
        /// </summary>
        public void InitializeNavigation()
        {
            SelectedTab = FuncList.FirstOrDefault(t => t.Key == "Auth_UserList");
            if (SelectedTab == null)
                SelectedTab = FuncList.FirstOrDefault();
        }

        private ObservableCollection<AuthTab> funcList;
        public ObservableCollection<AuthTab> FuncList
        {
            get { return funcList; }
            set { funcList = value; RaisePropertyChanged(); }
        }

        private AuthTab _selectedTab;
        private readonly IRegionManager regionManager;
        /// <summary>当前选中的 Tab 项（AuthTab）。TabControl.SelectedItem 绑定此对象。</summary>
        public AuthTab SelectedTab
        {
            get { return _selectedTab; }
            set
            {
                if (SetProperty(ref _selectedTab, value) && value != null)
                {
                    NavigateToSelectedView(value);
                }
            }
        }

        private void NavigateToSelectedView(AuthTab tab)
        {
            string viewName = tab?.ViewName;
            if (string.IsNullOrEmpty(viewName)) return;
            regionManager.Regions["UserRegion"].RequestNavigate(viewName);
        }

        /// <summary>Tab 模型：Key 用于导航匹配（稳定），DisplayName 由语言 key 动态解析</summary>
        public class AuthTab : System.ComponentModel.INotifyPropertyChanged
        {
            public string Key { get; }
            public string ViewName { get; }

            private string _displayName;
            public string DisplayName
            {
                get { return _displayName; }
                set
                {
                    if (_displayName != value)
                    {
                        _displayName = value;
                        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(DisplayName)));
                    }
                }
            }

            public AuthTab(string key, string viewName)
            {
                Key = key;
                ViewName = viewName;
            }

            public override string ToString() => DisplayName ?? Key;

            public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        }
    }
}