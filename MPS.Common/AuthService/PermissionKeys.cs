namespace MPS.Common.AuthService
{
    /// <summary>
    /// 权限关键字常量（对应 Menu.ElementName / 权限表中的权限键）。
    /// 统一维护，避免中英文混用、手写拼错。
    /// 注意：值对应数据库权限配置，如需调整必须同步修改权限数据。
    /// </summary>
    public static class PermissionKeys
    {
        // 用户管理
        public const string AddUser = "添加用户";
        public const string DeleteUser = "删除用户";
        public const string ExportUser = "导出用户";
        public const string ImportUser = "导入用户";

        // 角色管理
        public const string ManageRole = "管理角色关系";
        public const string EditMenus = "编辑管理菜单";
        public const string AddRole = "添加角色";
        public const string DeleteRole = "删除角色";

        // 系统设置
        public const string Save = "保存";
        public const string Reset = "重置";
        public const string Backup = "立即备份";
        public const string AddRow = "新增";
        public const string RemoveRow = "删除选中";

        // 变量表（PLC Tag）
        public const string AddGroup = "新增变量表";
        public const string DeleteGroup = "删除变量表";
        public const string AddTag = "添加Tag";
        public const string EditTag = "编辑Tag";
        public const string DeleteTag = "删除Tag";
        public const string SaveTag = "保存Tag";
        public const string EditAllTag = "EditAllTag";
        public const string WriteTag = "Btn_WriteTag";
        public const string ImportTag = "导入变量表";
        public const string ExportTag = "导出变量表";

        // MES
        public const string SaveMes = "保存MES";
        public const string ImportMes = "导入MES";
        public const string ExportMes = "导出MES";

        // PN 管理
        public const string AddPn = "AddPnButton";
        public const string RefreshPn = "RefreshPnButton";
        public const string DeletePn = "DeletePnButton";

        // 上传数据
        public const string Reupload = "重新上传";

        // 物料信息管理
        public const string MaterialAdd = "添加物料";
        public const string MaterialDelete = "删除物料";
        public const string MaterialEdit = "编辑物料";

        // 校验条码维护
        public const string CheckBarcodeUpdate = "更新条码";
        public const string CheckBarcodeEdit = "编辑条码";
    }
}