using System;
using System.Globalization;
using System.Windows.Data;

namespace MPS.Apps
{
    /// <summary>将 bool 状态显示为 "OK"/"NG" 文本。</summary>
    public class BoolOkNgConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b)
            {
                return b ? "OK" : "NG";
            }
            return "NG";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value?.ToString() == "OK";
        }
    }
}