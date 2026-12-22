namespace TestComm
{
    partial class Form1
    {
        /// <summary>
        /// 必需的设计器变量。
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// 清理所有正在使用的资源。
        /// </summary>
        /// <param name="disposing">如果应释放托管资源，为 true；否则为 false。</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows 窗体设计器生成的代码

        /// <summary>
        /// 设计器支持所需的方法 - 不要修改
        /// 使用代码编辑器修改此方法的内容。
        /// </summary>
        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.treeView1 = new System.Windows.Forms.TreeView();
            this.dataGridView1 = new System.Windows.Forms.DataGridView();
            this.timer1 = new System.Windows.Forms.Timer(this.components);
            this.contextMenuStrip1 = new System.Windows.Forms.ContextMenuStrip(this.components);
            this.writeDataToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.monitorTagToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.btnLoadTagTable = new System.Windows.Forms.Button();
            this.btnExportSample = new System.Windows.Forms.Button();
            this.lblTagTablePath = new System.Windows.Forms.Label();

            ((System.ComponentModel.ISupportInitialize)(this.dataGridView1)).BeginInit();
            this.contextMenuStrip1.SuspendLayout();
            this.SuspendLayout();
            // 
            // treeView1
            // 
            this.treeView1.Location = new System.Drawing.Point(3, 32);
            this.treeView1.Name = "treeView1";
            this.treeView1.Size = new System.Drawing.Size(179, 534);
            this.treeView1.TabIndex = 0;
            this.treeView1.AfterSelect += new System.Windows.Forms.TreeViewEventHandler(this.treeView1_AfterSelect);
            // 
            // dataGridView1
            // 
            this.dataGridView1.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom)
            | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
            this.dataGridView1.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            this.dataGridView1.Location = new System.Drawing.Point(188, 32);
            this.dataGridView1.Name = "dataGridView1";
            this.dataGridView1.RowTemplate.Height = 23;
            this.dataGridView1.Size = new System.Drawing.Size(655, 523);
            this.dataGridView1.TabIndex = 1;
            this.dataGridView1.Scroll += new System.Windows.Forms.ScrollEventHandler(this.dataGridView1_Scroll);
            this.dataGridView1.SelectionChanged += new System.EventHandler(this.dataGridView1_SelectionChanged);
            this.dataGridView1.MouseClick += new System.Windows.Forms.MouseEventHandler(this.dataGridView1_MouseClick);
            this.dataGridView1.MouseDoubleClick += new System.Windows.Forms.MouseEventHandler(this.dataGridView1_MouseDoubleClick);
            // 
            // btnLoadTagTable
            // 
            this.btnLoadTagTable.Location = new System.Drawing.Point(3, 3);
            this.btnLoadTagTable.Name = "btnLoadTagTable";
            this.btnLoadTagTable.Size = new System.Drawing.Size(110, 25);
            this.btnLoadTagTable.TabIndex = 2;
            this.btnLoadTagTable.Text = "读取变量表";
            this.btnLoadTagTable.UseVisualStyleBackColor = true;
            this.btnLoadTagTable.Click += new System.EventHandler(this.btnLoadTagTable_Click);
            // 
            // btnExportSample
            // 
            this.btnExportSample.Location = new System.Drawing.Point(119, 3);
            this.btnExportSample.Name = "btnExportSample";
            this.btnExportSample.Size = new System.Drawing.Size(110, 25);
            this.btnExportSample.TabIndex = 3;
            this.btnExportSample.Text = "导出示例文件";
            this.btnExportSample.UseVisualStyleBackColor = true;
            this.btnExportSample.Click += new System.EventHandler(this.btnExportSample_Click);
            // 
            // lblTagTablePath
            // 
            this.lblTagTablePath.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
            this.lblTagTablePath.AutoEllipsis = true;
            this.lblTagTablePath.ForeColor = System.Drawing.Color.DimGray;
            this.lblTagTablePath.Location = new System.Drawing.Point(235, 9);
            this.lblTagTablePath.Name = "lblTagTablePath";
            this.lblTagTablePath.Size = new System.Drawing.Size(608, 16);
            this.lblTagTablePath.TabIndex = 4;
            this.lblTagTablePath.Text = "未加载变量表";
            // 
            // timer1
            // 
            this.timer1.Enabled = true;
            this.timer1.Interval = 1000;
            this.timer1.Tick += new System.EventHandler(this.timer1_Tick);
            // 
            // contextMenuStrip1
            // 
            this.contextMenuStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.writeDataToolStripMenuItem,
            this.monitorTagToolStripMenuItem});
            this.contextMenuStrip1.Name = "contextMenuStrip1";
            this.contextMenuStrip1.Size = new System.Drawing.Size(136, 48);
            // 
            // writeDataToolStripMenuItem
            // 
            this.writeDataToolStripMenuItem.Name = "writeDataToolStripMenuItem";
            this.writeDataToolStripMenuItem.Size = new System.Drawing.Size(135, 22);
            this.writeDataToolStripMenuItem.Text = "WriteData";
            this.writeDataToolStripMenuItem.Click += new System.EventHandler(this.writeDataToolStripMenuItem_Click);
            // 
            // monitorTagToolStripMenuItem
            // 
            this.monitorTagToolStripMenuItem.Name = "monitorTagToolStripMenuItem";
            this.monitorTagToolStripMenuItem.Size = new System.Drawing.Size(135, 22);
            this.monitorTagToolStripMenuItem.Text = "监控曲线";
            this.monitorTagToolStripMenuItem.Click += new System.EventHandler(this.monitorTagToolStripMenuItem_Click);
            // 
            // Form1
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(842, 567);
            this.Controls.Add(this.lblTagTablePath);
            this.Controls.Add(this.btnExportSample);
            this.Controls.Add(this.btnLoadTagTable);
            this.Controls.Add(this.dataGridView1);
            this.Controls.Add(this.treeView1);
            this.Name = "Form1";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "PLC 通信测试工具";
            ((System.ComponentModel.ISupportInitialize)(this.dataGridView1)).EndInit();
            this.contextMenuStrip1.ResumeLayout(false);
            this.ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.TreeView treeView1;
        private System.Windows.Forms.DataGridView dataGridView1;
        private System.Windows.Forms.Timer timer1;
        private System.Windows.Forms.ContextMenuStrip contextMenuStrip1;
        private System.Windows.Forms.ToolStripMenuItem writeDataToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem monitorTagToolStripMenuItem;
        private System.Windows.Forms.Button btnLoadTagTable;
        private System.Windows.Forms.Button btnExportSample;
        private System.Windows.Forms.Label lblTagTablePath;
    }
}

