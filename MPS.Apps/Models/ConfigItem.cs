using System.Collections.Generic;

namespace MPS.Apps.Models
{
    /// <summary>
    /// MES 配置项的基类，用于 ViewModel 承载配置并数据绑定。
    /// </summary>
    public abstract class ConfigItem
    {
        public string Name { get; set; }
        public string Label { get; set; }
        public object Value { get; set; }
    }

    /// <summary>枚举类型配置项，渲染为 ComboBox。</summary>
    public class EnumConfigItem : ConfigItem
    {
        public List<string> Items { get; set; }
        public string SelectedValue
        {
            get => Value?.ToString();
            set => Value = value;
        }
    }

    /// <summary>普通文本配置项，渲染为 TextBox。</summary>
    public class TextConfigItem : ConfigItem
    {
    }

    /// <summary>敏感(password)配置项，渲染为 PasswordBox。</summary>
    public class PasswordConfigItem : ConfigItem
    {
    }
}