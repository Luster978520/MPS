using MPS.Apps.ViewModels;
using MPS.Apps.Services;
using Newtonsoft.Json;
using MPS.Common;
using MPS.Common.AuthService;
using MPS.Common.AuthService.Model;
using MPS.Tool;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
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

namespace MPS.Apps.Views
{
    /// <summary>
    /// PlcTagView.xaml 的交互逻辑
    /// </summary>
    public partial class PlcTagView : UserControl
    {
        private PlcTagViewModel _viewModel;
      
        public PlcTagView()
        {
            InitializeComponent();
            this.Loaded += PlcTagView_Loaded;
            this.Unloaded += PlcTagView_Unloaded;
        }
       
        private void PlcTagView_Loaded(object sender, RoutedEventArgs e)
        {
            _viewModel = DataContext as PlcTagViewModel;
        }
        private void PlcTagView_Unloaded(object sender, RoutedEventArgs e)
        {
            // 仅在“批量编辑”模式下才保存（有真正的变量定义改动）。
            // 避免双击写值/单纯浏览后离开页面时无条件 SaveTag → ReplaceAll → RebuildPlcCommunication → 全量重连。
            if (_viewModel != null && _viewModel.IsEditMode)
            {
                _viewModel.SaveTagCommand.Execute();
            }
        }

        private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (_viewModel != null && e.NewValue is MPS.Tool.Group group)
            {
                // 切换组前若处于编辑模式则保存当前修改（仅变量表页的编辑）
                if (_viewModel.IsEditMode)
                {
                    _viewModel.SaveTagCommand.Execute();
                    // 注意：变量表页切换分组不应退出 MES 批量编辑状态，
                    // 故不在此处 set IsEditMode=false
                }
                _viewModel.SelectedGroup = group;
            }
        }

        private void TreeNodeSelectedChangedMes(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (_viewModel != null && e.NewValue is MPS.Tool.Group group)
            {
                // 切换 MES 分组时退出编辑模式
                if (_viewModel.IsEditMode)
                    _viewModel.IsEditMode = false;
                _viewModel.SelectedGroup = group;
            }
        }

        /// <summary>
        /// 切换 Tab（变量表/MES上传信息）时退出批量编辑状态并重新加载对应表。
        /// 注意：SelectionChanged 是路由事件，内部 DataGrid 的选择变化也会冒泡到此处，
        /// 必须通过 e.OriginalSource 判断事件源确实是 TabControl 本身才响应。
        /// </summary>
        private void PlcTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_viewModel == null) return;

            // 只处理 TabControl 本身的选择变化，忽略内部 DataGrid 冒泡事件
            if (e.OriginalSource is TabControl tabControl && sender == tabControl)
            {
                // 退出编辑模式
                if (_viewModel.IsEditMode)
                    _viewModel.IsEditMode = false;

                // 判断切换到哪个 Tab，执行对应加载
                if (e.AddedItems.Count > 0 && e.AddedItems[0] is TabItem addedTab)
                {
                    int idx = tabControl.Items.IndexOf(addedTab);
                    if (idx == 0)
                        _viewModel.LoadTags();
                    else if (idx == 1)
                        _viewModel.LoadMesTagConfigs();
                }
            }
        }

        /// <summary>
        /// MES DataGrid 多选后同步到 ViewModel。
        /// </summary>
        private void MesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_viewModel == null) return;
            _viewModel.SelectedMesConfigs.Clear();
            foreach (var item in (sender as DataGrid)?.SelectedItems ?? new System.Collections.ArrayList())
            {
                if (item is MPS.Common.AuthService.Model.MesTagConfig cfg)
                    _viewModel.SelectedMesConfigs.Add(cfg);
            }
        }

        /// <summary>
        /// 双击 BIT 变量当前值：写入相反值（true<->false）。
        /// </summary>
        private void tagGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (_viewModel == null) return;
            var row = FindAncestor<DataGridRow>(e.OriginalSource as System.Windows.DependencyObject);
            if (row?.Item is Tag tag && tag.DataType == DataType.BIT && tag.Result.Available)
            {
                object opposite = !Convert.ToBoolean(tag.Result.Value);
                try
                {
                    tag.WriteValue(opposite);
                    _viewModel.LoadTags();
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(ex.Message, "错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
        }

        private static T FindAncestor<T>(System.Windows.DependencyObject current) where T : class
        {
            while (current != null)
            {
                if (current is T target) return target;
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private class EditContext
        {
            public string TagName { get; set; }
            public string ColumnName { get; set; }
            public string PropertyName { get; set; }
            public object OldValue { get; set; }
        }

        private EditContext _currentEdit;

        private void tagGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        {
            if (e.Row == null || e.Row.Item == null || e.Column == null) return;

            var tag = e.Row.Item as Tag;
            if (tag == null) return;

            _currentEdit = new EditContext
            {
                TagName = tag.TagName,
                ColumnName = e.Column.Header != null ? e.Column.Header.ToString() : "未知列",
                PropertyName = GetColumnPropertyName(e.Column),
                OldValue = GetCurrentCellValue(e.Row, e.Column)
            };
        }

        private void tagGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (_currentEdit == null || e.Row == null || e.Row.Item == null) return;

            var newValue = GetEditedCellValue(e.EditingElement);
            if (!object.Equals(_currentEdit.OldValue, newValue))
            {
                string log = string.Format("{0}修改[{1}]中的{2}：{3}=>{4}",
                    AppManager.GetInstance().UserInfo?.Name ?? "System",
                    _currentEdit.TagName,
                    _currentEdit.ColumnName,
                    _currentEdit.OldValue ?? "null",
                    newValue ?? "null");

                _viewModel?.FlushLogs(log);
            }
            _currentEdit = null;
        }

        #region 辅助方法（完全兼容.NET 4.8）
        private string GetColumnPropertyName(DataGridColumn column)
        {
            var boundColumn = column as DataGridBoundColumn;
            if (boundColumn != null && boundColumn.Binding is Binding binding)
            {
                return binding.Path.Path;
            }
            return null;
        }

        private object GetCurrentCellValue(DataGridRow row, DataGridColumn column)
        {
            var cellContent = column.GetCellContent(row);
            if (cellContent == null) return null;

            if (cellContent is TextBlock)
                return ((TextBlock)cellContent).Text;
            if (cellContent is CheckBox)
                return ((CheckBox)cellContent).IsChecked;
            if (cellContent is ComboBox)
                return ((ComboBox)cellContent).SelectedItem;
            // 通用处理
            var textProp = cellContent.GetType().GetProperty("Text");
            if (textProp != null)
                return textProp.GetValue(cellContent, null);

            var contentProp = cellContent.GetType().GetProperty("Content");
            return contentProp?.GetValue(cellContent, null);
        }

        private object GetEditedCellValue(FrameworkElement editingElement)
        {
            if (editingElement == null) return null;

            if (editingElement is TextBox)
                return ((TextBox)editingElement).Text;
            if (editingElement is CheckBox)
                return ((CheckBox)editingElement).IsChecked;
            if (editingElement is ComboBox)
                return ((ComboBox)editingElement).SelectedItem;

            // 通用处理
            var textProp = editingElement.GetType().GetProperty("Text");
            if (textProp != null)
                return textProp.GetValue(editingElement, null);

            var contentProp = editingElement.GetType().GetProperty("Content");
            return contentProp?.GetValue(editingElement, null);
        }
        #endregion


    }
}
