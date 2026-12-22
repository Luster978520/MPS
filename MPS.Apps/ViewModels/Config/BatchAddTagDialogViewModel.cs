using Prism.Commands;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using MPS.Common.AuthService.Services;
using MPS.Common;
using MPS.Tool;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MPS.Apps.ViewModels
{
    public class BatchAddTagDialogViewModel : BindableBase, IDialogAware
    {
        private readonly IDialogService _dialogService;
        private Group _group;

        public string Title => LanguageManager.Instance["Plc_BatchAddTitle"];
        public event Action<IDialogResult> RequestClose;

        #region Bindable Properties

        private string _namePrefix;
        public string NamePrefix
        {
            get => _namePrefix;
            set => SetProperty(ref _namePrefix, value);
        }

        private int _startIndex = 1;
        public int StartIndex
        {
            get => _startIndex;
            set => SetProperty(ref _startIndex, value);
        }

        private int _count = 2;
        public int Count
        {
            get => _count;
            set => SetProperty(ref _count, Math.Max(1, value));
        }

        private string _ip;
        public string IP
        {
            get => _ip;
            set => SetProperty(ref _ip, value);
        }

        private int _dbnr = 1;
        public int Dbnr
        {
            get => _dbnr;
            set => SetProperty(ref _dbnr, value);
        }

        private DataType _dataType = DataType.INT;
        public DataType DataType
        {
            get => _dataType;
            set
            {
                if (SetProperty(ref _dataType, value))
                {
                    UpdateLengthFromDataType();
                    if (IsFixedLength) Stride = Math.Max(Stride, DataLength);
                    RaisePropertyChanged(nameof(IsFixedLength));
                }
            }
        }

        private int _dataLength = 2;
        public int DataLength
        {
            get => _dataLength;
            set => SetProperty(ref _dataLength, value);
        }

        /// <summary>STRING/CHARARRAY 等变长类型允许手动指定长度。</summary>
        public bool IsFixedLength => !(DataType == DataType.STRING || DataType == DataType.CHARARRAY);

        private int _startAddress;
        public int StartAddress
        {
            get => _startAddress;
            set => SetProperty(ref _startAddress, Math.Max(0, value));
        }

        private int _stride = 2;
        /// <summary>间隔长度：每两个变量起始地址之间的 Byte 数（自然数）。</summary>
        public int Stride
        {
            get => _stride;
            set => SetProperty(ref _stride, Math.Max(1, value));
        }

        public Array DataTypeOptions { get; }

        #endregion

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public BatchAddTagDialogViewModel(IDialogService dialogService)
        {
            _dialogService = dialogService;
            DataTypeOptions = Enum.GetValues(typeof(DataType))
                .Cast<DataType>()
                .Where(x => x != DataType.NONE && x != DataType.BIT && x != DataType.DTL)
                .ToArray();
            UpdateLengthFromDataType();

            SaveCommand = new DelegateCommand(Save);
            CancelCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
        }

        private void UpdateLengthFromDataType()
        {
            switch (DataType)
            {
                case DataType.STRING:
                case DataType.CHARARRAY:
                    // 变长类型保留用户已有长度，不自动覆盖；若当前长度为0则设默认1
                    if (DataLength <= 0) DataLength = 1;
                    break;
                case DataType.BIT:
                case DataType.BYTE: DataLength = 1; break;
                case DataType.INT:
                case DataType.UINT: DataLength = 2; break;
                case DataType.DINT:
                case DataType.UDINT:
                case DataType.REAL: DataLength = 4; break;
                case DataType.LREAL: DataLength = 8; break;
                default: DataLength = 2; break;
            }
            Stride = DataLength;
        }

        private bool IsValidIpAddress(string ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return false;
            var parts = ip.Trim().Split('.');
            if (parts.Length != 4) return false;
            foreach (var p in parts)
            {
                if (p.Length == 0 || p.Length > 3 || !p.All(char.IsDigit)) return false;
                if (!int.TryParse(p, out int v) || v < 0 || v > 255) return false;
            }
            return true;
        }

        private void Save()
        {
            if (string.IsNullOrWhiteSpace(NamePrefix))
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_BatchNeedPrefix"]);
                return;
            }
            if (Count < 1)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_BatchNeedCount"]);
                return;
            }
            if (string.IsNullOrWhiteSpace(IP) || !IsValidIpAddress(IP))
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_NeedIp"]);
                return;
            }
            if (Dbnr <= 0)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_DbPositive"]);
                return;
            }
            if (DataLength <= 0)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_LengthPositive"]);
                return;
            }
            if (Stride < 1)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_BatchNeedStride"]);
                return;
            }

            var server = Server.GetInstance();
            var conn = server.GetConnection(new SiemensS7(IP), IP, 102);
            var tags = new List<Tag>();

            for (int i = 0; i < Count; i++)
            {
                string tagName = NamePrefix + (StartIndex + i);
                int addr = StartAddress + i * (DataLength + Stride);
                tags.Add(new Tag(conn, tagName, Dbnr, addr, DataLength, DataType, 0));
            }

            var parameters = new DialogParameters
            {
                { "tags", tags },
                { "group", _group }
            };
            RequestClose?.Invoke(new DialogResult(ButtonResult.OK, parameters));
        }

        public bool CanCloseDialog() => true;
        public void OnDialogClosed() { }
        public void OnDialogOpened(IDialogParameters parameters)
        {
            _group = parameters.GetValue<Group>("group");
            var lastTag = parameters.GetValue<Tag>("lastTag");
            if (lastTag != null)
            {
                IP = lastTag.Connection?.IP ?? "";
                Dbnr = lastTag.Dbnr;
                DataType = lastTag.DataType;
                DataLength = lastTag.DataLength;
                Stride = lastTag.DataLength;
                StartAddress = lastTag.StartAddress + lastTag.DataLength;
            }
        }
    }
}