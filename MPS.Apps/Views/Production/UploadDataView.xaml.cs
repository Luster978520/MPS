using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows;
using MPS.Apps.ViewModels;
using MPS.Common.Models;

namespace MPS.Apps.Views
{
    /// <summary>
    /// UploadDataView.xaml 的交互逻辑
    /// </summary>
    public partial class UploadDataView : UserControl
    {
        public UploadDataView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue is UploadDataViewModel oldVm)
                oldVm.PropertyChanged -= OnViewModelPropertyChanged;
            if (e.NewValue is UploadDataViewModel newVm)
            {
                newVm.PropertyChanged += OnViewModelPropertyChanged;
                ApplyColumnVisibility(newVm);
            }
        }

        private void OnViewModelPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(UploadDataViewModel.IsUploadMode) || e.PropertyName == nameof(UploadDataViewModel.IsLocalMode))
                ApplyColumnVisibility(sender as UploadDataViewModel);
        }

        /// <summary>
        /// DataGridColumn.Visibility 不是依赖属性，不能直接 Binding，只能在 code-behind 设置。
        /// 本地数据查询模式隐藏「接口」「数据组」两列。
        /// </summary>
        private void ApplyColumnVisibility(UploadDataViewModel vm)
        {
            if (vm == null || ColInterface == null) return;
            var vis = vm.IsUploadMode ? Visibility.Visible : Visibility.Collapsed;
            ColInterface.Visibility = vis;
            ColDataGroup.Visibility = vis;
        }

        /// <summary>
        /// 双击数据查询网格：仅当双击命中「上传参数值」列的单元格时，弹出该行参数明细对话框。
        /// </summary>
        private void DataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is DataGrid grid)) return;
            if (!(grid.SelectedItem is UploadData row)) return;
            if (!IsUploadValueColumnClicked(grid, e.OriginalSource as DependencyObject)) return;

            if (DataContext is UploadDataViewModel vm)
            {
                vm.ShowUploadDataDetail(row);
                e.Handled = true;
            }
        }

        /// <summary>判断双击命中的元素是否属于「上传参数值」列（即 UploadDataValue 列）。</summary>
        private bool IsUploadValueColumnClicked(DataGrid grid, DependencyObject source)
        {
            if (source == null) return false;
            var cell = FindAncestor<DataGridCell>(source);
            if (cell == null || cell.Column == null) return false;
            // 上传参数值列绑定 UploadDataValue：通过列 Header/绑定或可视化位置判定。
            // 最稳妥：判断命中的列是否为该列（用 DataGridColumn 相等性/位置）。
            return ReferenceEquals(cell.Column, UploadValueColumn);
        }

        private DataGridColumn UploadValueColumn
        {
            get
            {
                foreach (var col in dataGrid.Columns)
                {
                    if (col is DataGridBoundColumn bc && (bc.Binding as System.Windows.Data.Binding)?.Path?.Path == "UploadDataValue")
                        return col;
                }
                return null;
            }
        }

        private static T FindAncestor<T>(DependencyObject node) where T : DependencyObject
        {
            while (node != null)
            {
                if (node is T t) return t;
                node = VisualTreeHelper.GetParent(node);
            }
            return null;
        }
    }
}