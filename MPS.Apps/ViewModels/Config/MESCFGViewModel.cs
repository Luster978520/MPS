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
using Prism.Events;
using MPS.Common;
using System.Windows.Input;
using MPS.Common.Models;
using MPS.BusinessCore;
using Prism.Services.Dialogs;
using System.Linq.Expressions;
using MPS.Common.AuthService.Services;
using CatlMesBase;
using System.Reflection;
using System.IO;
using MPS.Apps.Models;

namespace MPS.Apps.ViewModels
{
    public class MESCFGViewModel : PermissionAwareViewModelBase
    {
        private readonly IDialogService _dialogService;

        #region 属性
        private string _interfaceName;
        public string InterfaceName
        {
            get { return _interfaceName; }
            set { SetProperty(ref _interfaceName, value); }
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
                    LoadSettings();
                }
            }
        }

        private ObservableCollection<ConfigItem> _configItems;
        public ObservableCollection<ConfigItem> ConfigItems
        {
            get { return _configItems; }
            set { SetProperty(ref _configItems, value); }
        }

        #endregion

        #region 命令
        public ICommand SaveCommand { get; private set; }
        #endregion

        public bool CanSave => HasPermission(MPS.Common.AuthService.PermissionKeys.Save);

        public MESCFGViewModel(IDialogService dialogService, IEventAggregator eventAggregator)
            : base(eventAggregator)
        {
            _dialogService = dialogService;
            SaveCommand = new DelegateCommand(SaveSettings);
            InitializeMenuItems();
        }

        public void LoadSettings()
        {
            try
            {
                // 空条目（不调用 MES 的业务配置行没有 MES 段）直接跳过：
                // 用空段名去构造插件会往 MESCFG.ini 写一个无效空段。
                if (string.IsNullOrWhiteSpace(SelectedMenuItem?.Title))
                {
                    InterfaceName = "not found";
                    ConfigItems = new ObservableCollection<ConfigItem>();
                    return;
                }

                var mes = MesInterfaceManager.Instance.GetMesInvoke(SelectedMenuItem.Title);
                // 左上角直接显示功能说明（FunctionName），不显示接口内部名称
                var row = SystemConfigManager.Instance.Config.BusinessConfigs
                    .FirstOrDefault(r => string.Equals(r.SectionName, SelectedMenuItem.Title, StringComparison.OrdinalIgnoreCase));
                InterfaceName = row?.FunctionName ?? mes?.InterfaceName ?? "not found";

                ConfigItems = new ObservableCollection<ConfigItem>();
                LoadConfigItems(SelectedMenuItem.Title);
            }
            catch (Exception ex)
            {
                InterfaceName = "load failed: " + ex.Message;
                ConfigItems = new ObservableCollection<ConfigItem>();
            }
        }

        private void LoadConfigItems(string sectionName)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "MESCFG.ini");
            string[] result = IniFileHelper.ReadKeyValuePairs(sectionName, path);
            if (result == null || result.Length == 0)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["MES_SectionMissing"]);
                return;
            }

            var propertyDict = MesInterfaceManager.Instance.PropertyDictionary;

            foreach (var item in result)
            {
                var parts = item.Split(new[] { '=' }, 2);
                if (parts.Length < 2) continue;

                string name = parts[0].Trim();
                string value = parts[1].Trim();

                if (propertyDict.TryGetValue(name, out Type propertyType))
                {
                    var enumItems = Enum.GetValues(propertyType)
                        .Cast<Enum>()
                        .Select(x => x.ToString())
                        .ToList();
                    ConfigItems.Add(new EnumConfigItem
                    {
                        Name = name,
                        Label = name,
                        Items = enumItems,
                        SelectedValue = enumItems.Contains(value) ? value : enumItems.FirstOrDefault()
                    });
                }
                else
                {
                    // username/password 都按敏感字段用 PasswordBox 显示占位圆点（参考原始实现）
                    bool isSensitive = name.Equals("password", StringComparison.OrdinalIgnoreCase)
                                    || name.Equals("username", StringComparison.OrdinalIgnoreCase);
                    if (isSensitive)
                    {
                        ConfigItems.Add(new PasswordConfigItem
                        {
                            Name = name,
                            Label = name,
                            Value = value
                        });
                    }
                    else
                    {
                        ConfigItems.Add(new TextConfigItem
                        {
                            Name = name,
                            Label = name,
                            Value = value
                        });
                    }
                }
            }
        }

        private void SaveSettings()
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "MESCFG.ini");
            if (ConfigItems == null) return;

            foreach (var configItem in ConfigItems)
            {
                try
                {
                    IniFileHelper.WriteValue(SelectedMenuItem.Title, configItem.Name, configItem.Value?.ToString() ?? "", path);
                }
                catch (Exception ex)
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance.L("MES_SaveFail", ex.Message));
                    return;
                }
            }
            _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["MES_SaveSuccess"]);
        }

        private void InitializeMenuItems()
        {
            MenuItems = new ObservableCollection<MenuItem>();

            var interfaceNames = MesInterfaceManager.Instance.GetAllInterfaceNames();
            // 按 section 名去重，避免重复条目
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var interfaceName in interfaceNames)
            {
                if (!seen.Add(interfaceName)) continue;
                MenuItem menuItem = new MenuItem { Title = interfaceName, Icon = "API" };
                MenuItems.Add(menuItem);
            }

            if (MenuItems.Count == 0)
            {
                string[] sections = IniFileHelper.ReadSections(Path.Combine(Directory.GetCurrentDirectory(), "MESCFG.ini"));
                seen.Clear();
                // ReadSections 在文件不存在或文件中没有任何 [section] 时返回 null
                if (sections != null)
                {
                    foreach (var item in sections)
                    {
                        if (string.IsNullOrWhiteSpace(item)) continue;
                        if (!seen.Add(item)) continue;
                        MenuItem menuItem = new MenuItem { Title = item, Icon = "API" };
                        MenuItems.Add(menuItem);
                    }
                }
            }

            SelectedMenuItem = MenuItems.FirstOrDefault();
        }
    }
}