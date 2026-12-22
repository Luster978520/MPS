using System;
using System.Globalization;
using System.Windows.Data;
using MPS.Tool;

namespace MPS.Apps.Converters
{
    /// <summary>
    /// int(MesDataType) 与 ParameterDataType 枚举对象互转，用于 MES 参数类型下拉。
    /// </summary>
    public class MesDataTypeConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // int -> 枚举对象
            int v = value is int i ? i : 0;
            return Enum.IsDefined(typeof(ParameterDataType), v) ? (ParameterDataType)v : ParameterDataType.TEXT;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // 枚举对象 -> int
            return (int)(value is ParameterDataType e ? e : ParameterDataType.TEXT);
        }
    }
}