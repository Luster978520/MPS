using Prism.Commands;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using System.Collections.ObjectModel;
using System.Linq;
using MPS.Common.AuthService.Model;
using System;
using System.Collections.Generic;
using System.Windows.Controls;
using Menu = MPS.Common.AuthService.Model.Menu;
using Prism.Events;

namespace MPS.Apps.ViewModels
{
    public class MenuSelectionDialogViewModel : BindableBase, IDialogAware
    {
        private bool _isAllSelected;
        private ObservableCollection<MenuItemViewModel> _menuItems;
        private readonly IEventAggregator _eventAggregator;
        private SubscriptionToken _closeToken;
        public void Dispose()
        {
            // 取消订阅
            if (_closeToken != null)
            {
                _eventAggregator.GetEvent<CloseAllDialogsEvent>().Unsubscribe(_closeToken);
                _closeToken = null;
            }
        }
        public bool IsAllSelected
        {
            get => _isAllSelected;
            set
            {
                if (SetProperty(ref _isAllSelected, value))
                {
                    foreach (var item in MenuItems)
                    {
                        item.IsSelected = value;
                    }
                }
            }
        }

        public ObservableCollection<MenuItemViewModel> MenuItems
        {
            get => _menuItems;
            set
            {
                SetProperty(ref _menuItems, value);
                UpdateAllSelectedState();
            }
        }

        public string Title => LanguageManager.Instance["Menu_SelectTitle"];

        public event Action<IDialogResult> RequestClose;

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public MenuSelectionDialogViewModel(IEventAggregator eventAggregator)
        {
            _eventAggregator = eventAggregator;
            _closeToken = _eventAggregator.GetEvent<CloseAllDialogsEvent>().Subscribe(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));

            MenuItems = new ObservableCollection<MenuItemViewModel>();
            SaveCommand = new DelegateCommand(Save);
            CancelCommand = new DelegateCommand(Cancel);
        }

        public void OnDialogOpened(IDialogParameters parameters)
        {
            var allMenus = parameters.GetValue<List<Menu>>("allMenus");
            var selectedMenuIds = parameters.GetValue<List<int>>("selectedMenuIds");

            MenuItems.Clear();
            //menuites 和传入的menus比对
            allMenus = allMenus.Where(p => p.Page != "N/A").OrderBy(P=>P.Page).ThenBy(P=>P.SubPage).ToList();
            foreach (var menu in allMenus)
            {
                if (selectedMenuIds.Contains(menu.Id))
                {
                    MenuItemViewModel selectMenu = new MenuItemViewModel()
                    {
                        Id = menu.Id,
                        MainPage = menu.Page,
                        SubPage = menu.SubPage,
                        Button = menu.ElementName,
                    };
                    selectMenu.IsSelected = true;
                    MenuItems.Add(selectMenu);
                }
                else
                {
                    MenuItemViewModel selectMenu = new MenuItemViewModel()
                    {
                        Id = menu.Id,
                        MainPage = menu.Page,
                        SubPage = menu.SubPage,
                        Button = menu.ElementName,
                    };
                    selectMenu.IsSelected = false;
                    MenuItems.Add(selectMenu);
                }
            }

            UpdateAllSelectedState();
        }

        private void UpdateAllSelectedState()
        {
            _isAllSelected = MenuItems.All(x => x.IsSelected);
            RaisePropertyChanged(nameof(IsAllSelected));
        }

        private void Save()
        {
            var selectedMenuIds = MenuItems.Where(x => x.IsSelected)
                                         .Select(x => x.Id)
                                         .ToList();

            var parameters = new DialogParameters
            {
                { "selectedMenuIds", selectedMenuIds }
            };

            RequestClose?.Invoke(new DialogResult(ButtonResult.OK, parameters));
        }

        private void Cancel()
        {
            RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel));
        }

        public bool CanCloseDialog() => true;

        public void OnDialogClosed()
        {
            Dispose();
        }
    }

    public class MenuItemViewModel : BindableBase
    {
        private bool _isSelected;

        public int Id { get; set; }
        public string MainPage { get; set; }
        public string PageName { get; set; }
        public string SubPage { get; set; }
        public string Button { get; set; }
        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }
    }

    public class SelectMenu : Menu
    {
        public bool Selected { get; set; }
    }
}