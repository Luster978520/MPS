using System.Windows;
using System.Windows.Controls;
using MPS.Apps.Models;

namespace MPS.Apps.Views
{
    /// <summary>
    /// 根据 ConfigItem 子类类型选择对应的编辑模板：
    /// Enum → ComboBox，文本 → TextBox，敏感 → PasswordBox。
    /// </summary>
    public class ConfigItemTemplateSelector : DataTemplateSelector
    {
        public DataTemplate EnumTemplate { get; set; }
        public DataTemplate TextTemplate { get; set; }
        public DataTemplate PasswordTemplate { get; set; }

        public override DataTemplate SelectTemplate(object item, DependencyObject container)
        {
            if (item is EnumConfigItem) return EnumTemplate;
            if (item is PasswordConfigItem) return PasswordTemplate;
            return TextTemplate;
        }
    }
}