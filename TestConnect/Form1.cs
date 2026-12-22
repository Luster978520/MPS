using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MPS.Tool;
using System.IO;

namespace TestComm
{
    public partial class Form1 : Form
    {
        Server plc;
        Form2 frm2 = new Form2();

        public Form1()
        {
            InitializeComponent();
            plc = Server.GetInstance();

            // 启动时自动从本地变量表（exe\Config 下的 CSV）加载；
            // 若目录中没有文件，界面保持空白并提示，可用“导出示例文件”生成模板。
            TryAutoLoadTagTable();
        }

        /// <summary>
        /// 启动自动加载：读取 Config 目录下已有的变量表文件（按文件名排序取第一个 *.txt / *.csv）。
        /// 目录中没有文件时不做加载，界面提示可导出示例或手动读取。
        /// </summary>
        private void TryAutoLoadTagTable()
        {
            try
            {
                string dir = TagTableFile.DefaultConfigDir;
                if (Directory.Exists(dir))
                {
                    var candidate = Directory.GetFiles(dir, "*.txt")
                                             .Concat(Directory.GetFiles(dir, "*.csv"))
                                             .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                                             .FirstOrDefault();
                    if (!string.IsNullOrEmpty(candidate))
                    {
                        LoadTagTableFromFile(candidate);
                        return;
                    }
                }
                lblTagTablePath.Text = "未加载变量表（可点击“导出示例文件”生成模板，或点击“读取变量表”选择文件）";
            }
            catch (Exception ex)
            {
                lblTagTablePath.Text = "自动加载变量表失败：" + ex.Message;
            }
        }

        private void btnLoadTagTable_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择变量表文件";
                dlg.Filter = "变量表文件 (*.txt;*.csv)|*.txt;*.csv|所有文件 (*.*)|*.*";
                string dir = TagTableFile.DefaultConfigDir;
                if (Directory.Exists(dir))
                    dlg.InitialDirectory = dir;

                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                LoadTagTableFromFile(dlg.FileName);
            }
        }

        private void btnExportSample_Click(object sender, EventArgs e)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "导出示例变量表";
                dlg.Filter = "变量表文件 (*.txt)|*.txt|CSV 文件 (*.csv)|*.csv";
                dlg.FileName = "TagTableSample.txt";
                string dir = TagTableFile.DefaultConfigDir;
                dlg.InitialDirectory = Directory.Exists(dir) ? dir : AppDomain.CurrentDomain.BaseDirectory;

                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    TagTableFile.WriteSample(dlg.FileName);
                    lblTagTablePath.Text = "已导出示例文件：" + dlg.FileName;
                    MessageBox.Show(
                        "示例变量表已导出：\n" + dlg.FileName +
                        "\n\n请按实际 PLC 修改 IP / DB 号 / 起始地址 / 长度后，点击“读取变量表”加载。",
                        "导出成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("导出失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        /// <summary>
        /// 从指定文件加载变量表并重建 Group，刷新左侧树与右侧表格。
        /// GroupName 取文件名（不含扩展名），便于在树上区分多份变量表。
        /// </summary>
        private void LoadTagTableFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                MessageBox.Show("文件不存在：" + filePath, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            try
            {
                string groupName = Path.GetFileNameWithoutExtension(filePath);
                int skipped;
                var defs = TagTableFile.Read(filePath, groupName, out skipped);
                if (defs.Count == 0)
                {
                    MessageBox.Show(
                        "变量表中没有可用的变量定义（需要至少 8 列：TagName,Protocol,IP,DataType,DbNumber,StartAddress,Length,Bit）。",
                        "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var testServer = MPS.Tool.Server.GetInstance();
                // 先停掉已有 Group 的轮询线程，避免重复加载产生多条连接线程
                try
                {
                    foreach (var g in testServer.Groups)
                    {
                        try { g.Shutdown(); } catch { }
                    }
                }
                catch { }

                // 直接持有新建 Group 的引用：Server 不提供移除 Group 的接口，
                // 若遍历 Server.Groups 会混入历次加载的旧实例，导致树上出现重复节点。
                var loadedGroup = new MPS.Tool.Group(groupName, testServer, defs);

                treeView1.BeginUpdate();
                treeView1.Nodes.Clear();
                treeView1.Nodes.Add(new TreeNode(loadedGroup.GroupName) { Tag = loadedGroup });
                treeView1.EndUpdate();

                if (treeView1.Nodes.Count > 0)
                    treeView1.SelectedNode = treeView1.Nodes[0];

                lblTagTablePath.Text = $"已加载：{filePath}（变量 {defs.Count} 条" +
                                       (skipped > 0 ? $"，跳过 {skipped} 行" : "") + "）";
            }
            catch (Exception ex)
            {
                MessageBox.Show("加载变量表失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                lblTagTablePath.Text = "加载失败：" + ex.Message;
            }
        }
        Group tagGroup;
        private void treeView1_AfterSelect(object sender, TreeViewEventArgs e)
        {
            if (treeView1.SelectedNode != null)
            {
                tagGroup = (Group)treeView1.SelectedNode.Tag;
                p = 0;
                rowIndex = 0;
                UpdataDataGrid();
            }
        }
        private void UpdataDataGrid()
        {
            if (dataGridView1.SelectedRows != null && dataGridView1.SelectedRows.Count > 0)
            {
                rowIndex = dataGridView1.SelectedRows[0].Index;
            }
            if (tagGroup != null)
            {
                DataTable dt = new DataTable();
                dt.Columns.Add(new DataColumn("TagName"));
                dt.Columns.Add(new DataColumn("IP"));
                dt.Columns.Add(new DataColumn("DataType"));
                dt.Columns.Add(new DataColumn("DbNr"));
                dt.Columns.Add(new DataColumn("StartAddr"));
                dt.Columns.Add(new DataColumn("DataLength"));
                dt.Columns.Add(new DataColumn("DataBit"));
                dt.Columns.Add(new DataColumn("Avilid"));
                dt.Columns.Add(new DataColumn("Value"));
                foreach (var item in tagGroup.Tags)
                {
                    string valueText = item.Result?.Value?.ToString() ?? "";
                    dt.Rows.Add(item.TagName, item.Connection?.IP, item.DataType, item.Dbnr, item.StartAddress,
                                item.DataLength, item.DataBit, item.Result?.Available, valueText);

                    //if (item.Result.Value is DateTime)
                    //{
                    //    DateTime dtTemp = (DateTime)item.Result.Value;
                    //    dt.Rows.Add(item.TagName, item.Connection.IP, item.DateType, item.Dbnr, item.StartAddress, item.DataLength, item.DataBit, item.Result.Avaliable, dtTemp.ToString());
                    //}
                    //else
                    //{
                    //    dt.Rows.Add(item.TagName, item.Connection.IP, item.DateType, item.Dbnr, item.StartAddress, item.DataLength, item.DataBit,item.Result.Avaliable,item.Result.Value.ToString());
                    //}
                }
                dataGridView1.DataSource = dt;
                foreach (DataGridViewColumn item in dataGridView1.Columns)
                {
                    item.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
                    item.SortMode = DataGridViewColumnSortMode.NotSortable;
                }
                dataGridView1.Columns["Value"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                dataGridView1.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
                dataGridView1.AllowUserToResizeRows = false;
                dataGridView1.MultiSelect = false;
                dataGridView1.AllowUserToAddRows = false;
                dataGridView1.RowHeadersVisible = false;
                dataGridView1.ReadOnly = true;
                if (dataGridView1.Rows.Count > 0)
                {
                    int scrollTo = Math.Max(0, Math.Min(p, dataGridView1.Rows.Count - 1));
                    dataGridView1.FirstDisplayedScrollingRowIndex = scrollTo;
                }
            }
        }

        private void timer1_Tick(object sender, EventArgs e)
        {
            // 无选中 Group（未加载变量表）时不刷新，避免空引用
            if (tagGroup == null || tagGroup.Tags == null || tagGroup.Tags.Count == 0)
            {
                return;
            }

            UpdataDataGrid();

            // 行数变化/越界时不再恢复选中，避免索引异常打断定时器
            if (rowIndex >= 0 && rowIndex < dataGridView1.Rows.Count)
            {
                dataGridView1.Rows[rowIndex].Selected = true;
            }
        }
        int p = 0;
        int rowIndex = 0;
        private void dataGridView1_Scroll(object sender, ScrollEventArgs e)
        {
            p = e.NewValue;
        }

        private void dataGridView1_SelectionChanged(object sender, EventArgs e)
        {

        }

        private void writeDataToolStripMenuItem_Click(object sender, EventArgs e)
        {
            frm2 = new Form2();
            frm2.StartPosition = FormStartPosition.CenterScreen;
            frm2.OnDataChange += new Action<string>(WritePlcData);
            frm2.Show();
            //frm2.OnDataChange -= WritePlcData;
        }

        private void WritePlcData(string obj)
        {
            Group group = (Group)treeView1.SelectedNode.Tag;
            if (this.dataGridView1.SelectedRows != null)
            {
                string name = this.dataGridView1.SelectedRows[0].Cells[0].Value.ToString();
                Tag tag = group.GetTag(name);
                tag.WriteValue(obj);
            }
            Console.WriteLine();
        }

        private void dataGridView1_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                this.contextMenuStrip1.Show(MousePosition);
            }
        }

        private void dataGridView1_MouseDoubleClick(object sender, MouseEventArgs e)
        {

            Group group = (Group)treeView1.SelectedNode.Tag;
            if (this.dataGridView1.SelectedRows != null)
            {
                string name = this.dataGridView1.SelectedRows[0].Cells[0].Value.ToString();
                Tag tag = group.GetTag(name);
                if (tag.Result.Available)
                {
                    if (tag.DataType == DataType.BIT)
                    {
                        if (tag.Result.Value.ToString() == "False")
                        {
                            tag.WriteValue(true);
                        }
                        else
                        {
                            tag.WriteValue(false);
                        }

                    }
                }


            }
            Console.WriteLine();
        }

        private void monitorTagToolStripMenuItem_Click(object sender, EventArgs e)
        {
            // 获取选中的 Group 和 Tag
            if (treeView1.SelectedNode == null || dataGridView1.SelectedRows == null || dataGridView1.SelectedRows.Count == 0)
            {
                MessageBox.Show("请先选择一个 Tag", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Group group = (Group)treeView1.SelectedNode.Tag;
            string tagName = dataGridView1.SelectedRows[0].Cells[0].Value.ToString();
            Tag tag = group.GetTag(tagName);

            if (tag == null)
            {
                MessageBox.Show("未找到选中的 Tag", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // 检查数据类型是否支持曲线显示
            if (!TagValueHistory.IsSupportedDataType(tag.DataType))
            {
                MessageBox.Show($"Tag '{tagName}' 的数据类型为 {tag.DataType}，不支持曲线显示。\n仅支持数值类型（BIT, BYTE, SHORT, INT, FLOAT 等）",
                    "不支持的数据类型", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // 打开监控窗口
            TagMonitorForm monitorForm = new TagMonitorForm(tag, group);
            monitorForm.StartPosition = FormStartPosition.CenterScreen;
            monitorForm.Show();
        }
    }
}
