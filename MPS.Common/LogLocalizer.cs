using System;

namespace MPS.Common
{
    /// <summary>
    /// 日志文本本地化桥梁（MPS.Common 层）。
    /// MPS.Apps 语言切换时设置 Resolve* 委托，MPS.Common / MPS.BusinessCore
    /// 写日志时通过这些委托将中文占位日志转化为当前语言。
    /// 静态容错：若委托未设置则返回原始键。不抛出异常。
    /// </summary>
    public static class LogLocalizer
    {
        /// <summary>解析产品 ID 显示文字（如 "心跳"→"HeartBeat"）。参数：原始值</summary>
        public static Func<string, string> ResolveProductId { get; set; }

        /// <summary>解析分组/接口名显示文字（如 "全部日志"→"All"）。参数：原始值</summary>
        public static Func<string, string> ResolveGroupName { get; set; }

        /// <summary>解析日志消息模板。参数：key, args</summary>
        public static Func<string, object[], string> ResolveMessage { get; set; }

        /// <summary>
        /// 日志展示时反向翻译器：把日志消息里能识别的中文日志片段转换为当前语言文本。
        /// 参数：含中文片段的原始日志消息；返回：翻译后的消息（未识别的部分保持不变）。
        /// 供历史/已落盘中文字段在展示层随当前语言切换显示。
        /// </summary>
        public static Func<string, string> ResolveTranslateLogText { get; set; }

        /// <summary>
        /// 解析产品 ID 的本地化文本。
        /// </summary>
        public static string ProductId(string raw)
        {
            try
            {
                if (ResolveProductId != null && !string.IsNullOrEmpty(raw))
                    return ResolveProductId(raw) ?? raw;
            }
            catch { }
            return raw;
        }

        /// <summary>
        /// 解析分组/接口名的本地化文本。
        /// </summary>
        public static string Group(string raw)
        {
            try
            {
                if (ResolveGroupName != null && !string.IsNullOrEmpty(raw))
                    return ResolveGroupName(raw) ?? raw;
            }
            catch { }
            return raw;
        }

        /// <summary>按指定语言解析日志消息模板。参数：key, languageCode, args（落盘按日志语言、展示按界面语言共用）。</summary>
        public static Func<string, string, object[], string> ResolveMessageInLanguage { get; set; }

        /// <summary>
        /// 展示层混合渲染：参数 (logKey, fallbackMessage) → 展示文本。
        /// 实现方应：logKey 无占位符时用界面语言重建，否则对 fallbackMessage 做反向翻译/原样返回。
        /// </summary>
        public static Func<string, string, string> ResolveDisplayText { get; set; }

        /// <summary>记录最近一次 Message 渲染所用的 key，供写日志时填入 LogKey 列。</summary>
        [ThreadStatic]
        private static string _lastRenderedKey;

        /// <summary>
        /// 解析格式化消息的本地化文本，并记录所用 key，供落盘 LogKey 列使用。
        /// </summary>
        public static string Message(string key, params object[] args)
        {
            _lastRenderedKey = key;
            try
            {
                if (ResolveMessage != null)
                    return ResolveMessage(key, args) ?? key;
            }
            catch { }
            return key;
        }

        /// <summary>
        /// 按指定语言解析 key+args 的本地化文本；languageCode 为空时回退按界面语言。
        /// 该方法不占用/不清空 LastRenderedKey 调用上下文，供落盘渲染使用。
        /// </summary>
        public static string Localize(string key, string languageCode, params object[] args)
        {
            try
            {
                if (ResolveMessageInLanguage != null)
                    return ResolveMessageInLanguage(key, languageCode, args) ?? key;
                if (ResolveMessage != null)
                    return ResolveMessage(key, args) ?? key;
            }
            catch { }
            return key;
        }

        /// <summary>取出并清空最近一次渲染使用的 key（供落盘 LogKey 列，取一次即失效）。</summary>
        public static string ConsumeLastRenderedKey()
        {
            string k = _lastRenderedKey;
            _lastRenderedKey = null;
            return k;
        }

        /// <summary>
        /// 按当前配置的『日志文件语言』渲染 key+args（用于动态拼接场景的逐段渲染）。
        /// 这是日志落盘语言（与界面语言解耦），前端展示仍可依据 LogKey 翻译。
        /// </summary>
        public static string MessageInLogLanguage(string key, params object[] args)
        {
            string logLang = "zh-CN";
            try
            {
                var l = SystemConfigManager.Instance?.Config?.LogSettings?.LogFileLanguage;
                if (!string.IsNullOrWhiteSpace(l))
                    logLang = l;
            }
            catch { }
            return Localize(key, logLang, args);
        }

        /// <summary>
        /// 展示层混合渲染：logKey 对应界面语言无占位模板时用界面语言文本，否则返回 fallbackMessage
        /// （提供方 MPS.Apps 会再做反向翻译/原样返回）。
        /// </summary>
        public static string DisplayText(string logKey, string fallbackMessage)
        {
            try
            {
                if (ResolveDisplayText != null)
                    return ResolveDisplayText(logKey, fallbackMessage) ?? fallbackMessage;
            }
            catch { }
            return fallbackMessage;
        }

        /// <summary>
        /// 展示层反向翻译：把日志消息中能识别的中文片段转成当前语言文本。
        /// 若未设置委托则原样返回。
        /// </summary>
        public static string TranslateLogText(string rawChinese)
        {
            try
            {
                if (ResolveTranslateLogText != null && !string.IsNullOrEmpty(rawChinese))
                    return ResolveTranslateLogText(rawChinese) ?? rawChinese;
            }
            catch { }
            return rawChinese;
        }
    }
}
