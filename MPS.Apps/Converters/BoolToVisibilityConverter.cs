using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MPS.Apps
{
    /// <summary>
    /// bool -> Visibility：true 显示、false 折叠。
    /// 背景色为 null 时不做可见性影响（保持可见）。
    /// </summary>
    public class BoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b)
            {
                return b ? Visibility.Visible : Visibility.Collapsed;
            }
            return Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is Visibility v && v == Visibility.Visible;
        }
    }

    /// <summary>
    /// bool 取反：既可作 InverseBoolToVis（bool -> Visibility 取反），
    /// 也可作 InverseBool（bool -> bool 取反）用于 IsEnabled 等布尔绑定。
    /// </summary>
    public class InverseBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool negated = value is bool b && !b;

            if (targetType == typeof(Visibility))
            {
                return negated ? Visibility.Visible : Visibility.Collapsed;
            }
            return negated;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is Visibility v) return v != Visibility.Visible;
            return value is bool b && !b;
        }
    }
}
