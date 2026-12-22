using MPS.BusinessCore.Business;
using MPS.Tool;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MPS.Common;
using MPS.Common.Models;

namespace MPS.BusinessCore
{
    public class BusinessDic
    {
        /// <summary>初始化时缺失的变量表文件（配置引用但找不到），供 UI 启动提示。</summary>
        public static List<string> MissingTagFiles { get; } = new List<string>();

        public Dictionary<string, IPlcInProcess> ProcessDics { get; private set; }
        public List<Group> PlcGroups { get; set; } = new List<Group>();
        public Server PlcServer = Server.GetInstance();

        private readonly Dictionary<string, Type> _businessTypes;

        public BusinessDic()
        {
            _businessTypes = LoadAllBusinessTypes();
            Initialize();
        }

        /// <summary>
        /// 扫描业务逻辑类（IPlcInProcess 的非抽象实现）。
        ///
        /// 业务类全部编译在本程序集（MPS.BusinessCore）内，直接扫执行程序集即可，
        /// 只遍历 40 余个类型，开销可忽略。
        /// </summary>
        private Dictionary<string, Type> LoadAllBusinessTypes()
        {
            var result = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);

            Type[] types;
            try
            {
                types = Assembly.GetExecutingAssembly().GetTypes();
            }
            catch (ReflectionTypeLoadException tle)
            {
                types = tle.Types.Where(t => t != null).ToArray();
            }

            foreach (var type in types)
            {
                if (type == null) continue;
                if (!typeof(IPlcInProcess).IsAssignableFrom(type) || type.IsInterface || type.IsAbstract)
                    continue;
                result[type.Name] = type;
            }

            return result;
        }

        public IPlcInProcess Create(string businessType, string groupName, string mesInterface)
        {
            if (!_businessTypes.TryGetValue(businessType, out var type))
                throw new ArgumentException("business type not found: " + businessType);

            var constructor = type.GetConstructor(new[] { typeof(string), typeof(string) });
            if (constructor == null)
                throw new MissingMethodException("no matching constructor for: " + businessType);

            return (IPlcInProcess)constructor.Invoke(new object[] { groupName, mesInterface });
        }

        /// <summary>获取所有业务逻辑类名(供系统设置下拉列表)</summary>
        public List<string> GetAllBusinessTypeNames()
        {
            return _businessTypes.Keys.OrderBy(x => x).ToList();
        }

        /// <summary>
        /// 纯扫描 IPlcInProcess 实现类名，不创建实例、不初始化。
        /// 供系统设置下拉列表使用，避免触发 PLC 连接副作用。
        /// 业务类全部编译在本程序集内，直接扫执行程序集即可。
        /// </summary>
        public static readonly object ScanLock = new object();
        private static List<string> _cachedBusinessTypes;

        public static List<string> ScanBusinessTypeNames()
        {
            if (_cachedBusinessTypes != null)
                return _cachedBusinessTypes;

            lock (ScanLock)
            {
                if (_cachedBusinessTypes != null)
                    return _cachedBusinessTypes;

                var types = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

                foreach (var type in GetTypesSafeStatic(Assembly.GetExecutingAssembly()))
                    CollectIp(type, types);

                _cachedBusinessTypes = types.Keys.OrderBy(x => x).ToList();
                return _cachedBusinessTypes;
            }
        }

        private static void CollectIp(Type type, Dictionary<string, bool> types)
        {
            if (type == null || type.IsInterface || type.IsAbstract) return;
            if (!typeof(IPlcInProcess).IsAssignableFrom(type)) return;
            if (!types.ContainsKey(type.Name)) types[type.Name] = true;
        }

        /// <summary>
        /// 判断指定业务类名是否需要调用 MES 接口。
        /// 通过反射读取 RequiresMes（读取基类默认值 true，不创建实例、不触发 PLC 连接）。
        /// 未知类型统一返回 true，保持与旧行为一致（宁可多校验，不漏校验）。
        /// </summary>
        public static bool RequiresMes(string businessType)
        {
            if (string.IsNullOrWhiteSpace(businessType)) return true;

            try
            {
                foreach (var type in GetTypesSafeStatic(Assembly.GetExecutingAssembly()))
                {
                    if (type == null || type.IsInterface || type.IsAbstract) continue;
                    if (!typeof(IPlcInProcess).IsAssignableFrom(type)) continue;
                    if (!string.Equals(type.Name, businessType, StringComparison.OrdinalIgnoreCase)) continue;

                    var prop = type.GetProperty(nameof(IPlcInProcess.RequiresMes));
                    if (prop == null) return true;

                    // RequiresMes 是只读属性：实例化一次只为取其值。
                    // 这些业务类构造函数只保存两个字符串字段，无副作用。
                    var ctor = type.GetConstructor(new[] { typeof(string), typeof(string) });
                    if (ctor == null) return true;
                    object instance = ctor.Invoke(new object[] { "", "" });
                    return (bool)(prop.GetValue(instance) ?? true);
                }
            }
            catch
            {
                // 反射失败时按“需要 MES”处理，避免误放过校验
            }
            return true;
        }

        private static Type[] GetTypesSafeStatic(Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException tle) { return tle.Types.Where(t => t != null).ToArray(); }
            catch { return new Type[0]; }
        }

        private void Initialize()
        {
            ProcessDics = new Dictionary<string, IPlcInProcess>();
            MissingTagFiles.Clear();

            var configs = SystemConfigManager.Instance.Config.BusinessConfigs;
            var seenGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in configs)
            {
                // 跳过不完整的占位行（未配置配置文件或业务逻辑类）
                if (string.IsNullOrWhiteSpace(row.ConfigFile) ||
                    string.IsNullOrWhiteSpace(row.BusinessType))
                {
                    continue;
                }

                try
                {
                    // 从数据库变量表(TagDefinition)加载（PnGroupManager 缓存重建）
                    string groupName = Path.GetFileNameWithoutExtension(row.ConfigFile);
                    Group group = PnGroupManager.Instance.GetGroup(groupName);
                    if (group == null)
                    {
                        if (!MissingTagFiles.Contains(groupName))
                            MissingTagFiles.Add(groupName);
                        DbContext.ErrorK("BusinessDic", "Log_PlcTagTableNotFound", 9999, "BusinessDic", groupName);
                        continue;
                    }

                    // 同一 group 只创建一个业务实例（多行配置对应多个接口，由 GetInterfaceName(step) 按 Step 取）
                    if (!seenGroups.Add(group.GroupName))
                        continue;

                    IPlcInProcess process = Create(row.BusinessType, group.GroupName, row.SectionName);
                    if (process != null)
                    {
                        ProcessDics.Add(group.GroupName, process);
                        PlcGroups.Add(group);
                    }
                }
                catch (Exception ex)
                {
                    DbContext.Error("BusinessDic", "init failed [" + row.ConfigFile + "]: " + ex.Message, 9999, "BusinessDic");
                }
            }
        }

        /// <summary>
        /// 运行时重建 ProcessDics + PlcGroups（模拟开关切换时调用）。
        /// </summary>
        public void Reload()
        {
            PlcGroups.Clear();
            ProcessDics?.Clear();
            MissingTagFiles.Clear();

            var configs = SystemConfigManager.Instance.Config.BusinessConfigs;
            var seenGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in configs)
            {
                if (string.IsNullOrWhiteSpace(row.ConfigFile) ||
                    string.IsNullOrWhiteSpace(row.BusinessType))
                {
                    continue;
                }

                try
                {
                    string groupName = Path.GetFileNameWithoutExtension(row.ConfigFile);
                    Group group = PnGroupManager.Instance.GetGroup(groupName);
                    if (group == null)
                    {
                        if (!MissingTagFiles.Contains(groupName))
                            MissingTagFiles.Add(groupName);
                        continue;
                    }

                    // 同一 group 只创建一个业务实例
                    if (!seenGroups.Add(group.GroupName))
                        continue;

                    IPlcInProcess process = Create(row.BusinessType, group.GroupName, row.SectionName);
                    if (process != null)
                    {
                        ProcessDics.Add(group.GroupName, process);
                        PlcGroups.Add(group);
                    }
                }
                catch { }
            }
        }
    }
}
