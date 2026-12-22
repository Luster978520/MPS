using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MPS.Apps
{
    /// <summary>
    /// 检查 SystemSettingsViewModel 中某字段是否有未保存修改（用于显示 * 星号提示）。
    /// 用法：Star.Visibility="{Binding DirtyState, Mode=OneWay, Converter={StaticResource FieldDirtyConverter}, ConverterParameter='StationName'}"
    /// </summary>
    public class FieldDirtyConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                if (value == null || parameter == null) return Visibility.Collapsed;
                if (value is ViewModels.SystemSettingsViewModel vm && vm.GetFieldDirty(parameter.ToString()))
                {
                    return Visibility.Visible;
                }
            }
            catch { }
            return Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}