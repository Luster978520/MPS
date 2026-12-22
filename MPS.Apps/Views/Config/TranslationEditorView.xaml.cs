using System.Windows;
using System.Windows.Controls;

namespace MPS.Apps.Views
{
    public partial class TranslationEditorView : UserControl
    {
        public TranslationEditorView()
        {
            InitializeComponent();
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            // 点击保存前强制提交 DataGrid 中正在编辑的单元格，避免绑定值未提交导致保存不生效
            if (TranslationGrid != null)
            {
                TranslationGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                TranslationGrid.CommitEdit(DataGridEditingUnit.Row, true);
            }
        }
    }
}