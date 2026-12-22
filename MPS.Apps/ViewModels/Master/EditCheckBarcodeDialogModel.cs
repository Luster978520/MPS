using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using MPS.Common;
using System;

namespace MPS.Apps.ViewModels
{
    /// <summary>
    /// 编辑校验条码对话框：只收集条码文本并做基本校验，落库由
    /// <see cref="CheckBarcodeViewModel"/> 统一处理（保证单行）。
    /// </summary>
    public class EditCheckBarcodeDialogModel : BindableBase, IDialogAware, IDisposable
    {
        private readonly IEventAggregator _eventAggregator;
        private readonly IDialogService _dialogService;
        private SubscriptionToken _closeToken;

        private string _barcode = "";

        public EditCheckBarcodeDialogModel(IEventAggregator eventAggregator, IDialogService dialogService)
        {
            _eventAggregator = eventAggregator;
            _dialogService = dialogService;

            SaveCommand = new DelegateCommand(Save);
            CancelCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));

            _closeToken = _eventAggregator.GetEvent<CloseAllDialogsEvent>()
                .Subscribe(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
        }

        /// <summary>对话框标题。</summary>
        public string Title => LanguageManager.Instance["CheckBarcode_EditTitle"];

        /// <summary>待编辑的校验条码（字符数由输入框自带计数显示）。</summary>
        public string Barcode
        {
            get => _barcode;
            set => SetProperty(ref _barcode, value);
        }

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public event Action<IDialogResult> RequestClose;

        private void Save()
        {
            string value = (_barcode ?? "").Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                _dialogService.ShowNotification(
                    LanguageManager.Instance["Set_ValidateTitle"],
                    LanguageManager.Instance["CheckBarcode_EmptyNotAllowed"]);
                return;
            }

            RequestClose?.Invoke(new DialogResult(ButtonResult.OK,
                new DialogParameters { { "barcode", value } }));
        }

        public bool CanCloseDialog() => true;

        public void OnDialogClosed() => Dispose();

        public void OnDialogOpened(IDialogParameters parameters)
        {
            if (parameters != null && parameters.ContainsKey("barcode"))
                Barcode = parameters.GetValue<string>("barcode") ?? "";
        }

        public void Dispose()
        {
            if (_closeToken != null)
            {
                _eventAggregator.GetEvent<CloseAllDialogsEvent>().Unsubscribe(_closeToken);
                _closeToken = null;
            }
        }
    }
}
