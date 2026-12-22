using Prism.Commands;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using MPS.Common.Models;
using System;
using System.Collections.ObjectModel;
using System.Globalization;

namespace MPS.Apps.ViewModels
{
    /// <summary>
    /// 数据查询-上传参数值 详情对话框。
    /// 双击数据查询页「上传参数值」单元格后弹出，按参数行展示：时间、SFC、参数名、值、类型、上限、下限。
    /// 当参数类型为 NUMBER 且值超出上下限时，整行以红色高亮提示。
    /// </summary>
    public class UploadDataDetailDialogViewModel : BindableBase, IDialogAware
    {
        public class DetailRow : BindableBase
        {
            public string Name { get; set; }
            public string Value { get; set; }
            public string Type { get; set; }
            public string UpperText { get; set; }
            public string LowerText { get; set; }
            /// <summary>是否启用上下限校验（存储时来自配置项“是否校验”）</summary>
            public bool IsCheck { get; set; }

            /// <summary>
            /// 是否数值超限：仅当该项启用了上下限校验（IsCheck）且值可解析并超出上下限时为 true。
            /// 不再依赖类型是否为 NUMBER 判定。
            /// </summary>
            public bool IsOutOfRange
            {
                get
                {
                    if (!IsCheck) return false;
                    if (!double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                        return false;
                    if (double.TryParse(UpperText, NumberStyles.Float, CultureInfo.InvariantCulture, out double up) && v > up)
                        return true;
                    if (double.TryParse(LowerText, NumberStyles.Float, CultureInfo.InvariantCulture, out double lo) && v < lo)
                        return true;
                    return false;
                }
            }
        }

        public string Title => LanguageManager.Instance["Data_DetailTitle"];

        public event Action<IDialogResult> RequestClose;

        private ObservableCollection<DetailRow> _rows = new ObservableCollection<DetailRow>();
        public ObservableCollection<DetailRow> Rows
        {
            get => _rows;
            set => SetProperty(ref _rows, value);
        }

        public string HeaderTime { get; set; }
        public string HeaderSfc { get; set; }
        public string HeaderInterface { get; set; }
        public string HeaderStation { get; set; }

        /// <summary>关闭命令（右上角/取消）。</summary>
        public DelegateCommand CloseCommand { get; private set; }

        public UploadDataDetailDialogViewModel()
        {
            CloseCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
        }

        public bool CanCloseDialog() => true;

        public void OnDialogClosed() { }

        public void OnDialogOpened(IDialogParameters parameters)
        {
            int id = parameters.GetValue<int>("uploadDataId");
            if (id <= 0) return;
            string tableName = parameters.GetValue<string>("tableName");
            if (string.IsNullOrWhiteSpace(tableName))
                tableName = "UploadData";

            // 按 ID + 表名重新查库（上传查询为 UploadData，本地查询为 LocalData），
            // 保证拿到完整 UploadDataValue，避免复杂对象经 DialogParameters 传递丢失数据。
            UploadData data;
            try
            {
                var db = MPS.Common.DbContext.GetInstance();
                data = db.Queryable<UploadData>().AS(tableName).Where(x => x.ID == id).First();
            }
            catch
            {
                data = null;
            }
            if (data == null) return;

            HeaderTime = data.Time.ToString("yyyy-MM-dd HH:mm:ss");
            HeaderSfc = data.SFC;
            HeaderInterface = data.InterfaceName;
            HeaderStation = data.StationName;
            RaisePropertyChanged(nameof(HeaderTime));
            RaisePropertyChanged(nameof(HeaderSfc));
            RaisePropertyChanged(nameof(HeaderInterface));
            RaisePropertyChanged(nameof(HeaderStation));

            Rows = new ObservableCollection<DetailRow>();
            foreach (var item in data.GetParameters())
            {
                Rows.Add(new DetailRow
                {
                    Name = item.name,
                    Value = item.value,
                    Type = item.TypeDisplay,
                    UpperText = item.upperLimit?.ToString("0.######") ?? "",
                    LowerText = item.lowerLimit?.ToString("0.######") ?? "",
                    IsCheck = item.isCheck
                });
            }
        }
    }
}