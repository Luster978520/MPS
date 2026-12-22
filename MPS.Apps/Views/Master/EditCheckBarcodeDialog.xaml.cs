using System.Windows.Controls;

namespace MPS.Apps.Views
{
    /// <summary>
    /// 编辑校验条码对话框。取值全部走 TwoWay 绑定；
    /// 字符数由 MaterialDesign 输入框自带计数显示，这里不需要后台代码。
    /// </summary>
    public partial class EditCheckBarcodeDialog : UserControl
    {
        public EditCheckBarcodeDialog()
        {
            InitializeComponent();
        }
    }
}
