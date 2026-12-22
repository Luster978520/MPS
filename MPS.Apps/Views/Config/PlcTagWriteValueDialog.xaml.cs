using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MPS.Apps.Views
{
    /// <summary>
    /// WriteValueDialog.xaml 的交互逻辑
    /// </summary>
    public partial class WriteValueDialog : UserControl
    {
        public WriteValueDialog()
        {
            InitializeComponent();
            Loaded += (s, e) =>
            {
                // 加载后自动聚焦输入框并全选文本，方便直接输入新值
                if (FindName("ValueTextBox") is TextBox tb)
                {
                    tb.Focus();
                    tb.Dispatcher.BeginInvoke(new Action(() => tb.SelectAll()));
                }
            };
        }

        /// <summary>
        /// 回车触发写入：强制刷新绑定（Text 默认 LostFocus 更新），再执行保存命令。
        /// </summary>
        private void ValueTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            var textBox = sender as TextBox;
            if (textBox != null)
            {
                var binding = textBox.GetBindingExpression(TextBox.TextProperty);
                binding?.UpdateSource();
            }
            if (DataContext is ViewModels.PlcTagWriteValueDialogViewModel vm && vm.SaveCommand.CanExecute())
            {
                vm.SaveCommand.Execute();
            }
        }
    }
}