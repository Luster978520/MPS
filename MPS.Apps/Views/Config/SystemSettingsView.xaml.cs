using System.Windows.Controls;
using MPS.Common.Models;
using MPS.Apps.ViewModels;

namespace MPS.Apps.Views
{
    public partial class SystemSettingsView : UserControl
    {
        private int _previousTabIndex = -1;

        public SystemSettingsView()
        {
            InitializeComponent();
        }

        private void ConfigDataGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (DataContext is SystemSettingsViewModel vm)
            {
                vm.NotifyConfigRowEdited();
            }
        }

        /// <summary>ComboBox 选择变更时立即触发脏标记（不等 CellEditEnding）。</summary>
        private void ConfigCell_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (DataContext is SystemSettingsViewModel vm)
            {
                vm.NotifyConfigRowEdited();
            }
        }

        private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!(DataContext is SystemSettingsViewModel vm)) return;
            var tc = (TabControl)sender;
            if (tc.SelectedIndex == _previousTabIndex) return; // 不是真的切换
            _previousTabIndex = tc.SelectedIndex;
            vm.OnTabChanged();
        }
    }
}
