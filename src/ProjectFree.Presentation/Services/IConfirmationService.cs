namespace ProjectFree.Presentation.Services;

/// <summary>Asks the user to confirm an action before the view model performs it.</summary>
public interface IConfirmationService
{
    bool Confirm(string title, string message);
}
