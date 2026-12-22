using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Controls;
using MPS.Apps.ViewModels;
using MPS.Apps.Views;
using MPS.Common;
using MPS.Common.Models;

namespace MPS.Apps.Services
{
    /// <summary>
    /// 一个可导航页面的登记项。
    /// </summary>
    public class PageDescriptor
    {
        /// <summary>配置中使用的稳定标识（英文、无空格），如 Spray。大小写不敏感。</summary>
        public string Key { get; set; }

        /// <summary>语言文件中的菜单键，如 Menu_Spray。</summary>
        public string MenuKey { get; set; }

        /// <summary>语言键缺失时显示的中文名。不得为键名。</summary>
        public string FallbackTitle { get; set; }

        /// <summary>菜单图标（MaterialDesign PackIcon Kind 字符串）。</summary>
        public string Icon { get; set; }

        /// <summary>页面类型，必须是 UserControl。</summary>
        public Type ViewType { get; set; }

        /// <summary>视图模型类型。</summary>
        public Type ViewModelType { get; set; }

        /// <summary>true = 默认界面，始终启用；false = 专用页面，按配置启用。</summary>
        public bool IsDefault { get; set; }
    }

    /// <summary>
    /// 页面登记表：集中登记所有可导航页面，驱动动态注册、动态菜单与系统设置页的勾选列表。
    ///
    /// 新增专用界面（见开发规范）只需在此追加一条 <see cref="PageDescriptor"/>，
    /// 不需要改 <c>App.xaml.cs</c> 的注册逻辑或 <c>MainViewModel</c> 的菜单构造逻辑。
    ///
    /// 登记顺序即菜单顺序（默认在前、专用在后）。
    /// </summary>
    public static class LayoutRegistry
    {
        /// <summary>
        /// 全部页面登记项，顺序即菜单顺序。
        /// 前 7 项必须与改造前硬编码菜单顺序完全一致（AC-01 门禁）。
        /// </summary>
        private static readonly List<PageDescriptor> _all = new List<PageDescriptor>
        {
            new PageDescriptor { Key = "Log",       MenuKey = "Menu_Log",       FallbackTitle = "日志",      Icon = "FileDocument",   ViewType = typeof(LogView),            ViewModelType = typeof(LogViewModel),            IsDefault = true },
            new PageDescriptor { Key = "MESCFG",    MenuKey = "Menu_MES",       FallbackTitle = "MES 配置",  Icon = "ServerNetwork",  ViewType = typeof(MESCFGView),         ViewModelType = typeof(MESCFGViewModel),         IsDefault = true },
            new PageDescriptor { Key = "UploadData",MenuKey = "Menu_Data",      FallbackTitle = "数据查询",  Icon = "DatabaseSearch", ViewType = typeof(UploadDataView),     ViewModelType = typeof(UploadDataViewModel),     IsDefault = true },
            new PageDescriptor { Key = "PlcTag",    MenuKey = "Menu_PLC",       FallbackTitle = "PLC 变量表",Icon = "Chip",           ViewType = typeof(PlcTagView),         ViewModelType = typeof(PlcTagViewModel),         IsDefault = true },
            new PageDescriptor { Key = "Operation", MenuKey = "Menu_Operation", FallbackTitle = "操作记录",  Icon = "History",        ViewType = typeof(UcOperationView),    ViewModelType = typeof(UcOperationViewModel),    IsDefault = true },
            new PageDescriptor { Key = "User",      MenuKey = "Menu_User",      FallbackTitle = "用户管理",  Icon = "AccountMultiple",ViewType = typeof(AuthMainView),       ViewModelType = typeof(AuthMainViewModel),       IsDefault = true },
            new PageDescriptor { Key = "Settings",  MenuKey = "Menu_Settings",  FallbackTitle = "系统设置",  Icon = "Cog",            ViewType = typeof(SystemSettingsView), ViewModelType = typeof(SystemSettingsViewModel), IsDefault = true },

            // 物料信息管理：按工位启用（系统设置页勾选），数据存本地配置库 MaterialInfo 表
            new PageDescriptor { Key = "Material",  MenuKey = "Menu_Material",  FallbackTitle = "物料信息管理", Icon = "PackageVariantClosed", ViewType = typeof(MaterialInfoView), ViewModelType = typeof(MaterialInfoViewModel), IsDefault = false },

            // 曲线记录：显示实时曲线（数据来自 CurveProcessRecord 表 / 实时缓存，采集结束时另导出 CSV）
            new PageDescriptor { Key = "Curve",     MenuKey = "Menu_Curve",     FallbackTitle = "曲线记录", Icon = "ChartLine", ViewType = typeof(CurveView), ViewModelType = typeof(CurveViewModel), IsDefault = false },

            // 校验条码维护：维护电芯校验用条码（更新 = 调 MES 释放一枚新条码），存 DB 库 CheckBarcode 表（单行）
            new PageDescriptor { Key = "CheckBarcode", MenuKey = "Menu_CheckBarcode", FallbackTitle = "校验条码维护", Icon = "BarcodeScan", ViewType = typeof(CheckBarcodeView), ViewModelType = typeof(CheckBarcodeViewModel), IsDefault = false },
        };

        /// <summary>
        /// 全部登记项（只读快照，顺序即菜单顺序）。
        /// </summary>
        public static IReadOnlyList<PageDescriptor> All => _all;

        /// <summary>
        /// 未启用的专用页面 View 名集合（权限注册过滤用）。
        ///
        /// 只包含 <see cref="PageDescriptor.IsDefault"/> = false 且不在 EnabledPages 中的页面。
        /// 默认页面与不在登记表中的页面（如 RoleView / RoleManagerView 子页签）**不会**出现在结果中，
        /// 保证默认行为零变化（AC-01）。
        /// </summary>
        public static HashSet<string> GetDisabledSpecialPageNames()
        {
            var enabled = new HashSet<string>(
                GetEnabled().Where(p => !p.IsDefault).Select(p => p.ViewType.Name),
                StringComparer.OrdinalIgnoreCase);

            var disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var page in _all)
            {
                if (page.IsDefault) continue;
                if (!enabled.Contains(page.ViewType.Name))
                    disabled.Add(page.ViewType.Name);
            }
            return disabled;
        }

        /// <summary>
        /// 本次运行实际启用的页面：默认页（按登记顺序）在前 + 配置启用的专用页（按登记顺序）在后。
        /// EnabledPages 为 null / 空 / 含未登记 Key 时只返回默认页，不抛异常。
        /// </summary>
        public static List<PageDescriptor> GetEnabled()
        {
            List<string> configured;
            try
            {
                configured = SystemConfigManager.Instance?.Config?.StationSettings?.EnabledPages;
            }
            catch
            {
                configured = null;
            }

            // 去重（大小写不敏感）+ 忽略空白项
            var enabledKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (configured != null)
            {
                foreach (var k in configured)
                {
                    if (!string.IsNullOrWhiteSpace(k))
                        enabledKeys.Add(k.Trim());
                }
            }

            var result = new List<PageDescriptor>();
            foreach (var page in _all)
            {
                if (page.IsDefault || enabledKeys.Contains(page.Key ?? ""))
                    result.Add(page);
            }
            return result;
        }

        /// <summary>
        /// 配置中未登记的 Key（用于启动告警）。空白项不计入。
        /// </summary>
        public static List<string> GetUnknownKeys()
        {
            var unknown = new List<string>();
            List<string> configured;
            try
            {
                configured = SystemConfigManager.Instance?.Config?.StationSettings?.EnabledPages;
            }
            catch
            {
                return unknown;
            }

            if (configured == null) return unknown;

            var known = new HashSet<string>(_all.Select(p => p.Key ?? ""), StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in configured)
            {
                if (string.IsNullOrWhiteSpace(k)) continue;
                string key = k.Trim();
                if (known.Contains(key)) continue;
                if (!seen.Add(key)) continue;
                unknown.Add(key);
            }
            return unknown;
        }

        /// <summary>
        /// 启动自检：ViewModel 命名是否符合 <c>XxxViewModel</c> → <c>XxxView</c> 约定。
        /// 不符时 <c>PermissionAwareViewModelBase.PageName</c> 推导会错，导致权限判断失效。
        /// 返回不合规的说明列表，由调用方记日志。
        /// </summary>
        public static List<string> CheckNamingConvention()
        {
            var problems = new List<string>();
            foreach (var page in _all)
            {
                if (page.ViewType == null || page.ViewModelType == null)
                {
                    problems.Add("Key[" + page.Key + "] 未配置 ViewType 或 ViewModelType");
                    continue;
                }
                if (!typeof(UserControl).IsAssignableFrom(page.ViewType))
                    problems.Add("Key[" + page.Key + "] 的 ViewType 不是 UserControl：" + page.ViewType.Name);

                string expected = page.ViewModelType.Name.Replace("ViewModel", "View");
                if (!string.Equals(expected, page.ViewType.Name, StringComparison.Ordinal))
                {
                    problems.Add("Key[" + page.Key + "] 命名不符约定：ViewModel[" + page.ViewModelType.Name
                                 + "] 推导为 [" + expected + "]，实际 View 为 [" + page.ViewType.Name + "]");
                }
            }
            return problems;
        }

        /// <summary>拼出「本次启用页面：Log,MESCFG,…」的日志文本（NFR-04）。</summary>
        public static string DescribeEnabled()
        {
            return string.Join(",", GetEnabled().Select(p => p.Key));
        }

        /// <summary>
        /// 取页面的界面显示标题：优先语言文件，缺失时回退 <see cref="PageDescriptor.FallbackTitle"/>。
        ///
        /// 注意不能用 <c>LanguageManager</c> 的索引器：索引器缺键返回键名本身，
        /// 会直接把「Menu_Material」这样的键名显示给用户。这里用 <c>Get()</c>（缺键返回 null）判断。
        /// </summary>
        public static string GetTitle(PageDescriptor page)
        {
            if (page == null) return "";
            try
            {
                string text = LanguageManager.Instance.Get(page.MenuKey, LanguageManager.Instance.CurrentLanguage);
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
            catch
            {
            }
            return page.FallbackTitle;
        }
    }
}
