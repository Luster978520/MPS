using System.Windows.Controls;

namespace MPS.Apps.Views
{
    /// <summary>
    /// 曲线记录页（实时曲线 + 导入 JSON）。业务逻辑在 <see cref="ViewModels.CurveViewModel"/>。
    /// </summary>
    public partial class CurveView : UserControl
    {
        public CurveView()
        {
            InitializeComponent();
        }
    }
}
