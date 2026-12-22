using MPS.Apps.ViewModels;
using System.Windows.Controls;

namespace MPS.Apps.Views
{
    /// <summary>
    /// 新增/编辑物料对话框的交互逻辑。
    ///
    /// 参考实现里在 Loaded 中手工把 VM 的值回填到 TextBox，覆盖了绑定。
    /// 这里全部走 TwoWay 绑定，后台代码只保留条码规则位数提示的刷新。
    /// </summary>
    public partial class AddMaterialInfoDialog : UserControl
    {
        public AddMaterialInfoDialog()
        {
            InitializeComponent();
        }

        /// <summary>条码规则输入变化时刷新「共 N 位」提示。</summary>
        private void txtBarCodeRule_TextChanged(object sender, TextChangedEventArgs e)
        {
            (DataContext as AddMaterialInfoDialogModel)?.NotifyBarCodeRuleChanged();
        }
    }
}
