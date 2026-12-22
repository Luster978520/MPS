using Newtonsoft.Json;
using OfficeOpenXml.FormulaParsing.FormulaExpressions;
using Prism.Commands;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using MPS.Common.AuthService.Services;
using MPS.Common.AuthService.Model;
using MPS.Common;
using MPS.Tool;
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
    public class PlcTagWriteValueDialogViewModel : BindableBase, IDialogAware
    {
        private readonly MPS.Common.AuthService.Services.AuthService _authService;
        Tag _tag;

        private string _tagName;
        public string TagValue
        {
            get => _tagName;
            set => SetProperty(ref _tagName, value);
        }
         

        public string Title => LanguageManager.Instance["Plc_ModifyValueTitle"];

        public event Action<IDialogResult> RequestClose;

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public PlcTagWriteValueDialogViewModel(AuthService authService)
        {
            _authService = authService;
            SaveCommand = new DelegateCommand(Save);
            CancelCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
        }
        private void Save()
        {
            var parameters = new DialogParameters
            {
                { "value", TagValue },
            };
            RequestClose?.Invoke(new DialogResult(ButtonResult.OK, parameters));
        }   

        public bool CanCloseDialog() => true;

        public void OnDialogClosed()
        {

        }

        public void OnDialogOpened(IDialogParameters parameters)
        { 
            _tag = parameters.GetValue<Tag>("tag");
            if (_tag != null&&_tag.Result.Available==true)
            {
                TagValue = _tag.GetValue().Value.ToString();
            }
        }
    }
}
