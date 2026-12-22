using System;
using System.Collections.Generic;
using System.Linq;
using MPS.Common.AuthService;
using MPS.Common.AuthService.Model;
using MPS.Common.AuthService.Services;

namespace MPS.Apps.Services
{
    /// <summary>
    /// 集中注册 Menu 权限表（不依赖页面打开/实例化）。
    /// 启动时把各页面的按钮权限关键字一次性幂等写入 Menu 表。
    /// </summary>
    public static class MenuRegistrationService
    {
        private static bool _registered;

        /// <summary>页面 -> [显示名, 权限关键字]，权限关键字与页面按钮的 Name/x:Name 一致。</summary>
        private static readonly Dictionary<string, List<string[]>> _pageButtons =
            new Dictionary<string, List<string[]>>
            {
                ["UserView"] = new List<string[]>
                {
                    new[] { "Auth_AddUser", "添加用户" },
                    new[] { "Auth_DelUser", "删除用户" },
                    new[] { "Auth_ExportUser", "导出用户" },
                    new[] { "Auth_ImportUser", "导入用户" }
                },
                ["RoleView"] = new List<string[]>
                {
                    new[] { "Auth_AddRole", "添加角色" },
                    new[] { "Auth_DelRole", "删除角色" },
                    new[] { "Auth_EditMenu", "编辑管理菜单" }
                },
                ["RoleManagerView"] = new List<string[]>
                {
                    new[] { "Auth_MgrRoleRel", "管理角色关系" }
                },
                ["PlcTagView"] = new List<string[]>
                {
                    new[] { "Plc_AddPn", "AddPnButton" },
                    new[] { "Plc_RefreshPn", "RefreshPnButton" },
                    new[] { "Plc_AddTag", "添加Tag" },
                    new[] { "Plc_NewGroup", "新增变量表" },
                    new[] { "Plc_DelGroup", "删除变量表" },
                    new[] { "Plc_EditTag", "编辑Tag" },
                    new[] { "Plc_DelTag", "删除Tag" },
                    new[] { "Plc_SaveTag", "保存Tag" },
                    new[] { "Plc_BatchEditTag", "EditAllTag" },
                    new[] { "Plc_SaveMes", "保存MES" },
                    new[] { "Plc_ImportTag", "导入变量表" },
                    new[] { "Plc_ExportTag", "导出变量表" },
                    new[] { "Plc_ImportMes", "导入MES" },
                    new[] { "Plc_ExportMes", "导出MES" },
                    new[] { "Plc_Write", "Btn_WriteTag" }
                },
                ["UploadDataView"] = new List<string[]>
                {
                    new[] { "Data_Reupload", "重新上传" }
                },
                ["MaterialInfoView"] = new List<string[]>
                {
                    new[] { "Material_Add", "添加物料" },
                    new[] { "Material_Delete", "删除物料" },
                    new[] { "Material_Edit", "编辑物料" }
                },
                ["CheckBarcodeView"] = new List<string[]>
                {
                    new[] { "CheckBarcode_Update", "更新条码" },
                    new[] { "CheckBarcode_Edit", "编辑条码" }
                },
                ["MESCFGView"] = new List<string[]>
                {
                    new[] { "Settings_Save", "保存" }
                },
                ["SystemSettingsView"] = new List<string[]>
                {
                    new[] { "Settings_Backup", "立即备份" },
                    new[] { "Settings_Reset2", "重置" },
                    new[] { "Settings_Save", "保存" },
                    new[] { "Settings_Add", "新增" },
                    new[] { "Settings_DeleteSel", "删除选中" }
                }
            };

        public static void EnsureRegistered()
        {
            if (_registered) return;

            try
            {
                MPS.Common.DbContext.GetInstance();
                var authService = new AuthService();
                var lang = LanguageManager.Instance;

                // FR-06：未启用的专用页面不注册权限关键字，避免权限表堆积无效数据。
                // 注意：只剔除「未启用的专用页」。
                // 默认页面与不在登记表中的页面（如 RoleView / RoleManagerView 子页签）必须照旧注册，
                // 否则角色管理相关按钮权限会全部失效（AC-01 零变化要求）。
                var disabledSpecial = LayoutRegistry.GetDisabledSpecialPageNames();

                int registered = 0;
                var skipped = new List<string>();

                foreach (var kvp in _pageButtons)
                {
                    string page = kvp.Key;
                    if (disabledSpecial.Contains(page)) { skipped.Add(page); continue; }

                    foreach (var btn in kvp.Value)
                    {
                        authService.AddMenu(new Menu
                        {
                            Page = page,
                            SubPage = lang[btn[0]],
                            ElementName = btn[1]
                        });
                        registered++;
                    }
                }

                _registered = true;

                // 正常的注册数量、启用页面清单属于常规信息，不写入运行日志。
                // 「未登记权限关键字」的页面属于正常设计（其按钮始终可用，不做权限控制），
                // 因此不再作为告警输出；真正需要关注的注册失败见下方 catch。
            }
            catch (Exception ex)
            {
                // 权限注册失败必须可追溯：原先静默 catch 会让按钮全灰却无从排查
                try
                {
                    MPS.Common.DbContext.ErrorK("", "Log_LayoutPermissionRegisterFail", 9999, "Layout", ex.Message);
                }
                catch { }
            }
        }

        /// <summary>
        /// 返回在 <c>_pageButtons</c> 中没有任何权限关键字登记的页面名（R2 启动自检用）。
        /// 这些页面的按钮会全部呈禁用态，需在接入时补权限关键字。
        /// </summary>
        public static List<string> GetPagesWithoutPermission(IEnumerable<string> pageNames)
        {
            var result = new List<string>();
            if (pageNames == null) return result;

            foreach (var name in pageNames)
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (!_pageButtons.ContainsKey(name))
                    result.Add(name);
            }
            return result;
        }
    }
}
