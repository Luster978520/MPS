using Newtonsoft.Json;
using OfficeOpenXml.FormulaParsing.FormulaExpressions;
using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using MPS.Common.AuthService.Services;
using MPS.Common.AuthService.Model;
using MPS.Common;
using MPS.Tool;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;


namespace MPS.Apps.ViewModels
{
    public class PlcTagAddDialogViewModel : BindableBase, IDialogAware, IDisposable
    {
        private readonly IEventAggregator _eventAggregator;
        private readonly IDialogService _dialogService;
        private SubscriptionToken _closeToken;
        Group _group;
        Tag _tag;

        private string _oldName;
        private int _selectIndex;
        private string _tagName;
        public string TagName
        {
            get => _tagName;
            set => SetProperty(ref _tagName, value);
        }

        private string _ip;
        public string IP
        {
            get => _ip;
            set => SetProperty(ref _ip, value);
        }

        private int _dbnr;
        public int Dbnr
        {
            get => _dbnr;
            set => SetProperty(ref _dbnr, value);
        }

        private int _startAddress;
        public int StartAddress
        {
            get => _startAddress;
            set => SetProperty(ref _startAddress, value);
        }

        private int _dataLength;
        public int DataLength
        {
            get => _dataLength;
            set => SetProperty(ref _dataLength, value);
        }

        private MPS.Tool.DataType _dateTypeValue;
        public MPS.Tool.DataType DateTypeValue
        {
            get => _dateTypeValue;
            set
            {
                if (SetProperty(ref _dateTypeValue, value))
                {
                    OnDataTypeChanged(value);
                }
            }
        }

        /// <summary>
        /// 切换数据类型时，数据长度与数据位跟随变化（除 bit 外数据位均为 0）。
        /// bit/byte=1、int/uint=2、dint/udint/REAL=4、LREAL=8、DTL=12；
        /// string/chararray 长度不限制（保留原值），其余类型数据位一律置 0。
        /// </summary>
        private void OnDataTypeChanged(MPS.Tool.DataType dataType)
        {
            switch (dataType)
            {
                case MPS.Tool.DataType.BIT:
                case MPS.Tool.DataType.BYTE:
                    DataLength = 1;
                    break;
                case MPS.Tool.DataType.INT:
                case MPS.Tool.DataType.UINT:
                    DataLength = 2;
                    break;
                case MPS.Tool.DataType.DINT:
                case MPS.Tool.DataType.UDINT:
                case MPS.Tool.DataType.REAL:
                    DataLength = 4;
                    break;
                case MPS.Tool.DataType.LREAL:
                    DataLength = 8;
                    break;
                case MPS.Tool.DataType.DTL:
                    DataLength = 12;
                    break;
                case MPS.Tool.DataType.STRING:
                case MPS.Tool.DataType.CHARARRAY:
                    // 长度不限制，保留当前值
                    break;
            }

            // 除 bit 外，其他类型数据位均为 0
            if (dataType != MPS.Tool.DataType.BIT)
            {
                DataBit = 0;
            }
        }

        private byte _dataBit;
        public byte DataBit
        {
            get => _dataBit;
            set => SetProperty(ref _dataBit, value);
        }

        private string _remark;
        public string Remark
        {
            get => _remark;
            set => SetProperty(ref _remark, value);
        }

        /// <summary>   
        /// 数据类型数据源
        /// </summary>
        private Array _lsDateType;
        public Array lsDateType
        {
            get => _lsDateType;
            set => SetProperty(ref _lsDateType, value);
        }

        public string Title => LanguageManager.Instance["Plc_EditVariableTitle"];

        public event Action<IDialogResult> RequestClose;

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public void Dispose()
        {
            // 取消订阅
            if (_closeToken != null)
            {
                _eventAggregator.GetEvent<CloseAllDialogsEvent>().Unsubscribe(_closeToken);
                _closeToken = null;
            }
        }


        public PlcTagAddDialogViewModel(IEventAggregator eventAggregator, IDialogService dialogService)
        {
            _eventAggregator = eventAggregator;
            _dialogService = dialogService;
            _closeToken = _eventAggregator.GetEvent<CloseAllDialogsEvent>().Subscribe(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));


            SaveCommand = new DelegateCommand(Save);
            CancelCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
            lsDateType = Enum.GetValues(typeof(MPS.Tool.DataType))
                                .Cast<MPS.Tool.DataType>()
                                .Where(x => x != MPS.Tool.DataType.NONE)
                                .ToArray();
        }

        private bool IsValidIpAddress(string ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return false;
            ip = ip.Trim();
            // 严格要求 4 段点分十进制 IP，每段 0~255
            var parts = ip.Split('.');
            if (parts.Length != 4) return false;
            foreach (var p in parts)
            {
                if (p.Length == 0 || p.Length > 3) return false;
                if (!p.All(char.IsDigit)) return false;
                if (!int.TryParse(p, out int v) || v < 0 || v > 255) return false;
            }
            return true;
        }

        private void Save()
        {
            if (string.IsNullOrWhiteSpace(TagName))
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_NeedTagName"]);
                return;
            }
            if (string.IsNullOrWhiteSpace(IP))
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_NeedIp"]);
                return;
            }
            if (!IsValidIpAddress(IP))
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_IpInvalid"]);
                return;
            }
            if (Dbnr <= 0)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_DbPositive"]);
                return;
            }
            if (StartAddress < 0)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_AddrPositive"]);
                return;
            }
            // 新增/编辑都必须选择数据类型（NONE 为未选择）
            if (DateTypeValue == MPS.Tool.DataType.NONE)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_NeedDataType"]);
                return;
            }
            if (DataLength <= 0)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_LengthPositive"]);
                return;
            }
            if (DataBit < 0)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_InputInvalid"]);
                return;
            }

            Tag tagEmpty = _group.GetTag(_oldName);
            if (tagEmpty == null && _group.GetTag(TagName) != null)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_NameExists"]);
                return;
            }

            // 用当前输入的 IP 获取 Connection（新 IP 则创建；UI 展示用，真正持久化由外层重建）
            var server = Server.GetInstance();
            var com = new SiemensS7(IP);
            var conn = server.GetConnection(com, IP, 102);

            int index = _group.Tags.IndexOf(tagEmpty);
            if (tagEmpty == null)
            {
                _tag = new Tag(conn, TagName, Dbnr, StartAddress, DataLength, DateTypeValue, DataBit);
                if (_selectIndex != -1)
                {
                    _group.Tags.Insert(_selectIndex + 1, _tag);
                }
                else
                {
                    _group.Tags.Add(_tag);
                }
            }
            else
            {
                _group.Tags.Remove(tagEmpty);
                _tag = new Tag(conn, TagName, Dbnr, StartAddress, DataLength, DateTypeValue, DataBit);
                _group.Tags.Insert(index, _tag);
            }
            if (_tag != null)
                _tag.Remark = Remark;
            var parameters = new DialogParameters
            {
                { "tag", _tag },
                { "group", _group }
            };
            RequestClose?.Invoke(new DialogResult(ButtonResult.OK, parameters));
        }

        public bool CanCloseDialog() => true;

        public void OnDialogClosed()
        {
            Dispose();
        }

        public void OnDialogOpened(IDialogParameters parameters)
        {
            _group = parameters.GetValue<Group>("group");
            _tag = parameters.GetValue<Tag>("tag");
            _selectIndex = parameters.GetValue<int>("index");
            if (_tag != null)
            {
                IP = _tag.Connection.IP;
                TagName = _tag.TagName;
                _oldName = _tag.TagName;
                Dbnr = _tag.Dbnr;
                StartAddress = _tag.StartAddress;
                // 先设类型（会触发 OnDataTypeChanged），再显式用标签已保存的值覆盖，
                // 避免打开编辑时把用户已配置的长度/位覆盖掉
                DateTypeValue = _tag.DataType;
                DataLength = _tag.DataLength;
                DataBit = _tag.DataBit;
                Remark = _tag.Remark;
            }
        }
    }
}
