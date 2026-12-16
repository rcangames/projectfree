using System.Windows;
using ProjectFree.Presentation.Services;

namespace ProjectFree.UI.Services;

/// <summary>Shows a native yes/no dialog for confirmation before an action is started.</summary>
public sealed class DialogConfirmationService : IConfirmationService
{
    public bool Confirm(string title, string message)
    {
        return MessageBox.Show(
            message,
            title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}
