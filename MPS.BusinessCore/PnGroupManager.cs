using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MPS.Tool;
using MPS.Common;

namespace MPS.BusinessCore
{
    public class PnGroupManager
    {
        private static PnGroupManager _instance;
        private static readonly object _lock = new object();
        private readonly Dictionary<string, Group> _defaultGroups;
        private readonly string _baseConfigPath;
        private readonly Server _plcServer;

        public static PnGroupManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                            _instance = new PnGroupManager();
                    }
                }
                return _instance;
            }
        }

        private PnGroupManager()
        {
            _defaultGroups = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
            _baseConfigPath = Path.Combine(Directory.GetCurrentDirectory(), "Config");
            _plcServer = Server.GetInstance();
        }

        /// <summary>
        /// 获取Group（变量表来自数据库 TagDefinition，按 GroupName 缓存）。
        /// </summary>
        public Group GetGroup(string groupName)
        {
            lock (_lock)
            {
                if (_defaultGroups.TryGetValue(groupName, out var group))
                    return group;

                try
                {
                    var defs = LoadDefinitionsFromDb(groupName);
                    if (defs == null || defs.Count == 0)
                    {
                        DbContext.ErrorK("PnGroupManager", "Log_PnTagTableEmpty", 9999, groupName, groupName);
                        return null;
                    }

                    group = new Group(groupName, _plcServer, defs);
                    _defaultGroups[groupName] = group;
                    return group;
                }
                catch (Exception ex)
                {
                    DbContext.ErrorK("PnGroupManager", "Log_PnLoadGroupFail", 9999, groupName, groupName, ex.Message);
                    return null;
                }
            }
        }

        /// <summary>
        /// 变量表变更后重建 Group（停止旧轮询 + 清除缓存，下次 GetGroup 从数据库重建并重新连接）。
        /// </summary>
        public void RefreshGroup(string groupName)
        {
            lock (_lock)
            {
                if (_defaultGroups.TryGetValue(groupName, out var old))
                {
                    old.Shutdown();
                    _defaultGroups.Remove(groupName);
                }
            }
        }

        /// <summary>
        /// 重建所有 PLC Group（释放旧连接 + 清除缓存）。下次 GetGroup 重新从数据库读取变量定义并连接 PLC。
        /// 用于 PLC 模拟开关切换后立即生效。
        /// </summary>
        public void RefreshAllGroups()
        {
            List<Group> olds;
            lock (_lock)
            {
                olds = _defaultGroups.Values.ToList();
                _defaultGroups.Clear();
            }
            // 并行关闭：原实现逐个 Shutdown(内部 Task.WaitAll 最多 2 秒) 串行累加，
            // 多个 Group 时启动/切换模拟模式的卡顿成倍放大。改为并行，总耗时≈单次上限。
            if (olds.Count == 0) return;
            Parallel.ForEach(olds, g =>
            {
                try { g.Shutdown(); } catch { }
            });
        }

        /// <summary>
        /// 从数据库读取指定 GroupName 的变量定义并转为 DTO。
        /// </summary>
        private List<TagDefinition> LoadDefinitionsFromDb(string groupName)
        {
            var entities = DbContext.GetConfigDb()
                .Queryable<MPS.Common.AuthService.Model.TagDefEntity>()
                .Where(x => x.GroupName == groupName)
                .OrderBy(x => x.Id)
                .ToList();

            return entities.Select(e => new TagDefinition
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
            }).ToList();
        }

        /// <summary>
        /// 获取所有已配置的Group
        /// </summary>
        public List<Group> GetAllGroups()
        {
            var result = new List<Group>();
            var expectedNames = GetExpectedGroupNames();
            foreach (var name in expectedNames)
            {
                var group = GetGroup(name);
                if (group != null)
                    result.Add(group);
            }
            return result;
        }

        public bool IsPnConfigured(string pn)
        {
            if (string.IsNullOrEmpty(pn)) return false;
            if (pn == "默认") return true;
            try
            {
                return DbContext.GetConfigDb().Queryable<MPS.Common.AuthService.Model.MesTagConfig>()
                    .Any(x => x.Pn == pn);
            }
            catch { return false; }
        }

        /// <summary>
        /// 获取所有已配置的PN列表（从数据库 MesTagConfig 表 distinct Pn，包括"默认"在最前）
        /// </summary>
        public List<string> GetAllConfiguredPnList()
        {
            var pnList = new List<string> { "默认" };
            try
            {
                var dbPns = DbContext.GetConfigDb()
                    .Queryable<MPS.Common.AuthService.Model.MesTagConfig>()
                    .Where(x => x.Pn != null && x.Pn.Trim() != "")
                    .Select(x => x.Pn)
                    .Distinct()
                    .ToList();

                DbContext.Info("PnGroupManager", $"GetAllConfiguredPnList: DB returned {dbPns.Count} PNs: [{string.Join(", ", dbPns)}]", 0, "System");

                foreach (var pn in dbPns)
                {
                    string p = pn?.Trim() ?? "";
                    if (!string.IsNullOrEmpty(p) && !p.Equals("默认", StringComparison.OrdinalIgnoreCase)
                        && !pnList.Contains(p))
                        pnList.Add(p);
                }
            }
            catch (Exception ex)
            {
                DbContext.Error("PnGroupManager", $"GetAllConfiguredPnList failed: {ex.Message}", 9999, "System");
            }
            return pnList;
        }

        /// <summary>
        /// 添加新PN：从指定模板PN复制MesTagConfig数据库记录。
        /// templatePn 为空时回退到「默认」PN。
        /// </summary>
        public bool AddPnConfig(string pn, out string errorMessage)
            => AddPnConfig(pn, null, out errorMessage);

        /// <summary>
        /// 添加新PN：从指定模板PN复制MesTagConfig数据库记录。
        /// </summary>
        /// <param name="pn">新PN号</param>
        /// <param name="templatePn">模板PN，为空则取「默认」</param>
        /// <param name="errorMessage">失败原因</param>
        public bool AddPnConfig(string pn, string templatePn, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (string.IsNullOrEmpty(pn))
            {
                errorMessage = "PN号不能为空";
                return false;
            }
            if (IsPnConfigured(pn))
            {
                errorMessage = $"PN[{pn}]已存在配置";
                return false;
            }

            // 模板PN：显式指定优先，否则回退「默认」
            string source = string.IsNullOrWhiteSpace(templatePn) ? "默认" : templatePn.Trim();
            if (string.Equals(source, pn.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = $"模板PN不能与新PN相同[{pn}]";
                return false;
            }

            try
            {
                var templateConfigs = DbContext.GetConfigDb()
                    .Queryable<MPS.Common.AuthService.Model.MesTagConfig>()
                    .Where(x => x.Pn == source)
                    .ToList();

                if (templateConfigs.Count == 0)
                {
                    errorMessage = $"模板PN[{source}]没有可复制的配置";
                    return false;
                }

                foreach (var cfg in templateConfigs)
                {
                    DbContext.GetConfigDb().Insertable(new MPS.Common.AuthService.Model.MesTagConfig
                    {
                        Pn = pn,
                        GroupName = cfg.GroupName,
                        TagName = cfg.TagName,
                        MesName = cfg.MesName,
                        MesDataType = cfg.MesDataType,
                        LowerLimit = cfg.LowerLimit,
                        UpperLimit = cfg.UpperLimit,
                        IsChecked = cfg.IsChecked,
                        IsUpload = cfg.IsUpload,
                        DataGroup = cfg.DataGroup,
                        CreatedTime = DateTime.Now
                    }).ExecuteCommand();
                }

                errorMessage = $"PN[{pn}]配置创建成功";
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = $"创建PN配置失败: {ex.Message}";
                return false;
            }
        }

        public List<string> GetExpectedGroupNames()
        {
            try
            {
                var configs = SystemConfigManager.Instance.Config.BusinessConfigs;
                return configs
                    .Where(x => !string.IsNullOrWhiteSpace(x.ConfigFile))
                    .Select(x => Path.GetFileNameWithoutExtension(x.ConfigFile))
                    .ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        /// <summary>
        /// 删除指定 PN 的 MES 配置：删除该 Pn 下所有 MesTagConfig 数据库记录，
        /// 并清理本地文件夹（若存在）与 PLC 组缓存。返回值 + 结果信息。
        /// </summary>
        public bool DeletePnConfig(string pn, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (string.IsNullOrEmpty(pn))
            {
                errorMessage = "PN号不能为空";
                return false;
            }
            if (pn.Trim().Equals("默认", StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "默认PN不允许删除";
                return false;
            }

            try
            {
                int deleted = DbContext.GetConfigDb()
                    .Deleteable<MPS.Common.AuthService.Model.MesTagConfig>()
                    .Where(x => x.Pn == pn)
                    .ExecuteCommand();

                string pnDir = Path.Combine(_baseConfigPath, "Mes", pn);
                if (Directory.Exists(pnDir))
                {
                    try { Directory.Delete(pnDir, true); } catch { }
                }

                errorMessage = $"PN[{pn}]配置已删除（删除 {deleted} 条记录）";
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = $"删除PN配置失败: {ex.Message}";
                return false;
            }
        }
    }
}
