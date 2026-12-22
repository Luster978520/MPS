using MPS.Apps.ViewModels;
using MPS.Common.Models;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MPS.Apps.Views
{
    /// <summary>
    /// 物料信息管理页的交互逻辑。
    ///
    /// 只处理两个界面事件（树上选 PN、表格双击编辑），业务逻辑全部在 <see cref="MaterialInfoViewModel"/>。
    /// </summary>
    public partial class MaterialInfoView : UserControl
    {
        public MaterialInfoView()
        {
            InitializeComponent();
        }

        private MaterialInfoViewModel ViewModel => DataContext as MaterialInfoViewModel;

        /// <summary>树上选中 PN 后刷新右侧表格。</summary>
        private void PnTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            var vm = ViewModel;
            if (vm == null) return;

            if (e.NewValue is MaterialPnNode node)
            {
                vm.OnPnSelected(node);
            }
        }

        /// <summary>双击行弹出编辑对话框（受「编辑物料」权限控制）。</summary>
        private void tagGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var vm = ViewModel;
            if (vm == null || !vm.CanEdit) return;

            // 只对数据行生效，点在表头/空白处不弹窗
            var row = ItemsControl.ContainerFromElement(tagGrid, e.OriginalSource as DependencyObject) as DataGridRow;
            if (row?.Item is MaterialInfo material)
            {
                vm.EditMaterialCommand.Execute(material);
                e.Handled = true;
            }
        }
    }
}
