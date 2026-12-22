using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using MPS.Apps.ViewModels;
using MPS.Common.Models;
namespace MPS.Apps.Views
{
    /// <summary>
    /// LogView.xaml 的交互逻辑
    /// </summary>
    public partial class LogView : UserControl
    {
        public LogView()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 面板收起时重置其所在列宽度为 Auto，释放 GridSplitter 拖动后残留的固定宽度空间。
        /// </summary>
        private void UploadPanelGrid_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!(bool)e.NewValue && MainContentGrid != null && PanelsColumn != null)
            {
                PanelsColumn.Width = new GridLength(0, GridUnitType.Auto);
            }
        }

    }
}
