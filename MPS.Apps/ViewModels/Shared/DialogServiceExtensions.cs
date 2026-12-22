using Prism.Services.Dialogs;

namespace MPS.Apps.ViewModels
{
    public static class DialogServiceExtensions
    {
        public static void ShowNotification(this IDialogService dialogService, string title, string message)
        {
            var parameters = new DialogParameters
            {
                { "title", title },
                { "message", message }
            };
            dialogService.ShowDialog("NotificationDialog", parameters, null);
        }
    }
}
