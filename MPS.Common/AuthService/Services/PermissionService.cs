using System.Linq;
using MPS.Common.AuthService.Model;

namespace MPS.Common.AuthService.Services
{
    /// <summary>
    /// 权限判断服务（纯逻辑，不依赖 View/控件）。
    /// 按 页面名 + 权限关键字 判断当前用户是否有操作权限。
    /// </summary>
    public static class PermissionService
    {
        /// <summary>
        /// 判断用户是否拥有指定页面、指定权限关键字的权限。
        /// </summary>
        /// <param name="user">当前登录用户（可能为 null）</param>
        /// <param name="pageName">视图/Xaml 所在页面名，对应 Menu.Page</param>
        /// <param name="elementName">权限关键字，对应 Menu.ElementName（沿用原按钮 Name）</param>
        public static bool HasPermission(UserInfo user, string pageName, string elementName)
        {
            if (user?.UserMenus == null) return false;
            return user.UserMenus.Any(m =>
                m.Page == pageName &&
                m.ElementName == elementName);
        }
    }
}