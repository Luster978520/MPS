using System;
using System.Globalization;
using System.Windows.Data;

namespace MPS.Apps.Converters
{
    /// <summary>
    /// 业务类型名 → 该业务类是否需要 MES 接口（true/false）。
    /// 用于系统设置「业务配置」表格：不调用 MES 的业务类，其 MES 相关三列显示为不可填提示。
    /// 反射扫描失败时按"需要 MES"处理，与保存校验保持一致（宁可多校验，不漏校验）。
    /// </summary>
    public class BusinessTypeRequiresMesConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string businessType = value as string;
            bool requiresMes;
            try
            {
                requiresMes = MPS.BusinessCore.BusinessDic.RequiresMes(businessType);
            }
            catch
            {
                requiresMes = true;
            }

            // parameter = "invert" 时返回相反值（用于"不填 MES 提示"的可见性）
            bool invert = string.Equals(parameter as string, "invert", StringComparison.OrdinalIgnoreCase);
            return invert ? !requiresMes : requiresMes;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
