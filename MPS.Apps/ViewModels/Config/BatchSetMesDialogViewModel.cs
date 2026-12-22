using Prism.Commands;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using MPS.Common.AuthService.Model;
using MPS.Tool;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace MPS.Apps.ViewModels
{
    /// <summary>
    /// MES 配置批量设值对话框。每行选择一个字段并输入值，可动态增删行。MESName 不可批量设置。
    /// </summary>
    public class BatchSetMesDialogViewModel : BindableBase, IDialogAware
    {
        public class BatchField
        {
            public string Key { get; set; }
            public string Label { get; set; }
            public string FieldType { get; set; } // text / bool / enum
            public override string ToString() => Label;
        }

        public class BatchSetItem : BindableBase
        {
            private BatchField _field;
            public BatchField Field
            {
                get => _field;
                set { SetProperty(ref _field, value); RaisePropertyChanged(nameof(IsBoolField)); RaisePropertyChanged(nameof(IsInputField)); RaisePropertyChanged(nameof(IsEnumField)); }
            }

            private string _value;
            public string Value { get => _value; set => SetProperty(ref _value, value); }

            private bool _boolValue;
            public bool BoolValue { get => _boolValue; set => SetProperty(ref _boolValue, value); }

            /// <summary>枚举字段选中的值（MesDataType）。</summary>
            private ParameterDataType _enumValue;
            public ParameterDataType EnumValue
            {
                get => _enumValue;
                set { SetProperty(ref _enumValue, value); }
            }

            /// <summary>枚举字段候选值（ParameterDataType）。</summary>
            public IList<ParameterDataType> EnumOptions { get; } =
                new List<ParameterDataType>((ParameterDataType[])Enum.GetValues(typeof(ParameterDataType)));

            public bool IsBoolField => Field != null && Field.FieldType == "bool";
            public bool IsInputField => Field != null && Field.FieldType == "text";
            public bool IsEnumField => Field != null && Field.FieldType == "enum";

            public int RowCount { get; set; } = 1;
            public bool CanRemove => RowCount > 1;
        }

        private static readonly List<BatchField> _availableFields = new List<BatchField>
        {
            new BatchField { Key = "MesDataType", Label = LanguageManager.Instance["Plc_MesParamType"], FieldType = "enum" },
            new BatchField { Key = "LowerLimit", Label = LanguageManager.Instance["Plc_LowerLimit"], FieldType = "text" },
            new BatchField { Key = "UpperLimit", Label = LanguageManager.Instance["Plc_UpperLimit"], FieldType = "text" },
            new BatchField { Key = "DataGroup", Label = LanguageManager.Instance["Plc_DataGroup"], FieldType = "text" },
            new BatchField { Key = "IsChecked", Label = LanguageManager.Instance["Plc_IsCheck"], FieldType = "bool" },
            new BatchField { Key = "IsUpload", Label = LanguageManager.Instance["Plc_IsUpload"], FieldType = "bool" },
        };

        private ObservableCollection<MesTagConfig> _targets = new ObservableCollection<MesTagConfig>();

        public string Title => LanguageManager.Instance["Plc_BatchSetTitle"];
        public event Action<IDialogResult> RequestClose;

        public List<BatchField> AvailableFields => _availableFields;

        private ObservableCollection<BatchSetItem> _items = new ObservableCollection<BatchSetItem>();
        public ObservableCollection<BatchSetItem> Items
        {
            get => _items;
            set => SetProperty(ref _items, value);
        }

        public DelegateCommand AddRowCommand { get; }
        public DelegateCommand<BatchSetItem> RemoveRowCommand { get; }
        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public BatchSetMesDialogViewModel()
        {
            Items = new ObservableCollection<BatchSetItem> { CreateItem() };
            AddRowCommand = new DelegateCommand(AddRow, CanAddRow).ObservesProperty(() => Items.Count);
            RemoveRowCommand = new DelegateCommand<BatchSetItem>(RemoveRow);
            SaveCommand = new DelegateCommand(Save);
            CancelCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
        }

        private const int MaxRows = 6;

        private BatchSetItem CreateItem()
        {
            var item = new BatchSetItem { Field = _availableFields[0] };
            item.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(BatchSetItem.Field))
                {
                    // 字段变更时清空旧值
                    item.Value = null;
                    item.BoolValue = false;
                }
            };
            return item;
        }

        private void AddRow()
        {
            if (Items.Count >= MaxRows) return;
            Items.Add(CreateItem());
            SyncRowCount();
        }

        /// <summary>最多允许添加至共6行（含初始1行）。</summary>
        private bool CanAddRow() => Items.Count < MaxRows;

        private void RemoveRow(BatchSetItem item)
        {
            if (Items.Count <= 1) return;
            Items.Remove(item);
            SyncRowCount();
        }

        private void SyncRowCount()
        {
            int count = Items.Count;
            foreach (var i in Items) i.RowCount = count;
        }

        private void Save()
        {
            if (_targets.Count == 0)
            {
                RequestClose?.Invoke(new DialogResult(ButtonResult.OK));
                return;
            }

            // 校验：同一字段不可在多行重复设置
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in Items)
            {
                if (item.Field == null) continue;
                string key = item.Field.Key;
                if (key == "MesName") continue;
                if (seen.Contains(key))
                {
                    string dupLabel = item.Field.Label;
                    System.Windows.MessageBox.Show(
                        LanguageManager.Instance.L("Plc_BatchDupField", dupLabel),
                        LanguageManager.Instance["Plc_BatchSetTitle"],
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }
                seen.Add(key);
            }

            // 收集每行设置（此时已保证字段不重复）
            var settings = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in Items)
            {
                if (item.Field == null) continue;
                if (item.Field.Key == "MesName") continue; // 安全跳过不应出现
                if (item.Field.FieldType == "bool")
                    settings[item.Field.Key] = item.BoolValue;
                else if (item.Field.FieldType == "enum")
                    settings[item.Field.Key] = (int)item.EnumValue;
                else
                    settings[item.Field.Key] = item.Value;
            }

            foreach (var t in _targets)
            {
                foreach (var kv in settings)
                {
                    switch (kv.Key)
                    {
                        case "MesDataType":
                            if (int.TryParse(kv.Value?.ToString(), out int dt))
                                t.MesDataType = dt;
                            break;
                        case "LowerLimit":
                            if (double.TryParse(kv.Value?.ToString(), out double ll))
                                t.LowerLimit = ll;
                            break;
                        case "UpperLimit":
                            if (double.TryParse(kv.Value?.ToString(), out double ul))
                                t.UpperLimit = ul;
                            break;
                        case "DataGroup":
                            t.DataGroup = kv.Value?.ToString() ?? "";
                            break;
                        case "IsChecked":
                            t.IsChecked = kv.Value is bool b1 && b1;
                            break;
                        case "IsUpload":
                            t.IsUpload = kv.Value is bool b2 && b2;
                            break;
                    }
                }
            }
            RequestClose?.Invoke(new DialogResult(ButtonResult.OK));
        }

        public bool CanCloseDialog() => true;
        public void OnDialogClosed() { }
        public void OnDialogOpened(IDialogParameters parameters)
        {
            var items = parameters.GetValue<List<MesTagConfig>>("targets");
            if (items != null)
            {
                _targets.Clear();
                foreach (var it in items) _targets.Add(it);
            }
        }
    }
}