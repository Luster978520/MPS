using Prism.Commands;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using MPS.Common;
using MPS.Common.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Microsoft.Win32;

namespace MPS.Apps.ViewModels
{
    /// <summary>
    /// 日志历史查询对话框。
    /// 通过独立弹窗选择日志类型与时间范围查询“任意历史日期”的日志，
    /// 查询结果在弹窗内独立展示，不写入主界面实时刷新、不覆盖主界面列表。
    /// </summary>
    public class LogQueryDialogViewModel : BindableBase, IDialogAware
    {
        public string Title => LanguageManager.Instance["Log_Query"];

        /// <summary>日志类型下拉数据源。</summary>
        public List<LogType> LogTypes { get; } = new List<LogType> { LogType.All, LogType.Run, LogType.Mes, LogType.Error };

        private LogType _selectedLogType = LogType.All;
        public LogType SelectedLogType
        {
            get => _selectedLogType;
            set => SetProperty(ref _selectedLogType, value);
        }

        private DateTime? _startDate = DateTime.Today;
        public DateTime? StartDate
        {
            get => _startDate;
            set => SetProperty(ref _startDate, value);
        }

        private DateTime? _startTime = DateTime.Today;
        public DateTime? StartTime
        {
            get => _startTime;
            set => SetProperty(ref _startTime, value);
        }

        private DateTime? _endDate = DateTime.Today;
        public DateTime? EndDate
        {
            get => _endDate;
            set => SetProperty(ref _endDate, value);
        }

        private DateTime? _endTime = DateTime.Today.AddDays(1);
        public DateTime? EndTime
        {
            get => _endTime;
            set => SetProperty(ref _endTime, value);
        }

        private string _productId;
        /// <summary>产品 ID 模糊查询关键字（可为空，空则不过滤）。</summary>
        public string ProductId
        {
            get => _productId;
            set => SetProperty(ref _productId, value);
        }

        private ObservableCollection<LogModel> _logs = new ObservableCollection<LogModel>();
        public ObservableCollection<LogModel> Logs
        {
            get => _logs;
            set => SetProperty(ref _logs, value);
        }

        private string _resultSummary;
        public string ResultSummary
        {
            get => _resultSummary;
            set => SetProperty(ref _resultSummary, value);
        }

        private bool _isQuerying;
        public bool IsQuerying
        {
            get => _isQuerying;
            set => SetProperty(ref _isQuerying, value);
        }

        /// <summary>查询结果显示/导出语言选项："(原始)" 表示按落盘原始文本；其余为指定语言码。</summary>
        public List<string> ViewLanguages { get; } = new List<string>
        {
            "(原始)", "zh-CN", "en-US", "es", "id", "hu", "de"
        };

        private string _selectedViewLanguage = "zh-CN";
        /// <summary>查询结果当前显示语言。切换时按该语言重渲染 Logs.Message；导出也以此语言为准。</summary>
        public string SelectedViewLanguage
        {
            get => _selectedViewLanguage;
            set
            {
                if (SetProperty(ref _selectedViewLanguage, value))
                    ReapplyViewLanguage();
            }
        }

        /// <summary>导出命令。</summary>
        public DelegateCommand ExportCommand { get; private set; }

        /// <summary>查询命令。</summary>
        public DelegateCommand QueryCommand { get; private set; }

        /// <summary>关闭命令。</summary>
        public DelegateCommand CloseCommand { get; private set; }

        public event Action<IDialogResult> RequestClose;

        public LogQueryDialogViewModel()
        {
            QueryCommand = new DelegateCommand(ExecuteQuery);
            ExportCommand = new DelegateCommand(ExportLogs);
            CloseCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
        }

        /// <summary>
        /// 按所选类型与时间范围调用历史读取接口（本地文件全量单遍读 + 日期过滤），
        /// 结果倒序取最新 500 条展示在弹窗内。
        /// </summary>
        private void ExecuteQuery()
        {
            DateTime startTime = (StartDate ?? DateTime.Today).Date
                                 + new TimeSpan(StartTime?.Hour ?? 0, StartTime?.Minute ?? 0, StartTime?.Second ?? 0);
            DateTime endTime = (EndDate ?? DateTime.Today).Date
                               + new TimeSpan(EndTime?.Hour ?? 24, EndTime?.Minute ?? 0, EndTime?.Second ?? 0);

            if (endTime < startTime)
            {
                ResultSummary = LanguageManager.Instance["Log_QueryRangeInvalid"];
                return;
            }

            IsQuerying = true;
            try
            {
                // 弹窗查询走独立历史读取，不经过增量缓存的 ReadLogs，避免影响主界面实时增量刷新
                string keyword = string.IsNullOrWhiteSpace(ProductId) ? null : ProductId.Trim();
                var rows = MPS.Common.LocalLogReader.ReadLogsByDateRangeFull(
                    startTime, endTime, SelectedLogType, interfaceName: null, take: 500, productId: keyword);

                Logs.Clear();
                foreach (var l in rows) Logs.Add(l);

                ResultSummary = string.Format(LanguageManager.Instance["Log_QueryResultCount"], rows.Count);
            }
            catch (Exception ex)
            {
                ResultSummary = ex.Message;
            }
            finally
            {
                IsQuerying = false;
            }
        }

        /// <summary>导出查询结果到 CSV，导出文本按所选语言渲染（无参日志用指定语言模板，带参/无 key 回退落盘原文）。</summary>
        private void ExportLogs()
        {
            if (Logs == null || Logs.Count == 0)
            {
                ResultSummary = LanguageManager.Instance["Log_ExportEmpty"];
                return;
            }

            var save = new SaveFileDialog
            {
                Filter = "CSV 文件 (*.csv)|*.csv",
                DefaultExt = ".csv",
                FileName = $"LogQuery_{DateTime.Now:yyyyMMdd_HHmmss}"
            };
            if (save.ShowDialog() != true) return;

            try
            {
                using (var sw = new StreamWriter(save.FileName, false, new UTF8Encoding(true)))
                {
                    sw.WriteLine(string.Join(",", new[]
                    {
                        Csv(LanguageManager.Instance["Log_Time"]),
                        Csv(LanguageManager.Instance["Log_Type"]),
                        Csv(LanguageManager.Instance["Log_Interface"]),
                        Csv(LanguageManager.Instance["Log_ProductID"]),
                        Csv(LanguageManager.Instance["Log_Result"]),
                        Csv(LanguageManager.Instance["Log_Content"])
                    }));

                    foreach (var l in Logs)
                    {
                        sw.WriteLine(string.Join(",", new[]
                        {
                            Csv(l.RecordTime.ToString("yyyy-MM-dd HH:mm:ss")),
                            Csv(l.LogType),
                            Csv(l.InterfaceName),
                            Csv(l.ProductID),
                            Csv(l.Result),
                            Csv(RenderByViewLanguage(l))
                        }));
                    }
                }

                ResultSummary = string.Format(LanguageManager.Instance["Log_ExportOk"], save.FileName);
            }
            catch (Exception ex)
            {
                ResultSummary = ex.Message;
            }
        }

        /// <summary>按当前显示语言渲染单条日志文本：无参日志用指定语言模板，带参/无 key 回退落盘原文。</summary>
        private string RenderByViewLanguage(LogModel l)
        {
            string lang = SelectedViewLanguage;
            // "(原始)" / 空：用落盘原文（日志文件语言）
            if (string.IsNullOrWhiteSpace(lang) || lang == "(原始)")
                return string.IsNullOrEmpty(l.RawMessage) ? l.Message : l.RawMessage;

            // 指定语言：无参日志按该语言模板重建；带参/无 key 对该语言做反向翻译（识别到的中文片段译文）
            return LanguageManager.Instance.RenderLogText(l.LogKey, l.RawMessage, lang);
        }

        /// <summary>切换显示语言后，按所选语言重渲染 Logs 中每条 Message 并刷新界面。</summary>
        private void ReapplyViewLanguage()
        {
            if (Logs == null || Logs.Count == 0) return;
            foreach (var l in Logs)
            {
                l.Message = RenderByViewLanguage(l);
            }
            // LogModel.Message 为普通 CLR 属性，不能逐条触发通知；用整表重建刷新 DataGrid。
            var snapshot = Logs.ToList();
            Logs.Clear();
            foreach (var x in snapshot) Logs.Add(x);
        }

        /// <summary>CSV 单元格转义：含逗号/引号/换行时用双引号包裹并把内部引号翻倍。</summary>
        private static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        public bool CanCloseDialog() => true;

        public void OnDialogClosed() { }

        public void OnDialogOpened(IDialogParameters parameters)
        {
            // 默认查询今天
            StartDate = DateTime.Today;
            StartTime = DateTime.Now.Date;
            EndDate = DateTime.Today;
            EndTime = DateTime.Now.Date.AddDays(1);
        }
    }
}