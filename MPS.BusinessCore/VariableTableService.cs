using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MPS.Common;
using MPS.Common.AuthService.Model;
using MPS.Tool;

namespace MPS.BusinessCore
{
    /// <summary>
    /// 变量表数据库访问服务。集中封装对 TagDefEntity 的增删改查，
    /// UI/业务层通过本服务操作变量表，不直接写 ORM。变更后自动重建 PLC Group。
    /// </summary>
    public static class VariableTableService
    {
        /// <summary>
        /// 获取指定 GroupName 的所有变量定义。
        /// </summary>
        public static List<TagDefinition> GetDefinitions(string groupName)
        {
            if (string.IsNullOrWhiteSpace(groupName)) return new List<TagDefinition>();
            return DbContext.GetConfigDb()
                .Queryable<TagDefEntity>()
                .Where(x => x.GroupName == groupName)
                .OrderBy(x => x.Id)
                .ToList()
                .Select(ToDto)
                .ToList();
        }

        /// <summary>
        /// 获取所有已配置的 GroupName（去重）。
        /// </summary>
        public static List<string> GetAllGroupNames()
        {
            return DbContext.GetConfigDb()
                .Queryable<TagDefEntity>()
                .Select(x => x.GroupName)
                .Distinct()
                .ToList();
        }

        /// <summary>
        /// 新增变量定义（校验 GroupName 内 TagName 唯一）。
        /// 成功后重建该 Group 的 PLC 连接。
        /// </summary>
        public static bool Add(string groupName, TagDefinition def, out string error)
        {
            error = "";
            try
            {
                var exist = DbContext.GetConfigDb().Queryable<TagDefEntity>()
                    .Any(x => x.GroupName == groupName && x.TagName == def.TagName);
                if (exist)
                {
                    error = $"变量 [{def.TagName}] 已存在";
                    return false;
                }

                DbContext.GetConfigDb().Insertable(new TagDefEntity
                {
                    GroupName = groupName,
                    TagName = def.TagName,
                    Protocol = def.Protocol ?? "SIEMENSS7",
                    IP = def.IP,
                    DataType = def.DataType,
                    DbNumber = def.DbNumber,
                    StartAddress = def.StartAddress,
                    Length = def.Length,
                    Bit = def.Bit,
                    Remark = def.Remark
                }).ExecuteCommand();

                // 自动同步 MesTagConfig
                SyncMesConfigForGroup(groupName, GetTagNames(groupName));
                PnGroupManager.Instance.RefreshGroup(groupName);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 更新变量定义。
        /// </summary>
        public static bool Update(string groupName, string originalTagName, TagDefinition def, out string error)
        {
            error = "";
            try
            {
                var entity = DbContext.GetConfigDb().Queryable<TagDefEntity>()
                    .First(x => x.GroupName == groupName && x.TagName == originalTagName);
                if (entity == null)
                {
                    error = $"变量 [{originalTagName}] 不存在";
                    return false;
                }

                // 若改名后与其它冲突
                if (!string.Equals(originalTagName, def.TagName, StringComparison.OrdinalIgnoreCase))
                {
                    var clash = DbContext.GetConfigDb().Queryable<TagDefEntity>()
                        .Any(x => x.GroupName == groupName && x.TagName == def.TagName && x.Id != entity.Id);
                    if (clash)
                    {
                        error = $"变量 [{def.TagName}] 已存在";
                        return false;
                    }
                }

                entity.TagName = def.TagName;
                entity.Protocol = def.Protocol ?? "SIEMENSS7";
                entity.IP = def.IP;
                entity.DataType = def.DataType;
                entity.DbNumber = def.DbNumber;
                entity.StartAddress = def.StartAddress;
                entity.Length = def.Length;
                entity.Bit = def.Bit;
                entity.Remark = def.Remark;
                DbContext.GetConfigDb().Updateable(entity).ExecuteCommand();

                // 若改名，同步 MesTagConfig 的 TagName
                if (!string.Equals(originalTagName, def.TagName, StringComparison.OrdinalIgnoreCase))
                {
                    var oldConfigs = DbContext.GetConfigDb().Queryable<MesTagConfig>()
                        .Where(x => x.GroupName == groupName && x.TagName == originalTagName)
                        .ToList();
                    foreach (var c in oldConfigs)
                    {
                        c.TagName = def.TagName;
                        DbContext.GetConfigDb().Updateable(c).ExecuteCommand();
                    }
                }

                PnGroupManager.Instance.RefreshGroup(groupName);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 删除变量定义，并同步清理关联的 MesTagConfig（所有 PN）。
        /// 被系统业务配置(TagName)引用时禁止删除并提示。
        /// </summary>
        public static bool Delete(string groupName, string tagName, out string error)
        {
            error = "";
            try
            {
                // 检查该 TagName 是否被系统业务配置引用（GroupName 匹配）
                var referenced = MPS.Common.SystemConfigManager.Instance.Config.BusinessConfigs.Any(c =>
                    !string.IsNullOrWhiteSpace(c.ConfigFile) &&
                    Path.GetFileNameWithoutExtension(c.ConfigFile).Equals(groupName, StringComparison.OrdinalIgnoreCase));
                if (referenced)
                {
                    error = $"变量 [{tagName}] 所在工序已被业务配置绑定，若删除会影响业务执行，请先在【系统设置-业务配置】移除绑定后再删除";
                    return false;
                }

                var db = DbContext.GetConfigDb();
                var result = db.Ado.UseTran(() =>
                {
                    db.Deleteable<TagDefEntity>()
                        .Where(x => x.GroupName == groupName && x.TagName == tagName)
                        .ExecuteCommand();

                    db.Deleteable<MesTagConfig>()
                        .Where(x => x.GroupName == groupName && x.TagName == tagName)
                        .ExecuteCommand();
                });

                if (!result.IsSuccess)
                {
                    error = result.ErrorMessage;
                    return false;
                }

                PnGroupManager.Instance.RefreshGroup(groupName);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

/// <summary>
    /// 批量替换变量表（导入场景）。删除+插入在同一事务内，失败时整体回滚，避免部分写入。
    /// </summary>
    public static bool ReplaceAll(string groupName, List<TagDefinition> defs)
        {
            try
            {
                var db = DbContext.GetConfigDb();
                var result = db.Ado.UseTran(() =>
                {
                    db.Deleteable<TagDefEntity>()
                        .Where(x => x.GroupName == groupName)
                        .ExecuteCommand();

                    foreach (var d in defs)
                    {
                        db.Insertable(new TagDefEntity
                        {
                            GroupName = groupName,
                            TagName = d.TagName,
                            Protocol = d.Protocol ?? "SIEMENSS7",
                            IP = d.IP,
                            DataType = d.DataType,
                            DbNumber = d.DbNumber,
                            StartAddress = d.StartAddress,
                            Length = d.Length,
                            Bit = d.Bit,
                            Remark = d.Remark
                        }).ExecuteCommand();
                    }
                });

                if (!result.IsSuccess)
                {
                    System.Diagnostics.Debug.WriteLine($"VariableTableService.ReplaceAll failed: {result.ErrorMessage}");
                    return false;
                }

                // 事务外同步 MesTagConfig（独立连接，不影响主事务回滚）
                SyncMesConfigForGroup(groupName, defs.Select(d => d.TagName));
                PnGroupManager.Instance.RefreshGroup(groupName);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"VariableTableService.ReplaceAll failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 新建变量表分组（向数据库插入一条占位变量，保证 GetGroup 可构建）。
        /// GroupName 类似原文件名（不含扩展名）。
        /// </summary>
        public static bool CreateGroup(string groupName, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(groupName))
            {
                error = "变量表名称不能为空";
                return false;
            }

            var exist = DbContext.GetConfigDb().Queryable<TagDefEntity>()
                .Any(x => x.GroupName == groupName);
            if (exist)
            {
                error = $"变量表 [{groupName}] 已存在";
                return false;
            }

            try
            {
                DbContext.GetConfigDb().Insertable(new TagDefEntity
                {
                    GroupName = groupName,
                    TagName = "SFC",
                    Protocol = "SIEMENSS7",
                    IP = "192.168.1.100",
                    DataType = "STRING",
                    DbNumber = 1,
                    StartAddress = 0,
                    Length = 24,
                    Bit = 0
                }).ExecuteCommand();
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 删除变量表分组（含变量定义 + 关联 MesTagConfig）。
        /// 被业务配置引用时禁止删除。
        /// </summary>
        public static bool DeleteGroup(string groupName, out string error)
        {
            error = "";
            // 检查系统业务配置是否引用
            var referenced = MPS.Common.SystemConfigManager.Instance.Config.BusinessConfigs.Any(c =>
                !string.IsNullOrWhiteSpace(c.ConfigFile) &&
                Path.GetFileNameWithoutExtension(c.ConfigFile).Equals(groupName, StringComparison.OrdinalIgnoreCase));
            if (referenced)
            {
                error = $"变量表 [{groupName}] 已被业务配置引用，无法删除\n请先在【系统设置-业务配置】中移除对应配置";
                return false;
            }

            try
            {
                var db = DbContext.GetConfigDb();
                var result = db.Ado.UseTran(() =>
                {
                    db.Deleteable<TagDefEntity>()
                        .Where(x => x.GroupName == groupName)
                        .ExecuteCommand();
                    db.Deleteable<MesTagConfig>()
                        .Where(x => x.GroupName == groupName)
                        .ExecuteCommand();
                });

                if (!result.IsSuccess)
                {
                    error = result.ErrorMessage;
                    return false;
                }

                PnGroupManager.Instance.RefreshGroup(groupName);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 变量表变动后自动同步 MesTagConfig：为该 group 下所有 PN 清理已删除的 TagName、补齐新增的默认配置。
        /// </summary>
        public static void SyncMesConfigForGroup(string groupName, IEnumerable<string> currentTagNames)
        {
            try
            {
                var names = (currentTagNames ?? new string[0])
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var pnList = PnGroupManager.Instance.GetAllConfiguredPnList();
                foreach (var pn in pnList)
                {
                    // 清理该 PN 该 group 下、已不在变量表中的旧配置
                    DbContext.GetConfigDb().Deleteable<MesTagConfig>()
                        .Where(x => x.Pn == pn && x.GroupName == groupName && !names.Contains(x.TagName))
                        .ExecuteCommand();

                    // 补齐变量表有但该 PN 缺失的默认配置
                    var existing = DbContext.GetConfigDb().Queryable<MesTagConfig>()
                        .Where(x => x.Pn == pn && x.GroupName == groupName)
                        .Select(x => x.TagName).ToList()
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);

                    foreach (var tagName in names)
                    {
                        if (!existing.Contains(tagName))
                        {
                            DbContext.GetConfigDb().Insertable(new MesTagConfig
                            {
                                Pn = pn,
                                GroupName = groupName,
                                TagName = tagName,
                                MesName = tagName,
                                MesDataType = 0,
                                LowerLimit = 0,
                                UpperLimit = 0,
                                IsChecked = false,
                                IsUpload = false,
                                DataGroup = "",
                                CreatedTime = DateTime.Now
                            }).ExecuteCommand();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SyncMesConfigForGroup failed: {ex.Message}");
            }
        }

        /// <summary>获取该 group 当前所有 TagName（用于同步 MesTagConfig）。</summary>
        private static List<string> GetTagNames(string groupName)
        {
            return DbContext.GetConfigDb()
                .Queryable<TagDefEntity>()
                .Where(x => x.GroupName == groupName)
                .Select(x => x.TagName)
                .ToList();
        }

        private static TagDefinition ToDto(TagDefEntity e)
        {
            return new TagDefinition
            {
                GroupName = e.GroupName,
                TagName = e.TagName,
                Protocol = e.Protocol,
                IP = e.IP,
                DataType = e.DataType,
                DbNumber = e.DbNumber,
                StartAddress = e.StartAddress,
                Length = e.Length,
                Bit = e.Bit,
                Remark = e.Remark
            };
        }
    }
}