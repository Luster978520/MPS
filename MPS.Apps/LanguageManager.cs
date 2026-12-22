using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Markup;
using System.Xml.Linq;
using MPS.Common;

namespace MPS.Apps
{
    /// <summary>
    /// 多语言管理器（单例 + INotifyPropertyChanged 索引器绑定）。
    /// 支持实时切换语言（无需重启）和热编辑翻译文件。
    ///
    /// XAML 绑定：  {Binding [App_Title], Source={x:Static lang:LanguageManager.Instance}}
    /// 后台代码：  LanguageManager.Instance["App_Title"]
    /// 切换语言：  LanguageManager.Instance.SwitchLanguage("en-US")
    /// </summary>
    public class LanguageManager : INotifyPropertyChanged
    {
        private static readonly Lazy<LanguageManager> _delay = new Lazy<LanguageManager>(() => new LanguageManager());

        public static LanguageManager Instance => _delay.Value;

        public event PropertyChangedEventHandler PropertyChanged;
        public event Action LanguageChanged;

        /// <summary>当前语言代码（如 "zh-CN", "en-US"）</summary>
        public string CurrentLanguage { get; private set; } = "zh-CN";

        /// <summary>支持的语言列表（动态扫描语言文件构建）</summary>
        public List<LanguageInfo> SupportedLanguages { get; private set; } = new List<LanguageInfo>();

        /// <summary>语言元数据：Code → (显示名, 国旗文件名相对路径)，用于下拉框展示与拓展新语言</summary>
        private static readonly Dictionary<string, (string display, string flag)> _languageMeta =
            new Dictionary<string, (string, string)>
            {
                ["zh-CN"] = ("中文", "国旗中国.png"),
                ["en-US"] = ("English", "国旗英国.png"),
                ["es"]    = ("Español", "国旗西班牙.png"),
                ["id"]    = ("Bahasa Indonesia", "国旗印度尼西亚.png"),
                ["hu"]    = ("Magyar", "国旗匈牙利.png"),
                ["de"]    = ("Deutsch", "国旗德国.png"),
            };

        /// <summary>翻译映射：语言代码 → { key → 翻译文本 }</summary>
        private readonly Dictionary<string, Dictionary<string, string>> _translations
            = new Dictionary<string, Dictionary<string, string>>();

        /// <summary>所有翻译 key 列表（按发现顺序）</summary>
        private readonly List<string> _allKeys = new List<string>();

        /// <summary>语言文件目录（启动时解析一次，供读写共用，避免 Load/Write 路径不一致）</summary>
        private readonly string _languagesDir;

        public class LanguageInfo
        {
            public string Code { get; set; }
            public string DisplayName { get; set; }
            /// <summary>国旗图片路径（相对 Images 目录，无则显示语言名）</summary>
            public string FlagPath { get; set; }
        }

        private LanguageManager()
        {
            _languagesDir = ResolveLanguagesDirectory();
            LoadAll();
        }

        /// <summary>解析国旗图片的绝对路径（Images 目录），文件不存在返回 null</summary>
        private static string ResolveFlagPath(string fileName)
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images");
            if (!Directory.Exists(dir))
                dir = Path.Combine(Environment.CurrentDirectory, "Images");
            string full = Path.Combine(dir, fileName);
            return File.Exists(full) ? full : null;
        }

        /// <summary>
        /// 解析语言文件目录：优先可写副本（输出目录），其次程序集目录，开发环境可回落到项目目录。
        /// </summary>
        private static string ResolveLanguagesDirectory()
        {
            string[] candidates =
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Languages"),
                Path.Combine(Path.GetDirectoryName(typeof(LanguageManager).Assembly.Location) ?? "", "Resources", "Languages"),
                Path.Combine(Environment.CurrentDirectory, "Resources", "Languages"),
            };
            foreach (var c in candidates)
            {
                if (Directory.Exists(c))
                    return c;
            }
            // 都不存在则默认用 BaseDirectory，Write 时自动创建
            return candidates[0];
        }

        /// <summary>从 Resources/Languages/ 目录重新加载所有语言文件</summary>
        public void LoadAll()
        {
            _translations.Clear();
            _allKeys.Clear();
            SupportedLanguages.Clear();

            if (!Directory.Exists(_languagesDir))
                return;

            foreach (var file in Directory.GetFiles(_languagesDir, "*.xaml"))
            {
                string code = Path.GetFileNameWithoutExtension(file);
                var dict = LoadXamlFile(file);
                _translations[code] = dict;

                // 动态构建语言下拉项（未配置元数据的也纳入，无国旗则显示语言码）
                _languageMeta.TryGetValue(code, out var meta);
                SupportedLanguages.Add(new LanguageInfo
                {
                    Code = code,
                    DisplayName = meta.display ?? code,
                    FlagPath = string.IsNullOrEmpty(meta.flag) ? null : ResolveFlagPath(meta.flag)
                });
            }

            // 保持稳定顺序：zh-CN 优先，其余按文件顺序
            SupportedLanguages = SupportedLanguages
                .OrderBy(l => l.Code == "zh-CN" ? 0 : 1)
                .ThenBy(l => l.Code)
                .ToList();

            // 收集所有 key（按 first-seen 顺序）
            foreach (var kv in _translations)
            {
                foreach (var key in kv.Value.Keys)
                {
                    if (!_allKeys.Contains(key))
                        _allKeys.Add(key);
                }
            }
        }

        private static Dictionary<string, string> LoadXamlFile(string filePath)
        {
            var result = new Dictionary<string, string>();
            try
            {
                var xDoc = XDocument.Load(filePath);
                var sysStrings = xDoc.Descendants()
                    .Where(e => e.Name.LocalName == "String" && e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")) != null);

                foreach (var el in sysStrings)
                {
                    string key = el.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")).Value;
                    string value = el.Value.Trim();
                    result[key] = value;
                }
            }
            catch { }
            return result;
        }

        /// <summary>通知 XAML 绑定的所有 Key 刷新</summary>
        private void RaiseAllProperties()
        {
            // 触发整个对象的 PropertyChanged（空字符串表示所有属性）
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            ApplyLogLocalizer();
            LanguageChanged?.Invoke();
        }

        /// <summary>根据当前语言同步 MPS.Common.LogLocalizer（供底层写日志时本地化）</summary>
        private void ApplyLogLocalizer()
        {
            try
            {
                MPS.Common.LogLocalizer.ResolveProductId = raw =>
                {
                    if (raw == "心跳") return this["Log_HeartBeat"];
                    return raw;
                };
                MPS.Common.LogLocalizer.ResolveGroupName = raw =>
                {
                    if (raw == "全部日志") return this["Log_AllGroup"];
                    return raw;
                };
                MPS.Common.LogLocalizer.ResolveMessage = (key, args) =>
                {
                    if (key != null && _translations.TryGetValue(CurrentLanguage, out var langDict)
                        && langDict.TryGetValue(key, out string val) && !string.IsNullOrEmpty(val))
                    {
                        return args == null || args.Length == 0 ? val : string.Format(val, args);
                    }
                    // fallback 到任意语言
                    foreach (var kv in _translations)
                    {
                        if (kv.Value.TryGetValue(key, out string fb) && !string.IsNullOrEmpty(fb))
                            return args == null || args.Length == 0 ? fb : string.Format(fb, args);
                    }
                    return key;
                };
                // 按指定语言渲染 key+args（落盘『日志文件语言』/展示『界面语言』共用）。languageCode 为空回退界面语言。
                MPS.Common.LogLocalizer.ResolveMessageInLanguage = (key, languageCode, args) =>
                {
                    string code = string.IsNullOrWhiteSpace(languageCode) ? CurrentLanguage : languageCode;
                    if (key != null && _translations.TryGetValue(code, out var langDict)
                        && langDict.TryGetValue(key, out string val) && !string.IsNullOrEmpty(val))
                    {
                        return args == null || args.Length == 0 ? val : string.Format(val, args);
                    }
                    foreach (var kv in _translations)
                    {
                        if (kv.Value.TryGetValue(key, out string fb) && !string.IsNullOrEmpty(fb))
                            return args == null || args.Length == 0 ? fb : string.Format(fb, args);
                    }
                    return key;
                };
                MPS.Common.LogLocalizer.ResolveDisplayText = (logKey, fallbackMessage) =>
                {
                    if (!string.IsNullOrWhiteSpace(logKey))
                    {
                        // 该 key 在当前界面语言下有翻译
                        string uiText = Get(logKey, CurrentLanguage);
                        if (!string.IsNullOrEmpty(uiText) && uiText.IndexOf('{') < 0)
                            return uiText;   // 无占位符：界面语言重建
                    }
                    // 带参或不可译：回退落盘文本，并尝试反向翻译（针对中文片段，英文日志语言时原样返回）
                    return TranslateLogMessage(fallbackMessage);
                };
                MPS.Common.LogLocalizer.ResolveTranslateLogText = TranslateLogMessage;
            }
            catch { }
        }

        /// <summary>
        /// 日志展示时的反向翻译：把日志消息里能识别的中文日志片段转换为当前语言文本，
        /// 使历史（已落盘中文）日志也能随当前语言切换显示为目标语言。
        /// 数据源为语言文件里"日志内容类"词条（名称以固定的日志前缀开头）。
        /// 支持 {0}/{1} 占位符（转换为正则捕获组做模板替换），长的模板优先匹配。
        /// 未识别的原文保持不变。
        /// </summary>
        public string TranslateLogMessage(string rawChinese)
        {
            return TranslateLogMessageFor(rawChinese, CurrentLanguage);
        }

        /// <summary>
        /// 指定语言版本的日志反向翻译：按指定语言把落盘消息里能识别的中文日志片段转换。
        /// 用于日志查询页在搜索结果中切换显示/导出语言。
        /// </summary>
        public string TranslateLogMessageFor(string rawChinese, string languageCode)
        {
            try
            {
                if (string.IsNullOrEmpty(rawChinese)) return rawChinese;
                string target = string.IsNullOrWhiteSpace(languageCode) ? CurrentLanguage : languageCode;

                if (!_translations.TryGetValue(target, out var langDict)
                    || !_translations.TryGetValue("zh-CN", out var zhDict))
                {
                    return rawChinese;
                }

                // 收集日志内容类词条（按 zh 值由长到短排序，避免短模板消解长模板的子串）
                var logKeys = _allKeys.Where(IsLogContentKey).ToList();
                var pools = logKeys
                    .Select(k => new
                    {
                        zh = zhDict.TryGetValue(k, out var z) ? z : null,
                        lang = langDict.TryGetValue(k, out var t) ? t : null
                    })
                    .Where(p => !string.IsNullOrEmpty(p.zh) && !string.IsNullOrEmpty(p.lang))
                    .Where(p => !string.Equals(p.zh, p.lang, StringComparison.Ordinal))
                    .OrderByDescending(p => p.zh.Length)
                    .ToList();

                string result = rawChinese;
                foreach (var p in pools)
                {
                    if (p.zh.IndexOf('{') < 0)
                    {
                        // 无占位：静态短语，直接整段替换
                        result = result.Replace(p.zh, p.lang);
                    }
                    else
                    {
                        // 含占位：把 {0} {1}... 转成捕获组，做模板级匹配替换
                        result = TranslateTemplate(result, p.zh, p.lang);
                    }
                }
                return result;
            }
            catch
            {
                return rawChinese;
            }
        }

        /// <summary>
        /// 用指定语言渲染单条日志的显示文本（供日志查询页在结果区切换显示语言 / 导出）。
        /// - 无参日志（logKey 无占位符模板）→ 返回指定语言模板文本；
        /// - 带参 / 无 key 日志 → 对落盘原文(rawMessage)做指定语言反向翻译（识别到的片段译文，其余原文）。
        /// </summary>
        public string RenderLogText(string logKey, string rawMessage, string languageCode)
        {
            string target = string.IsNullOrWhiteSpace(languageCode) ? CurrentLanguage : languageCode;
            if (!string.IsNullOrWhiteSpace(logKey))
            {
                string text = Get(logKey, target);
                if (!string.IsNullOrEmpty(text) && text.IndexOf('{') < 0)
                    return text;   // 无占位符：指定语言重建
            }
            // 带参或不可译：对落盘原文做指定语言反向翻译
            return TranslateLogMessageFor(rawMessage ?? "", target);
        }

        /// <summary>判断某 key 是否属于"日志内容类"（其值会写进日志 message），仅这些参与反向翻译。</summary>
        private static bool IsLogContentKey(string key)
        {
            // 只处理真正会出现在日志 message 里的业务/系统日志词条，忽略纯界面标签（Log_Type/Log_Content 等）。
            const string prefix = "Log_";
            if (key == null || !key.StartsWith(prefix, StringComparison.Ordinal)) return false;
            // 界面标签词条排除
            switch (key)
            {
                case "Log_Type": case "Log_Content": case "Log_Time": case "Log_Interface":
                case "Log_Result": case "Log_ProductID": case "Log_StartDate": case "Log_EndDate":
                case "Log_StartTime": case "Log_EndTime": case "Log_ApplyFilter": case "Log_Refresh":
                case "Log_EnableTimeFilter": case "Log_All": case "Log_DetailTitle": case "Log_FileMissing":
                case "Log_CheckFilePath": case "Log_NoDesc": case "Log_NoSolution": case "Log_CodeNotFound":
                case "Log_CheckCode": case "Log_ReadFail": case "Log_CheckFileFormat": case "Log_OpenFolder":
                case "Log_OpenFolderFailed": case "Log_OpenFolderTitle": case "Log_HeartBeat": case "Log_AllGroup":
                case "Log_Query": case "Log_QueryResultCount": case "Log_QueryRangeInvalid":
                    case "Log_ProductIDHint":
                    case "Log_ViewLanguage": case "Log_Export": case "Log_ExportEmpty": case "Log_ExportOk":
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>用 zh 模板定位当前语言模板，做带占位符捕获的替换。</summary>
        private static string TranslateTemplate(string text, string zhTemplate, string langTemplate)
        {
            // 转义正则元字符，把 {0}…{n} 换成捕获组
            string pattern = "^" + System.Text.RegularExpressions.Regex.Escape(zhTemplate) + "$";
            // 将 \{0} 等转义序列替换为捕获组 (\d+个参数)；Regex.Escape 仅转义 { 为 \{，} 不转义
            pattern = System.Text.RegularExpressions.Regex.Replace(
                pattern, @"\\\{(\d+)}", m => "(?<p" + m.Groups[1].Value + ">.*?)");
            // 允许前后有拼接片段（日志 message 常为多个片段相连）
            pattern = ".*?" + pattern.Substring(1, pattern.Length - 2) + ".*?";

            var re = new System.Text.RegularExpressions.Regex(pattern);
            var match = re.Match(text);
            if (!match.Success) return text;

            // 用捕获到的动态值填充当前语言模板
            string result = langTemplate;
            for (int i = 0; i < 10; i++)
            {
                string name = "p" + i;
                if (re.GroupNumberFromName(name) > 0 && match.Groups[name].Success)
                {
                    string raw = match.Groups[name].Value;
                    result = result.Replace("{" + i + "}", raw);
                }
                else
                {
                    break;
                }
            }
            // 将文本中匹配的整段替换为翻译结果
            return text.Substring(0, match.Index) + result + text.Substring(match.Index + match.Length);
        }

        /// <summary>重新加载所有语言文件并刷新所有绑定（热编辑后调用，实时生效无需重启）</summary>
        public void ReloadAndRefresh()
        {
            LoadAll();
            // 若当前语言因文件缺失被重置，则强制切回原语言保证文本可解析
            if (!_translations.ContainsKey(CurrentLanguage))
                CurrentLanguage = "zh-CN";
            RaiseAllProperties();
        }

        /// <summary>切换语言</summary>
        public void SwitchLanguage(string code)
        {
            if (string.IsNullOrEmpty(code) || CurrentLanguage == code)
                return;

            if (!_translations.ContainsKey(code))
            {
                LoadAll();
                if (!_translations.ContainsKey(code))
                    return;
            }

            CurrentLanguage = code;
            SaveCurrentLanguage();
            RaiseAllProperties();
        }

        /// <summary>获取指定 key 在当前语言下的翻译文本</summary>
        public string this[string key]
        {
            get
            {
                if (string.IsNullOrEmpty(key))
                    return key;

                if (_translations.TryGetValue(CurrentLanguage, out var langDict)
                    && langDict.TryGetValue(key, out string val)
                    && !string.IsNullOrEmpty(val))
                    return val;

                // fallback：尝试从其他语言取
                foreach (var kv in _translations)
                {
                    if (kv.Value.TryGetValue(key, out string fallback) && !string.IsNullOrEmpty(fallback))
                        return fallback;
                }

                return key;
            }
        }

        /// <summary>获取指定 key 在当前语言下的文本（后台代码便捷调用）</summary>
        public string L(string key) => this[key];

        /// <summary>获取指定 key 在当前语言下的格式化文本（支持 {0} 占位符）</summary>
        public string L(string key, params object[] args) => string.Format(this[key], args);

        /// <summary>获取指定 key 在指定语言下的文本（用于编辑器展示所有语言）</summary>
        public string Get(string key, string languageCode)
        {
            if (_translations.TryGetValue(languageCode, out var langDict)
                && langDict.TryGetValue(key, out string val))
                return val;
            return null;
        }

        /// <summary>保存单个翻译（热编辑：直接修改内存 + 写回 XAML 文件）。任一语言写回失败会抛出异常以暴露真实原因。</summary>
        public void SetTranslation(string key, string languageCode, string value)
        {
            if (!_translations.ContainsKey(languageCode))
                _translations[languageCode] = new Dictionary<string, string>();

            _translations[languageCode][key] = value;

            if (!_allKeys.Contains(key))
                _allKeys.Add(key);

            WriteXamlFile(languageCode, _translations[languageCode]);
        }

        /// <summary>将某语言的翻译写回 XAML 文件，若路径不可写等原因失败则抛出异常暴露问题</summary>
        private void WriteXamlFile(string code, Dictionary<string, string> dict)
        {
            if (!Directory.Exists(_languagesDir))
                Directory.CreateDirectory(_languagesDir);

            string filePath = Path.Combine(_languagesDir, $"{code}.xaml");

            XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
            XNamespace sysNs = "clr-namespace:System;assembly=mscorlib";

            var doc = new XDocument(
                new XElement(ns + "ResourceDictionary",
                    new XAttribute(XNamespace.Xmlns + "x", xNs.NamespaceName),
                    new XAttribute("xmlns", ns.NamespaceName),
                    new XAttribute(XNamespace.Xmlns + "sys", sysNs.NamespaceName),
                    dict.OrderBy(kv => kv.Key).Select(kv =>
                        new XElement(sysNs + "String",
                            new XAttribute(xNs + "Key", kv.Key),
                            kv.Value ?? "")
                    )
                )
            );

            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                doc.Save(fs);
            }

            // 重新加载此语言
            _translations[code] = LoadXamlFile(filePath);
        }

        /// <summary>全部 key 列表</summary>
        public IReadOnlyList<string> AllKeys => _allKeys.AsReadOnly();

        /// <summary>全部已加载的语言代码</summary>
        public IReadOnlyList<string> LoadedLanguages => _translations.Keys.ToList().AsReadOnly();

        private void SaveCurrentLanguage()
        {
            try
            {
                // 语言存 SystemConfig.json（SystemConfig.Language）
                MPS.Common.SystemConfigManager.Instance.Config.Language = CurrentLanguage;
                MPS.Common.SystemConfigManager.Instance.Save();
            }
            catch { }
        }

        /// <summary>初始化：从 SystemConfig.json 读取语言 + 加载语言文件</summary>
        public void Initialize()
        {
            try
            {
                var cfg = SystemConfigManager.Instance.Config;
                string lang = cfg.Language;
                if (!string.IsNullOrEmpty(lang))
                    CurrentLanguage = lang;
            }
            catch { }

            LoadAll();

            ApplyLogLocalizer();
        }
    }
}
