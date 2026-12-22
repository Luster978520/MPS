using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Configuration;
using CatlMesBase;
using MPS.Common;
using MPS.Common.Models;

namespace MPS.BusinessCore
{
    public class MesInterfaceManager
    {
        private static MesInterfaceManager _instance;
        private static readonly object _lock = new object();
        private readonly string _mesCfgPath;

        /// <summary>
        /// 命名空间前缀(如 "dataCollectForSfcEx") -> MesInvoke 类型
        /// 启动时动态扫描所有 MES 接口 DLL 构建，新增接口库零代码改动。
        /// </summary>
        private Dictionary<string, Type> _invokeTypes;

        private static readonly Random _ngRand = new Random();

        /// <summary>按配置的 MES 仿真 NG 率（0-100）随机判定本次模拟调用是否产生 NG。</summary>
        private static bool NgRolled()
        {
            try
            {
                double rate = MPS.Common.SystemConfigManager.Instance.Config.MesSimulationNgRate;
                if (rate <= 0) return false;
                if (rate >= 100) return true;
                return _ngRand.Next(0, 100) < (int)rate;
            }
            catch { return false; }
        }

        public bool bMesSimulation { get; set; }
        public Dictionary<string, Type> PropertyDictionary { get; private set; }
        public Dictionary<string, string> ShoporderPnDic { get; private set; }

        public static MesInterfaceManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                            _instance = new MesInterfaceManager();
                    }
                }
                return _instance;
            }
        }

        private MesInterfaceManager()
        {
            _mesCfgPath = Path.Combine(Directory.GetCurrentDirectory(), "MESCFG.ini");
            ShoporderPnDic = new Dictionary<string, string>();
            // 运行时开关从 MesSimulation 静态属性读取（App 启动时已强制设为 false）
            bMesSimulation = MesSimulation.Enabled;
            // 启动即注入系统配置的 MESLOG 写盘根路径，确保 MES 接口插件 MESLOG 走配置目录而非默认 D:\MESLOG
            var mesLog = SystemConfigManager.Instance.Config?.LogSettings?.MesLogPath;
            if (!string.IsNullOrWhiteSpace(mesLog))
                MesInvokeBase.ConfiguredMesLogPath = mesLog.Trim().TrimEnd('\\', '/');
            // 注入 MESLOG 报文落盘方向（Vertical 纵向 / Horizontal 横向）
            ApplyMesLogLayout();
            RegisterInterfaceAssemblyResolver();
            LoadMesInterfaceTypes();
            InitPropertyDictionary();
        }

        private static bool _resolverRegistered;

        /// <summary>
        /// 注册程序集解析回调：接口库位于 Plugins\Mes 子目录，不在程序根目录，
        /// CLR 默认探测路径找不到它们的依赖（如 CatlMesBase），必须在此按名从该目录补加载。
        /// 命中前先查已加载同名程序集，保证全进程只有一份（重复加载会产生同名类型无法强转的隐蔽故障）。
        /// 应在程序启动最早期调用（任何接口库类型被 JIT 之前），幂等。
        /// </summary>
        public static void RegisterInterfaceAssemblyResolver()
        {
            if (_resolverRegistered) return;
            _resolverRegistered = true;

            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                try
                {
                    string simpleName = new AssemblyName(args.Name).Name;
                    if (string.IsNullOrEmpty(simpleName)) return null;

                    // 1) 已加载的直接复用
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        try
                        {
                            if (string.Equals(asm.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase))
                                return asm;
                        }
                        catch { }
                    }

                    // 2) 从接口目录补加载
                    string candidate = Path.Combine(MesPluginDir, simpleName + ".dll");
                    if (File.Exists(candidate)) return Assembly.LoadFrom(candidate);

                    return null;
                }
                catch { return null; }
            };
        }

        /// <summary>把 SystemConfig 的 MesLogLayout 注入到 TxtFile（保存设置后调用即时生效）。</summary>
        public static void ApplyMesLogLayout()
        {
            try
            {
                var layout = SystemConfigManager.Instance.Config?.LogSettings?.MesLogLayout;
                CatlMesBase.TxtFile.Layout = string.IsNullOrWhiteSpace(layout) ? "Vertical" : layout.Trim();
            }
            catch { }
        }

        /// <summary>运行时设置 MES 模拟开关（系统设置界面保存时调用）。</summary>
        public void SetMesSimulation(bool enabled)
        {
            bMesSimulation = enabled;
            MesSimulation.Enabled = enabled;
        }

        /// <summary>
        /// 加载业务配置中实际引用的 MES 接口 DLL。
        /// 只从 Plugins\Mes 目录读取（不再扫描源码树 CATLMESInterface\*\bin\Debug），
        /// 保证全进程同名程序集只存在一份——否则业务类强转 List&lt;T&gt; 会因类型不一致失败。
        /// 显著降低启动内存占用（CATLMESInterface 由数十个接口 DLL 组成，全加载可多占数十MB）。
        /// 配置引用的库全部定位成功即返回；否则退化为加载 Plugins\Mes 全部 DLL 兜底。
        /// </summary>
        private void LoadMesInterfaceTypes()
        {
            _invokeTypes = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);

            string mesDir = MesPluginDir;
            bool mesDirExists = Directory.Exists(mesDir);

            // 1. 先尝试仅加载配置中引用的接口 DLL
            var referencedLibs = SystemConfigManager.Instance.Config.BusinessConfigs
                .Select(c => c.MesInterfaceLib)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (mesDirExists && referencedLibs.Count > 0)
            {
                bool allFound = true;
                foreach (var lib in referencedLibs)
                {
                    string dllPath = FindInterfaceDll(mesDir, lib);
                    if (dllPath == null)
                    {
                        allFound = false;
                        DbContext.ErrorK("插件加载", "Log_MesDllNotFound", 9999, "System", lib, mesDir);
                        break;
                    }
                    try
                    {
                        RegisterInvokeTypes(GetOrLoadAssembly(dllPath));
                    }
                    catch
                    {
                        allFound = false;
                        break;
                    }
                }

                // 引用库全部定位成功即返回（否则走全量兜底保证功能不缺失）
                if (allFound && _invokeTypes.Count > 0)
                    return;
            }

            // 2. 兜底：加载 Plugins\Mes 下全部 DLL（配置未引用 / 库名与 DLL 名不一致时）
            if (mesDirExists)
            {
                foreach (var dll in ListInterfaceDlls(mesDir))
                {
                    try
                    {
                        RegisterInvokeTypes(GetOrLoadAssembly(dll));
                    }
                    catch { }
                }
            }

            // 已加载程序集兜底
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                RegisterInvokeTypes(asm);
            }
        }

        /// <summary>MES 接口库所在子目录（相对程序运行目录）。</summary>
        private static string MesPluginDir =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "Mes");

        /// <summary>列出接口目录下的全部 DLL（目录不存在返回空数组）。</summary>
        private static string[] ListInterfaceDlls(string dir)
        {
            try
            {
                return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.dll") : new string[0];
            }
            catch
            {
                return new string[0];
            }
        }

        /// <summary>
        /// 按路径加载接口 DLL：先查已加载同名程序集，没有才 LoadFrom。
        /// 保证同名程序集全进程只出现一份——重复加载会产生同名类型无法强转的隐蔽故障。
        /// </summary>
        private Assembly GetOrLoadAssembly(string dllPath)
        {
            string simpleName = Path.GetFileNameWithoutExtension(dllPath);

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (string.Equals(asm.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase))
                        return asm;
                }
                catch { }
            }

            try { return Assembly.LoadFrom(dllPath); }
            catch { return null; }
        }

        /// <summary>
        /// 在插件目录 Plugins\Mes 中按 [MesInterfaceLib] 库名定位对应接口 DLL。
        /// 匹配规则：精确 DLL 名 → 忽略大小写 → 文件名包含库名。
        /// </summary>
        private string FindInterfaceDll(string mesDir, string lib)
        {
            string libName = Path.GetFileName(lib);
            if (string.IsNullOrWhiteSpace(libName)) return null;

            // 1) 精确 DLL 名
            string candidate = Path.Combine(mesDir, libName + ".dll");
            if (File.Exists(candidate)) return candidate;

            // 2) 忽略大小写 / 文件名包含库名（兼容历史库名与 DLL 名不完全一致的配置）
            string[] all;
            try { all = Directory.GetFiles(mesDir, "*.dll"); }
            catch { return null; }

            return all.FirstOrDefault(d =>
                       string.Equals(Path.GetFileNameWithoutExtension(d), libName, StringComparison.OrdinalIgnoreCase))
                   ?? all.FirstOrDefault(d =>
                       Path.GetFileNameWithoutExtension(d).IndexOf(libName, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>
        /// 按库名就地补加载接口类型（运行期兜底）。
        /// 场景：程序启动后用户在 MES 配置里新增了一行、引用了此前未使用的接口类库，
        /// 启动时的预加载不包含它，_invokeTypes 里查不到——此时按库名在 Plugins\Mes 定位 DLL、
        /// 加载并注册，无需重启程序。
        /// 成功返回注册到的类型；找不到 DLL 或其中没有 MesInvoke 类时返回 null。
        /// </summary>
        private Type TryRegisterInvokeType(string lib)
        {
            if (string.IsNullOrWhiteSpace(lib)) return null;

            string mesDir = MesPluginDir;
            if (!Directory.Exists(mesDir)) return null;

            string dllPath;
            try { dllPath = FindInterfaceDll(mesDir, lib); }
            catch { return null; }

            if (dllPath == null)
            {
                DbContext.ErrorK("插件加载", "Log_MesDllNotFound", 9999, "System", lib, mesDir);
                return null;
            }

            try
            {
                RegisterInvokeTypes(GetOrLoadAssembly(dllPath));
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("插件加载", "Log_MesInterfaceInstantiateFailed", 9999, "System", lib, ex.Message);
                return null;
            }

            // RegisterInvokeTypes 以类型命名空间为键；正常与库名一致，
            // 若不一致（历史库名与命名空间不同）则回退到按 DLL 中唯一的 MesInvoke 类注册。
            if (_invokeTypes.TryGetValue(lib, out var type)) return type;

            foreach (var kv in _invokeTypes)
            {
                if (string.Equals(Path.GetFileNameWithoutExtension(dllPath),
                        kv.Value.Assembly.GetName().Name, StringComparison.OrdinalIgnoreCase))
                {
                    _invokeTypes[lib] = kv.Value;
                    return kv.Value;
                }
            }
            return null;
        }

        private void RegisterInvokeTypes(Assembly asm)
        {
            if (asm == null) return;

            Type[] types;
            try
            {
                types = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException tle)
            {
                types = tle.Types.Where(t => t != null).ToArray();
            }
            catch
            {
                return;
            }

            foreach (var type in types)
            {
                if (type.IsAbstract || type.IsInterface || type.Name != "MesInvoke") continue;
                if (!typeof(MesInvokeBase).IsAssignableFrom(type)) continue;

                // 类型所在命名空间即配置里的 MesInterfaceLib
                var ns = type.Namespace;
                if (!string.IsNullOrWhiteSpace(ns))
                {
                    ns = ns.Trim();
                    if (!_invokeTypes.ContainsKey(ns))
                        _invokeTypes[ns] = type;
                }
            }
        }

        private void InitPropertyDictionary()
        {
            PropertyDictionary = new Dictionary<string, Type>();
            bool mesCfgExists = File.Exists(_mesCfgPath);

            foreach (var row in SystemConfigManager.Instance.Config.BusinessConfigs)
            {
                // 不调用 MES 的配置行（MES 类库/函数名留空）：不解析接口、不生成 MESCFG.ini 段，
                // 否则会用空 SectionName 去查接口并抛异常，留下无效的空段。
                if (string.IsNullOrWhiteSpace(row.SectionName))
                {
                    continue;
                }

                try
                {
                    var mes = GetMesInvoke(row.SectionName);
                    if (!mesCfgExists)
                        DbContext.Info("MesInterfaceManager", "MESCFG.ini section created: " + row.SectionName, 0, "System");
                    if (mes?.Model != null)
                    {
                        foreach (var prop in mes.Model.GetType().GetProperties())
                        {
                            if (prop.PropertyType.IsEnum)
                            {
                                string key = prop.Name.Replace("Field", "");
                                if (!PropertyDictionary.ContainsKey(key))
                                    PropertyDictionary[key] = prop.PropertyType;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    DbContext.Error("MesInterfaceManager", "InitPropertyDictionary failed for [" + row.SectionName + "]: " + ex.Message, 9999, "System");
                }
            }
        }

        public List<string> GetAllInterfaceNames()
        {
            // 只返回真正配置了 MES 接口的行；不调用 MES 的业务类（MES 类库/函数名为空）
            // 其 SectionName 会算成 "_"，若不过滤会在 MES 配置页多出一个无效条目，
            // 选中它还会让插件基类往 MESCFG.ini 里写一个空段。
            return SystemConfigManager.Instance.Config.BusinessConfigs
                .Where(r => !string.IsNullOrWhiteSpace(r.MesInterfaceLib)
                         && !string.IsNullOrWhiteSpace(r.FunctionName))
                .Select(r => r.SectionName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// 业务配置增删后调用：重建 PropertyDictionary（枚举映射），同步 MESCFG.ini 段与配置一致。
        /// </summary>
        public void ReloadBusinessConfigs()
        {
            try { InitPropertyDictionary(); } catch { }
        }

        /// <summary>从 MESCFG.ini 中删除指定 section（业务配置行删除后同步清理）。</summary>
        public void DeleteMesCfgSection(string sectionName)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sectionName)) return;
                CatlMesBase.IniFileHelper.DeleteSection(sectionName, _mesCfgPath);
            }
            catch { }
        }

        /// <summary>获取所有已识别的 MES 接口类库命名空间(供系统设置下拉列表)</summary>
        public List<string> GetAllMesInterfaceLibs()
        {
            // 下拉需列出所有可用库，而非仅当前配置引用的库
            var libs = ScanAllAvailableLibs();
            if (libs.Count > 0)
                return libs;
            return _invokeTypes.Keys.OrderBy(x => x).ToList();
        }

        /// <summary>
        /// 全量扫描已加载程序集及输出目录中所有 DLL，收集 MesInvoke 类型的命名空间（MES 接口库名）。
        /// 供系统设置-业务配置下拉选择新接口使用。仅反射类型，不创建实例。
        /// </summary>
        public List<string> ScanAllAvailableLibs()
        {
            var result = new List<string>();
            try
            {
                // 1. 已加载程序集
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try { CollectInvokeNamespaces(asm, result); } catch { }
                }

                // 2. 输出目录程序集
                if (Directory.Exists(AppDomain.CurrentDomain.BaseDirectory))
                {
                    foreach (var dll in Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, "*.dll"))
                    {
                        var asm = GetOrLoadAssembly(dll);
                        try { CollectInvokeNamespaces(asm, result); } catch { }
                    }
                }

                // 3. 接口库目录 Plugins\Mes（接口库的唯一存放位置，供界面下拉列出全部可用库）
                foreach (var dll in ListInterfaceDlls(MesPluginDir))
                {
                    var asm = GetOrLoadAssembly(dll);
                    try { CollectInvokeNamespaces(asm, result); } catch { }
                }
            }
            catch { }

            return result.Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static void CollectInvokeNamespaces(Assembly asm, List<string> result)
        {
            if (asm == null) return;
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException tle) { types = tle.Types.Where(t => t != null).ToArray(); }
            catch { return; }

            foreach (var type in types)
            {
                if (type.IsAbstract || type.IsInterface || type.Name != "MesInvoke") continue;
                if (!typeof(MesInvokeBase).IsAssignableFrom(type)) continue;
                var ns = type.Namespace;
                if (!string.IsNullOrWhiteSpace(ns))
                {
                    ns = ns.Trim();
                    if (!result.Contains(ns, StringComparer.OrdinalIgnoreCase))
                        result.Add(ns);
                }
            }
        }

        /// <summary>
        /// 按接口库的入参契约，把参数列表组装成该接口 <c>MesInvoke.GetResult</c> 期望的 <c>List&lt;object&gt;</c>。
        ///
        /// 各接口库的入参结构historically并不统一，集中在此适配，调用方不必再关心：
        ///   A. MiBatchdataCollectForSfc         → [ List&lt;sfcObj&gt; ]（参数挂在 sfcObj.parametricDataArray）
        ///   B. DataCollectForResourceInspectTask → [ List&lt;machineIntegrationParametricData&gt; ]（无 sfc）
        ///   C. 其余（dataCollectForSfcEx 等）    → [ sfc(string), List&lt;参数类&gt; ]
        /// 判定依据是接口程序集里是否存在 sfcObj 类型，以及是否声明了 SFC 入参（见 InterfaceNeedsSfc）。
        /// </summary>
        /// <returns>组装好的入参；失败返回 null（已记日志）。</returns>
        public List<object> BuildMesInputs(string interfaceName, string sfc,
            List<Tuple<string, string, int>> items)
        {
            if (items == null || items.Count == 0)
            {
                DbContext.ErrorK("插件加载", "Log_MesBuildParamsNoData", 9999, "System", interfaceName);
                return null;
            }

            MesInvokeBase mes;
            try
            {
                mes = GetMesInvoke(interfaceName);
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("插件加载", "Log_MesInterfaceInstantiateFailed", 9999, "System", interfaceName, ex.Message);
                return null;
            }

            var asm = mes.GetType().Assembly;
            var allTypes = GetTypesSafeOrEmpty(asm);

            // A. 需要 List<sfcObj> 的接口（当前仅 MiBatchdataCollectForSfc）
            var sfcObjType = allTypes.FirstOrDefault(t => t.Name == "sfcObj" && t.IsClass && !t.IsAbstract);
            if (sfcObjType != null)
            {
                var paramList = BuildParametricListCore(asm, allTypes, items, interfaceName);
                if (paramList == null) return null;

                var sfcObjList = WrapIntoSfcObjList(sfcObjType, sfc, paramList, interfaceName);
                return sfcObjList == null ? null : new List<object> { sfcObjList };
            }

            var dataList = BuildParametricListCore(asm, allTypes, items, interfaceName);
            if (dataList == null) return null;

            // B. 只吃参数列表、不要 sfc 的接口
            if (!InterfaceNeedsSfc(allTypes))
                return new List<object> { dataList };

            // C. 标准格式 [sfc, 参数列表]
            return new List<object> { sfc ?? string.Empty, dataList };
        }

        /// <summary>
        /// 判断接口的 GetResult 是否把 objs[0] 当 sfc 用。
        /// 依据：接口库里是否存在「标准格式」所需的 sfc 参数——即 GetResult 的源码约定。
        /// 由于无法在运行时读源码，这里按接口库登记表判定，未登记的默认需要 sfc（兼容多数存量接口）。
        /// </summary>
        private static readonly HashSet<string> InterfacesWithoutSfc = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DataCollectForResourceInspectTask",   // GetResult 直接把 objs[0] 当参数列表，不接收 sfc
            "MiBatchdataCollectForSfc",            // 走 List<sfcObj> 分支，不会到这里，登记以防结构变动
        };

        private static bool InterfaceNeedsSfc(Type[] allTypes)
        {
            // 用程序集名判定（GetMesInvoke 已确认类型来自该库）
            var asmName = allTypes.FirstOrDefault()?.Assembly.GetName().Name;
            return !(asmName != null && InterfacesWithoutSfc.Contains(asmName));
        }

        /// <summary>把参数三元组列表组装成接口库内参数类的 List（反射）。失败返回 null。</summary>
        private static object BuildParametricListCore(Assembly asm, Type[] allTypes,
            List<Tuple<string, string, int>> items, string interfaceName)
        {
            var t = ParametricClassNames
                .Select(n => allTypes.FirstOrDefault(x => x.Name == n && x.IsClass && !x.IsAbstract))
                .FirstOrDefault(x => x != null);

            if (t == null)
            {
                DbContext.ErrorK("插件加载", "Log_MesParamClassNotFound", 9999, "System",
                    asm.GetName().Name, interfaceName,
                    string.Join(LogLocalizer.Message("Common_ListSeparator"), ParametricClassNames));
                return null;
            }

            try
            {
                var nameP = t.GetProperty("name");
                var valP = t.GetProperty("value");
                var dtP = t.GetProperty("dataType");

                if (nameP == null || valP == null || dtP == null)
                {
                    DbContext.ErrorK("插件加载", "Log_MesParamClassMissingProp", 9999, "System",
                        t.FullName,
                        string.Join(LogLocalizer.Message("Common_ListSeparator"),
                            t.GetProperties().Select(p => p.Name)));
                    return null;
                }

                var listType = typeof(List<>).MakeGenericType(t);
                var list = Activator.CreateInstance(listType);
                var add = listType.GetMethod("Add");

                foreach (var it in items)
                {
                    var obj = Activator.CreateInstance(t);
                    nameP.SetValue(obj, it.Item1);
                    valP.SetValue(obj, it.Item2);
                    if (dtP.PropertyType.IsEnum)
                        dtP.SetValue(obj, Enum.ToObject(dtP.PropertyType, it.Item3));
                    add.Invoke(list, new object[] { obj });
                }
                return list;
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("插件加载", "Log_MesParamAssembleFailed", 9999, "System",
                    t.FullName, (ex.InnerException ?? ex).Message);
                return null;
            }
        }

        /// <summary>把参数列表包装成接口要求的 List&lt;sfcObj&gt;。失败返回 null（已记日志）。</summary>
        private static object WrapIntoSfcObjList(Type sfcObjType, string sfc, object paramList, string interfaceName)
        {
            try
            {
                var listType = paramList.GetType();
                var paramType = listType.IsGenericType ? listType.GetGenericArguments()[0] : null;
                if (paramType == null) return null;

                var src = (System.Collections.IList)paramList;
                var array = Array.CreateInstance(paramType, src.Count);
                src.CopyTo(array, 0);

                var sfcProp = sfcObjType.GetProperty("sfc");
                var arrProp = sfcObjType.GetProperty("parametricDataArray");
                if (sfcProp == null || arrProp == null)
                {
                    DbContext.ErrorK("插件加载", "Log_MesSfcObjMissingProp", 9999, "System",
                        interfaceName,
                        string.Join(LogLocalizer.Message("Common_ListSeparator"),
                            sfcObjType.GetProperties().Select(p => p.Name)));
                    return null;
                }

                var sfcObj = Activator.CreateInstance(sfcObjType);
                sfcProp.SetValue(sfcObj, sfc ?? string.Empty);
                arrProp.SetValue(sfcObj, array);
                // ncCodeArray 保持默认 null：本项目不上传 NC 码

                var sfcObjListType = typeof(List<>).MakeGenericType(sfcObjType);
                var list = Activator.CreateInstance(sfcObjListType);
                sfcObjListType.GetMethod("Add").Invoke(list, new[] { sfcObj });
                return list;
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("插件加载", "Log_MesSfcObjAssembleFailed", 9999, "System",
                    interfaceName, (ex.InnerException ?? ex).Message);
                return null;
            }
        }

        /// <summary>
        /// 按接口命名空间反射构造参数数据列表（元素类型为接口程序集内定义的参数类）。
        /// 保留此方法供「只需要参数列表、不需要包装」的场景使用（如出站补传自行拼装入参）。
        /// 需要完整入参结构时请优先用 <see cref="BuildMesInputs"/>。
        /// items：Item1=name、Item2=value、Item3=dataType(枚举整型)。
        /// </summary>
        public object BuildMachineParametricList(string interfaceName, List<Tuple<string, string, int>> items)
        {
            if (items == null || items.Count == 0) return null;

            MesInvokeBase mes;
            try
            {
                mes = GetMesInvoke(interfaceName);
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("插件加载", "Log_MesInterfaceInstantiateFailed", 9999, "System", interfaceName, ex.Message);
                return null;
            }

            var asm = mes.GetType().Assembly;
            return BuildParametricListCore(asm, GetTypesSafeOrEmpty(asm), items, interfaceName);
        }

        /// <summary>
        /// 参数数据类的候选类名（按优先级）。各接口库历史命名不一致，这里集中登记，
        /// 新增接口库时只改此处，不必再改业务代码。
        /// </summary>
        private static readonly string[] ParametricClassNames =
        {
            "parametricData",                  // MiBatchdataCollectForSfc
            "machineIntegrationParametricData", // dataCollectForSfcEx / SfcComplete / MiAssembleAndCollectDataForSfc / DataCollectForResourceInspectTask
        };

      

        /// <summary>
        private static Type[] GetTypesSafeOrEmpty(Assembly asm)
        {
            if (asm == null) return new Type[0];
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException tle) { return tle.Types.Where(x => x != null).ToArray(); }
            catch { return new Type[0]; }
        }

        public List<object> Invoke(string interfaceName, List<object> inputs)
        {
            // 先定位接口实例（真实与模拟共用）
            var mesInvoke = GetMesInvoke(interfaceName);

            // MES 离线模拟：调用每个接口类自身实现的 GetResultSimulation，
            // 不再统一返回成功（避免真实业务只读模拟结果受影响）。
            if (bMesSimulation)
            {
                var result = mesInvoke.GetResultSimulation(inputs);
                if (NgRolled())
                {
                    // 命中 NG 率：将模拟结果改写为失败（首元素失败码，第二元素为 NG 提示）
                    if (result != null && result.Count > 0)
                    {
                        result[0] = 1;
                        if (result.Count > 1)
                            result[1] = "NG(模拟)";
                    }
                }
                return result;
            }
            return mesInvoke.GetResult(inputs);
        }

        public MesInvokeBase GetMesInvoke(string interfaceName)
        {
            var row = ResolveBusinessConfigRow(interfaceName);
            if (row == null)
                throw new ArgumentException("MES interface not found: " + interfaceName);

            if (!_invokeTypes.TryGetValue(row.MesInterfaceLib, out var type))
            {
                // 运行期兜底：配置中的接口库是在程序启动之后才新增/修改时，启动阶段的
                // 预加载不包含它（_invokeTypes 只在构造时构建一次），这里按库名就地补加载，
                // 避免必须重启程序才能使用新配置的接口。
                type = TryRegisterInvokeType(row.MesInterfaceLib);
            }

            if (type == null)
                throw new ArgumentException("MES invoke class not found for lib: " + row.MesInterfaceLib);

            // 让 MESLOG 写盘路径与系统设置一致（MesInvokeBase 静态属性，避免改 24 个插件构造）
            var mesLogPath = SystemConfigManager.Instance.Config?.LogSettings?.MesLogPath;
            if (!string.IsNullOrWhiteSpace(mesLogPath))
                MesInvokeBase.ConfiguredMesLogPath = mesLogPath.Trim().TrimEnd('\\', '/');
            return (MesInvokeBase)Activator.CreateInstance(type, _mesCfgPath, row.SectionName, (row.Step ?? 0).ToString(), "");
        }

        /// <summary>
        /// 按接口函数名精确查找配置行（FunctionName → SectionName → Contains 兜底带告警）。
        /// </summary>
        private BusinessConfigRow ResolveBusinessConfigRow(string interfaceName)
        {
            // 空名字直接返回 null：否则下面的 Contains 兜底会匹配到所有行
            // （任何字符串都包含空串），把请求错派给别的接口。
            if (string.IsNullOrWhiteSpace(interfaceName)) return null;

            var rows = SystemConfigManager.Instance.Config.BusinessConfigs;

            // 1. FunctionName 精确匹配
            var row = rows.FirstOrDefault(r => string.Equals(r.FunctionName, interfaceName, StringComparison.OrdinalIgnoreCase));
            if (row != null) return row;

            // 2. SectionName 精确匹配
            row = rows.FirstOrDefault(r => string.Equals(r.SectionName, interfaceName, StringComparison.OrdinalIgnoreCase));
            if (row != null) return row;

            // 3. Contains 兜底（命中时告警，避免静默误匹配）
            row = rows.FirstOrDefault(r => !string.IsNullOrEmpty(r.SectionName) && r.SectionName.Contains(interfaceName));
            if (row != null)
            {
                try { DbContext.InfoK("", "Log_MesFuzzyMatch", 0, "MesInterfaceManager", interfaceName); } catch { }
            }
            return row;
        }

        /// <summary>
        /// 按「接口类库名」(BusinessConfigs.MesInterfaceLib) 查找配置行。
        ///
        /// 用于「不确定具体接口名、只知道要用哪个类库」的场景（如校验条码释放：
        /// 业务配置里引用了 miReleaseSfcByOrder 类库的那一行）。同名多行时取第一行，
        /// 并记录一次性告警，便于现场发现配置重复。
        /// </summary>
        /// <returns>命中的配置行；未配置该类库返回 null。</returns>
        public BusinessConfigRow FindBusinessConfigRowByInterfaceLib(string interfaceLib)
        {
            if (string.IsNullOrWhiteSpace(interfaceLib)) return null;

            var rows = SystemConfigManager.Instance?.Config?.BusinessConfigs;
            if (rows == null) return null;

            var matches = rows
                .Where(r => string.Equals(r.MesInterfaceLib, interfaceLib.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matches.Count == 0) return null;

            if (matches.Count > 1)
            {
                try
                {
                    DbContext.Info($"MES配置", $"接口类库[{interfaceLib}]在业务配置中出现 {matches.Count} 次（"
                        + string.Join(",", matches.Select(m => m.FunctionName)) + "），取第一行[{matches[0].FunctionName}]",
                        0, "MesInterfaceManager");
                }
                catch { }
            }
            return matches[0];
        }
    }
}
