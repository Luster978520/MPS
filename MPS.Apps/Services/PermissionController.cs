using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MPS.Common.AuthService;
using MPS.Common.AuthService.Model;
using MPS.Common.AuthService.Services;
using Menu = MPS.Common.AuthService.Model.Menu;

namespace MPS.Apps.Services
{
    /// <summary>
    /// 页面控件权限应用器（View 层）。
    /// 仅用于尚未迁移到 ViewModel 权限绑定的遗留 View；
    /// 新代码请改用 PermissionAwareViewModelBase + PermissionService + Can* 绑定。
    /// </summary>
    public static class PermissionController
    {
        public static void RegisterPageControls(UserControl currentPage)
        {
            var authService = new MPS.Common.AuthService.Services.AuthService();
            string pageName = currentPage.GetType().Name;

            var buttons = GetChildControls<Button>(currentPage);
            foreach (var button in buttons)
            {
                if (string.IsNullOrEmpty(button.Name)) continue;
                authService.AddMenu(new Menu
                {
                    Page = pageName,
                    SubPage = button.Content?.ToString(),
                    ElementName = button.Name
                });
            }
        }

        public static void UpdatePagePermissions(UserControl currentPage, UserInfo user)
        {
            string pageName = currentPage.GetType().Name;
            var buttons = GetChildControls<Button>(currentPage);
            foreach (var button in buttons)
            {
                if (string.IsNullOrEmpty(button.Name))
                {
                    button.IsEnabled = true;
                    continue;
                }
                button.IsEnabled = PermissionService.HasPermission(user, pageName, button.Name);
            }
        }

        private static IEnumerable<T> GetChildControls<T>(DependencyObject depObj)
            where T : DependencyObject
        {
            if (depObj == null) yield break;

            // 反射读取 View 的所有 x:Name 字段（InitializeComponent 生成的 .g.cs 字段），
            // 不依赖视觉树/逻辑树，对未加载的控件也有效（启动时集中注册）。
            var fields = depObj.GetType()
                .GetFields(System.Reflection.BindingFlags.Instance |
                           System.Reflection.BindingFlags.NonPublic |
                           System.Reflection.BindingFlags.Public);

            foreach (var f in fields)
            {
                object val;
                try { val = f.GetValue(depObj); }
                catch { continue; }

                if (val is Button b &&
                    (b.TemplatedParent == null || !b.Name?.StartsWith("PART_") == true))
                {
                    if (val is T bt) yield return bt;
                    continue;
                }

                if (val is T t)
                    yield return t;
            }
        }
    }
}