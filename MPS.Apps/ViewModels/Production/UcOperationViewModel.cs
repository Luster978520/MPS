using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Prism.Commands;
using Prism.Mvvm;
using MPS.Common.AuthService.Model;
using MPS.Common;
using SqlSugar;
using System.Windows.Input;
using MPS.Common.Models;

namespace MPS.Apps.ViewModels
{
    public class UcOperationViewModel : BindableBase, Prism.Regions.INavigationAware, Prism.Regions.IRegionMemberLifetime
    {

        public UcOperationViewModel()
        {
            InitializeCommands();
            InitializeDefaultValues();
            Logs = new ObservableCollection<UserOperationLog>();
               LoadDataAsync();
        }

        public bool KeepAlive => false;

        public bool IsNavigationTarget(Prism.Regions.NavigationContext navigationContext) => true;
        public void OnNavigatedTo(Prism.Regions.NavigationContext navigationContext) { }
        public void OnNavigatedFrom(Prism.Regions.NavigationContext navigationContext)
        {
            // 离开时释放数据集合，让 GC 快速回收
            Logs.Clear();
            Logs = null;
        }

        private void InitializeCommands()
        {
            RefreshCommand = new DelegateCommand(RefreshLogs);
            ExportCommand = new DelegateCommand(ExportData);
        }
        private void InitializeDefaultValues()
        {
            StartDate = DateTime.Today;
            StartTime = DateTime.Today;
            EndDate = DateTime.Today.AddDays(1);
            EndTime = DateTime.Today;
        }
        private void RefreshLogs()
        {
            CurrentPage = 1;       
          LoadDataAsync();
        }

        /// <summary>导出操作记录（最多5000行，格式可选 CSV/TXT）。</summary>
        private async void ExportData()
        {
            try
            {
                var sfd = new Microsoft.Win32.SaveFileDialog
                {
                    DefaultExt = ".csv",
                    Filter = "CSV|*.csv|TXT|*.txt",
                    FileName = $"操作记录_{DateTime.Now:yyyyMMddHHmmssfff}"
                };
                if (sfd.ShowDialog() != true) return;

                DateTime startDateTime = StartDate.GetValueOrDefault(DateTime.Today);
                startDateTime = startDateTime.Date + new TimeSpan(StartTime?.Hour ?? 0, StartTime?.Minute ?? 0, 0);
                DateTime endDateTime = EndDate.GetValueOrDefault(DateTime.Today);
                endDateTime = endDateTime.Date + new TimeSpan(EndTime?.Hour ?? 0, EndTime?.Minute ?? 0, 0);
                const int maxRows = 5000;

                var rows = await DbContext.GetInstance().Queryable<UserOperationLog>()
                    .Where(p => p.CreateTime >= startDateTime && p.CreateTime < endDateTime)
                    .OrderBy(x => x.Id, OrderByType.Desc)
                    .ToListAsync();

                var limited = rows.Take(maxRows).ToList();
                bool isCsv = System.IO.Path.GetExtension(sfd.FileName)?.ToLower() == ".csv";
                char sep = isCsv ? ',' : '\t';
                var sb = new StringBuilder();
                sb.Append("ID").Append(sep);
                sb.Append("UserName").Append(sep);
                sb.Append("EmployeeId").Append(sep);
                sb.Append("Level").Append(sep);
                sb.Append("Operation").Append(sep);
                sb.Append("ViewName").Append(sep);
                sb.Append("Description").Append(sep);
                sb.Append("UserWorkstations").Append(sep);
                sb.Append("IpAddress").Append(sep);
                sb.Append("CreateTime").Append("\r\n");
                foreach (var r in limited)
                {
                    sb.Append(r.Id).Append(sep);
                    sb.Append(Escape(r.UserName, sep)).Append(sep);
                    sb.Append(Escape(r.EmployeeId, sep)).Append(sep);
                    sb.Append(Escape(r.Level, sep)).Append(sep);
                    sb.Append(r.Operation.ToString()).Append(sep);
                    sb.Append(Escape(r.ViewName, sep)).Append(sep);
                    sb.Append(Escape(r.Description, sep)).Append(sep);
                    sb.Append(Escape(r.UserWorkstations, sep)).Append(sep);
                    sb.Append(Escape(r.IpAddress, sep)).Append(sep);
                    sb.Append(r.CreateTime.ToString("yyyy-MM-dd HH:mm:ss")).Append("\r\n");
                }

                System.IO.File.WriteAllText(sfd.FileName, sb.ToString(), new UTF8Encoding(true));
                System.Windows.MessageBox.Show($"导出完成：{limited.Count} 条", "操作记录导出",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("导出失败：" + ex.Message, "操作记录导出",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private static string Escape(string s, char sep)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOf(sep) >= 0 || s.IndexOf('"') >= 0 || s.IndexOf('\n') >= 0 || s.IndexOf('\r') >= 0)
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        private int _currentPage = 1;
        private int _pageSize = 24;
        private int _totalPages;
        public ObservableCollection<UserOperationLog> Logs { get; set; }

        private DateTime? _startDate = DateTime.Now.Date;
        public DateTime? StartDate
        {
            get { return _startDate; }
            set { SetProperty(ref _startDate, value); }
        }

        private DateTime? _startTime;
        public DateTime? StartTime
        {
            get { return _startTime; }
            set { SetProperty(ref _startTime, value); }
        }

        private DateTime? _endDate = DateTime.Now.Date.AddDays(1);
        public DateTime? EndDate
        {
            get { return _endDate; }
            set { SetProperty(ref _endDate, value); }
        }

        private DateTime? _endTime;
        public DateTime? EndTime
        {
            get { return _endTime; }
            set { SetProperty(ref _endTime, value); }
        }

        public int CurrentPage
        {
            get => _currentPage;
            set => SetProperty(ref _currentPage, value);
        }

        public int TotalPages
        {
            get => _totalPages;
            set => SetProperty(ref _totalPages, value);
        }

        private async Task LoadDataAsync()
        {
            try
            {
                DateTime startDateTime = StartDate.GetValueOrDefault(DateTime.Today);
                startDateTime = startDateTime.Date + new TimeSpan(StartTime?.Hour ?? 0, StartTime?.Minute ?? 0, 0);
                DateTime endDateTime = EndDate.GetValueOrDefault(DateTime.Today);
                endDateTime = endDateTime.Date + new TimeSpan(EndTime?.Hour ?? 0, EndTime?.Minute ?? 0, 0);


                var totalCount = await DbContext.GetInstance().Queryable<UserOperationLog>().Where(p => p.CreateTime >= startDateTime && p.CreateTime < endDateTime).CountAsync();
                TotalPages = (int)Math.Ceiling((double)totalCount / _pageSize);

                var pageData = await DbContext.GetInstance().Queryable<UserOperationLog>()
                    .Where(p => p.CreateTime >= startDateTime && p.CreateTime < endDateTime)
                    .OrderBy(x => x.Id, OrderByType.Desc)
                    .ToPageListAsync(CurrentPage, _pageSize);

                Logs.Clear();
                foreach (var item in pageData)
                    Logs.Add(item);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"加载日志失败: {ex.Message}");
            }
        }
        public ICommand RefreshCommand { get; private set; }
        public ICommand ExportCommand { get; private set; }
        private DelegateCommand _firstPageCommand;
        public DelegateCommand FirstPageCommand
        {
            get
            {
                if (_firstPageCommand == null)
                {
                    _firstPageCommand = new DelegateCommand(() =>
                    {
                        if (CurrentPage != 1)
                        {
                            CurrentPage = 1;
                            _ = LoadDataAsync();
                        }
                    });
                }
                return _firstPageCommand;
            }
        }

        private DelegateCommand _prevPageCommand;
        public DelegateCommand PrevPageCommand
        {
            get
            {
                if (_prevPageCommand == null)
                {
                    _prevPageCommand = new DelegateCommand(() =>
                    {
                        if (CurrentPage > 1)
                        {
                            CurrentPage--;
                            _ = LoadDataAsync();
                        }
                    });
                }
                return _prevPageCommand;
            }
        }

        private DelegateCommand _nextPageCommand;
        public DelegateCommand NextPageCommand
        {
            get
            {
                if (_nextPageCommand == null)
                {
                    _nextPageCommand = new DelegateCommand(() =>
                    {
                        if (CurrentPage < TotalPages)
                        {
                            CurrentPage++;
                            _ = LoadDataAsync();
                        }
                    });
                }
                return _nextPageCommand;
            }
        }

        private DelegateCommand _previousPageCommand;
        public DelegateCommand LastPageCommand
        {
            get
            {
                if (_previousPageCommand == null)
                {
                    _previousPageCommand = new DelegateCommand(() =>
                    {
                        if (CurrentPage != TotalPages)
                        {
                            CurrentPage = TotalPages;
                            _ = LoadDataAsync();
                        }
                    });
                }
               return _previousPageCommand;
            }
        }

    }
}
