using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MPS.Common.Models
{
    public class LogModel
    {
        public int ID { get; set; }
        public DateTime RecordTime { get; set; }
        public string LogType { get; set; }
        public string InterfaceName { get; set; }
        public string ProductID { get; set; }
        public string Message { get; set; }
        public string Result { get; set; }
        /// <summary>日志级别（INFO / WARN / ERROR / FATAL），来自日志文件第 2 列。</summary>
        public string Level { get; set; }
        /// <summary>日志翻译 key（落盘 LogKey 列；为空表示旧格式日志/无 key）。展示层依据它按界面语言重建无参消息。</summary>
        public string LogKey { get; set; }
        /// <summary>原始落盘消息文本（日志文件里的 message，未做界面语言本地化）。用于导出指定语言时对带参/无 key 日志回退原文。</summary>
        public string RawMessage { get; set; }
    }
}
