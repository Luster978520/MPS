using System;
using System.Globalization;
using System.Windows.Data;
using MPS.Tool;

namespace MPS.Apps.Converters
{
    /// <summary>
    /// 根据 TagName 在当前所选 Group 中查找 Tag 详情（只读展示）。
    /// 用于 MES 上传信息页显示变量详细信息。
    /// </summary>
    public class TagDetailConverter : IValueConverter
    {
        /// <summary>当前查看的 Group（由 ViewModel 维护），供转换器查找 Tag。</summary>
        public static Group CurrentGroup { get; set; }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string tagName = value as string;
            if (string.IsNullOrEmpty(tagName) || CurrentGroup == null)
                return "";

            Tag tag = CurrentGroup.GetTag(tagName);
            if (tag == null) return "";

            string p = parameter as string;
            switch (p)
            {
                case "IP": return tag.Connection?.IP ?? "";
                case "Db": return tag.Dbnr.ToString();
                case "Addr": return tag.StartAddress.ToString();
                case "Type": return tag.DataType.ToString();
                case "Len": return tag.DataLength.ToString();
                case "Bit": return tag.DataBit.ToString();
                case "Remark": return tag.Remark ?? "";
                default: return tagName;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}